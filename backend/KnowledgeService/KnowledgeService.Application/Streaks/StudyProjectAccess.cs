using KnowledgeService.Application.Exceptions;
using KnowledgeService.Application.Persistence;
using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 研习册归属校验：既没有图谱也没有复习日志，说明这个研习册对当前用户不存在。
/// </summary>
internal static class StudyProjectAccess
{
    /// <summary>校验用户确实拥有该研习册的数据。</summary>
    public static async Task EnsureAccessibleAsync(
        Guid studyProjectId,
        Guid userId,
        IReadOnlyList<ReviewLogEntry> entries,
        IKnowledgeRepository repository,
        CancellationToken cancellationToken)
    {
        // 已经有该研习册的复习日志，说明归属没问题，不用再多查一次图谱。
        if (entries.Count > 0)
        {
            return;
        }

        var graphs = await repository.ListGraphsAsync(
            studyProjectId,
            userId,
            cancellationToken);
        if (graphs.Count > 0)
        {
            return;
        }

        throw new KnowledgeServiceException(
            404,
            "STUDY_PROJECT_NOT_FOUND",
            "研习册不存在，或不属于当前用户。");
    }
}
