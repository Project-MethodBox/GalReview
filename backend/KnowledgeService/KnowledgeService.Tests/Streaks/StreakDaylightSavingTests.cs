using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// DST 组：跨夏令时切换的日子既不能凭空多一天，也不能凭空少一天（方案 §16 S3 行）。
/// </summary>
public sealed class StreakDaylightSavingTests
{
    [Fact]
    public void Compute_keeps_three_days_when_the_clock_springs_forward()
    {
        // 纽约 2026-03-08 夏令时开始：本地 03-07 12:00 EST -> 03-08 12:00 EDT 实际相隔 25 小时。
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-07T17:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-08T16:00:00Z"), "evt-2"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-09T16:00:00Z"), "evt-3")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-09T20:00:00Z"),
            StreakTestData.Zone("America/New_York"));

        Assert.Equal(3, snapshot.CurrentDays);
        Assert.Equal(3, snapshot.LongestDays);
        Assert.Equal(new DateOnly(2026, 3, 9), snapshot.LastActiveDate);
    }

    [Fact]
    public void Compute_keeps_three_days_when_the_clock_falls_back()
    {
        // 纽约 2026-11-01 夏令时结束：本地 11-01 12:00 EDT -> 11-02 12:00 EST 实际相隔 25 小时。
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-10-31T16:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-11-01T16:00:00Z"), "evt-2"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-11-02T17:00:00Z"), "evt-3")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-11-02T20:00:00Z"),
            StreakTestData.Zone("America/New_York"));

        Assert.Equal(3, snapshot.CurrentDays);
        Assert.Equal(3, snapshot.LongestDays);
        Assert.Equal(new DateOnly(2026, 11, 2), snapshot.LastActiveDate);
    }

    [Fact]
    public void Compute_keeps_the_switch_day_itself()
    {
        // 纽约本地 2026-03-08 23:50 EDT，对应 UTC 2026-03-09T03:50Z。
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-09T03:50:00Z"), "evt-1")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-09T04:00:00Z"),
            StreakTestData.Zone("America/New_York"));

        Assert.Equal(new DateOnly(2026, 3, 8), snapshot.LastActiveDate);
        Assert.Equal(1, snapshot.CurrentDays);
    }

    [Fact]
    public void Compute_counts_consecutive_days_in_a_zone_without_daylight_saving()
    {
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-07T04:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-08T04:00:00Z"), "evt-2"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-09T04:00:00Z"), "evt-3")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-09T12:00:00Z"),
            StreakTestData.Zone("Asia/Shanghai"));

        Assert.Equal(3, snapshot.CurrentDays);
        Assert.Equal(3, snapshot.LongestDays);
        Assert.Equal(new DateOnly(2026, 3, 9), snapshot.LastActiveDate);
    }
}
