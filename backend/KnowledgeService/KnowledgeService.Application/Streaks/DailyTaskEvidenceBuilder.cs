using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 把复习日志汇总成每日任务的完成证据。
/// </summary>
/// <remarks>
/// 口径假设：复习日志是一张卡片一条记录（<c>due</c> 是下一次到期时间，
/// <c>lastReview</c> 是最近一次作答时间，<c>lastReview</c> 为空表示还没复习过）。
/// 「复习到期 N」= 今天该复习的知识点数（含今天已经复习完的那几个）。
/// </remarks>
internal static class DailyTaskEvidenceBuilder
{
    /// <summary>汇总今天的任务证据。</summary>
    public static DailyTaskEvidence Build(
        IReadOnlyList<ReviewLogEntry> entries,
        DateOnly today,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(zone);

        var duePoints = new HashSet<Guid>();
        var completedPoints = new HashSet<Guid>();
        var firstReviewDays = new Dictionary<Guid, DateOnly>();
        var mockExamPlans = new HashSet<Guid>();

        foreach (var entry in entries)
        {
            if (!entry.IsCountedReview)
            {
                continue;
            }

            var pointId = entry.PointId;
            if (pointId is { } duePointId &&
                entry.Due is { } due &&
                StreakTimeZone.LocalDate(due, zone) <= today)
            {
                // 到期（含逾期未清）的知识点。
                duePoints.Add(duePointId);
            }

            if (!entry.HasReview)
            {
                // 还没复习过的卡片不产生任何「今天完成」的证据。
                continue;
            }

            var reviewDay = StreakTimeZone.LocalDate(entry.ReviewedAt, zone);
            if (pointId is { } reviewedPointId)
            {
                if (reviewDay == today)
                {
                    completedPoints.Add(reviewedPointId);
                    // 今天复习过的知识点，它的到期日已经被推到明天，
                    // 但它仍然是「今天到期清单」的一部分。
                    duePoints.Add(reviewedPointId);
                }

                if (!firstReviewDays.TryGetValue(reviewedPointId, out var first) ||
                    reviewDay < first)
                {
                    firstReviewDays[reviewedPointId] = reviewDay;
                }
            }

            if (entry.PlanId is { } planId &&
                entry.IsMockExamPlan &&
                reviewDay == today)
            {
                mockExamPlans.Add(planId);
            }
        }

        var completedDue = duePoints.Count(completedPoints.Contains);
        var newPointCount = firstReviewDays.Count(pair => pair.Value == today);
        return new DailyTaskEvidence(
            duePoints.Count,
            completedDue,
            newPointCount,
            mockExamPlans.Count);
    }
}
