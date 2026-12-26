using PracticeService.Domain.Evaluation;

namespace PracticeService.Tests.Domain;

public sealed class EvaluationReportingTests
{
    [Fact]
    public void Hallucination_map_groups_by_subject_and_question_kind()
    {
        var observations = new[]
        {
            new JudgeObservation("生物", "简答", Grounded: true, Abstained: false, Unsupported: false),
            new JudgeObservation("生物", "简答", Grounded: false, Abstained: true, Unsupported: false),
            new JudgeObservation("生物", "简答", Grounded: false, Abstained: false, Unsupported: true),
            new JudgeObservation("生物", "单选", Grounded: true, Abstained: false, Unsupported: false),
        };

        var cells = HallucinationMap.Build(observations);

        Assert.Equal(2, cells.Count);
        var essay = cells.First(cell => cell.QuestionKind == "简答");
        Assert.Equal(3, essay.SampleCount);
        Assert.Equal(1d / 3, essay.UnsupportedRate, 10);
        Assert.Equal(1d / 3, essay.AbstentionRate, 10);
        Assert.Equal(1d / 3, essay.GroundedRate, 10);
    }

    [Fact]
    public void Hallucination_map_overall_rate_covers_every_observation()
    {
        var observations = new[]
        {
            new JudgeObservation("生物", "简答", Grounded: true, Abstained: false, Unsupported: false),
            new JudgeObservation("生物", "简答", Grounded: false, Abstained: false, Unsupported: true),
        };

        var (unsupported, abstained) = HallucinationMap.Overall(observations);

        Assert.Equal(0.5, unsupported, 10);
        Assert.Equal(0, abstained, 10);
    }

    [Fact]
    public void Agreement_report_lists_disagreements_for_manual_review()
    {
        var first = new[] { "correct", "correct", "wrong", "partial" };
        var second = new[] { "correct", "wrong", "wrong", "correct" };

        var report = ReviewAgreement.Build(first, second);

        Assert.Equal(4, report.SampleCount);
        Assert.Equal(0.5, report.AgreementRate, 10);
        Assert.True(report.HasDisagreement);
        Assert.Equal(2, report.Disagreements.Count);
        Assert.Equal(1, report.Disagreements[0].Index);
    }

    [Fact]
    public void Agreement_report_caps_the_disagreement_list()
    {
        var first = Enumerable.Repeat("a", 10).ToArray();
        var second = Enumerable.Repeat("b", 10).ToArray();

        var report = ReviewAgreement.Build(first, second, disagreementLimit: 3);

        Assert.Equal(3, report.Disagreements.Count);
        Assert.Equal(10, report.SampleCount);
    }

    [Fact]
    public void Agreement_report_rejects_mismatched_lengths()
    {
        Assert.Throws<ArgumentException>(() =>
            ReviewAgreement.Build(new[] { "a" }, new[] { "a", "b" }));
    }
}
