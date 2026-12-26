using KnowledgeService.Application.Exceptions;
using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 复习事件时间的范围校验。事件时间明显超出当前时刻说明上游写入了脏数据，
/// 与其算出离谱的连续天数，不如直接报错让调用方知道要修数据。
/// </summary>
internal static class StreakEventRange
{
    /// <summary>允许的最大未来偏移：一天（覆盖跨时区的正常误差）。</summary>
    public static readonly TimeSpan MaxFutureDrift = TimeSpan.FromDays(1);

    /// <summary>校验事件时间是否落在可接受范围内。</summary>
    public static void EnsureWithinRange(
        IReadOnlyList<ReviewLogEntry> entries,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var limit = now.Add(MaxFutureDrift);
        foreach (var entry in entries)
        {
            if (entry.ReviewedAt > limit)
            {
                throw new KnowledgeServiceException(
                    400,
                    "STREAK_EVENT_OUT_OF_RANGE",
                    "复习事件时间超出可接受范围，无法计算连续天数。");
            }
        }
    }
}
