using KnowledgeService.Domain.Mastery;

namespace KnowledgeService.Application.Scheduling;

/// <summary>
/// 一个待复习候选点的调度视图：到期 / 预先复习 / 新卡三态，以及排序需要的难度与失效次数。
/// </summary>
internal sealed record ReviewCandidate(
    Guid PointId,
    bool IsNew,
    bool IsDue,
    double Retrievability,
    double Difficulty,
    int Lapses,
    int DependencyDepth);

/// <summary>
/// 复习集合的切分结果。Deferred 是被每日预算挤出去的点，天然顺延到次日。
/// </summary>
internal sealed record ReviewSelection(
    IReadOnlyList<Guid> Due,
    IReadOnlyList<Guid> EarlyReview,
    IReadOnlyList<Guid> New,
    IReadOnlyList<Guid> Deferred);

/// <summary>
/// 复习计划的选择与排序（doc §6.4 / §6.5 / §7.5）。
/// 纯函数：不碰 IO，只按调度状态把候选点切分、排序并套用每日预算。
/// </summary>
internal static class ReviewPlanSelection
{
    public const string SortByDue = "due";
    public const string SortByHardest = "hardest";
    public const string SortByPrerequisite = "prerequisite";

    /// <summary>
    /// 未到期但可提取性已经低于「目标保留率 − 0.1」时进入预先复习分区。
    /// </summary>
    public const double EarlyReviewMargin = 0.1;

    public static bool IsKnownSort(string? sort) =>
        string.IsNullOrWhiteSpace(sort) ||
        string.Equals(sort, SortByDue, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(sort, SortByHardest, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(sort, SortByPrerequisite, StringComparison.OrdinalIgnoreCase);

    public static ReviewSelection Select(
        IReadOnlyList<ReviewCandidate> candidates,
        ReviewSchedulerSettings settings,
        string? sort = null)
    {
        var due = candidates
            .Where(candidate => candidate.IsDue && !candidate.IsNew)
            .ToList();
        var early = candidates
            .Where(candidate =>
                !candidate.IsDue &&
                !candidate.IsNew &&
                candidate.Retrievability <
                settings.DesiredRetention - EarlyReviewMargin)
            .ToList();
        var fresh = candidates.Where(candidate => candidate.IsNew).ToList();

        var sortedDue = Sort(due, sort);
        var sortedEarly = Sort(early, sort);
        var sortedNew = Sort(fresh, sort);

        var dueBudget = Math.Max(0, settings.DailyReview);
        var newBudget = Math.Max(0, settings.DailyNew);

        var selectedDue = sortedDue.Take(dueBudget).ToList();
        var deferredDue = sortedDue.Skip(dueBudget).ToList();
        var selectedNew = sortedNew.Take(newBudget).ToList();
        var deferredNew = sortedNew.Skip(newBudget).ToList();

        return new ReviewSelection(
            selectedDue.Select(candidate => candidate.PointId).ToArray(),
            sortedEarly.Select(candidate => candidate.PointId).ToArray(),
            selectedNew.Select(candidate => candidate.PointId).ToArray(),
            deferredDue
                .Concat(deferredNew)
                .Select(candidate => candidate.PointId)
                .ToArray());
    }

    private static List<ReviewCandidate> Sort(
        List<ReviewCandidate> candidates,
        string? sort)
    {
        if (string.Equals(
                sort,
                SortByHardest,
                StringComparison.OrdinalIgnoreCase))
        {
            return candidates
                .OrderByDescending(candidate => candidate.Lapses)
                .ThenByDescending(candidate => candidate.Difficulty)
                .ThenBy(candidate => candidate.Retrievability)
                .ThenBy(candidate => candidate.PointId)
                .ToList();
        }

        if (string.Equals(
                sort,
                SortByPrerequisite,
                StringComparison.OrdinalIgnoreCase))
        {
            return candidates
                .OrderBy(candidate => candidate.DependencyDepth)
                .ThenBy(candidate => candidate.Retrievability)
                .ThenBy(candidate => candidate.PointId)
                .ToList();
        }

        return candidates
            .OrderBy(candidate => candidate.Retrievability)
            .ThenBy(candidate => candidate.PointId)
            .ToList();
    }
}
