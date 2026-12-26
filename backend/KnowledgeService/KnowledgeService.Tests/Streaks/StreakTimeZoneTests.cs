using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// 时区组：同一批事件在不同时区落到不同的本地日期（方案 §16 S3 行）。
/// </summary>
public sealed class StreakTimeZoneTests
{
    [Fact]
    public void Resolve_accepts_iana_zone_identifiers()
    {
        Assert.True(StreakTimeZone.TryResolve("Asia/Shanghai", out var shanghai));
        Assert.True(StreakTimeZone.TryResolve("America/New_York", out var newYork));
        Assert.True(StreakTimeZone.TryResolve("UTC", out var utc));

        Assert.Equal(TimeSpan.FromHours(8), shanghai.GetUtcOffset(new DateTime(2026, 3, 20, 12, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(TimeSpan.FromHours(-4), newYork.GetUtcOffset(new DateTime(2026, 7, 20, 12, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(TimeSpan.Zero, utc.GetUtcOffset(new DateTime(2026, 3, 20, 12, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void Resolve_falls_back_to_utc_for_an_unknown_zone()
    {
        Assert.False(StreakTimeZone.TryResolve("Mars/Olympus_Mons", out var zone));

        Assert.Equal(TimeZoneInfo.Utc, zone);
    }

    [Fact]
    public void Compute_places_an_event_on_the_local_date_of_the_users_timezone()
    {
        // 2026-03-20T16:50Z = 上海 2026-03-21 00:50，纽约 2026-03-20 12:50。
        var at = DateTimeOffset.Parse("2026-03-20T16:50:00Z");
        var events = new[] { StreakTestData.Event(at, "evt-1") };

        var shanghai = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-20T17:00:00Z"),
            StreakTimeZone.TryResolve("Asia/Shanghai", out var zone) ? zone : TimeZoneInfo.Utc);
        var newYork = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-20T17:00:00Z"),
            StreakTimeZone.TryResolve("America/New_York", out var nyZone) ? nyZone : TimeZoneInfo.Utc);

        Assert.Equal(new DateOnly(2026, 3, 21), shanghai.LastActiveDate);
        Assert.Equal(1, shanghai.CurrentDays);
        Assert.Equal(new DateOnly(2026, 3, 20), newYork.LastActiveDate);
        Assert.Equal(1, newYork.CurrentDays);
    }

    [Fact]
    public void Compute_keeps_an_event_at_late_evening_on_its_own_local_date()
    {
        // 上海本地 2026-03-21 23:50。
        var at = DateTimeOffset.Parse("2026-03-21T15:50:00Z");
        var events = new[] { StreakTestData.Event(at, "evt-1") };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-21T15:55:00Z"),
            StreakTimeZone.TryResolve("Asia/Shanghai", out var zone) ? zone : TimeZoneInfo.Utc);

        Assert.Equal(new DateOnly(2026, 3, 21), snapshot.LastActiveDate);
        Assert.Equal(1, snapshot.CurrentDays);
    }

    [Fact]
    public void Compute_counts_two_events_on_the_same_local_date_as_one_day()
    {
        var zone = StreakTimeZone.TryResolve("Asia/Shanghai", out var shanghai)
            ? shanghai
            : TimeZoneInfo.Utc;
        var events = new[]
        {
            // 本地 2026-03-21 00:10
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-20T16:10:00Z"), "evt-1"),
            // 本地 2026-03-21 23:50
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-21T15:50:00Z"), "evt-2")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-21T15:55:00Z"),
            zone);

        Assert.Equal(1, snapshot.CurrentDays);
        Assert.Equal(1, snapshot.LongestDays);
        Assert.Equal(2, snapshot.CountedEventCount);
    }
}
