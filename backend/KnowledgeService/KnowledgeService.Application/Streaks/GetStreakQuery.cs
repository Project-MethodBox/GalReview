using MediatR;

namespace KnowledgeService.Application.Streaks;

/// <summary>读取当前用户的连续天数与今日三条任务。</summary>
public sealed record GetStreakQuery(Guid UserId) : IRequest<StreakView>;
