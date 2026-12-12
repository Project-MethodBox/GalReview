// ============================================================================
// 启动恢复：将因服务重启而卡在 RUNNING/QUEUED 的生成任务标记为 FAILED，
// 并释放它们仍持有的 HELD 预授权。
// ============================================================================

public static class GalGameStartupRecovery
{
    public static async Task RecoverStaleJobsAsync(WebApplication app, bool useMongoStore)
    {
        if (!useMongoStore) return;
        var startupLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("GalGameService");
        try
        {
            var store = app.Services.GetRequiredService<IGameStore>();
            var recovery = store.RecoverStaleJobs();
            if (recovery.FailedCount == 0) return;
            startupLogger.LogWarning("Startup recovery: {Count} stale job(s) marked as FAILED", recovery.FailedCount);
            // 恢复置 FAILED 的作业仍持有 HELD 预授权，必须释放，避免 credits 悬挂。
            // 释放交给后台重试队列：CreditService 恰在 GalGame 启动时不可用是常见场景，
            // 此前只 LogError 一次即永久 HELD；最终兜底由 CreditService 的预授权 TTL 清理负责。
            app.Services.GetRequiredService<CreditReleaseRetryQueue>().Enqueue(recovery.FailedJobIds);
        }
        catch (Exception ex)
        {
            startupLogger.LogWarning(ex, "Startup recovery failed; stale jobs may remain in RUNNING/QUEUED state");
        }
        await Task.CompletedTask;
    }
}
