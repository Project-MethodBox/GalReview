using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

/// <summary>
/// P2-1b：启动恢复释放失败的预授权进入后台重试队列，指数退避重试；
/// 重试耗尽计放弃，最终由 CreditService 的 TTL 清理兜底。
/// </summary>
public sealed class CreditReleaseRetryQueueTests
{
private sealed class ScriptedBilling : IGameCreditBilling
{
    private readonly Func<Guid, int, bool> _shouldSucceedOnAttempt;
    public readonly List<(Guid OperationId, int Attempt)> Calls = [];
    public int ReleaseCalls;

    public ScriptedBilling(Func<Guid, int, bool> shouldSucceedOnAttempt) => _shouldSucceedOnAttempt = shouldSucceedOnAttempt;

    public Task ReserveAsync(Guid userId, Guid operationId, long estimated, CancellationToken ct) => Task.CompletedTask;
    public Task SettleAsync(Guid operationId, long actual, CancellationToken ct) => Task.CompletedTask;

    public Task ReleaseAsync(Guid operationId, CancellationToken ct)
    {
        var attempt = Calls.Count(x => x.OperationId == operationId) + 1;
        Calls.Add((operationId, attempt));
        Interlocked.Increment(ref ReleaseCalls);
        return _shouldSucceedOnAttempt(operationId, attempt)
            ? Task.CompletedTask
            : throw new HttpRequestException("credits service unavailable");
    }
}

private static CreditReleaseRetryQueue CreateQueue(int maxAttempts = 8, int baseDelaySeconds = 1) =>
    new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["CreditReleaseRetry:MaxAttempts"] = maxAttempts.ToString(),
        ["CreditReleaseRetry:BaseDelaySeconds"] = baseDelaySeconds.ToString(),
    }).Build());

[Fact]
public void Enqueue_and_TakeDue_round_trip_immediate_items()
{
    var queue = CreateQueue();
    var a = Guid.NewGuid();
    var b = Guid.NewGuid();
    queue.Enqueue([a, b]);
    Assert.Equal(0, queue.PendingCount);
    Assert.True(queue.Reader.TryRead(out var first));
    Assert.True(queue.Reader.TryRead(out var second));
    Guid[] actual = [first, second];
Array.Sort(actual);
Guid[] expected = [a, b];
Array.Sort(expected);
Assert.Equal(expected, actual);
}

[Fact]
public void ScheduleRetry_respects_backoff_and_drops_at_max_attempts()
{
    var queue = CreateQueue(maxAttempts: 3, baseDelaySeconds: 1);
    var op = Guid.NewGuid();

    Assert.True(queue.ScheduleRetry(op, 1));
    Assert.True(queue.ScheduleRetry(op, 2));
    Assert.Equal(2, queue.PendingCount);
    // 第 3 次已达 maxAttempts=3：放弃并计数
    Assert.False(queue.ScheduleRetry(op, 3));
    Assert.Equal(1, queue.AbandonedCount);

    // 尚未到退避时间：不可取
    Assert.Empty(queue.TakeDue());
    Assert.NotNull(queue.NextDelay());
}

[Fact]
public async Task Worker_retries_until_success_then_records_release()
{
    var queue = CreateQueue(maxAttempts: 8, baseDelaySeconds: 1);
    var billing = new ScriptedBilling((_, attempt) => attempt >= 3); // 第 3 次成功
    var op = Guid.NewGuid();
    using var services = new ServiceCollection()
        .AddSingleton<IGameCreditBilling>(billing)
        .BuildServiceProvider();
    using var worker = new CreditReleaseRetryWorker(queue, services, NullLogger<CreditReleaseRetryWorker>.Instance);

    queue.Enqueue(op);
    await worker.StartAsync(CancellationToken.None);
    // 前两次失败后分别退避 1s、2s，第 3 次成功；给足时间
    await WaitUntil(() => queue.ReleasedCount >= 1, TimeSpan.FromSeconds(15));
    await worker.StopAsync(CancellationToken.None);

    Assert.Equal(1, queue.ReleasedCount);
    Assert.Equal(0, queue.AbandonedCount);
    Assert.Equal(3, billing.Calls.Count(x => x.OperationId == op));
    Assert.Equal(0, queue.PendingCount);
}

[Fact]
public async Task Worker_gives_up_after_max_attempts_and_counts_abandon()
{
    var queue = CreateQueue(maxAttempts: 3, baseDelaySeconds: 1);
    var billing = new ScriptedBilling((_, _) => false); // 永远失败
    using var services = new ServiceCollection()
        .AddSingleton<IGameCreditBilling>(billing)
        .BuildServiceProvider();
    using var worker = new CreditReleaseRetryWorker(queue, services, NullLogger<CreditReleaseRetryWorker>.Instance);

    var op = Guid.NewGuid();
    queue.Enqueue(op);
    await worker.StartAsync(CancellationToken.None);
    await WaitUntil(() => queue.AbandonedCount >= 1, TimeSpan.FromSeconds(15));
    await worker.StopAsync(CancellationToken.None);

    Assert.Equal(1, queue.AbandonedCount);
    Assert.Equal(0, queue.ReleasedCount);
    Assert.Equal(3, billing.Calls.Count(x => x.OperationId == op));
    Assert.Equal(0, queue.PendingCount);
}

[Fact]
public async Task Worker_isolates_failures_per_operation()
{
    var queue = CreateQueue(maxAttempts: 8, baseDelaySeconds: 1);
    var billing = new ScriptedBilling((opId, _) => opId != AlwaysFailId);
    using var services = new ServiceCollection()
        .AddSingleton<IGameCreditBilling>(billing)
        .BuildServiceProvider();
    using var worker = new CreditReleaseRetryWorker(queue, services, NullLogger<CreditReleaseRetryWorker>.Instance);

    var ok = Guid.NewGuid();
    queue.Enqueue(AlwaysFailId);
    queue.Enqueue(ok);
    await worker.StartAsync(CancellationToken.None);
    await WaitUntil(() => queue.ReleasedCount >= 1, TimeSpan.FromSeconds(10));
    await worker.StopAsync(CancellationToken.None);

    Assert.Equal(1, queue.ReleasedCount);
    Assert.Equal(1, billing.Calls.Count(x => x.OperationId == ok));
    Assert.Contains(billing.Calls, x => x.OperationId == AlwaysFailId);
}

private static readonly Guid AlwaysFailId = Guid.Parse("0f0f0f0f-0f0f-4f0f-8f0f-0f0f0f0f0f0f");

private static async Task WaitUntil(Func<bool> condition, TimeSpan timeout)
{
    var deadline = DateTimeOffset.UtcNow + timeout;
    while (!condition())
    {
        if (DateTimeOffset.UtcNow > deadline) throw new TimeoutException("Condition not met in time.");
        await Task.Delay(50);
    }
}
}
