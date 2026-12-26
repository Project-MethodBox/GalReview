using KnowledgeService.Domain.Builds;
using KnowledgeService.Domain.Graphs;
using KnowledgeService.Domain.Mastery;
using KnowledgeService.Domain.Reviews;

namespace KnowledgeService.Application.Persistence;

public interface IKnowledgeRepository
{
    Task InitializeSchemaAsync(CancellationToken cancellationToken);

    Task<bool> IsReadyAsync(CancellationToken cancellationToken);

    Task<(GraphBuildJob Job, bool Created)> CreateBuildJobAsync(
        GraphBuildJob job,
        CancellationToken cancellationToken);

    Task<GraphBuildJob?> GetBuildJobAsync(
        Guid buildId,
        Guid? ownerUserId,
        CancellationToken cancellationToken);

    Task UpdateBuildJobAsync(
        GraphBuildJob job,
        CancellationToken cancellationToken);

    /// <summary>
    /// 列出仍处于 Queued/Running 的构建任务，供进程启动时重新排队。
    /// 内存队列在重启后清空，若不重放这些任务，其状态将永远停在 RUNNING。
    /// </summary>
    Task<IReadOnlyList<GraphBuildJob>> ListUnfinishedBuildJobsAsync(
        int limit,
        CancellationToken cancellationToken);

    Task<KnowledgeGraph> SaveGraphAsync(
        KnowledgeGraph graph,
        Guid buildId,
        CancellationToken cancellationToken);

    Task<KnowledgeGraph?> GetGraphAsync(
        Guid graphId,
        Guid? ownerUserId,
        CancellationToken cancellationToken);

    Task<KnowledgePoint?> GetPointAsync(
        Guid pointId,
        Guid ownerUserId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeGraphSummary>> ListGraphsAsync(
        Guid studyProjectId,
        Guid ownerUserId,
        CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, MasteryState>> GetMasteryAsync(
        Guid graphId,
        Guid userId,
        CancellationToken cancellationToken);

    Task SaveReviewPlanAsync(
        ReviewPlanGraph plan,
        CancellationToken cancellationToken);

    Task<ReviewPlanGraph?> GetReviewPlanAsync(
        Guid reviewPlanId,
        Guid? ownerUserId,
        CancellationToken cancellationToken);

    Task<bool> IsReviewSubmissionDuplicateAsync(
        Guid reviewPlanId,
        Guid userId,
        Guid submissionId,
        Guid idempotencyKey,
        string payloadChecksum,
        CancellationToken cancellationToken);

    /// <summary>
    /// Applies every mastery update and records the submission in one transaction.
    /// Returns true when the submission was already applied.
    /// reviewLogs 与掌握度更新写在同一个事务里，避免出现“有掌握度没日志”的中间态。
    /// </summary>
    Task<bool> ApplyMasteryUpdatesAsync(
        Guid reviewPlanId,
        Guid userId,
        Guid submissionId,
        Guid idempotencyKey,
        string payloadChecksum,
        IReadOnlyList<MasteryState> updates,
        CancellationToken cancellationToken,
        IReadOnlyList<FsrsReviewLog>? reviewLogs = null);

    /// <summary>
    /// 读取研习册级调度设置；未设置时返回 null，由上层套用默认值。
    /// </summary>
    Task<ReviewSchedulerSettings?> GetReviewSchedulerSettingsAsync(
        Guid studyProjectId,
        Guid ownerUserId,
        CancellationToken cancellationToken);

    Task SaveReviewSchedulerSettingsAsync(
        ReviewSchedulerSettings settings,
        CancellationToken cancellationToken);

    /// <summary>
    /// 读取复习日志。studyProjectId 与 graphId 至少要有一个，避免全表扫描。
    /// </summary>
    Task<IReadOnlyList<FsrsReviewLog>> GetReviewLogsAsync(
        Guid ownerUserId,
        Guid? studyProjectId,
        Guid? graphId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task AppendReviewLogsAsync(
        IReadOnlyList<FsrsReviewLog> logs,
        CancellationToken cancellationToken);

    /// <summary>
    /// 改期：只挪到期日，不动稳定性、难度与历史（doc §6.6）。
    /// 没有掌握度记录时返回 false。
    /// </summary>
    Task<bool> PostponeMasteryReviewAsync(
        Guid graphId,
        Guid userId,
        Guid pointId,
        DateTimeOffset due,
        CancellationToken cancellationToken);
}
