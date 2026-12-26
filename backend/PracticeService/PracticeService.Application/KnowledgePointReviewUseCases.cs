using MediatR;
using PracticeService.Domain;

namespace PracticeService.Application;

public sealed record SourcePassage(
    Guid KnowledgePointId,
    string Title,
    string Text,
    Guid MaterialId,
    long StartOffset,
    long EndOffset,
    string SourceMapVersion);

public sealed record GetSourcePassageQuery(Guid OwnerUserId, Guid ProjectId, Guid KnowledgePointId) : IRequest<SourcePassage>;
public sealed record RateKnowledgePointCommand(Guid OwnerUserId, Guid ProjectId, Guid KnowledgePointId, string? Rating) : IRequest<KnowledgePointReview>;
public sealed record UpdateKnowledgePointNoteCommand(Guid OwnerUserId, Guid ProjectId, Guid KnowledgePointId, string? Note) : IRequest<KnowledgePointReview>;

/// <summary>
/// 笔记复习（resurface：读原文 → 评一个 → 顺手改笔记）。
/// 「回看原段落」复用已有的来源引用与资料文本路径；自评与改笔记都记为一次复习。
/// </summary>
public sealed class KnowledgePointReviewHandlers(IPracticeRepository repository, IPracticeGateway gateway) :
    IRequestHandler<GetSourcePassageQuery, SourcePassage>,
    IRequestHandler<RateKnowledgePointCommand, KnowledgePointReview>,
    IRequestHandler<UpdateKnowledgePointNoteCommand, KnowledgePointReview>
{
    public async Task<SourcePassage> Handle(GetSourcePassageQuery request, CancellationToken cancellationToken)
    {
        var project = PracticeOwnership.Project(request.ProjectId, request.OwnerUserId, repository);
        if (project.GraphId is not Guid graphId)
            throw new PracticeDomainException(422, "PROJECT_GRAPH_REQUIRED", "回看原段落需要研习册先绑定知识图谱。");
        var scope = await gateway.GetGraphScopeAsync(graphId, request.OwnerUserId, cancellationToken);
        var point = scope.Points.FirstOrDefault(candidate => candidate.KnowledgePointId == request.KnowledgePointId);
        if (point is null) throw PracticeOwnership.NotFound();
        var source = (point.SourceReferences ?? []).FirstOrDefault();
        if (source is null)
            throw new PracticeDomainException(404, "SOURCE_PASSAGE_NOT_FOUND", "该知识点还没有可回看的原文引用。");
        var material = await gateway.GetMaterialTextAsync(source.MaterialId, cancellationToken);
        if (material.OwnerUserId != request.OwnerUserId) throw PracticeOwnership.NotFound();
        var start = (int)Math.Clamp(source.StartOffset, 0, material.Text.Length);
        var end = (int)Math.Clamp(source.EndOffset, start, material.Text.Length);
        return new(request.KnowledgePointId, point.Title, material.Text[start..end], material.MaterialId,
            source.StartOffset, source.EndOffset, material.SourceMapVersion);
    }

    public Task<KnowledgePointReview> Handle(RateKnowledgePointCommand request, CancellationToken cancellationToken)
    {
        _ = PracticeOwnership.Project(request.ProjectId, request.OwnerUserId, repository);
        var rating = KnowledgeReviewRules.Parse(request.Rating);
        var current = repository.GetKnowledgePointReview(request.ProjectId, request.KnowledgePointId);
        var review = new KnowledgePointReview(request.ProjectId, request.KnowledgePointId, request.OwnerUserId,
            current?.Note, rating, (current?.ReviewCount ?? 0) + 1, DateTimeOffset.UtcNow);
        repository.SaveKnowledgePointReview(review);
        return Task.FromResult(review);
    }

    public Task<KnowledgePointReview> Handle(UpdateKnowledgePointNoteCommand request, CancellationToken cancellationToken)
    {
        _ = PracticeOwnership.Project(request.ProjectId, request.OwnerUserId, repository);
        var current = repository.GetKnowledgePointReview(request.ProjectId, request.KnowledgePointId);
        // 编辑研习册笔记也算一次复习（resurface：编辑即复习）。
        var review = new KnowledgePointReview(request.ProjectId, request.KnowledgePointId, request.OwnerUserId,
            request.Note?.Trim(), current?.Rating, (current?.ReviewCount ?? 0) + 1, DateTimeOffset.UtcNow);
        repository.SaveKnowledgePointReview(review);
        return Task.FromResult(review);
    }

}
