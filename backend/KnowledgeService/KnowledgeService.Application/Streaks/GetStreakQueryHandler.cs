using System.Globalization;
using KnowledgeService.Application.Persistence;
using KnowledgeService.Application.Time;
using KnowledgeService.Domain.Streaks;
using MediatR;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 连续天数查询处理器。读操作不写库：没有设置节点的用户直接拿默认值。
/// </summary>
public sealed class GetStreakQueryHandler
    : IRequestHandler<GetStreakQuery, StreakView>
{
    private readonly IStreakRepository _streaks;
    private readonly ISystemClock _clock;

    public GetStreakQueryHandler(
        IStreakRepository streaks,
        ISystemClock clock)
    {
        _streaks = streaks;
        _clock = clock;
    }

    public async Task<StreakView> Handle(
        GetStreakQuery request,
        CancellationToken cancellationToken)
    {
        var settings = await _streaks.GetStreakSettingsAsync(
            request.UserId,
            cancellationToken);
        var zone = StreakTimeZoneResolver.Resolve(settings.Timezone);
        var now = _clock.UtcNow;

        var entries = await _streaks.ListReviewLogsAsync(
            request.UserId,
            null,
            null,
            null,
            ReviewLogQueryLimits.Maximum,
            cancellationToken);
        StreakEventRange.EnsureWithinRange(entries, now);

        var events = entries
            .Select(StreakEventMapper.ToEvent)
            .OfType<StreakEvent>()
            .ToArray();
        var snapshot = StreakService.Compute(
            events,
            settings,
            now,
            zone,
            settings.Timezone);

        var today = StreakTimeZone.LocalDate(now, zone);
        var tasks = DailyTaskEvaluator.Compute(
            DailyTaskEvidenceBuilder.Build(entries, today, zone));

        return new StreakView(
            snapshot.CurrentDays,
            snapshot.LongestDays,
            snapshot.LastActiveDate?.ToString(
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture),
            settings.Timezone,
            snapshot.FreezeAvailable,
            snapshot.FreezeUsedThisMonth,
            snapshot.CountedEventCount,
            tasks
                .Select(task => new DailyTaskSummary(
                    task.Id,
                    task.Title,
                    task.Done))
                .ToArray());
    }
}
