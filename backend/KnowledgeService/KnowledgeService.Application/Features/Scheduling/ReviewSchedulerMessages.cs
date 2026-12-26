using KnowledgeService.Domain.Mastery;
using MediatR;

namespace KnowledgeService.Application.Features.Scheduling;

public sealed record GetReviewSchedulerSettingsQuery(
    Guid StudyProjectId,
    Guid OwnerUserId) : IRequest<ReviewSchedulerSettings>;

public sealed record UpdateReviewSchedulerSettingsCommand(
    Guid StudyProjectId,
    Guid OwnerUserId,
    string? Scheduler,
    double? DesiredRetention,
    int? DailyNew,
    int? DailyReview,
    int? FastAnswerSeconds = null) : IRequest<ReviewSchedulerSettings>;

public sealed record CreateReviewAdjustmentCommand(
    Guid StudyProjectId,
    Guid OwnerUserId,
    Guid PointId,
    int PostponeDays,
    string? Reason) : IRequest<ReviewAdjustmentResult>;

public sealed record GetReviewCalendarQuery(
    Guid StudyProjectId,
    Guid OwnerUserId,
    DateOnly From,
    DateOnly To) : IRequest<ReviewCalendar>;
