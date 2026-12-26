using System.Globalization;
using KnowledgeService.Application.Persistence;
using KnowledgeService.Application.Time;
using KnowledgeService.Domain.Streaks;
using MediatR;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 设置写入处理器。写入前先校验时区，避免存下一个解析不了的时区名，
/// 让之后的每一次读取都直接失败。
/// </summary>
public sealed class UpdateStreakSettingsCommandHandler
    : IRequestHandler<UpdateStreakSettingsCommand, StreakSettings>
{
    private readonly IStreakRepository _streaks;
    private readonly ISystemClock _clock;

    public UpdateStreakSettingsCommandHandler(
        IStreakRepository streaks,
        ISystemClock clock)
    {
        _streaks = streaks;
        _clock = clock;
    }

    public async Task<StreakSettings> Handle(
        UpdateStreakSettingsCommand request,
        CancellationToken cancellationToken)
    {
        var current = await _streaks.GetStreakSettingsAsync(
            request.UserId,
            cancellationToken);

        var updated = (current with
        {
            Timezone = request.Timezone is null
                ? current.Timezone
                : request.Timezone,
            FreezeEnabled = request.FreezeEnabled ?? current.FreezeEnabled,
            FreezeTokensPerMonth = request.FreezeTokensPerMonth ??
                                   current.FreezeTokensPerMonth,
            BackfillEnabled = request.BackfillEnabled ?? current.BackfillEnabled
        }).Normalize();

        // 解析不了就当场报错，不把坏时区写进库里。
        var zone = StreakTimeZoneResolver.Resolve(updated.Timezone);
        var now = _clock.UtcNow;

        var entries = await _streaks.ListReviewLogsAsync(
            request.UserId,
            null,
            null,
            null,
            ReviewLogQueryLimits.Maximum,
            cancellationToken);
        var events = entries
            .Select(StreakEventMapper.ToEvent)
            .OfType<StreakEvent>()
            .ToArray();
        var snapshot = StreakService.Compute(events, updated, now, zone);

        var saved = updated with
        {
            FreezeUsedMonth = StreakTimeZone.LocalDate(now, zone)
                .ToString("yyyy-MM", CultureInfo.InvariantCulture),
            FreezeUsedCount = snapshot.FreezeUsedThisMonth
        };
        await _streaks.SaveStreakSettingsAsync(
            request.UserId,
            saved,
            cancellationToken);
        return saved;
    }
}
