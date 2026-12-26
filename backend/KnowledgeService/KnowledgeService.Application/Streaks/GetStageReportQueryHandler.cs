using KnowledgeService.Application.Exceptions;
using KnowledgeService.Application.Persistence;
using KnowledgeService.Application.Time;
using KnowledgeService.Domain.Graphs;
using KnowledgeService.Domain.Streaks;
using MediatR;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 阶段报告处理器。三个指标（正确率 / 到期完成率 / 薄弱 hub）全部由复习日志推导，
/// 不做二次加工，可以逐条回溯到原始日志。
/// </summary>
public sealed class GetStageReportQueryHandler
    : IRequestHandler<GetStageReportQuery, StageReport>
{
    /// <summary>一个知识点被多少个知识点依赖才算 hub（薄弱 hub 需要是真正的枢纽）。</summary>
    public const int HubMinimumDependents = 2;

    /// <summary>允许比较的最大周期长度。</summary>
    public const int MaximumDays = 90;

    private readonly IStreakRepository _streaks;
    private readonly IKnowledgeRepository _repository;
    private readonly ISystemClock _clock;

    public GetStageReportQueryHandler(
        IStreakRepository streaks,
        IKnowledgeRepository repository,
        ISystemClock clock)
    {
        _streaks = streaks;
        _repository = repository;
        _clock = clock;
    }

    public async Task<StageReport> Handle(
        GetStageReportQuery request,
        CancellationToken cancellationToken)
    {
        if (request.Days is < 1 or > MaximumDays)
        {
            throw new KnowledgeServiceException(
                400,
                "STREAK_EVENT_OUT_OF_RANGE",
                $"比较天数必须在 1 到 {MaximumDays} 之间。");
        }

        var settings = await _streaks.GetStreakSettingsAsync(
            request.UserId,
            cancellationToken);
        var zone = StreakTimeZoneResolver.Resolve(settings.Timezone);
        var now = _clock.UtcNow;
        var today = StreakTimeZone.LocalDate(now, zone);

        var currentTo = today;
        var currentFrom = currentTo.AddDays(-(request.Days - 1));
        var previousTo = currentFrom.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(request.Days - 1));

        var entries = await _streaks.ListReviewLogsAsync(
            request.UserId,
            request.StudyProjectId,
            StartOfLocalDay(previousFrom, zone),
            StartOfLocalDay(currentTo.AddDays(1), zone),
            ReviewLogQueryLimits.Maximum,
            cancellationToken);
        StreakEventRange.EnsureWithinRange(entries, now);

        await StudyProjectAccess.EnsureAccessibleAsync(
            request.StudyProjectId,
            request.UserId,
            entries,
            _repository,
            cancellationToken);

        var hubPointIds = await ResolveHubPointIdsAsync(
            request.StudyProjectId,
            request.UserId,
            cancellationToken);

        return StageReportCalculator.Compute(
            entries,
            hubPointIds,
            currentFrom,
            currentTo,
            previousFrom,
            previousTo,
            zone);
    }

    /// <summary>
    /// hub 集合 = 被两个以上知识点依赖的前置知识点。
    /// 前置关系方向稳定：FromPointId 是前置，ToPointId 是依赖它的那一个。
    /// </summary>
    private async Task<IReadOnlySet<Guid>> ResolveHubPointIdsAsync(
        Guid studyProjectId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var graphs = await _repository.ListGraphsAsync(
            studyProjectId,
            userId,
            cancellationToken);
        var dependents = new Dictionary<Guid, int>();
        foreach (var summary in graphs)
        {
            var graph = await _repository.GetGraphAsync(
                summary.GraphId,
                userId,
                cancellationToken);
            if (graph is null)
            {
                continue;
            }

            foreach (var relation in graph.Relations)
            {
                if (relation.Type != KnowledgeRelationType.Prerequisite)
                {
                    continue;
                }

                dependents.TryGetValue(relation.FromPointId, out var count);
                dependents[relation.FromPointId] = count + 1;
            }
        }

        return dependents
            .Where(pair => pair.Value >= HubMinimumDependents)
            .Select(pair => pair.Key)
            .ToHashSet();
    }

    /// <summary>
    /// 本地日的 UTC 起点。刻意放宽一天：Neo4j 里时间戳以字符串保存，
    /// 跨时区比较时宁可多取一点，真正的边界判定交给领域层按本地日做。
    /// </summary>
    private static DateTimeOffset StartOfLocalDay(DateOnly date, TimeZoneInfo zone)
    {
        var offset = zone.GetUtcOffset(
            new DateTime(date.Year, date.Month, date.Day, 12, 0, 0, DateTimeKind.Utc));
        return new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, offset);
    }
}
