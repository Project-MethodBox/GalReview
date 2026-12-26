using PracticeService.Application;
using PracticeService.Domain;
using PracticeService.Persistence;
using Xunit;

namespace PracticeService.Tests.Application;

/// <summary>错题轮（方案 §7.6）：每轮最多 20 题、两对即出、答错重置、证据按 extra 提交。</summary>
public sealed class WrongQuestionRoundTests
{
    [Fact]
    public void A_round_holds_at_most_twenty_questions()
    {
        var questionIds = Enumerable.Range(0, 25).Select(_ => Guid.NewGuid()).ToArray();

        var round = WrongQuestionRules.Start(Guid.NewGuid(), Guid.NewGuid(), 1, questionIds, DateTimeOffset.UtcNow);

        Assert.Equal(20, round.Items.Count);
        Assert.Equal(20, WrongQuestionRules.RemainingCount(round));
    }

    [Fact]
    public void Two_correct_answers_leave_the_round_and_a_wrong_answer_resets_the_counter()
    {
        var questionId = Guid.NewGuid();
        var round = WrongQuestionRules.Start(Guid.NewGuid(), Guid.NewGuid(), 1, [questionId], DateTimeOffset.UtcNow);

        var afterFirst = WrongQuestionRules.Apply(round, questionId, true)!;
        Assert.Equal(1, afterFirst.Items[0].CorrectStreak);
        Assert.False(afterFirst.Items[0].Completed);

        var afterSecond = WrongQuestionRules.Apply(afterFirst, questionId, true)!;
        Assert.True(afterSecond.Items[0].Completed);
        Assert.Equal(0, WrongQuestionRules.RemainingCount(afterSecond));
        Assert.Contains(questionId, afterSecond.ClearedQuestionIds);

        var other = Guid.NewGuid();
        var reset = WrongQuestionRules.Apply(WrongQuestionRules.Start(Guid.NewGuid(), Guid.NewGuid(), 1, [other], DateTimeOffset.UtcNow), other, false)!;
        Assert.Equal(0, reset.Items[0].CorrectStreak);
        Assert.False(reset.Items[0].Completed);
    }

    [Fact]
    public async Task Starting_a_round_creates_an_extra_practice_session_with_the_wrong_questions()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var wrong = ReadyQuestion(repository, project);
        repository.CreateSession(new PracticeSession(Guid.NewGuid(), owner, project.ProjectId, project.QuestionBankId,
            PracticeSessionMode.Random, null, null, null, [wrong.QuestionId], [WrongAnswer(wrong.QuestionId)], null, 1,
            PracticeSessionStatus.Completed, null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        var handlers = new WrongQuestionRoundHandlers(repository);

        var state = await handlers.Handle(new StartWrongQuestionRoundCommand(owner, project.ProjectId), CancellationToken.None);

        Assert.Equal(1, state.TotalCount);
        Assert.Equal(1, state.RemainingCount);
        Assert.NotNull(state.SessionId);
        var session = repository.GetSession(state.SessionId!.Value)!;
        Assert.Equal("extra", session.EvidenceKind);
        Assert.Equal([wrong.QuestionId], session.QuestionIds);
    }

    [Fact]
    public async Task Answering_twice_in_a_row_removes_the_question_from_the_round()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var wrong = ReadyQuestion(repository, project);
        repository.CreateSession(new PracticeSession(Guid.NewGuid(), owner, project.ProjectId, project.QuestionBankId,
            PracticeSessionMode.Random, null, null, null, [wrong.QuestionId], [WrongAnswer(wrong.QuestionId)], null, 1,
            PracticeSessionStatus.Completed, null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        var roundHandlers = new WrongQuestionRoundHandlers(repository);
        var state = await roundHandlers.Handle(new StartWrongQuestionRoundCommand(owner, project.ProjectId), CancellationToken.None);
        var sessions = new SessionHandlers(repository, new FlowGateway(owner, Guid.NewGuid(), project.GraphId!.Value), new AlwaysCorrectScorer());

        await sessions.Handle(new SaveAnswerCommand(owner, state.SessionId!.Value, wrong.QuestionId, ["一种常用数据结构"], 1000, 1, Guid.NewGuid()), CancellationToken.None);
        var midway = await roundHandlers.Handle(new GetWrongQuestionRoundQuery(owner, project.ProjectId), CancellationToken.None);
        Assert.Equal(1, midway.RemainingCount);

        await sessions.Handle(new SaveAnswerCommand(owner, state.SessionId!.Value, wrong.QuestionId, ["一种常用数据结构"], 1000, 2, Guid.NewGuid()), CancellationToken.None);
        var finished = await roundHandlers.Handle(new GetWrongQuestionRoundQuery(owner, project.ProjectId), CancellationToken.None);
        Assert.Equal(0, finished.RemainingCount);
        Assert.True(Assert.Single(finished.Items).Completed);
    }

    private static PracticeQuestion ReadyQuestion(InMemoryPracticeRepository repository, StudyProject project)
    {
        var now = DateTimeOffset.UtcNow;
        return repository.CreateQuestion(new PracticeQuestion(Guid.NewGuid(), project.ProjectId, project.QuestionBankId,
            PracticeQuestionKind.FillBlank, "二叉树是指____。", [], ["一种常用数据结构"], null, 2, 2, null, [],
            QuestionStatus.Ready, 1, now, now));
    }

    private static PracticeAnswer WrongAnswer(Guid questionId) => new(Guid.NewGuid(), questionId, Guid.NewGuid(),
        ["错答案"], false, null, 0, 0, 1000, 1, "test-v1", DateTimeOffset.UtcNow);

    private sealed class AlwaysCorrectScorer : IAnswerScorer
    {
        public Task<ScoreResult> ScoreAsync(PracticeQuestion question, IReadOnlyList<string> answer, int responseTimeMs,
            CancellationToken cancellationToken) => Task.FromResult(new ScoreResult(
                GradingStatus.Decided, RecallOutcome.Perfect, true, 1, 5, question.Score, "test-v1", null, [], false));
    }
}
