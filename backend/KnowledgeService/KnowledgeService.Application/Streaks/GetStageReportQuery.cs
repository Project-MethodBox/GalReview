using KnowledgeService.Domain.Streaks;
using MediatR;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 阶段报告查询：最近 N 天与前 N 天的对比（方案 §11.6）。
/// </summary>
/// <param name="StudyProjectId">研习册。</param>
/// <param name="UserId">当前用户。</param>
/// <param name="Days">周期长度，默认 14 天，两个周期等长。</param>
public sealed record GetStageReportQuery(
    Guid StudyProjectId,
    Guid UserId,
    int Days = 14) : IRequest<StageReport>;
