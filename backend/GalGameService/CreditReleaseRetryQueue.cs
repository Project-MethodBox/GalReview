using System.Threading.Channels;

/// <summary>
/// P2-1b：HELD 预授权释放的后台重试队列。
///
/// 启动恢复把卡死的生成任务置 FAILED 后，其预授权仍需 CreditService 释放。此前释放失败只记
/// 一次 LogError，该预授权便永久 HELD。现在失败的释放进入本队列，由 HostedService 以指数退避
/// 重试（默认 2s × 2^n，最多 8 次 ≈ 8.5 分钟）；重试耗尽后记录指标并放弃——此时 CreditService
/// 侧的预授权 TTL 清理（ReservationExpiryHostedService）是最终兜底。
///
/// 进程内语义：随 Host 取消并排空；不做持久化（重启后会由新的启动恢复重新入队）。
/// </summary>
public sealed class CreditReleaseRetryQueue
{
    public sealed record PendingRelease(Guid OperationId, int Attempt, DateTimeOffset ReadyAt);

    public const int DefaultMaxAttempts = 8;
    public const int DefaultBaseDelaySeconds = 2;

    private readonly object _sync = new();
    private readonly List<PendingRelease> _pending = [];
    private readonly Channel<Guid> _immediate = Channel.CreateUnbounded<Guid>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    private readonly int _maxAttempts;
    private readonly TimeSpan _baseDelay;

    public CreditReleaseRetryQueue(IConfiguration configuration)
    {
        _maxAttempts = Math.Clamp(configuration.GetValue("CreditReleaseRetry:MaxAttempts", DefaultMaxAttempts), 1, 20);
        _baseDelay = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("CreditReleaseRetry:BaseDelaySeconds", DefaultBaseDelaySeconds), 1, 60));
    }

    /// <summary>当前排队等待释放的预授权数（含等待退避的），供 /readyz 与运维观测。</summary>
    public int PendingCount { get { lock (_sync) return _pending.Count; } }

    /// <summary>重试耗尽、最终放弃的预授权数——告警信号，持续增长说明 CreditService 长时间不可用。</summary>
    public long AbandonedCount => Interlocked.Read(ref _abandoned);

    /// <summary>成功释放的预授权数（含重试后成功）。</summary>
    public long ReleasedCount => Interlocked.Read(ref _released);

    private long _abandoned;
    private long _released;

    public void Enqueue(IEnumerable<Guid> operationIds)
    {
        foreach (var id in operationIds) Enqueue(id);
    }

    public void Enqueue(Guid operationId)
    {
        if (!_immediate.Writer.TryWrite(operationId))
            throw new InvalidOperationException("Credit release retry queue is completed.");
    }

    /// <summary>Worker 读取立即队列；返回 false 表示队列已关闭。</summary>
    internal ChannelReader<Guid> Reader => _immediate.Reader;
    internal void Complete() => _immediate.Writer.TryComplete();

    /// <summary>取出已到退避时间的重试项（携带其 attempt，保证次数累计而非重置）。</summary>
    internal List<PendingRelease> TakeDue()
    {
        lock (_sync)
        {
            if (_pending.Count == 0) return [];
            var now = DateTimeOffset.UtcNow;
            var due = new List<PendingRelease>();
            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].ReadyAt > now) continue;
                due.Add(_pending[i]);
                _pending.RemoveAt(i);
            }
            return due;
        }
    }

    internal TimeSpan? NextDelay()
    {
        lock (_sync)
        {
            if (_pending.Count == 0) return null;
            var wait = _pending.Min(x => x.ReadyAt) - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(50);
        }
    }

    /// <summary>
    /// 第 <paramref name="attempt"/> 次释放失败后安排第 attempt+1 次；若下一次会超过最大次数则计放弃并返回 false。
    /// 存入的是「下一次」的 attempt，保证 Worker 取出后调用 ReleaseAsync(op, next) 时次数严格累计。
    /// </summary>
    internal bool ScheduleRetry(Guid operationId, int attempt)
    {
        var next = attempt + 1;
        if (next > _maxAttempts)
        {
            Interlocked.Increment(ref _abandoned);
            return false;
        }
        var delay = TimeSpan.FromSeconds(_baseDelay.TotalSeconds * Math.Pow(2, Math.Max(0, attempt - 1)));
        lock (_sync) _pending.Add(new PendingRelease(operationId, next, DateTimeOffset.UtcNow + delay));
        return true;
    }

    internal void RecordReleased() => Interlocked.Increment(ref _released);
}

public sealed class CreditReleaseRetryWorker(
    CreditReleaseRetryQueue queue,
    IServiceProvider services,
    ILogger<CreditReleaseRetryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                foreach (var due in queue.TakeDue())
                    await ReleaseAsync(due.OperationId, due.Attempt, stoppingToken);

                if (queue.Reader.TryRead(out var operationId))
                {
                    await ReleaseAsync(operationId, 1, stoppingToken);
                    continue;
                }

                if (queue.NextDelay() is { } delay)
                {
                    await Task.WhenAny(queue.Reader.WaitToReadAsync(stoppingToken).AsTask(), Task.Delay(delay, stoppingToken));
                    continue;
                }

                if (!await queue.Reader.WaitToReadAsync(stoppingToken)) break;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutdown
        }
    }

    private async Task ReleaseAsync(Guid operationId, int attempt, CancellationToken ct)
    {
        try
        {
            // 从根 Provider 取 billing：与请求路径用同一 HttpClientFactory 配置
            await services.GetRequiredService<IGameCreditBilling>().ReleaseAsync(operationId, ct);
            queue.RecordReleased();
            if (attempt > 1) logger.LogInformation("Released HELD credits for {GenerationId} on retry #{Attempt}", operationId, attempt);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 关闭中断：该预授权交由下次启动恢复或 CreditService TTL 兜底
        }
        catch (Exception error)
        {
            if (queue.ScheduleRetry(operationId, attempt))
                logger.LogWarning(error, "Unable to release credits for {GenerationId}; retry #{Next} scheduled", operationId, attempt + 1);
            else
                logger.LogError(error, "Gave up releasing credits for {GenerationId} after {Attempts} attempts; CreditService TTL sweep is the final backstop", operationId, attempt);
        }
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Complete();
        return base.StopAsync(cancellationToken);
    }
}
