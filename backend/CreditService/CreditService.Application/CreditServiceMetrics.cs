namespace CreditService.Application;

/// <summary>进程内轻量计数器（T10 告警信号源）：Credit 预授权释放/过期兜底。</summary>
public static class CreditServiceMetrics
{
    private static long _releaseFailures;
    private static long _expiredReservations;

    public static long ReleaseFailures => Interlocked.Read(ref _releaseFailures);
    public static void RecordReleaseFailure() => Interlocked.Increment(ref _releaseFailures);

    /// <summary>被 TTL 兜底自动释放的预授权数：持续增长说明调用方补偿路径在漏释放。</summary>
    public static long ExpiredReservations => Interlocked.Read(ref _expiredReservations);
    public static void RecordExpiredReservations(int count) => Interlocked.Add(ref _expiredReservations, count);

    public static string RenderPrometheus() =>
        "# HELP credit_release_failures_total Credit reservation release attempts that failed\n" +
        "# TYPE credit_release_failures_total counter\n" +
        $"credit_release_failures_total {ReleaseFailures}\n" +
        "# HELP credit_reservations_expired_total Reservations auto-released by the held TTL sweep\n" +
        "# TYPE credit_reservations_expired_total counter\n" +
        $"credit_reservations_expired_total {ExpiredReservations}\n";
}
