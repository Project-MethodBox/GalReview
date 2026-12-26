using KnowledgeService.Application.Exceptions;
using KnowledgeService.Application.Persistence;
using KnowledgeService.Application.Scheduling;
using KnowledgeService.Application.Time;
using KnowledgeService.Domain.Mastery;
using MediatR;

namespace KnowledgeService.Application.Features.Scheduling;

public sealed class GetReviewSchedulerSettingsQueryHandler
    : IRequestHandler<GetReviewSchedulerSettingsQuery, ReviewSchedulerSettings>
{
    private readonly IKnowledgeRepository _repository;
    private readonly ISystemClock _clock;

    public GetReviewSchedulerSettingsQueryHandler(
        IKnowledgeRepository repository,
        ISystemClock clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ReviewSchedulerSettings> Handle(
        GetReviewSchedulerSettingsQuery request,
        CancellationToken cancellationToken) =>
        await _repository.GetReviewSchedulerSettingsAsync(
            request.StudyProjectId,
            request.OwnerUserId,
            cancellationToken) ??
        ReviewSchedulerSettings.Default(
            request.StudyProjectId,
            request.OwnerUserId,
            _clock.UtcNow);
}

public sealed class UpdateReviewSchedulerSettingsCommandHandler
    : IRequestHandler<UpdateReviewSchedulerSettingsCommand, ReviewSchedulerSettings>
{
    private readonly IKnowledgeRepository _repository;
    private readonly ISystemClock _clock;

    public UpdateReviewSchedulerSettingsCommandHandler(
        IKnowledgeRepository repository,
        ISystemClock clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ReviewSchedulerSettings> Handle(
        UpdateReviewSchedulerSettingsCommand request,
        CancellationToken cancellationToken)
    {
        var current = await _repository.GetReviewSchedulerSettingsAsync(
            request.StudyProjectId,
            request.OwnerUserId,
            cancellationToken) ??
            ReviewSchedulerSettings.Default(
                request.StudyProjectId,
                request.OwnerUserId,
                _clock.UtcNow);
        var updated = ReviewSchedulerSettingsValidator.Validate(
            current,
            request.Scheduler,
            request.DesiredRetention,
            request.DailyNew,
            request.DailyReview,
            request.FastAnswerSeconds) with
        {
            UpdatedAt = _clock.UtcNow
        };
        await _repository.SaveReviewSchedulerSettingsAsync(
            updated,
            cancellationToken);
        return updated;
    }
}

public sealed class CreateReviewAdjustmentCommandHandler
    : IRequestHandler<CreateReviewAdjustmentCommand, ReviewAdjustmentResult>
{
    private readonly IKnowledgeRepository _repository;
    private readonly ISystemClock _clock;

    public CreateReviewAdjustmentCommandHandler(
        IKnowledgeRepository repository,
        ISystemClock clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<ReviewAdjustmentResult> Handle(
        CreateReviewAdjustmentCommand request,
        CancellationToken cancellationToken)
    {
        if (request.PostponeDays is < 1 or > 3650)
        {
            throw new KnowledgeServiceException(
                400,
                "REVIEW_ADJUSTMENT_INVALID",
                "postponeDays 必须落在 1 与 3650 之间。");
        }

        var point = await _repository.GetPointAsync(
            request.PointId,
            request.OwnerUserId,
            cancellationToken) ?? throw new KnowledgeServiceException(
                404,
                "KNOWLEDGE_POINT_NOT_FOUND",
                "知识点不存在或不属于当前用户。");
        var graph = await _repository.GetGraphAsync(
            point.GraphId,
            request.OwnerUserId,
            cancellationToken) ?? throw new KnowledgeServiceException(
                404,
                "KNOWLEDGE_GRAPH_NOT_FOUND",
                "知识点所属图谱不存在。");
        if (graph.StudyProjectId != request.StudyProjectId)
        {
            throw new KnowledgeServiceException(
                422,
                "REVIEW_ADJUSTMENT_PROJECT_MISMATCH",
                "知识点不属于该研习册。");
        }

        var mastery = await _repository.GetMasteryAsync(
            graph.GraphId,
            request.OwnerUserId,
            cancellationToken);
        var previousDue = mastery.GetValueOrDefault(point.PointId)?.NextReviewAt ??
            _clock.UtcNow;
        var now = _clock.UtcNow;
        var due = now.AddDays(request.PostponeDays);
        var reason = string.IsNullOrWhiteSpace(request.Reason)
            ? "调整到期日"
            : request.Reason.Trim();
        var log = new FsrsReviewLog(
            null,
            0,
            0,
            FsrsCardState.Review,
            due,
            null,
            0,
            0,
            request.PostponeDays,
            ReviewSchedulerSettings.DefaultDesiredRetention,
            false,
            true,
            reason,
            ReviewLogKinds.Adjust,
            Guid.NewGuid().ToString("N"),
            request.OwnerUserId,
            point.PointId,
            graph.GraphId,
            request.StudyProjectId,
            Guid.Empty,
            now);
        await _repository.AppendReviewLogsAsync(
            new[] { log },
            cancellationToken);
        await _repository.PostponeMasteryReviewAsync(
            graph.GraphId,
            request.OwnerUserId,
            point.PointId,
            due,
            cancellationToken);
        return new ReviewAdjustmentResult(
            log.ReviewLogId,
            point.PointId,
            previousDue,
            due,
            reason,
            now);
    }
}

public sealed class GetReviewCalendarQueryHandler
    : IRequestHandler<GetReviewCalendarQuery, ReviewCalendar>
{
    private readonly IKnowledgeRepository _repository;

    public GetReviewCalendarQueryHandler(IKnowledgeRepository repository)
    {
        _repository = repository;
    }

    public async Task<ReviewCalendar> Handle(
        GetReviewCalendarQuery request,
        CancellationToken cancellationToken)
    {
        if (request.From > request.To)
        {
            throw new KnowledgeServiceException(
                400,
                "REVIEW_CALENDAR_RANGE_INVALID",
                "from 不能晚于 to。");
        }

        if (request.To.DayNumber - request.From.DayNumber > 366)
        {
            throw new KnowledgeServiceException(
                400,
                "REVIEW_CALENDAR_RANGE_INVALID",
                "查询区间不能超过 366 天。");
        }

        var from = request.From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var to = request.To.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        var logs = await _repository.GetReviewLogsAsync(
            request.OwnerUserId,
            request.StudyProjectId,
            null,
            from,
            to,
            cancellationToken);
        var counted = logs
            .Where(log => string.Equals(
                log.Kind,
                ReviewLogKinds.Review,
                StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var days = new List<ReviewCalendarDay>();
        for (var date = request.From; date <= request.To; date = date.AddDays(1))
        {
            var answered = counted.Count(log =>
                ReviewDay.From(InstantOf(log)) == date);
            var overdue = counted.Count(log =>
                ReviewDay.From(log.Due) <= date &&
                ReviewDay.From(InstantOf(log)) > date);
            days.Add(new ReviewCalendarDay(date, answered, overdue));
        }

        return new ReviewCalendar(request.StudyProjectId, days);
    }

    private static DateTimeOffset InstantOf(FsrsReviewLog log) =>
        log.LastReview ?? log.CreatedAt ?? log.Due;
}
