namespace KnowledgeService.Domain.Streaks;

/// <summary>
/// 连续天数的纯逻辑实现：输入事件 + 设置 + 当前时刻，输出连续天数快照。
/// 这里不碰数据库、不碰系统时钟，因此时区 / DST / 幂等 / 迟到四组场景都能用单测钉死。
/// </summary>
/// <remarks>
/// 口径（方案 §8.1）：
/// <list type="bullet">
/// <item>事件按用户 IANA 时区折算本地日历日，同一本地日内的多次作答只算一天。</item>
/// <item>锚点只可能是「今天」或「昨天」：今天还没学时保留到昨天的连续，超过昨天就断了。</item>
/// <item>迟到事件（发生日早于记录日）默认不改写历史；补记开关打开时也只允许补昨天。</item>
/// <item>重放事件按 eventId 或 (pointId, 时间戳) 去重，不会重复计天、也不会多消耗冻结券。</item>
/// <item>冻结券只影响连续显示，不写复习证据；冻结日只保连续，不计入天数。</item>
/// </list>
/// </remarks>
public static class StreakService
{
    /// <summary>计算连续天数快照。</summary>
    /// <param name="events">全部复习事件（含 extra / adjust，函数内部自行过滤）。</param>
    /// <param name="settings">用户设置。</param>
    /// <param name="nowUtc">当前时刻。</param>
    /// <param name="zone">用户时区。</param>
    /// <param name="timezoneName">回显用的时区名；为空时取设置里的名字。</param>
    public static StreakSnapshot Compute(
        IReadOnlyList<StreakEvent> events,
        StreakSettings settings,
        DateTimeOffset nowUtc,
        TimeZoneInfo zone,
        string? timezoneName = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(zone);

        var effective = settings.Normalize();
        var today = StreakTimeZone.LocalDate(nowUtc, zone);

        var accepted = AcceptEvents(events, effective, today, zone);
        var activeDates = new HashSet<DateOnly>();
        foreach (var evt in accepted)
        {
            activeDates.Add(StreakTimeZone.LocalDate(evt.At, zone));
        }

        // 时钟漂移或脏数据可能写下未来日期，未来的一天不计入连续。
        activeDates.RemoveWhere(date => date > today);

        var anchor = ResolveAnchor(activeDates, today);
        var currentDays = 0;
        var freezesUsed = 0;
        if (anchor is not null)
        {
            var budget = effective.FreezeEnabled
                ? Math.Max(0, effective.FreezeTokensPerMonth)
                : 0;
            // 冻结券只覆盖当前这个连续窗口：锚点所在自然月的 1 号再往前一天，
            // 避免用今天的券去补几个月前的漏日，把历史连续也一起「买」回来。
            var windowStart = new DateOnly(
                anchor.Value.Year,
                anchor.Value.Month,
                1).AddDays(-1);
            var earliest = activeDates.Min();
            var date = anchor.Value;
            while (true)
            {
                if (activeDates.Contains(date))
                {
                    currentDays++;
                    date = date.AddDays(-1);
                    continue;
                }

                // 缺口后面已经没有更早的学习记录了：这只是历史的尽头，
                // 不用冻结券去「补」一个本来就不存在的日子。
                if (date <= earliest)
                {
                    break;
                }

                if (budget > 0 && date >= windowStart)
                {
                    budget--;
                    freezesUsed++;
                    // 冻结日只保连续，不计入天数。
                    date = date.AddDays(-1);
                    continue;
                }

                break;
            }
        }

        var freezeAvailable = effective.FreezeEnabled &&
                              effective.FreezeTokensPerMonth - freezesUsed > 0;
        return new StreakSnapshot(
            currentDays,
            LongestRun(activeDates),
            anchor,
            timezoneName ?? effective.Timezone,
            freezeAvailable,
            freezesUsed,
            accepted.Count);
    }

    /// <summary>
    /// 锚点：今天有学习就是今天；今天还没学但昨天有学习就是昨天（今天还没过完）；
    /// 两天都没有就说明连续已经断了。
    /// </summary>
    private static DateOnly? ResolveAnchor(
        ISet<DateOnly> activeDates,
        DateOnly today)
    {
        if (activeDates.Contains(today))
        {
            return today;
        }

        var yesterday = today.AddDays(-1);
        return activeDates.Contains(yesterday) ? yesterday : null;
    }

    /// <summary>历史最长连续天数，不使用冻结券：它是不可改写的历史记录。</summary>
    private static int LongestRun(IEnumerable<DateOnly> activeDates)
    {
        var longest = 0;
        var run = 0;
        DateOnly? previous = null;
        foreach (var date in activeDates.OrderBy(date => date))
        {
            run = previous is not null && date == previous.Value.AddDays(1)
                ? run + 1
                : 1;
            if (run > longest)
            {
                longest = run;
            }

            previous = date;
        }

        return longest;
    }

    /// <summary>
    /// 过滤出可以计入连续天数的事件：只认正式复习、拒绝未来事件、
    /// 拒绝过期迟到事件、按幂等键去掉重放。
    /// </summary>
    private static List<StreakEvent> AcceptEvents(
        IReadOnlyList<StreakEvent> events,
        StreakSettings settings,
        DateOnly today,
        TimeZoneInfo zone)
    {
        var seenEventIds = new HashSet<string>(StringComparer.Ordinal);
        var seenPointStamps = new HashSet<string>(StringComparer.Ordinal);
        var accepted = new List<StreakEvent>();
        foreach (var evt in events)
        {
            if (evt.Kind != StreakEventKind.Review)
            {
                continue;
            }

            var occurredOn = StreakTimeZone.LocalDate(evt.At, zone);
            if (occurredOn > today)
            {
                continue;
            }

            var recordedOn = StreakTimeZone.LocalDate(
                evt.RecordedAt ?? evt.At,
                zone);
            if (occurredOn < recordedOn)
            {
                // 迟到事件：补记开关打开也只允许补昨天，更早的迟到永远不改写历史。
                if (!settings.BackfillEnabled ||
                    occurredOn != recordedOn.AddDays(-1))
                {
                    continue;
                }
            }

            var stamp = evt.At.ToUniversalTime().Ticks;
            var eventKey = string.IsNullOrWhiteSpace(evt.EventId)
                ? null
                : "id:" + evt.EventId.Trim();
            var pointKey = evt.PointId is { } pointId
                ? $"pt:{pointId:D}|{stamp}"
                : null;
            var fallbackKey = eventKey is null && pointKey is null
                ? $"at:{stamp}"
                : null;
            if (eventKey is not null && seenEventIds.Contains(eventKey))
            {
                continue;
            }

            if (pointKey is not null && seenPointStamps.Contains(pointKey))
            {
                continue;
            }

            if (fallbackKey is not null && seenEventIds.Contains(fallbackKey))
            {
                continue;
            }

            if (eventKey is not null)
            {
                seenEventIds.Add(eventKey);
            }

            if (pointKey is not null)
            {
                seenPointStamps.Add(pointKey);
            }

            if (fallbackKey is not null)
            {
                seenEventIds.Add(fallbackKey);
            }

            accepted.Add(evt);
        }

        return accepted;
    }
}
