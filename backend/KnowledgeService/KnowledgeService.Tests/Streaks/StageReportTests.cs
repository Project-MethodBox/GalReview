using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// 阶段报告组：两个等长周期对比，三个指标都能回溯到复习日志（方案 §11.6）。
/// </summary>
public sealed class StageReportTests
{
    private static readonly DateOnly CurrentFrom = new(2026, 3, 7);
    private static readonly DateOnly CurrentTo = new(2026, 3, 8);
    private static readonly DateOnly PreviousFrom = new(2026, 3, 5);
    private static readonly DateOnly PreviousTo = new(2026, 3, 6);

    [Fact]
    public void Compute_compares_two_periods_of_the_same_length()
    {
        var report = StageReportCalculator.Compute(
            Entries(),
            Hubs(),
            CurrentFrom,
            CurrentTo,
            PreviousFrom,
            PreviousTo,
            StreakTestData.Zone("UTC"));

        var currentLength = CurrentTo.DayNumber - CurrentFrom.DayNumber + 1;
        var previousLength = PreviousTo.DayNumber - PreviousFrom.DayNumber + 1;

        Assert.Equal(currentLength, previousLength);
        Assert.Equal(2, currentLength);
        Assert.Equal(CurrentFrom, report.CurrentPeriod.From);
        Assert.Equal(CurrentTo, report.CurrentPeriod.To);
        Assert.Equal(PreviousFrom, report.PreviousPeriod.From);
        Assert.Equal(PreviousTo, report.PreviousPeriod.To);
    }

    [Fact]
    public void Compute_reports_the_correct_rate_of_each_period()
    {
        var report = StageReportCalculator.Compute(
            Entries(),
            Hubs(),
            CurrentFrom,
            CurrentTo,
            PreviousFrom,
            PreviousTo,
            StreakTestData.Zone("UTC"));

        // 当前周期 4 次作答里 3 次答对，前一周期 4 次里 1 次答对。
        Assert.Equal(0.75, report.CurrentPeriod.CorrectRate, 4);
        Assert.Equal(0.25, report.PreviousPeriod.CorrectRate, 4);
        Assert.Equal(0.5, report.Deltas.CorrectRate, 4);
    }

    [Fact]
    public void Compute_reports_the_due_completion_rate_of_each_period()
    {
        var report = StageReportCalculator.Compute(
            Entries(),
            Hubs(),
            CurrentFrom,
            CurrentTo,
            PreviousFrom,
            PreviousTo,
            StreakTestData.Zone("UTC"));

        // 当前周期到期 2 个知识点，其中 1 个在周期内被真正复习过。
        Assert.Equal(0.5, report.CurrentPeriod.DueCompletionRate, 4);
        Assert.Equal(0d, report.PreviousPeriod.DueCompletionRate, 4);
        Assert.Equal(0.5, report.Deltas.DueCompletionRate, 4);
    }

    [Fact]
    public void Compute_lists_the_weak_hubs_and_their_change()
    {
        var report = StageReportCalculator.Compute(
            Entries(),
            Hubs(),
            CurrentFrom,
            CurrentTo,
            PreviousFrom,
            PreviousTo,
            StreakTestData.Zone("UTC"));

        // 当前周期的薄弱 hub 是 PointD（一次作答全错），前一周期是 PointA。
        Assert.Equal(new[] { StreakTestData.PointD }, report.CurrentPeriod.WeakPointIds);
        Assert.Equal(1, report.CurrentPeriod.WeakHubCount);
        Assert.Equal(new[] { StreakTestData.PointA }, report.PreviousPeriod.WeakPointIds);
        Assert.Equal(1, report.PreviousPeriod.WeakHubCount);
        Assert.Equal(new[] { StreakTestData.PointD }, report.Deltas.NewWeakPointIds);
        Assert.Equal(new[] { StreakTestData.PointA }, report.Deltas.ResolvedWeakPointIds);
        Assert.Equal(0, report.Deltas.WeakHubCount);
    }

    [Fact]
    public void Compute_ignores_the_reviews_outside_both_periods()
    {
        var report = StageReportCalculator.Compute(
            Entries(),
            Hubs(),
            CurrentFrom,
            CurrentTo,
            PreviousFrom,
            PreviousTo,
            StreakTestData.Zone("UTC"));

        // 03-09 的那次作答落在两个周期之外，不能改变任何一个周期的正确率。
        Assert.Equal(0.75, report.CurrentPeriod.CorrectRate, 4);
        Assert.Equal(0.25, report.PreviousPeriod.CorrectRate, 4);
    }

    private static IReadOnlySet<Guid> Hubs() =>
        new HashSet<Guid>
        {
            StreakTestData.PointA,
            StreakTestData.PointB,
            StreakTestData.PointC,
            StreakTestData.PointD
        };

    private static IReadOnlyList<ReviewLogEntry> Entries()
    {
        var entries = new List<ReviewLogEntry>();
        var created = DateTimeOffset.Parse("2026-03-01T00:00:00Z");

        // 前一周期：03-05 三次作答（1 对 2 错）、03-06 一次答错。
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointA,
            DateTimeOffset.Parse("2026-03-05T10:00:00Z"),
            created,
            rating: 3));
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointA,
            DateTimeOffset.Parse("2026-03-05T11:00:00Z"),
            created,
            rating: 1));
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointA,
            DateTimeOffset.Parse("2026-03-05T12:00:00Z"),
            created,
            rating: 1));
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointA,
            DateTimeOffset.Parse("2026-03-06T10:00:00Z"),
            created,
            rating: 1));

        // 当前周期：03-07 两次作答（2 对）、03-08 两次作答（1 对 1 错）。
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointA,
            DateTimeOffset.Parse("2026-03-07T10:00:00Z"),
            created,
            rating: 3,
            due: DateTimeOffset.Parse("2026-03-07T00:00:00Z")));
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointB,
            DateTimeOffset.Parse("2026-03-07T11:00:00Z"),
            created,
            rating: 3));
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointD,
            DateTimeOffset.Parse("2026-03-08T10:00:00Z"),
            created,
            rating: 1));
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointB,
            DateTimeOffset.Parse("2026-03-08T11:00:00Z"),
            created,
            rating: 3));

        // 两个周期之外：03-09 才复习到期项，既不进当前周期，也不进前一周期。
        entries.Add(StreakTestData.Entry(
            StreakTestData.PointC,
            DateTimeOffset.Parse("2026-03-09T10:00:00Z"),
            created,
            rating: 1,
            due: DateTimeOffset.Parse("2026-03-07T00:00:00Z")));

        return entries;
    }
}
