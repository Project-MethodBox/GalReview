using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>连续天数测试用的公共数据。</summary>
internal static class StreakTestData
{
    public static readonly Guid UserId = Guid.Parse(
        "00000000-0000-0000-0000-00000000c001");

    public static readonly Guid PointA = Guid.Parse(
        "00000000-0000-0000-0000-00000000c0a1");

    public static readonly Guid PointB = Guid.Parse(
        "00000000-0000-0000-0000-00000000c0b1");

    public static readonly Guid PointC = Guid.Parse(
        "00000000-0000-0000-0000-00000000c0c1");

    public static readonly Guid PointD = Guid.Parse(
        "00000000-0000-0000-0000-00000000c0d1");

    public static readonly Guid PlanA = Guid.Parse(
        "00000000-0000-0000-0000-00000000c0c2");

    /// <summary>解析时区；解析不到时退回 UTC（测试里不会触发）。</summary>
    public static TimeZoneInfo Zone(string ianaId) =>
        StreakTimeZone.TryResolve(ianaId, out var zone) ? zone : TimeZoneInfo.Utc;

    /// <summary>构造一条复习事件。</summary>
    public static StreakEvent Event(
        DateTimeOffset at,
        string? eventId = null,
        Guid? pointId = null,
        DateTimeOffset? recordedAt = null,
        StreakEventKind kind = StreakEventKind.Review) =>
        new(UserId, at, recordedAt, eventId, pointId, kind);

    /// <summary>构造一条复习日志。</summary>
    public static ReviewLogEntry Entry(
        Guid pointId,
        DateTimeOffset reviewedAt,
        DateTimeOffset createdAt,
        int? rating = 3,
        DateTimeOffset? due = null,
        Guid? planId = null,
        string? planPurpose = null,
        string kind = "review") =>
        new(
            $"log-{pointId:D}-{reviewedAt.UtcTicks}",
            UserId,
            pointId,
            null,
            null,
            planId,
            planPurpose,
            rating,
            null,
            due,
            reviewedAt,
            createdAt,
            kind);
}
