using MediatR;
using PracticeService.Domain;

namespace PracticeService.Application;

/// <summary>待复核队列里的一道题：自动成题先落在这里，接受后才进入正式题库。</summary>
public sealed record ReviewInboxItem(
    Guid QuestionId,
    PracticeQuestionKind Kind,
    string Prompt,
    IReadOnlyList<QuestionOption> Options,
    IReadOnlyList<string> CorrectAnswers,
    decimal Score,
    int Difficulty,
    Guid? KnowledgePointId,
    IReadOnlyList<SourceReference> SourceReferences,
    CitationRef? Citation,
    string? SourceHash,
    IReadOnlyList<string> Warnings,
    ReviewStatus ReviewStatus,
    DateTimeOffset CreatedAt);

public sealed record ReviewInbox(IReadOnlyList<ReviewInboxItem> Items, int PendingCount);

public sealed record ReviewDecision(Guid QuestionId, string Decision, string? Reason, DateTimeOffset DecidedAt);

public sealed record BatchReviewDecision(
    IReadOnlyList<ReviewDecision> Decisions,
    int Accepted,
    int Rejected,
    int Failed);

public sealed record ListReviewInboxQuery(Guid OwnerUserId, Guid ProjectId) : IRequest<ReviewInbox>;
public sealed record AcceptReviewQuestionCommand(Guid OwnerUserId, Guid ProjectId, Guid QuestionId) : IRequest<PracticeQuestion>;
public sealed record RejectReviewQuestionCommand(Guid OwnerUserId, Guid ProjectId, Guid QuestionId, string? Reason) : IRequest<ReviewDecision>;
public sealed record BatchReviewDecisionCommand(Guid OwnerUserId, Guid ProjectId, string? Action, IReadOnlyList<Guid>? QuestionIds, string? Reason) : IRequest<BatchReviewDecision>;

/// <summary>
/// 待复核 Inbox（mneme：AI 产出先进 Inbox，用户接受后才成正式对象）。
/// 证据不足（evidence_warning）的题可以被拒绝，但不能被接受进正式题库。
/// </summary>
public sealed class ReviewInboxHandlers(IPracticeRepository repository) :
    IRequestHandler<ListReviewInboxQuery, ReviewInbox>,
    IRequestHandler<AcceptReviewQuestionCommand, PracticeQuestion>,
    IRequestHandler<RejectReviewQuestionCommand, ReviewDecision>,
    IRequestHandler<BatchReviewDecisionCommand, BatchReviewDecision>
{
    public Task<ReviewInbox> Handle(ListReviewInboxQuery request, CancellationToken cancellationToken)
    {
        _ = PracticeOwnership.Project(request.ProjectId, request.OwnerUserId, repository);
        var items = repository.ListQuestions(request.ProjectId)
            .Where(question => question.Status == QuestionStatus.PendingReview)
            .OrderBy(question => question.CreatedAt)
            .Select(ToItem)
            .ToArray();
        return Task.FromResult(new ReviewInbox(items, items.Length));
    }

    public Task<PracticeQuestion> Handle(AcceptReviewQuestionCommand request, CancellationToken cancellationToken)
    {
        var question = LoadPending(request.ProjectId, request.OwnerUserId, request.QuestionId);
        return Task.FromResult(Accept(question));
    }

    public Task<ReviewDecision> Handle(RejectReviewQuestionCommand request, CancellationToken cancellationToken)
    {
        var question = LoadPending(request.ProjectId, request.OwnerUserId, request.QuestionId);
        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length == 0) throw new PracticeDomainException(400, "VALIDATION_ERROR", "驳回必须填写原因。");
        var rejected = Reject(question, reason);
        return Task.FromResult(new ReviewDecision(rejected.QuestionId, "REJECTED", reason, DateTimeOffset.UtcNow));
    }

    public Task<BatchReviewDecision> Handle(BatchReviewDecisionCommand request, CancellationToken cancellationToken)
    {
        _ = PracticeOwnership.Project(request.ProjectId, request.OwnerUserId, repository);
        var action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
        if (action is not ("accept" or "reject"))
            throw new PracticeDomainException(400, "VALIDATION_ERROR", "action 只能是 accept 或 reject。");
        var pending = repository.ListQuestions(request.ProjectId)
            .Where(question => question.Status == QuestionStatus.PendingReview)
            .ToArray();
        var targets = request.QuestionIds is { Count: > 0 }
            ? pending.Where(question => request.QuestionIds.Contains(question.QuestionId)).ToArray()
            : pending;
        var decisions = new List<ReviewDecision>();
        var accepted = 0; var rejected = 0; var failed = 0;
        foreach (var question in targets)
        {
            try
            {
                if (action == "accept")
                {
                    var result = Accept(question);
                    decisions.Add(new(result.QuestionId, "ACCEPTED", null, DateTimeOffset.UtcNow));
                    accepted++;
                }
                else
                {
                    var reason = (request.Reason ?? string.Empty).Trim();
                    if (reason.Length == 0) throw new PracticeDomainException(400, "VALIDATION_ERROR", "驳回必须填写原因。");
                    var result = Reject(question, reason);
                    decisions.Add(new(result.QuestionId, "REJECTED", reason, DateTimeOffset.UtcNow));
                    rejected++;
                }
            }
            catch (PracticeDomainException error)
            {
                failed++;
                decisions.Add(new(question.QuestionId, "FAILED", error.Message, DateTimeOffset.UtcNow));
            }
        }
        return Task.FromResult(new BatchReviewDecision(decisions, accepted, rejected, failed));
    }

    private PracticeQuestion Accept(PracticeQuestion question)
    {
        if (question.Warnings.Contains(CitationBindingRules.EvidenceWarning))
            throw new PracticeDomainException(422, "CITATION_BINDING_FAILED",
                "证据不足的题目不能进入正式题库，请先补齐引用或驳回重做。",
                new { question.QuestionId, question.Warnings });
        var accepted = question with
        {
            Status = QuestionStatus.Ready,
            ReviewStatus = ReviewStatus.Accepted,
            ReviewedAt = DateTimeOffset.UtcNow,
            Version = question.Version + 1,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        repository.SaveQuestion(accepted);
        return accepted;
    }

    private PracticeQuestion Reject(PracticeQuestion question, string reason)
    {
        var rejected = question with
        {
            Status = QuestionStatus.Draft,
            ReviewStatus = ReviewStatus.Rejected,
            ReviewReason = reason,
            ReviewedAt = DateTimeOffset.UtcNow,
            Version = question.Version + 1,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        repository.SaveQuestion(rejected);
        return rejected;
    }

    private PracticeQuestion LoadPending(Guid projectId, Guid ownerUserId, Guid questionId)
    {
        _ = PracticeOwnership.Project(projectId, ownerUserId, repository);
        var question = repository.GetQuestion(questionId);
        if (question is null || question.ProjectId != projectId || question.Status != QuestionStatus.PendingReview)
            throw new PracticeDomainException(404, "REVIEW_INBOX_ITEM_NOT_FOUND", "待复核队列中没有这道题。");
        return question;
    }

    private static ReviewInboxItem ToItem(PracticeQuestion question) => new(
        question.QuestionId,
        question.Kind,
        question.Prompt,
        question.Options,
        question.CorrectAnswers,
        question.Score,
        question.Difficulty,
        question.KnowledgePointId,
        question.SourceReferences,
        question.Citation,
        question.SourceHash,
        question.Warnings,
        question.ReviewStatus,
        question.CreatedAt);
}
