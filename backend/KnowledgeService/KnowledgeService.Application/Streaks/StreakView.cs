using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 首页「今日」一行需要的连续天数视图（方案 §14）。
/// </summary>
/// <param name="CurrentDays">当前连续天数。</param>
/// <param name="LongestDays">历史最长连续天数。</param>
/// <param name="LastActiveDate">最近一次有效学习日（yyyy-MM-dd）。</param>
/// <param name="Timezone">用户时区。</param>
/// <param name="FreezeAvailable">本月是否还有冻结券可用。</param>
/// <param name="FreezeUsedThisMonth">本月已消耗的冻结券张数。</param>
/// <param name="CountedEventCount">计入统计的有效事件数（已按幂等键去重）。</param>
/// <param name="DailyTasks">今日三条任务。</param>
public sealed record StreakView(
    int CurrentDays,
    int LongestDays,
    string? LastActiveDate,
    string Timezone,
    bool FreezeAvailable,
    int FreezeUsedThisMonth,
    int CountedEventCount,
    IReadOnlyList<DailyTaskSummary> DailyTasks);

/// <summary>首页任务条目：只显示标识、标题与是否完成。</summary>
public sealed record DailyTaskSummary(string Id, string Title, bool Done);

/// <summary>研习册维度的每日任务列表。</summary>
public sealed record DailyTasksView(IReadOnlyList<DailyTask> Tasks);
