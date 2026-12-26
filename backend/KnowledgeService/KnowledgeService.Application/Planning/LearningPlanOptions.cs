using KnowledgeService.Domain.Mastery;

namespace KnowledgeService.Application.Planning;

public sealed record LearningPlanOptions(
    IReadOnlyList<Guid> ChapterIds,
    int MaximumPoints = 20,
    int MaximumDependencyDepth = 5,
    string Sort = "due",
    ReviewSchedulerSettings? Scheduler = null);
