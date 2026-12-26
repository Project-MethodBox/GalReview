namespace KnowledgeService.Domain.Streaks;

/// <summary>
/// IANA 时区名到 <see cref="TimeZoneInfo"/> 的解析，以及「UTC 时刻 → 本地日历日」的折算。
/// </summary>
public static class StreakTimeZone
{
    /// <summary>
    /// Windows 容器缺少 ICU 时 <see cref="TimeZoneInfo.FindSystemTimeZoneById(string)"/> 不认 IANA 名，
    /// 这里保留一份常用映射兜底，保证同一份时区配置在 Linux / Windows 上结果一致。
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> WindowsFallback =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["UTC"] = "UTC",
            ["Etc/UTC"] = "UTC",
            ["Etc/GMT"] = "UTC",
            ["Asia/Shanghai"] = "China Standard Time",
            ["Asia/Chongqing"] = "China Standard Time",
            ["Asia/Hong_Kong"] = "China Standard Time",
            ["Asia/Macau"] = "China Standard Time",
            ["Asia/Taipei"] = "Taipei Standard Time",
            ["Asia/Tokyo"] = "Tokyo Standard Time",
            ["Asia/Singapore"] = "Singapore Standard Time",
            ["Asia/Seoul"] = "Korea Standard Time",
            ["Asia/Kolkata"] = "India Standard Time",
            ["Asia/Dubai"] = "Arabian Standard Time",
            ["Europe/London"] = "GMT Standard Time",
            ["Europe/Berlin"] = "W. Europe Standard Time",
            ["Europe/Paris"] = "Romance Standard Time",
            ["America/New_York"] = "Eastern Standard Time",
            ["America/Chicago"] = "Central Standard Time",
            ["America/Denver"] = "Mountain Standard Time",
            ["America/Los_Angeles"] = "Pacific Standard Time",
            ["America/Sao_Paulo"] = "E. South America Standard Time",
            ["Australia/Sydney"] = "AUS Eastern Standard Time"
        };

    /// <summary>
    /// 解析时区。无法识别时返回 false，由上层抛 <c>STREAK_TIMEZONE_INVALID</c>。
    /// </summary>
    public static bool TryResolve(string? ianaId, out TimeZoneInfo zone)
    {
        if (string.IsNullOrWhiteSpace(ianaId))
        {
            zone = TimeZoneInfo.Utc;
            return true;
        }

        var id = ianaId.Trim();
        if (TryFind(id, out zone))
        {
            return true;
        }

        if (WindowsFallback.TryGetValue(id, out var windowsId) &&
            TryFind(windowsId, out zone))
        {
            return true;
        }

        zone = TimeZoneInfo.Utc;
        return false;
    }

    /// <summary>
    /// 把 UTC 时刻折算成用户本地日历日。跨 DST 的时区也取真实当天：
    /// 夏令时切换当天的本地日期既不会凭空多出一天，也不会凭空少一天。
    /// </summary>
    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).Date);

    private static bool TryFind(string id, out TimeZoneInfo zone)
    {
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
        }
        catch (InvalidTimeZoneException)
        {
        }

        zone = TimeZoneInfo.Utc;
        return false;
    }
}
