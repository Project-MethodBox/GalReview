using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Application.Persistence;

/// <summary>
/// 连续天数 / 每日任务 / 阶段报告的数据访问。
/// 单独开一个接口而不是扩展 <see cref="IKnowledgeRepository"/>，
/// 避免和其他同事正在改动的仓储契约互相踩踏。
/// </summary>
public interface IStreakRepository
{
    /// <summary>
    /// 读取用户的连续天数设置。没有设置节点时返回默认值且不写库。
    /// </summary>
    Task<StreakSettings> GetStreakSettingsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    /// <summary>写入（覆盖）用户的连续天数设置。</summary>
    Task SaveStreakSettingsAsync(
        Guid userId,
        StreakSettings settings,
        CancellationToken cancellationToken);

    /// <summary>
    /// 列出复习日志。<paramref name="studyProjectId"/> 为 null 表示不限研习册；
    /// <paramref name="fromUtc"/> / <paramref name="toUtc"/> 为 null 表示不限时间。
    /// </summary>
    Task<IReadOnlyList<ReviewLogEntry>> ListReviewLogsAsync(
        Guid userId,
        Guid? studyProjectId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int limit,
        CancellationToken cancellationToken);
}
