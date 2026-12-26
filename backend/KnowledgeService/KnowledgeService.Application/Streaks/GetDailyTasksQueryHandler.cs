using KnowledgeService.Application.Persistence;
using KnowledgeService.Application.Time;
using KnowledgeService.Domain.Streaks;
using MediatR;

namespace KnowledgeService.Application.Streaks;

/// <summary>研习册每日任务查询处理器。</summary>
public sealed class GetDailyTasksQueryHandler
    : IRequestHandler<GetDailyTasksQuery, DailyTasksView>
{
    private readonly IStreakRepository _streaks;
    private readonly IKnowledgeRepository _repository;
    private readonly ISystemClock _clock;

    public GetDailyTasksQueryHandler(
        IStreakRepository streaks,
        IKnowledgeRepository repository,
        ISystemClock clock)
    {
        _streaks = streaks;
        _repository = repository;
        _clock = clock;
    }

    public async Task<DailyTasksView> Handle(
        GetDailyTasksQuery request,
        CancellationToken cancellationToken)
    {
        var settings = await _streaks.GetStreakSettingsAsync(
            request.UserId,
            cancellationToken);
        var zone = StreakTimeZoneResolver.Resolve(settings.Timezone);
        var now = _clock.UtcNow;

        var entries = await _streaks.ListReviewLogsAsync(
            request.UserId,
            request.StudyProjectId,
            null,
            null,
            ReviewLogQueryLimits.Maximum,
            cancellationToken);
        StreakEventRange.EnsureWithinRange(entries, now);

        await StudyProjectAccess.EnsureAccessibleAsync(
            request.StudyProjectId,
            request.UserId,
            entries,
            _repository,
            cancellationToken);

        var today = StreakTimeZone.LocalDate(now, zone);
        var tasks = DailyTaskEvaluator.Compute(
            DailyTaskEvidenceBuilder.Build(entries, today, zone));
        return new DailyTasksView(tasks);
    }
}
