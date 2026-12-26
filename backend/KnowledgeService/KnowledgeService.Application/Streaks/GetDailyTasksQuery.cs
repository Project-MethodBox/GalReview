using MediatR;

namespace KnowledgeService.Application.Streaks;

/// <summary>读取某个研习册今天的每日任务。</summary>
public sealed record GetDailyTasksQuery(
    Guid StudyProjectId,
    Guid UserId) : IRequest<DailyTasksView>;
