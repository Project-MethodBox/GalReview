using KnowledgeService.Application.Mastery;
using KnowledgeService.Domain.Mastery;
using KnowledgeService.Domain.Reviews;

namespace KnowledgeService.Application.Scheduling;

/// <summary>
/// 评分按钮上的间隔预览（doc §14）。
/// FSRS 项目用 FSRS 调度器算，SM-2 项目沿用既有 SM-2 规则；
/// 只有出题节点需要预览，先修与上下文节点返回 null。
/// </summary>
internal static class PreviewIntervalCalculator
{
    public static PreviewIntervals? Compute(
        bool isQuestionTarget,
        MasteryState? mastery,
        DateTimeOffset now,
        ReviewSchedulerSettings? scheduler)
    {
        if (!isQuestionTarget)
        {
            return null;
        }

        if (scheduler?.UsesFsrs == true)
        {
            var card = ToFsrsCard(mastery, now);
            var retention = scheduler.DesiredRetention;
            return new PreviewIntervals(
                FsrsScheduler.Interval(card, FsrsRating.Again, now, retention),
                FsrsScheduler.Interval(card, FsrsRating.Hard, now, retention),
                FsrsScheduler.Interval(card, FsrsRating.Good, now, retention),
                FsrsScheduler.Interval(card, FsrsRating.Easy, now, retention));
        }

        // SM-2 没有四档语义：Hard 对应部分正确，Good 与 Easy 都按全对处理。
        var seed = mastery ?? MasteryState.Initial(Guid.Empty, Guid.Empty, now);
        var again = Sm2Scheduler.Apply(seed, 0, false, false, now, "PREVIEW");
        var hard = Sm2Scheduler.Apply(seed, 3, true, false, now, "PREVIEW");
        var good = Sm2Scheduler.Apply(seed, 5, true, false, now, "PREVIEW");
        return new PreviewIntervals(
            again.IntervalDays,
            hard.IntervalDays,
            good.IntervalDays,
            good.IntervalDays);
    }

    public static FsrsCard ToFsrsCard(
        MasteryState? mastery,
        DateTimeOffset now)
    {
        if (mastery is null)
        {
            return FsrsCard.New(now);
        }

        if (mastery.FsrsStability is not null &&
            mastery.FsrsState is not null)
        {
            return new FsrsCard(
                mastery.FsrsStability.Value,
                mastery.FsrsDifficulty ?? 0,
                ParseState(mastery.FsrsState),
                mastery.NextReviewAt,
                mastery.LastReviewedAt,
                mastery.Repetitions,
                mastery.Lapses);
        }

        // 老卡：按迁移口径折算出等价的 FSRS 卡，保证预览与实际调度一致。
        return FsrsScheduler.MigrateFromSm2(
            mastery.IntervalDays,
            mastery.EasinessFactor,
            mastery.Repetitions,
            mastery.Lapses,
            mastery.NextReviewAt,
            mastery.LastReviewedAt);
    }

    public static double Retrievability(
        MasteryState? mastery,
        DateTimeOffset now)
    {
        if (mastery is null)
        {
            return 0;
        }

        return FsrsScheduler.Retrievability(
            ToFsrsCard(mastery, now),
            now);
    }

    public static double Difficulty(MasteryState? mastery) =>
        mastery is null
            ? 0
            : mastery.FsrsDifficulty ??
              Math.Clamp(11.0 / 2.0 - mastery.EasinessFactor, 1.0, 10.0);

    private static FsrsCardState ParseState(string state) =>
        Enum.TryParse<FsrsCardState>(state, true, out var parsed)
            ? parsed
            : FsrsCardState.Review;
}
