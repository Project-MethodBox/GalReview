using System.Globalization;
using System.Text;
using KnowledgeService.Application.Mastery;
using KnowledgeService.Domain.Mastery;
using KnowledgeService.Tests.Fixtures;

namespace KnowledgeService.Tests.Mastery;

public sealed class FsrsSchedulerTests
{
    private const double StabilityTolerance = 1e-6;
    private const double DifficultyTolerance = 1e-6;
    private const double IntervalTolerance = 0.01;

    private static readonly DateTimeOffset Epoch =
        DateTimeOffset.Parse(
            "2026-01-05T08:00:00Z",
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind);

    [Fact]
    public void Parity_sweep_matches_the_python_reference_for_all_forty_cases()
    {
        var rows = new StringBuilder();
        rows.AppendLine(
            "| card | rating | step | reference S | C# S | reference D | C# D | reference interval (d) | C# interval (d) | delta (d) |");
        rows.AppendLine(
            "| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");

        Assert.Equal(40, FsrsParityFixtures.All.Length);

        foreach (var parity in FsrsParityFixtures.All)
        {
            var rating = RatingFrom(parity.Rating);
            var card = new FsrsCard(
                parity.Stability,
                parity.Difficulty,
                StateFrom(parity.State),
                Parse(parity.Due),
                parity.LastReview is null ? null : Parse(parity.LastReview),
                parity.Repetitions,
                parity.Lapses);

            var stepIndex = 0;
            foreach (var step in parity.Steps)
            {
                stepIndex += 1;
                var now = Parse(step.ReviewedAt);
                var (updated, log) = FsrsScheduler.Review(
                    card,
                    rating,
                    now,
                    FsrsParityFixtures.DesiredRetention);

                Assert.True(
                    Math.Abs(log.Stability - step.Stability) <= StabilityTolerance,
                    $"{parity.Card}/{parity.Rating} step {stepIndex}: " +
                    $"stability {log.Stability} vs reference {step.Stability}");
                Assert.True(
                    Math.Abs(log.Difficulty - step.Difficulty) <= DifficultyTolerance,
                    $"{parity.Card}/{parity.Rating} step {stepIndex}: " +
                    $"difficulty {log.Difficulty} vs reference {step.Difficulty}");
                Assert.True(
                    Math.Abs(log.IntervalDays - step.IntervalDays) <= IntervalTolerance,
                    $"{parity.Card}/{parity.Rating} step {stepIndex}: " +
                    $"interval {log.IntervalDays} vs reference {step.IntervalDays}");
                Assert.Equal(step.State, log.State.ToString());
                Assert.True(
                    Math.Abs(log.ElapsedDays - step.ElapsedDays) <= StabilityTolerance,
                    $"{parity.Card}/{parity.Rating} step {stepIndex}: elapsed mismatch");
                Assert.True(
                    Math.Abs(log.Retrievability - step.Retrievability) <= StabilityTolerance,
                    $"{parity.Card}/{parity.Rating} step {stepIndex}: retrievability mismatch");

                rows.AppendLine(
                    $"| {parity.Card} | {parity.Rating} | {stepIndex} | " +
                    $"{step.Stability.ToString("0.######", CultureInfo.InvariantCulture)} | " +
                    $"{log.Stability.ToString("0.######", CultureInfo.InvariantCulture)} | " +
                    $"{step.Difficulty.ToString("0.######", CultureInfo.InvariantCulture)} | " +
                    $"{log.Difficulty.ToString("0.######", CultureInfo.InvariantCulture)} | " +
                    $"{step.IntervalDays.ToString("0.######", CultureInfo.InvariantCulture)} | " +
                    $"{log.IntervalDays.ToString("0.######", CultureInfo.InvariantCulture)} | " +
                    $"{Math.Abs(log.IntervalDays - step.IntervalDays).ToString("0.######", CultureInfo.InvariantCulture)} |");

                card = updated;
            }
        }

        var table = rows.ToString();
        Console.WriteLine(table);
        var artifact = Path.Combine(
            Path.GetTempPath(),
            "galreview-fsrs-parity.md");
        File.WriteAllText(artifact, table, Encoding.UTF8);
    }

    [Fact]
    public void Migration_matches_the_frozen_golden_values()
    {
        Assert.Equal(10, FsrsParityFixtures.Migrations.Length);

        foreach (var golden in FsrsParityFixtures.Migrations)
        {
            var migrated = FsrsScheduler.MigrateFromSm2(
                golden.IntervalDays,
                golden.EasinessFactor,
                golden.Repetitions,
                golden.Lapses,
                Epoch,
                Epoch.AddDays(-golden.IntervalDays));

            Assert.True(
                Math.Abs(migrated.Stability - golden.ExpectedStability) <= StabilityTolerance,
                $"stability {migrated.Stability} vs reference {golden.ExpectedStability}");
            Assert.True(
                Math.Abs(migrated.Difficulty - golden.ExpectedDifficulty) <= DifficultyTolerance,
                $"difficulty {migrated.Difficulty} vs reference {golden.ExpectedDifficulty}");
            Assert.Equal(golden.ExpectedState, migrated.State.ToString());
            Assert.Equal(golden.Repetitions, migrated.Repetitions);
            Assert.Equal(golden.Lapses, migrated.Lapses);
        }
    }

    [Fact]
    public void Desired_retention_at_the_lower_bound_extends_the_interval()
    {
        var card = MatureCard(30, 5);

        // 目标保留率越低，间隔越长：保留率低就少复习。
        var low = FsrsScheduler.Interval(card, FsrsRating.Good, 0.8);
        var high = FsrsScheduler.Interval(card, FsrsRating.Good, 0.97);

        Assert.True(low > high);
        Assert.Equal(0.8, FsrsScheduler.ClampRetention(0.8));
    }

    [Fact]
    public void Desired_retention_at_the_upper_bound_shortens_the_interval()
    {
        var card = MatureCard(30, 5);

        // 目标保留率越高，间隔越短：保留率高就多复习。
        var interval = FsrsScheduler.Interval(card, FsrsRating.Good, 0.97);
        var relaxed = FsrsScheduler.Interval(card, FsrsRating.Good, 0.8);

        Assert.True(interval < relaxed);
        Assert.True(interval > 0);
    }

    [Fact]
    public void Desired_retention_out_of_range_is_clamped_to_the_bounds()
    {
        Assert.Equal(0.8, FsrsScheduler.ClampRetention(0.1));
        Assert.Equal(0.97, FsrsScheduler.ClampRetention(1.5));

        var card = MatureCard(30, 5);
        Assert.Equal(
            FsrsScheduler.Interval(card, FsrsRating.Good, 0.8),
            FsrsScheduler.Interval(card, FsrsRating.Good, 0.2),
            6);
    }

    [Fact]
    public void Review_before_the_last_review_clamps_elapsed_to_zero()
    {
        var card = MatureCard(30, 5);

        var (updated, log) = FsrsScheduler.Review(
            card,
            FsrsRating.Good,
            card.LastReview!.Value.AddDays(-3),
            0.9);

        Assert.Equal(0, log.ElapsedDays);
        Assert.True(log.IntervalDays > 0);
        Assert.True(updated.Due > updated.LastReview!.Value);
    }

    [Fact]
    public void New_card_enters_learning_state_after_a_good_answer()
    {
        var card = FsrsCard.New(Epoch);

        var (updated, log) = FsrsScheduler.Review(card, FsrsRating.Good, Epoch, 0.9);

        Assert.Equal(FsrsCardState.Learning, updated.State);
        Assert.Equal(1, updated.Repetitions);
        Assert.Equal(0, updated.Lapses);
        Assert.Equal(1, log.IntervalDays);
    }

    [Fact]
    public void Again_moves_a_review_card_into_relearning()
    {
        var card = MatureCard(30, 5);

        var (updated, log) = FsrsScheduler.Review(card, FsrsRating.Again, Epoch, 0.9);

        Assert.Equal(FsrsCardState.Relearning, updated.State);
        Assert.Equal(5, updated.Repetitions);
        Assert.Equal(4, updated.Lapses);
        Assert.Equal(10.0 / 1440.0, log.IntervalDays, 9);
    }

    [Fact]
    public void Hard_answer_penalises_stability_more_than_good()
    {
        var card = MatureCard(30, 5);

        var (_, good) = FsrsScheduler.Review(card, FsrsRating.Good, Epoch, 0.9);
        var (_, hard) = FsrsScheduler.Review(card, FsrsRating.Hard, Epoch, 0.9);

        Assert.True(hard.Stability < good.Stability);
    }

    [Fact]
    public void Easy_answer_bonuses_stability_more_than_good()
    {
        var card = MatureCard(30, 5);

        var (_, good) = FsrsScheduler.Review(card, FsrsRating.Good, Epoch, 0.9);
        var (_, easy) = FsrsScheduler.Review(card, FsrsRating.Easy, Epoch, 0.9);

        Assert.True(easy.Stability > good.Stability);
    }

    [Fact]
    public void Retrievability_decreases_monotonically_with_elapsed_time()
    {
        var card = MatureCard(30, 5);

        var previous = double.MaxValue;
        for (var day = 0; day <= 30; day++)
        {
            var current = FsrsScheduler.Retrievability(
                card,
                card.LastReview!.Value.AddDays(day));
            Assert.True(current <= previous);
            previous = current;
        }

        Assert.True(previous < 1);
        Assert.True(previous > 0.5);
    }

    [Fact]
    public void Interval_is_clamped_to_the_maximum_interval_days()
    {
        var card = new FsrsCard(
            100000,
            1,
            FsrsCardState.Review,
            Epoch.AddDays(100000),
            Epoch.AddDays(-30),
            50,
            0);

        var interval = FsrsScheduler.Interval(card, FsrsRating.Good, 0.97);

        Assert.Equal(FsrsScheduler.MaximumIntervalDays, interval, 6);
    }

    [Fact]
    public void Short_term_learning_step_keeps_the_learning_state()
    {
        var card = new FsrsCard(
            1,
            5,
            FsrsCardState.Learning,
            Epoch,
            Epoch.AddHours(-2),
            1,
            0);

        var (updated, log) = FsrsScheduler.Review(card, FsrsRating.Good, Epoch, 0.9);

        Assert.Equal(FsrsCardState.Learning, updated.State);
        Assert.Equal(1, log.IntervalDays);
    }

    [Fact]
    public void Relearning_card_returns_to_review_after_a_long_enough_gap()
    {
        var card = new FsrsCard(
            0.5,
            8,
            FsrsCardState.Relearning,
            Epoch,
            Epoch.AddDays(-2),
            3,
            2);

        var (updated, _) = FsrsScheduler.Review(card, FsrsRating.Good, Epoch, 0.9);

        Assert.Equal(FsrsCardState.Review, updated.State);
        Assert.Equal(4, updated.Repetitions);
    }

    [Fact]
    public void Relearning_again_increments_lapses()
    {
        var card = new FsrsCard(
            0.5,
            8,
            FsrsCardState.Relearning,
            Epoch,
            Epoch.AddDays(-2),
            3,
            2);

        var (updated, _) = FsrsScheduler.Review(card, FsrsRating.Again, Epoch, 0.9);

        Assert.Equal(3, updated.Lapses);
        Assert.Equal(FsrsCardState.Relearning, updated.State);
    }

    [Fact]
    public void Difficulty_rises_after_again_and_falls_after_easy()
    {
        var card = MatureCard(30, 5);

        var (_, again) = FsrsScheduler.Review(card, FsrsRating.Again, Epoch, 0.9);
        var (_, good) = FsrsScheduler.Review(card, FsrsRating.Good, Epoch, 0.9);
        var (_, easy) = FsrsScheduler.Review(card, FsrsRating.Easy, Epoch, 0.9);

        Assert.True(again.Difficulty > card.Difficulty);
        Assert.True(good.Difficulty < card.Difficulty);
        Assert.True(easy.Difficulty < good.Difficulty);
    }

    [Fact]
    public void Migrated_sm2_card_without_repetitions_stays_in_learning()
    {
        var migrated = FsrsScheduler.MigrateFromSm2(
            0,
            2.5,
            0,
            0,
            Epoch,
            null);

        Assert.Equal(FsrsCardState.Learning, migrated.State);
        Assert.Equal(0.1, migrated.Stability, 9);
        Assert.Equal(3.0, migrated.Difficulty, 9);
    }

    [Fact]
    public void Migrated_sm2_card_with_repetitions_enters_review()
    {
        var migrated = FsrsScheduler.MigrateFromSm2(
            6,
            2.5,
            2,
            0,
            Epoch,
            Epoch.AddDays(-6));

        Assert.Equal(FsrsCardState.Review, migrated.State);
        Assert.Equal(6, migrated.Stability, 9);
    }

    [Fact]
    public void Migration_keeps_lapses_and_the_stability_floor()
    {
        var migrated = FsrsScheduler.MigrateFromSm2(
            0,
            1.3,
            3,
            5,
            Epoch,
            Epoch);

        Assert.Equal(5, migrated.Lapses);
        Assert.Equal(0.1, migrated.Stability, 9);
        Assert.Equal(4.2, migrated.Difficulty, 9);
    }

    [Fact]
    public void Review_log_reports_the_same_state_and_interval_as_the_card()
    {
        var card = MatureCard(30, 5);

        var (updated, log) = FsrsScheduler.Review(card, FsrsRating.Good, Epoch, 0.9);

        Assert.Equal(updated.State, log.State);
        Assert.Equal(updated.Stability, log.Stability, 9);
        Assert.Equal(updated.Difficulty, log.Difficulty, 9);
        Assert.Equal(updated.Due, log.Due);
        Assert.Equal("FSRS:Good", log.Reason);
        Assert.Equal(ReviewLogKinds.Review, log.Kind);
        Assert.False(log.Migrated);
        Assert.False(log.ScheduledAdjust);
    }

    [Fact]
    public void Rating_mapper_answers_again_for_a_wrong_answer()
    {
        Assert.Equal(
            FsrsRating.Again,
            FsrsRatingMapper.Map(false, 0, false, 12));
    }

    [Fact]
    public void Rating_mapper_downgrades_a_hinted_answer_to_hard()
    {
        Assert.Equal(
            FsrsRating.Hard,
            FsrsRatingMapper.Map(true, 3, true, 12));
    }

    [Fact]
    public void Rating_mapper_downgrades_a_partially_correct_answer_to_hard()
    {
        Assert.Equal(
            FsrsRating.Hard,
            FsrsRatingMapper.Map(true, 4, false, 12));
    }

    [Fact]
    public void Rating_mapper_returns_good_for_a_fully_correct_answer()
    {
        Assert.Equal(
            FsrsRating.Good,
            FsrsRatingMapper.Map(true, 5, false, 120));
    }

    [Fact]
    public void Rating_mapper_never_selects_easy_without_a_configured_threshold()
    {
        Assert.Equal(
            FsrsRating.Good,
            FsrsRatingMapper.Map(true, 5, false, 3));
    }

    [Fact]
    public void Rating_mapper_selects_easy_when_the_fast_threshold_is_configured()
    {
        Assert.Equal(
            FsrsRating.Easy,
            FsrsRatingMapper.Map(true, 5, false, 3, 10));
        Assert.Equal(
            FsrsRating.Good,
            FsrsRatingMapper.Map(true, 5, false, 30, 10));
    }

    private static FsrsCard MatureCard(double stability, double difficulty) =>
        new(
            stability,
            difficulty,
            FsrsCardState.Review,
            Epoch,
            Epoch.AddDays(-30),
            5,
            3);

    private static FsrsRating RatingFrom(string name) =>
        name switch
        {
            "Again" => FsrsRating.Again,
            "Hard" => FsrsRating.Hard,
            "Good" => FsrsRating.Good,
            "Easy" => FsrsRating.Easy,
            _ => throw new InvalidOperationException($"未知评分：{name}")
        };

    private static FsrsCardState StateFrom(string name) =>
        name switch
        {
            "Learning" => FsrsCardState.Learning,
            "Review" => FsrsCardState.Review,
            "Relearning" => FsrsCardState.Relearning,
            _ => throw new InvalidOperationException($"未知状态：{name}")
        };

    private static DateTimeOffset Parse(string value) =>
        DateTimeOffset.Parse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind);
}
