using System.Globalization;
using KnowledgeService.Application.Persistence;
using KnowledgeService.Domain.Streaks;
using KnowledgeService.Persistence.Mapping;
using Neo4j.Driver;

namespace KnowledgeService.Persistence.Repositories;

/// <summary>
/// 连续天数 / 每日任务 / 阶段报告的数据访问。
/// 只读 <c>ReviewLog</c> 节点，不写入复习证据；冻结券、时区等新状态写在
/// <c>StreakSettings</c> 节点上，是纯新增的状态，不影响既有节点。
/// </summary>
public sealed partial class Neo4jKnowledgeRepository : IStreakRepository
{
    /// <inheritdoc />
    public async Task<StreakSettings> GetStreakSettingsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var session = OpenSession(AccessMode.Read);
        var cursor = await session.RunAsync(
            """
            MATCH (settings:StreakSettings {userId: $userId})
            RETURN settings
            """,
            new
            {
                userId = Neo4jParameterMapper.Id(userId)
            });
        var records = await cursor.ToListAsync();
        if (records.Count == 0)
        {
            // 没有设置节点 = 用默认值，不写库。
            return StreakSettings.Default;
        }

        return Neo4jStreakMapper.Settings(records[0]["settings"].As<INode>());
    }

    /// <inheritdoc />
    public async Task SaveStreakSettingsAsync(
        Guid userId,
        StreakSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();
        await using var session = OpenSession(AccessMode.Write);
        var cursor = await session.RunAsync(
            """
            MERGE (user:User {userId: $userId})
            MERGE (user)-[:HAS_STREAK_SETTINGS]->(settings:StreakSettings {userId: $userId})
            SET settings.timezone = $timezone,
                settings.freezeEnabled = $freezeEnabled,
                settings.freezeTokensPerMonth = $freezeTokensPerMonth,
                settings.backfillEnabled = $backfillEnabled,
                settings.freezeUsedMonth = $freezeUsedMonth,
                settings.freezeUsedCount = $freezeUsedCount,
                settings.updatedAt = $updatedAt
            """,
            new
            {
                userId = Neo4jParameterMapper.Id(userId),
                timezone = settings.Timezone,
                freezeEnabled = settings.FreezeEnabled,
                freezeTokensPerMonth = settings.FreezeTokensPerMonth,
                backfillEnabled = settings.BackfillEnabled,
                freezeUsedMonth = settings.FreezeUsedMonth,
                freezeUsedCount = settings.FreezeUsedCount,
                updatedAt = Neo4jParameterMapper.Timestamp(DateTimeOffset.UtcNow)
            });
        await cursor.ConsumeAsync();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReviewLogEntry>> ListReviewLogsAsync(
        Guid userId,
        Guid? studyProjectId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 时间戳在 Neo4j 里以字符串保存，跨时区比较时宁可多取一天，
        // 精确的本地日边界由领域层判定。
        var paddedFrom = fromUtc is { } from ? from.AddDays(-1) : (DateTimeOffset?)null;
        var paddedTo = toUtc is { } to ? to.AddDays(1) : (DateTimeOffset?)null;

        await using var session = OpenSession(AccessMode.Read);
        var cursor = await session.RunAsync(
            """
            MATCH (log:ReviewLog)
            WHERE log.userId = $userId
              AND coalesce(log.kind, 'review') = 'review'
              AND ($studyProjectId IS NULL OR log.studyProjectId = $studyProjectId)
              AND ($fromUtc IS NULL OR coalesce(log.lastReview, log.createdAt) >= $fromUtc)
              AND ($toUtc IS NULL OR coalesce(log.lastReview, log.createdAt) < $toUtc)
            OPTIONAL MATCH (plan:ReviewPlan {reviewPlanId: log.planId})
            RETURN log, plan.purpose AS planPurpose
            // 必须按时间倒序取：正序会在日志量超过 limit 时只拿到最旧的一段，
            // 导致「今天的记录不在集合里」→ 当前连续天数被静默算成 0（审计 B1）。
            ORDER BY coalesce(log.lastReview, log.createdAt) DESC
            LIMIT $limit
            """,
            new
            {
                userId = Neo4jParameterMapper.Id(userId),
                studyProjectId = studyProjectId is { } projectId
                    ? Neo4jParameterMapper.Id(projectId)
                    : null,
                fromUtc = paddedFrom is { } fromValue
                    ? Neo4jParameterMapper.Timestamp(fromValue)
                    : null,
                toUtc = paddedTo is { } toValue
                    ? Neo4jParameterMapper.Timestamp(toValue)
                    : null,
                limit = Math.Max(1, limit)
            });
        var records = await cursor.ToListAsync();
        var entries = new List<ReviewLogEntry>(records.Count);
        foreach (var record in records)
        {
            var purpose = record["planPurpose"];
            entries.Add(Neo4jStreakMapper.ReviewLog(
                record["log"].As<INode>(),
                purpose is null
                    ? null
                    : Convert.ToString(purpose, CultureInfo.InvariantCulture)));
        }

        return entries;
    }
}
