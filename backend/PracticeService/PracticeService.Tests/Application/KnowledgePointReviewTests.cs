using PracticeService.Application;
using PracticeService.Domain;
using PracticeService.Persistence;
using Xunit;

namespace PracticeService.Tests.Application;

/// <summary>笔记复习（方案 §7.3）：回看原段落、自评「记住了 / 模糊 / 忘了」、改笔记也算复习。</summary>
public sealed class KnowledgePointReviewTests
{
    [Fact]
    public async Task The_source_passage_returns_the_retrieved_text_of_the_knowledge_point()
    {
        var owner = Guid.NewGuid();
        var materialId = Guid.NewGuid();
        var graphId = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, materialId, graphId);
        const string text = "二叉树是一种常用的数据结构。";
        var gateway = new FlowGateway(owner, materialId, graphId) { Text = text };
        var point = FlowFixtures.Point(Guid.NewGuid(), "二叉树", new KnowledgePointSource(materialId, 0, 9));
        gateway.ScopePoints = [point];
        var handlers = new KnowledgePointReviewHandlers(repository, gateway);

        var passage = await handlers.Handle(new GetSourcePassageQuery(owner, project.ProjectId, point.KnowledgePointId), CancellationToken.None);

        Assert.Equal("二叉树是一种常用的", passage.Text);
        Assert.Equal(materialId, passage.MaterialId);
        Assert.Equal(0, passage.StartOffset);
        Assert.Equal(9, passage.EndOffset);
    }

    [Fact]
    public async Task Rating_a_knowledge_point_records_one_review()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var pointId = Guid.NewGuid();
        var handlers = new KnowledgePointReviewHandlers(repository, new FlowGateway(owner, Guid.NewGuid(), project.GraphId!.Value));

        var review = await handlers.Handle(new RateKnowledgePointCommand(owner, project.ProjectId, pointId, "remembered"), CancellationToken.None);

        Assert.Equal(KnowledgeReviewRating.Remembered, review.Rating);
        Assert.Equal(1, review.ReviewCount);
        Assert.Equal(pointId, review.KnowledgePointId);
    }

    [Fact]
    public async Task An_unknown_rating_is_rejected()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var handlers = new KnowledgePointReviewHandlers(repository, new FlowGateway(owner, Guid.NewGuid(), project.GraphId!.Value));

        Assert.Null(KnowledgeReviewRules.Parse("maybe"));
        Assert.Equal(KnowledgeReviewRating.Fuzzy, KnowledgeReviewRules.Parse("fuzzy"));
        Assert.Equal(KnowledgeReviewRating.Forgotten, KnowledgeReviewRules.Parse("forgotten"));
    }

    [Fact]
    public async Task Editing_the_note_counts_as_a_review_and_keeps_the_rating()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var pointId = Guid.NewGuid();
        var handlers = new KnowledgePointReviewHandlers(repository, new FlowGateway(owner, Guid.NewGuid(), project.GraphId!.Value));
        await handlers.Handle(new RateKnowledgePointCommand(owner, project.ProjectId, pointId, "fuzzy"), CancellationToken.None);

        var review = await handlers.Handle(new UpdateKnowledgePointNoteCommand(owner, project.ProjectId, pointId, "二叉树每个节点最多两个孩子"), CancellationToken.None);

        Assert.Equal("二叉树每个节点最多两个孩子", review.Note);
        Assert.Equal(KnowledgeReviewRating.Fuzzy, review.Rating);
        Assert.Equal(2, review.ReviewCount);
        Assert.Equal(2, repository.GetKnowledgePointReview(project.ProjectId, pointId)!.ReviewCount);
    }
}
