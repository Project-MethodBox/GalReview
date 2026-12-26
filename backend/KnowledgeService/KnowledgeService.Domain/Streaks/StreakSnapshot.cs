namespace KnowledgeService.Domain.Streaks;

/// <summary>
/// 连续天数计算结果。
/// </summary>
/// <param name="CurrentDays">当前连续天数；今天还没学习时仍保留到昨天的连续。</param>
/// <param name="LongestDays">历史最长连续天数（不含冻结券桥接，是不可改写的历史记录）。</param>
/// <param name="LastActiveDate">最近一次有效学习日（本地日历日）。</param>
/// <param name="Timezone">计算所用的时区名。</param>
/// <param name="FreezeAvailable">本月是否还有冻结券可用。</param>
/// <param name="FreezeUsedThisMonth">本次计算消耗的冻结券张数。</param>
/// <param name="CountedEventCount">计入统计的有效事件数（已按幂等键去重）。</param>
public sealed record StreakSnapshot(
    int CurrentDays,
    int LongestDays,
    DateOnly? LastActiveDate,
    string Timezone,
    bool FreezeAvailable,
    int FreezeUsedThisMonth,
    int CountedEventCount);
