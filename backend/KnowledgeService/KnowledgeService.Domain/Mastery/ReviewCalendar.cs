namespace KnowledgeService.Domain.Mastery;

/// <summary>
/// 日历上的一天：当天完成的复习数与当天逾期的知识点数。
/// </summary>
public sealed record ReviewCalendarDay(
    DateOnly Date,
    int AnsweredCount,
    int OverdueCount);

/// <summary>
/// 某研习册在指定区间内的复习日历。
/// </summary>
public sealed record ReviewCalendar(
    Guid StudyProjectId,
    IReadOnlyList<ReviewCalendarDay> Days);

/// <summary>
/// 一次改期的结果：只挪到期日，不改稳定性、难度与历史。
/// </summary>
public sealed record ReviewAdjustmentResult(
    string ReviewLogId,
    Guid PointId,
    DateTimeOffset PreviousDue,
    DateTimeOffset Due,
    string Reason,
    DateTimeOffset CreatedAt);
