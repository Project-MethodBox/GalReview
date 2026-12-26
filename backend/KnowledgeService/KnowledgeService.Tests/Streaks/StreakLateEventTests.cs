using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// 迟到组：迟到的事件不改写历史，只从它真正发生的那天起算（方案 §16 S3 行）。
/// </summary>
public sealed class StreakLateEventTests
{
    private static readonly DateTimeOffset Now =
        DateTimeOffset.Parse("2026-03-10T12:00:00Z");

    [Fact]
    public void Compute_does_not_rewrite_todays_streak_with_a_late_event_when_backfill_is_disabled()
    {
        var events = new[]
        {
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                "evt-1"),
            // 昨天发生、今天才送达：默认不补记。
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-09T10:00:00Z"),
                "evt-2",
                recordedAt: DateTimeOffset.Parse("2026-03-10T11:00:00Z"))
        };

        var snapshot = StreakService.Compute(
            events,
            new StreakSettings { FreezeEnabled = false },
            Now,
            StreakTestData.Zone("UTC"));

        Assert.Equal(1, snapshot.CurrentDays);
        Assert.Equal(1, snapshot.LongestDays);
        Assert.Equal(1, snapshot.CountedEventCount);
        Assert.Equal(new DateOnly(2026, 3, 10), snapshot.LastActiveDate);
    }

    [Fact]
    public void Compute_backfills_yesterday_when_backfill_is_enabled()
    {
        var events = new[]
        {
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                "evt-1"),
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-09T10:00:00Z"),
                "evt-2",
                recordedAt: DateTimeOffset.Parse("2026-03-10T11:00:00Z"))
        };

        var snapshot = StreakService.Compute(
            events,
            new StreakSettings
            {
                FreezeEnabled = false,
                BackfillEnabled = true
            },
            Now,
            StreakTestData.Zone("UTC"));

        Assert.Equal(2, snapshot.CurrentDays);
        Assert.Equal(2, snapshot.LongestDays);
        Assert.Equal(2, snapshot.CountedEventCount);
    }

    [Fact]
    public void Compute_rejects_a_late_event_older_than_yesterday_even_with_backfill_enabled()
    {
        var events = new[]
        {
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                "evt-1"),
            // 三天前发生、今天才送达：补记窗口只允许补昨天。
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-07T10:00:00Z"),
                "evt-2",
                recordedAt: DateTimeOffset.Parse("2026-03-10T11:00:00Z"))
        };

        var snapshot = StreakService.Compute(
            events,
            new StreakSettings
            {
                FreezeEnabled = false,
                BackfillEnabled = true
            },
            Now,
            StreakTestData.Zone("UTC"));

        Assert.Equal(1, snapshot.CurrentDays);
        Assert.Equal(1, snapshot.CountedEventCount);
    }

    [Fact]
    public void Compute_keeps_the_historical_streak_intact_when_an_event_arrives_after_a_gap()
    {
        var events = new[]
        {
            // 历史的一段连续：03-04、03-05。
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-04T10:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-05T10:00:00Z"), "evt-2"),
            // 断了几天之后重新开始：03-09、03-10。
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-09T10:00:00Z"), "evt-3"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-10T10:00:00Z"), "evt-4")
        };

        var snapshot = StreakService.Compute(
            events,
            new StreakSettings { FreezeEnabled = false },
            Now,
            StreakTestData.Zone("UTC"));

        Assert.Equal(2, snapshot.CurrentDays);
        Assert.Equal(2, snapshot.LongestDays);
        Assert.Equal(new DateOnly(2026, 3, 10), snapshot.LastActiveDate);
    }

    [Fact]
    public void Compute_extends_only_from_the_correct_date_when_events_arrive_out_of_order()
    {
        var ordered = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-08T10:00:00Z"), "evt-1"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-09T10:00:00Z"), "evt-2"),
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-10T10:00:00Z"), "evt-3")
        };
        var scrambled = new[]
        {
            ordered[2],
            ordered[0],
            ordered[1]
        };

        var snapshot = StreakService.Compute(
            scrambled,
            new StreakSettings { FreezeEnabled = false },
            Now,
            StreakTestData.Zone("UTC"));

        Assert.Equal(3, snapshot.CurrentDays);
        Assert.Equal(3, snapshot.LongestDays);
    }
}
