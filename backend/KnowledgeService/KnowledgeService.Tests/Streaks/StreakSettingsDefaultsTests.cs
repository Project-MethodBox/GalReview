using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// 默认设置组：没有设置节点的用户直接拿到默认值，时区按 UTC，结果可复现。
/// </summary>
public sealed class StreakSettingsDefaultsTests
{
    [Fact]
    public void Defaults_use_utc_with_one_freeze_token_and_no_backfill()
    {
        var settings = StreakSettings.Default;

        Assert.Equal("UTC", settings.Timezone);
        Assert.True(settings.FreezeEnabled);
        Assert.Equal(1, settings.FreezeTokensPerMonth);
        Assert.False(settings.BackfillEnabled);
    }

    [Fact]
    public void Normalize_falls_back_to_utc_for_a_blank_timezone()
    {
        var settings = new StreakSettings { Timezone = "   " }.Normalize();

        Assert.Equal("UTC", settings.Timezone);
    }

    [Fact]
    public void Normalize_clamps_a_negative_freeze_token_count_to_zero()
    {
        var settings = new StreakSettings { FreezeTokensPerMonth = -3 }.Normalize();

        Assert.Equal(0, settings.FreezeTokensPerMonth);
    }

    [Fact]
    public void Compute_uses_utc_by_default_for_the_local_date()
    {
        // UTC 2026-03-10T00:30Z 已经是上海 2026-03-10 08:30，同一天。
        var events = new[]
        {
            StreakTestData.Event(DateTimeOffset.Parse("2026-03-10T00:30:00Z"), "evt-1")
        };

        var snapshot = StreakService.Compute(
            events,
            StreakSettings.Default,
            DateTimeOffset.Parse("2026-03-10T01:00:00Z"),
            StreakTestData.Zone(StreakSettings.Default.Timezone));

        Assert.Equal(new DateOnly(2026, 3, 10), snapshot.LastActiveDate);
        Assert.Equal(1, snapshot.CurrentDays);
    }
}
