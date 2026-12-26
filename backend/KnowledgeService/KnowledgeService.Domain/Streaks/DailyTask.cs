namespace KnowledgeService.Domain.Streaks;

/// <summary>
/// 每日任务的完成证据，由复习日志汇总而来。
/// </summary>
/// <param name="DueCount">今天到期（含逾期未清）的知识点数量。</param>
/// <param name="CompletedDueCount">其中今天已经真正复习过的数量。</param>
/// <param name="NewPointCount">今天首次接触的知识点数量。</param>
/// <param name="MockExamCount">今天完成的模拟卷套数。</param>
public sealed record DailyTaskEvidence(
    int DueCount,
    int CompletedDueCount,
    int NewPointCount,
    int MockExamCount);

/// <summary>
/// 每日任务条目。任务只打勾，不加分、不兑换、不参与排名（方案 §5.6 / §8.2）。
/// </summary>
/// <param name="Id">任务标识，跨天稳定。</param>
/// <param name="Title">任务标题。</param>
/// <param name="Done">是否已完成。</param>
/// <param name="Target">目标数量。</param>
/// <param name="Progress">已完成数量。</param>
public sealed record DailyTask(
    string Id,
    string Title,
    bool Done,
    int Target,
    int Progress);

/// <summary>
/// 三条每日任务的判定逻辑（方案 §8.2）：复习到期 / 学新知识点 / 做一套模拟卷。
/// </summary>
public static class DailyTaskEvaluator
{
    /// <summary>复习到期任务的标识。</summary>
    public const string ReviewDueTaskId = "review-due";

    /// <summary>学新知识点任务的标识。</summary>
    public const string LearnNewPointTaskId = "learn-new-point";

    /// <summary>模拟卷任务的标识。</summary>
    public const string MockExamTaskId = "mock-exam";

    /// <summary>按证据计算三条任务的状态。</summary>
    public static IReadOnlyList<DailyTask> Compute(DailyTaskEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        var dueTarget = Math.Max(0, evidence.DueCount);
        var dueProgress = Math.Max(0, evidence.CompletedDueCount);
        var newPointProgress = Math.Max(0, evidence.NewPointCount);
        var mockExamProgress = Math.Max(0, evidence.MockExamCount);

        return
        [
            new DailyTask(
                ReviewDueTaskId,
                $"复习到期 {dueTarget}",
                dueTarget > 0 && dueProgress >= dueTarget,
                dueTarget,
                dueProgress),
            new DailyTask(
                LearnNewPointTaskId,
                "学新知识点 1",
                newPointProgress >= 1,
                1,
                newPointProgress),
            new DailyTask(
                MockExamTaskId,
                "做一套模拟卷（任一）",
                mockExamProgress >= 1,
                1,
                mockExamProgress)
        ];
    }
}
