using CreditService.Application;
using CreditService.Domain;
using MediatR;

/// <summary>
/// P2-1a 预授权 TTL 兜底：周期性把超过 <c>Credits:HeldTtl</c> 仍为 HELD 的预授权自动释放，
/// 并为每条写 <see cref="CreditPolicy.ReservationExpiredEntryType"/> ledger。
///
/// 调用方补偿路径（Practice/GalGame 的 catch-Release、启动恢复释放）已覆盖常规失败；
/// 本服务只处理补偿本身失败的残余窗口（如 GalGame 启动时 CreditService 恰好不可用）。
/// 开关：<c>Credits:ExpirySweepEnabled</c>（默认 true），<c>Credits:ExpirySweepInterval</c>（默认 5 分钟）。
/// </summary>
public sealed class ReservationExpiryHostedService(
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<ReservationExpiryHostedService> logger) : BackgroundService
{
    public const string SweepFailedMetric = "credit_reservation_expiry_sweep_failures_total";

    private static long _sweepFailures;
    public static long SweepFailures => Interlocked.Read(ref _sweepFailures);

    private readonly TimeSpan _ttl = Parse(configuration["Credits:HeldTtl"], TimeSpan.FromHours(24), "Credits:HeldTtl");
    private readonly TimeSpan _interval = Parse(configuration["Credits:ExpirySweepInterval"], TimeSpan.FromMinutes(5), "Credits:ExpirySweepInterval");
    private readonly bool _enabled = configuration.GetValue("Credits:ExpirySweepEnabled", true);

    public TimeSpan HeldTtl => _ttl;
    public bool Enabled => _enabled;

    private static TimeSpan Parse(string? raw, TimeSpan fallback, string name)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        if (!TimeSpan.TryParse(raw, out var parsed) || parsed <= TimeSpan.Zero)
            throw new InvalidOperationException($"{name} must be a positive TimeSpan (e.g. 24:00:00).");
        return parsed;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_enabled) return;
        // 首次延迟一个完整间隔：给启动恢复（GalGame）留出先手释放的窗口，避免同时争抢同一预授权
        try { await Task.Delay(_interval, stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = services.CreateScope();
                var result = await services.GetRequiredService<ISender>()
                    .Send(new ExpireStaleReservationsCommand(_ttl), stoppingToken);
                if (result.ReleasedCount > 0)
                    logger.LogWarning(
                        "Reservation expiry sweep released {Count} stale reservation(s) totalling {Units} units; operations: {Operations}",
                        result.ReleasedCount, result.ReleasedUnits,
                        string.Join(',', result.ReleasedOperationIds.Take(20)));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                Interlocked.Increment(ref _sweepFailures);
                logger.LogError(error, "Reservation expiry sweep failed; will retry next interval.");
            }

            try { await Task.Delay(_interval, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
