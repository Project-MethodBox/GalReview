using KnowledgeService.Application.Exceptions;
using KnowledgeService.Domain.Mastery;
using KnowledgeService.Persistence.Mapping;
using Neo4j.Driver;

namespace KnowledgeService.Persistence.Repositories;

/// <summary>
/// 研习册级调度设置、复习日志与改期的落库。
/// 与 S1 之外的同事共享 :ReviewLog 节点，
/// 因此属性名与写入约定写在这里而不是散落在调用方。
/// </summary>
public sealed partial class Neo4jKnowledgeRepository
{
    public async Task<ReviewSchedulerSettings?> GetReviewSchedulerSettingsAsync(
        Guid studyProjectId,
        Guid ownerUserId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var session = OpenSession(AccessMode.Read);
        var cursor = await session.RunAsync(
            """
            MATCH (settings:ReviewScheduler {
                studyProjectId: $studyProjectId,
                ownerUserId: $ownerUserId
            })
            RETURN settings
            """,
            new
            {
                studyProjectId = Neo4jParameterMapper.Id(studyProjectId),
                ownerUserId = Neo4jParameterMapper.Id(ownerUserId)
            });
        var records = await cursor.ToListAsync();
        return records.Count == 0
            ? null
            : Neo4jDomainMapper.ReviewSchedulerSettings(
                records[0]["settings"].As<INode>());
    }

    public async Task SaveReviewSchedulerSettingsAsync(
        ReviewSchedulerSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();
        if (settings.StudyProjectId == Guid.Empty ||
            settings.OwnerUserId == Guid.Empty ||
            string.IsNullOrWhiteSpace(settings.Scheduler))
        {
            throw new KnowledgeServiceException(
                422,
                "REVIEW_SCHEDULER_SETTINGS_INVALID",
                "调度设置缺少研习册、用户或调度器。");
        }

        await using var session = OpenSession(AccessMode.Write);
        var cursor = await session.RunAsync(
            """
            MERGE (settings:ReviewScheduler {
                studyProjectId: $studyProjectId,
                ownerUserId: $ownerUserId
            })
            SET settings += $properties
            """,
            new
            {
                properties = Neo4jParameterMapper.ReviewSchedulerSettings(
                    settings)
            });
        await cursor.ConsumeAsync();
    }

    public async Task<IReadOnlyList<FsrsReviewLog>> GetReviewLogsAsync(
        Guid ownerUserId,
        Guid? studyProjectId,
        Guid? graphId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var session = OpenSession(AccessMode.Read);
        var cursor = await session.RunAsync(
            """
            MATCH (:User {userId: $ownerUserId})-[:HAS_REVIEW_LOG]->(log:ReviewLog)
            WHERE ($studyProjectId IS NULL OR log.studyProjectId = $studyProjectId)
              AND ($graphId IS NULL OR log.graphId = $graphId)
              AND log.createdAt >= $from
              AND (log.due <= $to OR log.createdAt <= $to)
            RETURN log
            ORDER BY log.createdAt, log.reviewLogId
            """,
            new
            {
                ownerUserId = Neo4jParameterMapper.Id(ownerUserId),
                studyProjectId = studyProjectId is null
                    ? null
                    : Neo4jParameterMapper.Id(studyProjectId.Value),
                graphId = graphId is null
                    ? null
                    : Neo4jParameterMapper.Id(graphId.Value),
                from = Neo4jParameterMapper.Timestamp(from),
                to = Neo4jParameterMapper.Timestamp(to)
            });
        var records = await cursor.ToListAsync();
        return records
            .Select(record => Neo4jDomainMapper.ReviewLog(
                record["log"].As<INode>()))
            .ToArray();
    }

    public async Task AppendReviewLogsAsync(
        IReadOnlyList<FsrsReviewLog> logs,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(logs);
        cancellationToken.ThrowIfCancellationRequested();
        if (logs.Count == 0)
        {
            return;
        }

        await using var session = OpenSession(AccessMode.Write);
        var cursor = await session.RunAsync(
            """
            UNWIND $logs AS properties
            MERGE (user:User {userId: properties.userId})
            MERGE (user)-[:HAS_REVIEW_LOG]->(
                log:ReviewLog {reviewLogId: properties.reviewLogId})
            SET log += properties
            """,
            new
            {
                logs = logs.Select(Neo4jParameterMapper.ReviewLog).ToArray()
            });
        await cursor.ConsumeAsync();
    }

    public async Task<bool> PostponeMasteryReviewAsync(
        Guid graphId,
        Guid userId,
        Guid pointId,
        DateTimeOffset due,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var session = OpenSession(AccessMode.Write);
        var cursor = await session.RunAsync(
            """
            MATCH (:User {userId: $userId})-[mastery:MASTERY]->
                  (:KnowledgePoint {pointId: $pointId})
            SET mastery.nextReviewAt = $due
            RETURN count(mastery) AS updated
            """,
            new
            {
                userId = Neo4jParameterMapper.Id(userId),
                pointId = Neo4jParameterMapper.Id(pointId),
                due = Neo4jParameterMapper.Timestamp(due)
            });
        var record = await cursor.SingleAsync();
        return record["updated"].As<long>() > 0;
    }

    /// <summary>
    /// 在掌握度更新的同一个事务里写入复习日志。
    /// </summary>
    internal static async Task WriteReviewLogsAsync(
        IAsyncQueryRunner transaction,
        IReadOnlyList<FsrsReviewLog> logs)
    {
        if (logs.Count == 0)
        {
            return;
        }

        var cursor = await transaction.RunAsync(
            """
            UNWIND $logs AS properties
            MERGE (user:User {userId: properties.userId})
            MERGE (user)-[:HAS_REVIEW_LOG]->(
                log:ReviewLog {reviewLogId: properties.reviewLogId})
            SET log += properties
            """,
            new
            {
                logs = logs.Select(Neo4jParameterMapper.ReviewLog).ToArray()
            });
        await cursor.ConsumeAsync();
    }
}
