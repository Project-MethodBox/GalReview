using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// 幂等组：重放事件不重复计天，也不把连续天数改写成别的样子（方案 §16 S3 行）。
/// </summary>
public sealed class StreakIdempotencyTests
{
    [Fact]
    public void Compute_counts_a_replayed_event_id_once_even_when_the_timestamp_changes()
    {
        var events = new[]
        {
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-09T10:00:00Z"),
                "evt-1",
                StreakTestData.PointA),
            // 同一次作答被重放，时间戳已经变了。
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                "evt-1",
                StreakTestData.PointA)
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-10T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        Assert.Equal(1, snapshot.CurrentDays);
        Assert.Equal(1, snapshot.LongestDays);
        Assert.Equal(1, snapshot.CountedEventCount);
        Assert.Equal(new DateOnly(2026, 3, 9), snapshot.LastActiveDate);
    }

    [Fact]
    public void Compute_counts_the_same_point_and_timestamp_once()
    {
        var at = DateTimeOffset.Parse("2026-03-09T10:00:00Z");
        var events = new[]
        {
            StreakTestData.Event(at, "evt-1", StreakTestData.PointA),
            StreakTestData.Event(at, "evt-2", StreakTestData.PointA)
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-09T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        Assert.Equal(1, snapshot.CountedEventCount);
        Assert.Equal(1, snapshot.CurrentDays);
    }

    [Fact]
    public void Compute_still_counts_two_different_points_on_the_same_day()
    {
        var events = new[]
        {
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-09T10:00:00Z"),
                "evt-1",
                StreakTestData.PointA),
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-09T10:00:00Z"),
                "evt-2",
                StreakTestData.PointB)
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-09T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        Assert.Equal(2, snapshot.CountedEventCount);
        Assert.Equal(1, snapshot.CurrentDays);
    }

    [Fact]
    public void Compute_ignores_extra_and_adjust_events()
    {
        var events = new[]
        {
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-09T10:00:00Z"),
                "evt-1",
                StreakTestData.PointA,
                kind: StreakEventKind.Extra),
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-09T11:00:00Z"),
                "evt-2",
                StreakTestData.PointA,
                kind: StreakEventKind.Adjust)
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-09T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        Assert.Equal(0, snapshot.CountedEventCount);
        Assert.Equal(0, snapshot.CurrentDays);
        Assert.Equal(0, snapshot.LongestDays);
        Assert.Null(snapshot.LastActiveDate);
    }

    [Fact]
    public void Compute_does_not_let_a_replay_consume_an_extra_freeze_token()
    {
        var events = new[]
        {
            // 前天有学习，昨天漏了，今天补上：一张冻结券刚好补住昨天。
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-08T10:00:00Z"),
                "evt-1",
                StreakTestData.PointA),
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                "evt-2",
                StreakTestData.PointA),
            StreakTestData.Event(
                DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                "evt-2",
                StreakTestData.PointA)
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-10T12:00:00Z"),
            StreakTestData.Zone("UTC"));

        Assert.Equal(1, snapshot.FreezeUsedThisMonth);
        Assert.Equal(2, snapshot.CurrentDays);
        Assert.Equal(2, snapshot.CountedEventCount);
    }
}
