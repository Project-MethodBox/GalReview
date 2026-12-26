using KnowledgeService.Domain.Mastery;

namespace KnowledgeService.API.Contracts;

/// <summary>
/// 研习册级调度设置的响应。字段形状是冻结契约，不随实现变化。
/// </summary>
public sealed record ReviewSchedulerSettingsResponse(
    string Scheduler,
    double DesiredRetention,
    int DailyNew,
    int DailyReview,
    DateTimeOffset UpdatedAt,
    /// <summary>快答阈值（秒）；null 表示未启用 Easy 档自动判定。</summary>
    int? FastAnswerSeconds = null)
{
    public static ReviewSchedulerSettingsResponse From(
        ReviewSchedulerSettings settings) =>
        new(
            settings.Scheduler,
            settings.DesiredRetention,
            settings.DailyNew,
            settings.DailyReview,
            settings.UpdatedAt,
            settings.FastAnswerSeconds);
}

/// <summary>
/// 更新研习册级调度设置。全部字段可选，未传的沿用现值。
/// </summary>
public sealed record UpdateReviewSchedulerSettingsRequest(
    string? Scheduler,
    double? DesiredRetention,
    int? DailyNew,
    int? DailyReview,
    /// <summary>快答阈值（秒）：首答全对且用时不超过该值时评 Easy 档；不传表示关闭（默认）。</summary>
    int? FastAnswerSeconds = null);

/// <summary>
/// 改期请求：把某个知识点推到若干天之后。
/// </summary>
public sealed record ReviewAdjustmentRequest(
    Guid PointId,
    int PostponeDays,
    string? Reason);

/// <summary>
/// 改期结果：只挪到期日，稳定性、难度与历史不变。
/// </summary>
public sealed record ReviewAdjustmentResponse(
    string ReviewLogId,
    Guid PointId,
    DateTimeOffset PreviousDue,
    DateTimeOffset Due,
    string Reason,
    DateTimeOffset CreatedAt)
{
    public static ReviewAdjustmentResponse From(ReviewAdjustmentResult result) =>
        new(
            result.ReviewLogId,
            result.PointId,
            result.PreviousDue,
            result.Due,
            result.Reason,
            result.CreatedAt);
}

/// <summary>
/// 日历上的一天。
/// </summary>
public sealed record ReviewCalendarDayResponse(
    string Date,
    int AnsweredCount,
    int OverdueCount)
{
    public static ReviewCalendarDayResponse From(ReviewCalendarDay day) =>
        new(
            day.Date.ToString("yyyy-MM-dd"),
            day.AnsweredCount,
            day.OverdueCount);
}
