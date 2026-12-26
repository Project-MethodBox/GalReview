using PracticeService.Domain.Evaluation;

namespace PracticeService.Tests.Domain;

public sealed class ScoringStatisticsTests
{
    [Fact]
    public void Cohens_kappa_is_one_when_two_reviewers_agree_completely()
    {
        var first = new[] { "correct", "correct", "wrong", "wrong" };
        var second = new[] { "correct", "correct", "wrong", "wrong" };

        Assert.Equal(1, ScoringStatistics.CohensKappa(first, second), 10);
    }

    [Fact]
    public void Cohens_kappa_is_zero_when_agreement_matches_chance()
    {
        var first = new[] { "correct", "correct", "wrong", "wrong" };
        var second = new[] { "correct", "wrong", "correct", "wrong" };

        Assert.Equal(0, ScoringStatistics.CohensKappa(first, second), 10);
    }

    [Fact]
    public void Cohens_kappa_returns_one_for_a_single_shared_category_instead_of_nan()
    {
        var first = new[] { "correct", "correct" };
        var second = new[] { "correct", "correct" };

        Assert.Equal(1, ScoringStatistics.CohensKappa(first, second), 10);
    }

    [Fact]
    public void Cohens_kappa_rejects_mismatched_sample_counts()
    {
        Assert.Throws<ArgumentException>(() =>
            ScoringStatistics.CohensKappa(new[] { "a" }, new[] { "a", "b" }));
    }

    [Fact]
    public void Bradley_terry_gives_the_winner_a_higher_win_probability()
    {
        var comparisons = new List<(string, string, bool)>
        {
            ("answer-a", "answer-b", true),
            ("answer-a", "answer-b", true),
            ("answer-a", "answer-b", true),
            ("answer-a", "answer-b", false),
        };

        var strengths = ScoringStatistics.BradleyTerryStrengths(comparisons);

        Assert.True(strengths["answer-a"] > strengths["answer-b"]);
        Assert.True(ScoringStatistics.WinProbability(strengths, "answer-a", "answer-b") > 0.5);
        Assert.True(ScoringStatistics.WinProbability(strengths, "answer-b", "answer-a") < 0.5);
    }

    [Fact]
    public void Bradley_terry_is_symmetric_for_evenly_matched_answers()
    {
        var comparisons = new List<(string, string, bool)>
        {
            ("answer-a", "answer-b", true),
            ("answer-b", "answer-a", true),
        };

        var strengths = ScoringStatistics.BradleyTerryStrengths(comparisons);

        Assert.Equal(0.5, ScoringStatistics.WinProbability(strengths, "answer-a", "answer-b"), 10);
    }

    [Fact]
    public void Bootstrap_interval_is_reproducible_for_the_same_seed()
    {
        var samples = Enumerable.Range(0, 40).Select(index => index % 5 == 0 ? 1 : 0).ToArray();
        double Metric(IReadOnlyList<int> values) => (double)values.Count(value => value == 1) / values.Count;

        var first = ScoringStatistics.BootstrapConfidenceInterval(samples, Metric, iterations: 200, seed: 42);
        var second = ScoringStatistics.BootstrapConfidenceInterval(samples, Metric, iterations: 200, seed: 42);

        Assert.Equal(first.Low, second.Low, 10);
        Assert.Equal(first.High, second.High, 10);
        Assert.True(first.Low <= Metric(samples) && Metric(samples) <= first.High);
    }

    [Fact]
    public void Classification_metrics_report_accuracy_macro_f1_and_confusion_counts()
    {
        var expected = new[] { "a", "a", "b", "b" };
        var actual = new[] { "a", "a", "b", "a" };

        var metrics = ScoringStatistics.Evaluate(expected, actual);

        Assert.Equal(0.75, metrics.Accuracy, 10);
        Assert.Equal(0.7333333333, metrics.MacroF1, 8);
        Assert.Equal(2, metrics.ConfusionCounts["a→a"]);
        Assert.Equal(1, metrics.ConfusionCounts["b→b"]);
        Assert.Equal(1, metrics.ConfusionCounts["b→a"]);
        Assert.Equal(0.8, metrics.PerClassF1["a"], 10);
    }

    [Fact]
    public void Classification_metrics_on_a_single_class_do_not_divide_by_zero()
    {
        var metrics = ScoringStatistics.Evaluate(new[] { "a", "a" }, new[] { "a", "a" });

        Assert.Equal(1, metrics.Accuracy, 10);
        Assert.Equal(1, metrics.MacroF1, 10);
    }
}
