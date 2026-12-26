using KnowledgeService.Application.Persistence;
using KnowledgeService.Domain.Builds;
using KnowledgeService.Domain.Graphs;
using KnowledgeService.Domain.Mastery;
using KnowledgeService.Domain.Reviews;

namespace KnowledgeService.Tests.Fixtures;

internal sealed class KnowledgeRepositoryStub : IKnowledgeRepository
{
    public Func<
        GraphBuildJob,
        (GraphBuildJob Job, bool Created)> CreateBuildJob { get; init; } =
        _ => throw new NotSupportedException();

    public Func<
        Guid,
        Guid,
        CancellationToken,
        Task<ReviewSchedulerSettings?>>? ReadReviewSchedulerSettings { get; init; }

    public Func<
        ReviewSchedulerSettings,
        CancellationToken,
        Task>? WriteReviewSchedulerSettings { get; init; }

    public Func<
        Guid,
        Guid?,
        Guid?,
        DateTimeOffset,
        DateTimeOffset,
        CancellationToken,
        Task<IReadOnlyList<FsrsReviewLog>>>? ReadReviewLogs { get; init; }

    public Func<
        IReadOnlyList<FsrsReviewLog>,
        CancellationToken,
        Task>? WriteReviewLogs { get; init; }

    public Func<
        Guid,
        Guid,
        Guid,
        DateTimeOffset,
        CancellationToken,
        Task<bool>>? PostponeReview { get; init; }

    public Func<
        Guid,
        Guid,
        CancellationToken,
        Task<KnowledgePoint?>>? ReadPoint { get; init; }

    public Func<
        Guid,
        Guid?,
        CancellationToken,
        Task<KnowledgeGraph?>>? ReadGraph { get; init; }

    public Func<
        Guid,
        Guid,
        CancellationToken,
        Task<IReadOnlyDictionary<Guid, MasteryState>>>? ReadMastery { get; init; }

    public Task<(GraphBuildJob Job, bool Created)> CreateBuildJobAsync(
        GraphBuildJob job,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateBuildJob(job));
    }

    public Task InitializeSchemaAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<bool> IsReadyAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<GraphBuildJob?> GetBuildJobAsync(
        Guid buildId,
        Guid? ownerUserId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task UpdateBuildJobAsync(
        GraphBuildJob job,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<GraphBuildJob>> ListUnfinishedBuildJobsAsync(
        int limit,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<KnowledgeGraph> SaveGraphAsync(
        KnowledgeGraph graph,
        Guid buildId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<KnowledgeGraph?> GetGraphAsync(
        Guid graphId,
        Guid? ownerUserId,
        CancellationToken cancellationToken) =>
        ReadGraph is null
            ? throw new NotSupportedException()
            : ReadGraph(graphId, ownerUserId, cancellationToken);

    public Task<KnowledgePoint?> GetPointAsync(
        Guid pointId,
        Guid ownerUserId,
        CancellationToken cancellationToken) =>
        ReadPoint is null
            ? throw new NotSupportedException()
            : ReadPoint(pointId, ownerUserId, cancellationToken);

    public Task<IReadOnlyList<KnowledgeGraphSummary>> ListGraphsAsync(
        Guid materialId,
        Guid ownerUserId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyDictionary<Guid, MasteryState>> GetMasteryAsync(
        Guid graphId,
        Guid userId,
        CancellationToken cancellationToken) =>
        ReadMastery is null
            ? throw new NotSupportedException()
            : ReadMastery(graphId, userId, cancellationToken);

    public Task SaveReviewPlanAsync(
        ReviewPlanGraph plan,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<ReviewPlanGraph?> GetReviewPlanAsync(
        Guid reviewPlanId,
        Guid? ownerUserId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<bool> IsReviewSubmissionDuplicateAsync(
        Guid reviewPlanId,
        Guid userId,
        Guid submissionId,
        Guid idempotencyKey,
        string payloadChecksum,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<bool> ApplyMasteryUpdatesAsync(
        Guid reviewPlanId,
        Guid userId,
        Guid submissionId,
        Guid idempotencyKey,
        string payloadChecksum,
        IReadOnlyList<MasteryState> updates,
        CancellationToken cancellationToken,
        IReadOnlyList<FsrsReviewLog>? reviewLogs = null) =>
        throw new NotSupportedException();

    public Task<ReviewSchedulerSettings?> GetReviewSchedulerSettingsAsync(
        Guid studyProjectId,
        Guid ownerUserId,
        CancellationToken cancellationToken) =>
        ReadReviewSchedulerSettings is null
            ? throw new NotSupportedException()
            : ReadReviewSchedulerSettings(
                studyProjectId,
                ownerUserId,
                cancellationToken);

    public Task SaveReviewSchedulerSettingsAsync(
        ReviewSchedulerSettings settings,
        CancellationToken cancellationToken) =>
        WriteReviewSchedulerSettings is null
            ? throw new NotSupportedException()
            : WriteReviewSchedulerSettings(settings, cancellationToken);

    public Task<IReadOnlyList<FsrsReviewLog>> GetReviewLogsAsync(
        Guid ownerUserId,
        Guid? studyProjectId,
        Guid? graphId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken) =>
        ReadReviewLogs is null
            ? throw new NotSupportedException()
            : ReadReviewLogs(
                ownerUserId,
                studyProjectId,
                graphId,
                from,
                to,
                cancellationToken);

    public Task AppendReviewLogsAsync(
        IReadOnlyList<FsrsReviewLog> logs,
        CancellationToken cancellationToken) =>
        WriteReviewLogs is null
            ? throw new NotSupportedException()
            : WriteReviewLogs(logs, cancellationToken);

    public Task<bool> PostponeMasteryReviewAsync(
        Guid graphId,
        Guid userId,
        Guid pointId,
        DateTimeOffset due,
        CancellationToken cancellationToken) =>
        PostponeReview is null
            ? throw new NotSupportedException()
            : PostponeReview(
                graphId,
                userId,
                pointId,
                due,
                cancellationToken);
}
