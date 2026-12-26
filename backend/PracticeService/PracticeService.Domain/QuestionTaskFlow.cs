namespace PracticeService.Domain;

/// <summary>
/// 成题任务的状态机（TermFinale 口径）：parsed → grounded → generated → verified → published。
/// 任一门禁不过都不允许进入 published，也就不允许把任务标记为「完成」。
/// </summary>
public enum QuestionTaskStage { Parsed, Grounded, Generated, Verified, Published }

public sealed record QuestionTaskOutcome(
    QuestionTaskStage Stage,
    PracticeJobStatus Status,
    IReadOnlyList<PracticeJobDiagnostic> Diagnostics);

public static class QuestionTaskFlow
{
    public const string GateFailureCode = "QUESTION_GATE_FAILED";
    public const string AwaitingReviewCode = "QUESTION_AWAITING_REVIEW";

    /// <summary>
    /// 汇总一次成题任务的最终阶段与状态。
    /// 有题命中门禁时停在 verified 并记为部分成功；全部题目都进入正式题库才算 published。
    /// </summary>
    public static QuestionTaskOutcome Complete(
        int createdCount,
        int gateFailedCount,
        int awaitingReviewCount,
        IReadOnlyList<PracticeJobDiagnostic> diagnostics)
    {
        var all = diagnostics.ToList();
        if (createdCount == 0)
            return new(QuestionTaskStage.Verified, PracticeJobStatus.Failed, all);
        if (gateFailedCount > 0)
        {
            all.Add(new(null, GateFailureCode, $"{gateFailedCount} 道题没有通过证据链门禁，任务不能标记为完成。", false));
            return new(QuestionTaskStage.Verified, PracticeJobStatus.PartiallySucceeded, all);
        }
        if (awaitingReviewCount > 0)
        {
            all.Add(new(null, AwaitingReviewCode, $"{awaitingReviewCount} 道题在待复核队列中，接受后才进入正式题库。", false));
            return new(QuestionTaskStage.Verified, PracticeJobStatus.PartiallySucceeded, all);
        }
        return new(QuestionTaskStage.Published, PracticeJobStatus.Succeeded, all);
    }
}
