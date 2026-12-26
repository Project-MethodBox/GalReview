using PracticeService.Application;
using PracticeService.Domain;
using PracticeService.Persistence;
using Xunit;

namespace PracticeService.Tests.Application;

/// <summary>待复核 Inbox（方案 §9.5）：接受进正式题库、驳回回炉、可按册批量。</summary>
public sealed class ReviewInboxTests
{
    [Fact]
    public async Task Accept_publishes_a_pending_question_into_the_formal_bank()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var question = PendingQuestion(repository, project);
        var handlers = new ReviewInboxHandlers(repository);

        var accepted = await handlers.Handle(new AcceptReviewQuestionCommand(owner, project.ProjectId, question.QuestionId), CancellationToken.None);

        Assert.Equal(QuestionStatus.Ready, accepted.Status);
        Assert.Equal(ReviewStatus.Accepted, accepted.ReviewStatus);
        Assert.Equal(QuestionStatus.Ready, repository.GetQuestion(question.QuestionId)!.Status);
    }

    [Fact]
    public async Task Reject_requires_a_reason_and_returns_the_question_for_rework()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var question = PendingQuestion(repository, project);
        var handlers = new ReviewInboxHandlers(repository);

        var error = await Assert.ThrowsAsync<PracticeDomainException>(() => handlers.Handle(
            new RejectReviewQuestionCommand(owner, project.ProjectId, question.QuestionId, "  "), CancellationToken.None));
        Assert.Equal("VALIDATION_ERROR", error.Code);

        var decision = await handlers.Handle(new RejectReviewQuestionCommand(owner, project.ProjectId, question.QuestionId, "答案与原文不一致"), CancellationToken.None);

        Assert.Equal("REJECTED", decision.Decision);
        var reworked = repository.GetQuestion(question.QuestionId)!;
        Assert.Equal(QuestionStatus.Draft, reworked.Status);
        Assert.Equal(ReviewStatus.Rejected, reworked.ReviewStatus);
        Assert.Equal("答案与原文不一致", reworked.ReviewReason);
    }

    [Fact]
    public async Task Batch_operations_accept_or_reject_the_whole_book()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var first = PendingQuestion(repository, project);
        var second = PendingQuestion(repository, project);
        var third = PendingQuestion(repository, project);
        var handlers = new ReviewInboxHandlers(repository);

        var accepted = await handlers.Handle(new BatchReviewDecisionCommand(owner, project.ProjectId, "accept", [first.QuestionId], null), CancellationToken.None);

        Assert.Equal(1, accepted.Accepted);
        Assert.Equal(0, accepted.Rejected);
        Assert.Equal(QuestionStatus.Ready, repository.GetQuestion(first.QuestionId)!.Status);

        var rejected = await handlers.Handle(new BatchReviewDecisionCommand(owner, project.ProjectId, "reject", [second.QuestionId], "需要重做"), CancellationToken.None);

        Assert.Equal(1, rejected.Rejected);
        Assert.Equal(QuestionStatus.Draft, repository.GetQuestion(second.QuestionId)!.Status);
        Assert.Equal(QuestionStatus.PendingReview, repository.GetQuestion(third.QuestionId)!.Status);
    }

    [Fact]
    public async Task A_question_with_an_evidence_warning_cannot_be_published()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var question = PendingQuestion(repository, project, [CitationBindingRules.EvidenceWarning]);
        var handlers = new ReviewInboxHandlers(repository);

        var error = await Assert.ThrowsAsync<PracticeDomainException>(() => handlers.Handle(
            new AcceptReviewQuestionCommand(owner, project.ProjectId, question.QuestionId), CancellationToken.None));

        Assert.Equal("CITATION_BINDING_FAILED", error.Code);
        Assert.Equal(QuestionStatus.PendingReview, repository.GetQuestion(question.QuestionId)!.Status);
    }

    [Fact]
    public async Task The_inbox_lists_only_pending_questions()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        PendingQuestion(repository, project);
        var handlers = new ReviewInboxHandlers(repository);

        var inbox = await handlers.Handle(new ListReviewInboxQuery(owner, project.ProjectId), CancellationToken.None);

        Assert.Equal(1, inbox.PendingCount);
        Assert.Single(inbox.Items);
        Assert.Equal(ReviewStatus.Pending, inbox.Items[0].ReviewStatus);
    }

    private static PracticeQuestion PendingQuestion(InMemoryPracticeRepository repository, StudyProject project,
        IReadOnlyList<string>? warnings = null)
    {
        var pointId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var draft = new QuestionDraft(PracticeQuestionKind.FillBlank, "二叉树是指____。", [], ["一种常用数据结构"], null, 2, 2,
            pointId, [], QuestionStatus.PendingReview);
        var question = PracticeRules.CreateQuestion(project, draft);
        return repository.CreateQuestion(warnings is null ? question : question with { Warnings = warnings });
    }
}
