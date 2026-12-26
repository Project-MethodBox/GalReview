namespace KnowledgeService.Domain.Streaks;

/// <summary>
/// 单个周期内的阶段报告指标（方案 §11.6）。每一项都能回溯到复习日志。
/// </summary>
/// <param name="From">周期起始日（含）。</param>
/// <param name="To">周期结束日（含）。</param>
/// <param name="CorrectRate">正确率。</param>
/// <param name="DueCompletionRate">到期完成率。</param>
/// <param name="WeakHubCount">薄弱 hub 数量。</param>
/// <param name="WeakPointIds">薄弱 hub 的知识点 id 列表。</param>
public sealed record StagePeriodMetrics(
    DateOnly From,
    DateOnly To,
    double CorrectRate,
    double DueCompletionRate,
    int WeakHubCount,
    IReadOnlyList<Guid> WeakPointIds);

/// <summary>两个等长周期之间的差值。</summary>
/// <param name="CorrectRate">正确率变化（当前 - 前一周期）。</param>
/// <param name="DueCompletionRate">到期完成率变化。</param>
/// <param name="WeakHubCount">薄弱 hub 数量变化。</param>
/// <param name="NewWeakPointIds">新出现的薄弱 hub。</param>
/// <param name="ResolvedWeakPointIds">已修复的薄弱 hub。</param>
public sealed record StageReportDeltas(
    double CorrectRate,
    double DueCompletionRate,
    int WeakHubCount,
    IReadOnlyList<Guid> NewWeakPointIds,
    IReadOnlyList<Guid> ResolvedWeakPointIds);

/// <summary>
/// 阶段报告：最近 N 天与前 N 天的对比。
/// </summary>
public sealed record StageReport(
    StagePeriodMetrics CurrentPeriod,
    StagePeriodMetrics PreviousPeriod,
    StageReportDeltas Deltas);

/// <summary>
/// 阶段报告的纯计算。输入是复习日志与 hub 知识点集合，输出是两个等长周期的指标与差值。
/// </summary>
public static class StageReportCalculator
{
    /// <summary>
    /// 评分 ≥ 该值算作「答对」：Again(1) 记错，Hard(2) / Good(3) / Easy(4) 记对。
    /// 与方案 §6.2 的评分映射保持一致，判分仍以规则/NLI 为准（方案 §5.4）。
    /// </summary>
    public const int CorrectRatingThreshold = 2;

    /// <summary>周期内正确率低于该值即视为薄弱。</summary>
    public const double WeakAccuracyThreshold = 0.5;

    /// <summary>计算阶段报告。</summary>
    /// <param name="entries">复习日志（可覆盖两个周期的范围）。</param>
    /// <param name="hubPointIds">图谱里的 hub 知识点集合（被多个知识点依赖）。</param>
    /// <param name="currentFrom">当前周期起始日。</param>
    /// <param name="currentTo">当前周期结束日。</param>
    /// <param name="previousFrom">前一周期起始日。</param>
    /// <param name="previousTo">前一周期结束日。</param>
    /// <param name="zone">用户时区。</param>
    public static StageReport Compute(
        IReadOnlyList<ReviewLogEntry> entries,
        IReadOnlySet<Guid> hubPointIds,
        DateOnly currentFrom,
        DateOnly currentTo,
        DateOnly previousFrom,
        DateOnly previousTo,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(hubPointIds);
        ArgumentNullException.ThrowIfNull(zone);

        var current = ComputePeriod(
            entries,
            hubPointIds,
            currentFrom,
            currentTo,
            zone);
        var previous = ComputePeriod(
            entries,
            hubPointIds,
            previousFrom,
            previousTo,
            zone);

        var currentWeak = current.WeakPointIds.ToHashSet();
        var previousWeak = previous.WeakPointIds.ToHashSet();
        var deltas = new StageReportDeltas(
            current.CorrectRate - previous.CorrectRate,
            current.DueCompletionRate - previous.DueCompletionRate,
            current.WeakHubCount - previous.WeakHubCount,
            current.WeakPointIds.Where(id => !previousWeak.Contains(id)).ToArray(),
            previous.WeakPointIds.Where(id => !currentWeak.Contains(id)).ToArray());

        return new StageReport(current, previous, deltas);
    }

    private static StagePeriodMetrics ComputePeriod(
        IReadOnlyList<ReviewLogEntry> entries,
        IReadOnlySet<Guid> hubPointIds,
        DateOnly from,
        DateOnly to,
        TimeZoneInfo zone)
    {
        var reviews = new List<ReviewLogEntry>();
        foreach (var entry in entries)
        {
            // 只统计真正发生过作答的记录：待复习卡片不算一次作答。
            if (!entry.IsCountedReview || !entry.HasReview)
            {
                continue;
            }

            var day = StreakTimeZone.LocalDate(entry.ReviewedAt, zone);
            if (day < from || day > to)
            {
                continue;
            }

            reviews.Add(entry);
        }

        var correct = reviews.Count(entry => IsCorrect(entry));
        var correctRate = reviews.Count == 0
            ? 0d
            : (double)correct / reviews.Count;

        // 到期完成率：周期内到期的知识点里，有多少在周期内被真正复习过。
        var duePoints = new HashSet<Guid>();
        foreach (var entry in entries)
        {
            if (!entry.IsCountedReview ||
                entry.PointId is not { } pointId ||
                entry.Due is not { } due)
            {
                continue;
            }

            var dueDay = StreakTimeZone.LocalDate(due, zone);
            if (dueDay < from || dueDay > to)
            {
                continue;
            }

            duePoints.Add(pointId);
        }

        var reviewedPoints = new HashSet<Guid>();
        foreach (var entry in reviews)
        {
            if (entry.PointId is not { } pointId)
            {
                continue;
            }

            // 到期之前就复习过的不算「完成到期项」。
            if (entry.Due is { } due && entry.ReviewedAt < due)
            {
                continue;
            }

            reviewedPoints.Add(pointId);
        }

        var completed = duePoints.Count(reviewedPoints.Contains);
        var dueCompletionRate = duePoints.Count == 0
            ? 0d
            : (double)completed / duePoints.Count;

        // 薄弱 hub：周期内正确率低于阈值，且在图谱里被多个知识点依赖。
        var statistics = new Dictionary<Guid, (int Total, int Correct)>();
        foreach (var entry in reviews)
        {
            if (entry.PointId is not { } pointId)
            {
                continue;
            }

            var current = statistics.TryGetValue(pointId, out var value)
                ? value
                : (Total: 0, Correct: 0);
            statistics[pointId] = (
                current.Total + 1,
                current.Correct + (IsCorrect(entry) ? 1 : 0));
        }

        var weak = statistics
            .Where(pair =>
                (double)pair.Value.Correct / pair.Value.Total <
                WeakAccuracyThreshold)
            .Where(pair => hubPointIds.Contains(pair.Key))
            .OrderBy(pair => (double)pair.Value.Correct / pair.Value.Total)
            .ThenBy(pair => pair.Key)
            .Select(pair => pair.Key)
            .ToArray();

        return new StagePeriodMetrics(
            from,
            to,
            correctRate,
            dueCompletionRate,
            weak.Length,
            weak);
    }

    private static bool IsCorrect(ReviewLogEntry entry) =>
        entry.Rating is { } rating && rating >= CorrectRatingThreshold;
}
