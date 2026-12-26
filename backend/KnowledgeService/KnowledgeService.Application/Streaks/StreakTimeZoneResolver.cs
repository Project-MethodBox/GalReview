using KnowledgeService.Application.Exceptions;
using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 时区解析：识别不了就报 <c>STREAK_TIMEZONE_INVALID</c>，
/// 不静默回退到 UTC——回退会让用户看到的连续天数和自己设定的时区对不上。
/// </summary>
internal static class StreakTimeZoneResolver
{
    /// <summary>解析用户设置的 IANA 时区名。</summary>
    public static TimeZoneInfo Resolve(string? timezone)
    {
        if (StreakTimeZone.TryResolve(timezone, out var zone))
        {
            return zone;
        }

        throw new KnowledgeServiceException(
            400,
            "STREAK_TIMEZONE_INVALID",
            $"无法识别时区「{timezone}」，请使用 IANA 时区名（例如 Asia/Shanghai）。");
    }
}
