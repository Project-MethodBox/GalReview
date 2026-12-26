using MediatR;
using PracticeService.Domain;

namespace PracticeService.Application;

public sealed record WrongQuestionRoundItemState(Guid QuestionId, int CorrectStreak, bool Completed);

public sealed record WrongQuestionRoundState(
    Guid? RoundId,
    int RoundNumber,
    int TotalCount,
    int RemainingCount,
    IReadOnlyList<WrongQuestionRoundItemState> Items,
    Guid? SessionId,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt);

public sealed record GetWrongQuestionRoundQuery(Guid OwnerUserId, Guid ProjectId) : IRequest<WrongQuestionRoundState>;
public sealed record StartWrongQuestionRoundCommand(Guid OwnerUserId, Guid ProjectId) : IRequest<WrongQuestionRoundState>;

/// <summary>
/// 错题轮（Lecta：两对即出）：每轮最多 20 题，连续答对两次出轮，答错重置计数。
/// 错题轮是额外练习，提交的证据带 kind=extra，不改掌握度。
/// </summary>
public sealed class WrongQuestionRoundHandlers(IPracticeRepository repository) :
    IRequestHandler<GetWrongQuestionRoundQuery, WrongQuestionRoundState>,
    IRequestHandler<StartWrongQuestionRoundCommand, WrongQuestionRoundState>
{
    public Task<WrongQuestionRoundState> Handle(GetWrongQuestionRoundQuery request, CancellationToken cancellationToken)
    {
        _ = PracticeOwnership.Project(request.ProjectId, request.OwnerUserId, repository);
        var round = repository.GetWrongQuestionRound(request.ProjectId, request.OwnerUserId);
        return Task.FromResult(ToState(round, repository));
    }

    public Task<WrongQuestionRoundState> Handle(StartWrongQuestionRoundCommand request, CancellationToken cancellationToken)
    {
        var project = PracticeOwnership.Project(request.ProjectId, request.OwnerUserId, repository);
        var existing = repository.GetWrongQuestionRound(request.ProjectId, request.OwnerUserId);
        if (existing is not null && WrongQuestionRules.RemainingCount(existing) > 0)
            return Task.FromResult(ToState(existing, repository));

        var wrongQuestionIds = CollectWrongQuestionIds(request.ProjectId);
        var roundNumber = (existing?.RoundNumber ?? 0) + 1;
        var round = WrongQuestionRules.Start(request.ProjectId, request.OwnerUserId, roundNumber,
            wrongQuestionIds, DateTimeOffset.UtcNow, existing?.ClearedQuestionIds);
        if (round.Items.Count == 0)
            throw new PracticeDomainException(409, "WRONG_QUESTION_ROUND_EMPTY", "当前没有需要重做的错题。");
        repository.SaveWrongQuestionRound(round);

        var now = DateTimeOffset.UtcNow;
        var session = repository.CreateSession(new PracticeSession(Guid.NewGuid(), request.OwnerUserId, project.ProjectId,
            project.QuestionBankId, PracticeSessionMode.Random, null, null, null,
            round.Items.Select(item => item.QuestionId).ToArray(), [], null, Random.Shared.Next(int.MaxValue),
            PracticeSessionStatus.Active, null, null, now, now, null)
        {
            EvidenceKind = "extra",
            WrongQuestionRoundId = round.RoundId
        });
        return Task.FromResult(ToState(round, repository, session.SessionId));
    }

    /// <summary>找出最近答错的题：按作答时间倒序，同一题只保留最后一次。</summary>
    internal IReadOnlyList<Guid> CollectWrongQuestionIds(Guid projectId)
    {
        var latest = new Dictionary<Guid, DateTimeOffset>();
        foreach (var session in repository.ListSessions(projectId))
        {
            foreach (var answer in session.Answers)
            {
                if (answer.Correct != false) continue;
                if (!latest.TryGetValue(answer.QuestionId, out var at) || answer.AnsweredAt > at)
                    latest[answer.QuestionId] = answer.AnsweredAt;
            }
        }
        return latest.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key).Select(entry => entry.Key).ToArray();
    }

    private static WrongQuestionRoundState ToState(WrongQuestionRound? round, IPracticeRepository repository, Guid? sessionId = null)
    {
        if (round is null) return new(null, 0, 0, 0, [], null, null, null);
        var sessions = repository.ListSessions(round.ProjectId);
        var linked = round.RoundId == Guid.Empty ? null : sessions.FirstOrDefault(session => session.WrongQuestionRoundId == round.RoundId);
        return new(round.RoundId, round.RoundNumber, round.Items.Count, WrongQuestionRules.RemainingCount(round),
            round.Items.Select(item => new WrongQuestionRoundItemState(item.QuestionId, item.CorrectStreak, item.Completed)).ToArray(),
            sessionId ?? linked?.SessionId, round.StartedAt, round.CompletedAt);
    }
}
