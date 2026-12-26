using PracticeService.Application;
using PracticeService.Domain;
using PracticeService.Persistence;
using Xunit;

namespace PracticeService.Tests.Application;

/// <summary>
/// 四档自评（方案 §6.2）：答对时 hard/good/easy 映射到 3/4/5；答错只允许 again。
/// 自评缺省时自动判分完全不变。
/// </summary>
public sealed class SelfRatingTests
{
    [Fact]
    public async Task Absent_self_rating_keeps_the_automatic_quality()
    {
        var context = await Answer(correct: true, selfRating: null);

        Assert.True(context.Answer.Correct);
        Assert.Equal(5, context.Answer.Quality);
    }

    [Theory]
    [InlineData("hard", 3)]
    [InlineData("good", 4)]
    [InlineData("easy", 5)]
    public async Task Self_rating_maps_to_the_expected_quality(string rating, int expected)
    {
        var context = await Answer(correct: true, selfRating: rating);

        Assert.True(context.Answer.Correct);
        Assert.Equal(expected, context.Answer.Quality);
    }

    [Fact]
    public async Task An_incorrect_answer_accepts_again_and_keeps_the_quality_at_most_two()
    {
        var context = await Answer(correct: false, selfRating: "again");

        Assert.False(context.Answer.Correct);
        Assert.True(context.Answer.Quality <= 2);
    }

    [Fact]
    public async Task An_inconsistent_self_rating_is_rejected_instead_of_being_downgraded()
    {
        var wrongWithGood = await Assert.ThrowsAsync<PracticeDomainException>(() => Answer(correct: false, selfRating: "good"));
        Assert.Equal("VALIDATION_ERROR", wrongWithGood.Code);

        var correctWithAgain = await Assert.ThrowsAsync<PracticeDomainException>(() => Answer(correct: true, selfRating: "again"));
        Assert.Equal("VALIDATION_ERROR", correctWithAgain.Code);

        var unknown = await Assert.ThrowsAsync<PracticeDomainException>(() => Answer(correct: true, selfRating: "excellent"));
        Assert.Equal("VALIDATION_ERROR", unknown.Code);
    }

    private static async Task<AnswerOutcome> Answer(bool correct, string? selfRating)
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var question = repository.CreateQuestion(new PracticeQuestion(Guid.NewGuid(), project.ProjectId, project.QuestionBankId,
            PracticeQuestionKind.FillBlank, "二叉树是指____。", [], ["一种常用数据结构"], null, 2, 2, null, [],
            QuestionStatus.Ready, 1, now, now));
        var session = repository.CreateSession(new PracticeSession(Guid.NewGuid(), owner, project.ProjectId, project.QuestionBankId,
            PracticeSessionMode.Random, null, null, null, [question.QuestionId], [], null, 1,
            PracticeSessionStatus.Active, null, null, now, now, null));
        var handlers = new SessionHandlers(repository, new FlowGateway(owner, Guid.NewGuid(), project.GraphId!.Value), new FixedScorer(correct));

        return await handlers.Handle(new SaveAnswerCommand(owner, session.SessionId, question.QuestionId,
            ["一种常用数据结构"], 1000, 1, Guid.NewGuid(), selfRating), CancellationToken.None);
    }

    private sealed class FixedScorer(bool correct) : IAnswerScorer
    {
        public Task<ScoreResult> ScoreAsync(PracticeQuestion question, IReadOnlyList<string> answer, int responseTimeMs,
            CancellationToken cancellationToken) => Task.FromResult(new ScoreResult(
                GradingStatus.Decided, correct ? RecallOutcome.Perfect : RecallOutcome.NoRecall, correct, 1,
                correct ? 5 : 0, correct ? question.Score : 0, "test-v1", null, [], false));
    }
}
