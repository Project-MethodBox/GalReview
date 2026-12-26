using PracticeService.Application;
using PracticeService.Domain;
using PracticeService.Persistence;

namespace PracticeService.Tests.Application;

/// <summary>
/// S2/S4 测试用的最小网关替身：资料文本可切换、来源片段可带页码，图谱范围可带知识点引用区间。
/// </summary>
internal sealed class FlowGateway(Guid owner, Guid materialId, Guid graphId) : IPracticeGateway
{
    public Guid PlanId { get; } = Guid.NewGuid();
    public string Text { get; set; } = "二叉树是一种常用的数据结构。";
    public string? SourceFile { get; set; } = "materials/notes.pdf";
    public IReadOnlyList<MaterialTextSpan> Spans { get; set; } = [];
    public IReadOnlyList<PlanGraphPoint> Points { get; set; } = [];
    public IReadOnlyList<PlanGraphPoint> ScopePoints { get; set; } = [];

    public Task<MaterialText> GetMaterialTextAsync(Guid requestedMaterialId, CancellationToken cancellationToken) =>
        Task.FromResult(new MaterialText(materialId, owner, Text, PracticeRules.Sha256(Text), "source-map-1")
        {
            Spans = Spans,
            SourceFile = SourceFile
        });

    public Task<PlanGraphSnapshot> GetPlanAsync(Guid planId, string snapshotVersion, CancellationToken cancellationToken) =>
        Task.FromResult(new PlanGraphSnapshot(planId, snapshotVersion, graphId, owner, "OPEN", "assessment-planner-v1", Points));

    public Task<object> SubmitEvidenceAsync(PracticeSession session, IReadOnlyList<PracticeQuestion> questions,
        Guid resultId, Guid idempotencyKey, CancellationToken cancellationToken) => Task.FromResult<object>(new { resultId });

    public Task<KnowledgeGraphScope> GetGraphScopeAsync(Guid requestedGraphId, Guid ownerUserId, CancellationToken cancellationToken) =>
        Task.FromResult(new KnowledgeGraphScope(graphId, materialId, null, owner, ScopePoints));
}

internal sealed class StubBilling : ICreditBilling
{
    public Task ReserveAsync(Guid userId, Guid operationId, string operationType, long estimatedTokenUnits, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task SettleAsync(Guid operationId, long actualTokenUnits, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task ReleaseAsync(Guid operationId, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>可编排输出的题目生成器替身。</summary>
internal sealed class StubQuestionGenerator(IReadOnlyList<QuestionDraft>? drafts = null) : IPracticeQuestionGenerator
{
    public IReadOnlyList<QuestionDraft> Drafts { get; set; } = drafts ?? [];
    public QuestionGenerationEstimate Estimate(QuestionGenerationInput input) =>
        new(input.RequestedTargetCount ?? Math.Max(1, Drafts.Count), 1, "TEST");
    public Task<QuestionGenerationOutput> GenerateAsync(QuestionGenerationInput input, CancellationToken cancellationToken) =>
        Task.FromResult(new QuestionGenerationOutput(Drafts, [], 1, "TEST"));
}

internal static class FlowFixtures
{
    internal static StudyProject CreateProject(InMemoryPracticeRepository repository, Guid owner, Guid materialId, Guid graphId)
    {
        var now = DateTimeOffset.UtcNow;
        return repository.CreateProject(new StudyProject(Guid.NewGuid(), owner, "复习项目", "CS", [materialId], graphId,
            Guid.NewGuid(), ProjectStatus.Active, 1, now, now));
    }

    internal static PlanGraphPoint Point(Guid chapterId, string title, params KnowledgePointSource[] sources)
    {
        var id = Guid.NewGuid();
        return new PlanGraphPoint(id, chapterId, title, title, [title], 1, [id], sources.Length == 0 ? null : sources);
    }
}
