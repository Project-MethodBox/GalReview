using PracticeService.Application;
using PracticeService.Domain;
using Xunit;

namespace PracticeService.Tests.Domain;

/// <summary>输入比对：字符级的对 / 错 / 缺，只做展示不进判分（方案 §7.2）。</summary>
public sealed class AnswerCharacterDiffTests
{
    [Fact]
    public void Diff_marks_correct_wrong_and_missing_characters()
    {
        var diff = AnswerCharacterDiff.Compute("cat", "car");

        Assert.Equal(2, diff.CorrectCount);
        Assert.Equal(1, diff.WrongCount);
        Assert.Equal(1, diff.MissingCount);
        Assert.Equal(AnswerDiffStatus.Correct, diff.Characters[0].Status);
        Assert.Equal(AnswerDiffStatus.Wrong, diff.Characters[2].Status);
        Assert.Equal(AnswerDiffStatus.Missing, diff.Characters[3].Status);
        Assert.Equal("r", diff.Characters[3].Character.ToString());
    }

    [Fact]
    public void Diff_ignores_case_and_full_width_differences()
    {
        var diff = AnswerCharacterDiff.Compute("ＡＢ", "ab");

        Assert.Equal(2, diff.CorrectCount);
        Assert.Equal(0, diff.WrongCount);
        Assert.Equal(0, diff.MissingCount);
    }

    [Fact]
    public void Diff_reports_a_missing_tail_when_the_answer_is_short()
    {
        var diff = AnswerCharacterDiff.Compute("二叉", "二叉树");

        Assert.Equal(2, diff.CorrectCount);
        Assert.Equal(0, diff.WrongCount);
        Assert.Equal(1, diff.MissingCount);
        Assert.Equal("树", diff.Characters[2].Character.ToString());
    }

    [Fact]
    public async Task Diff_does_not_change_the_scoring_result()
    {
        var scorer = new AutomaticAnswerScorer(new UnexpectedAdjudicator());
        var question = Question("二叉树");

        var outcome = await scorer.ScoreAsync(question, ["二叉林"], 1_000, TestContext.Current.CancellationToken);
        var diff = AnswerCharacterDiff.Compute("二叉林", question.CorrectAnswers[0]);

        Assert.False(outcome.Correct);
        Assert.Equal(0m, outcome.AwardedScore);
        Assert.Equal(2, diff.CorrectCount);
        Assert.Equal(1, diff.WrongCount);
    }

    private static PracticeQuestion Question(string answer)
    {
        var now = DateTimeOffset.UtcNow;
        return new PracticeQuestion(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), PracticeQuestionKind.FillBlank,
            "请说明二叉树的结构：____。", [], [answer], null, 3, 2, null, [],
            QuestionStatus.Ready, 1, now, now);
    }

    private sealed class UnexpectedAdjudicator : IFacetAdjudicator
    {
        public Task<FacetAdjudicationBatch> AdjudicateAsync(string answer, IReadOnlyList<ReferenceFacet> facets,
            CancellationToken cancellationToken) => throw new InvalidOperationException("填空题判分不得调用 NLI 评审。");
    }
}
