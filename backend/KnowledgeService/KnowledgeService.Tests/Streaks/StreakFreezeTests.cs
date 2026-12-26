using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// 冻结券组：漏日可用一张券补住，冻结只影响连续显示，不写复习证据（方案 §8.1）。
/// </summary>
public sealed class StreakFreezeTests
{
    [Fact]
    public void Compute_bridges_one_missed_day_with_a_freeze_token()
    {
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-08T10:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-10T10:00:00Z"), "evt-2")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-10T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        // 03-09 漏了，用一张券补住；冻结日只保连续，不计入天数。
        Assert.Equal(2, snapshot.CurrentDays);
        Assert.Equal(1, snapshot.FreezeUsedThisMonth);
        Assert.False(snapshot.FreezeAvailable);
    }

    [Fact]
    public void Compute_stops_at_the_second_gap_when_only_one_token_is_available()
    {
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-07T10:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-10T10:00:00Z"), "evt-2")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-10T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        Assert.Equal(1, snapshot.CurrentDays);
        Assert.Equal(1, snapshot.FreezeUsedThisMonth);
    }

    [Fact]
    public void Compute_breaks_the_streak_when_freeze_is_disabled()
    {
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-08T10:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-10T10:00:00Z"), "evt-2")
        };

        var snapshot = StreakService.Compute(
            events,
            new StreakSettings { FreezeEnabled = false },
            DateTimeOffset.Parse("2026-03-10T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        Assert.Equal(1, snapshot.CurrentDays);
        Assert.Equal(0, snapshot.FreezeUsedThisMonth);
        Assert.False(snapshot.FreezeAvailable);
    }

    [Fact]
    public void Compute_does_not_use_a_freeze_when_there_is_no_gap()
    {
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-09T10:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-10T10:00:00Z"), "evt-2")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-10T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        Assert.Equal(2, snapshot.CurrentDays);
        Assert.Equal(0, snapshot.FreezeUsedThisMonth);
        Assert.True(snapshot.FreezeAvailable);
    }

    [Fact]
    public void Compute_does_not_bridge_a_gap_older_than_the_current_window()
    {
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-02-20T10:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-20T10:00:00Z"), "evt-2")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-20T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        // 一张券只能补最近的一个漏日，不能把整个 2 月的空洞买回来。
        Assert.Equal(1, snapshot.CurrentDays);
        Assert.Equal(1, snapshot.FreezeUsedThisMonth);
        Assert.Equal(1, snapshot.LongestDays);
    }

    [Fact]
    public void Compute_never_counts_a_frozen_day_as_a_review_event()
    {
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-08T10:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-10T10:00:00Z"), "evt-2")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-10T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        // 冻结日没有事件，不进事件计数，也就没有写入任何复习证据。
        Assert.Equal(2, snapshot.CountedEventCount);
    }
}
