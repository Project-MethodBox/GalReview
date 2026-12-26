using KnowledgeService.Application.Exceptions;
using KnowledgeService.Domain.Graphs;
using KnowledgeService.Domain.Mastery;
using KnowledgeService.Domain.Reviews;

namespace KnowledgeService.Application.Mastery;

/// <summary>
/// 掌握度更新入口。
/// 调度器由研习册级设置决定：sm2 走既有 SM-2 逻辑（行为与今天完全一致），
/// fsrs 走 FSRS 调度器；两种路径都遵守同一条防刷规则：
/// 同一知识点同一本地日只有首答计入掌握度，其余记为 extra。
/// </summary>
public sealed class MasteryEvidenceUpdater
{
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(5);

    public MasteryUpdateBatch Calculate(
        ReviewPlanGraph plan,
        KnowledgeGraph graph,
        IReadOnlyDictionary<Guid, MasteryState> existing,
        ReviewResultSubmission submission,
        DateTimeOffset now,
        ReviewSchedulerSettings? scheduler = null,
        IReadOnlyList<FsrsReviewLog>? dayLogs = null)
    {
        Validate(plan, graph, submission, existing, now);
        var allowed = plan.Purpose == ReviewPlanPurpose.Assessment
            ? plan.Nodes
                .Where(node => node.IsQuestionTarget)
                .Select(node => node.PointId)
                .ToHashSet()
            : plan.Nodes.Select(node => node.PointId).ToHashSet();
        if (submission.Answers.Any(answer => !allowed.Contains(answer.KnowledgePointId)))
        {
            throw new KnowledgeServiceException(
                422,
                "ANSWER_POINT_NOT_IN_PLAN",
                "结果包含不属于该计划可作答范围的知识点。");
        }

        var useFsrs = scheduler?.UsesFsrs == true;
        var countedToday = CountedPointIds(dayLogs, submission.CompletedAt);
        var states = new Dictionary<Guid, MasteryState>();
        var changes = new List<AppliedMasteryChange>();
        var reviewLogs = new List<FsrsReviewLog>();
        var ignored = 0;

        foreach (var answer in submission.Answers)
        {
            var current = existing.GetValueOrDefault(answer.KnowledgePointId) ??
                          MasteryState.Initial(
                              plan.OwnerUserId,
                              answer.KnowledgePointId,
                              graph.CreatedAt);

            if (IsExtra(answer, countedToday))
            {
                // 首答防刷（doc §8.3）与练习型作答（doc §7.6）：
                // 只记录，不动稳定性 / 难度 / reps / lapses。
                ignored++;
                reviewLogs.Add(
                    BuildExtraLog(
                        current,
                        answer,
                        submission,
                        scheduler));
                continue;
            }

            if (useFsrs)
            {
                var (updated, logs) = ApplyFsrs(
                    current,
                    answer,
                    submission,
                    scheduler!);
                states[answer.KnowledgePointId] = updated;
                reviewLogs.AddRange(logs);
                changes.Add(new AppliedMasteryChange(
                    answer.KnowledgePointId,
                    current.Score,
                    updated.Score,
                    true,
                    updated.Reason));
                continue;
            }

            var sm2 = Sm2Scheduler.Apply(
                current,
                answer.Quality,
                answer.Correct,
                answer.UsedHint,
                submission.CompletedAt,
                plan.Purpose.ToString().ToUpperInvariant());
            states[answer.KnowledgePointId] = sm2;
            changes.Add(new AppliedMasteryChange(
                answer.KnowledgePointId,
                current.Score,
                sm2.Score,
                true,
                sm2.Reason));
            reviewLogs.Add(BuildSm2Log(current, sm2, answer, submission, scheduler));
        }

        // 日志标识与写入时间在这里补齐：
        // reviewLogId 必须唯一，否则 Neo4j 的 MERGE 会把多条日志并成一条；
        // createdAt 用作答完成时间，日历与连续天数才能按作答日归集。
        var preparedLogs = reviewLogs
            .Select(log => log with
            {
                ReviewLogId = string.IsNullOrEmpty(log.ReviewLogId)
                    ? Guid.NewGuid().ToString("N")
                    : log.ReviewLogId,
                CreatedAt = log.CreatedAt ?? submission.CompletedAt,
                PlanPurpose = log.PlanPurpose ?? plan.Purpose.ToString()
            })
            .ToArray();

        return new MasteryUpdateBatch(
            states.Values.ToArray(),
            changes,
            preparedLogs,
            ignored);
    }

    private static (MasteryState Updated, IReadOnlyList<FsrsReviewLog> Logs) ApplyFsrs(
        MasteryState current,
        ReviewAnswer answer,
        ReviewResultSubmission submission,
        ReviewSchedulerSettings scheduler)
    {
        var logs = new List<FsrsReviewLog>();
        var card = ToFsrsCard(current);
        var migrated = false;
        if (card is null)
        {
            if (HasSm2History(current))
            {
                // 老卡首次走 FSRS：先迁移一次，并单独记一条 rating=null 的迁移日志。
                card = FsrsScheduler.MigrateFromSm2(
                    current.IntervalDays,
                    current.EasinessFactor,
                    current.Repetitions,
                    current.Lapses,
                    current.NextReviewAt,
                    current.LastReviewedAt);
                migrated = true;
                logs.Add(new FsrsReviewLog(
                    null,
                    card.Stability,
                    card.Difficulty,
                    card.State,
                    card.Due,
                    card.LastReview,
                    ElapsedDays(card.LastReview, submission.CompletedAt),
                    FsrsScheduler.Retrievability(card, submission.CompletedAt),
                    IntervalDays(card.Due, card.LastReview),
                    scheduler.DesiredRetention,
                    true,
                    false,
                    "FSRS:MIGRATED",
                    ReviewLogKinds.Review));
            }
            else
            {
                card = FsrsCard.New(submission.CompletedAt);
            }
        }

        var rating = FsrsRatingMapper.Map(
            answer.Correct,
            answer.Quality,
            answer.UsedHint,
            answer.DurationSeconds,
            scheduler.FastAnswerSeconds);
        var (updatedCard, log) = FsrsScheduler.Review(
            card,
            rating,
            submission.CompletedAt,
            scheduler.DesiredRetention);
        // 落库口径：Due 记被这次复习消掉的原定到期日，
        // 新到期日由掌握度关系的 nextReviewAt 承担。
        logs.Add(log with { Due = card.Due });

        var updated = current with
        {
            Score = Math.Round(answer.Quality / 5d * 100, 2),
            IntervalDays = (int)Math.Clamp(
                Math.Round((updatedCard.Due - submission.CompletedAt).TotalDays),
                0,
                3650),
            Repetitions = updatedCard.Repetitions,
            Lapses = updatedCard.Lapses,
            NextReviewAt = updatedCard.Due,
            LastReviewedAt = submission.CompletedAt,
            Reason = log.Reason,
            Version = current.Version + 1,
            FsrsStability = updatedCard.Stability,
            FsrsDifficulty = updatedCard.Difficulty,
            FsrsState = updatedCard.State.ToString(),
            MigratedFromSm2 = current.MigratedFromSm2 ?? migrated,
            Scheduler = ReviewSchedulerSettings.SchedulerFsrs
        };
        return (updated, logs);
    }

    private static FsrsCard? ToFsrsCard(MasteryState current)
    {
        if (current.FsrsStability is null || current.FsrsState is null)
        {
            return null;
        }

        return new FsrsCard(
            current.FsrsStability.Value,
            current.FsrsDifficulty ?? 0,
            ParseState(current.FsrsState),
            current.NextReviewAt,
            current.LastReviewedAt,
            current.Repetitions,
            current.Lapses);
    }

    private static bool HasSm2History(MasteryState current) =>
        current.LastReviewedAt is not null ||
        current.Repetitions > 0 ||
        current.IntervalDays > 0;

    private static FsrsReviewLog BuildExtraLog(
        MasteryState current,
        ReviewAnswer answer,
        ReviewResultSubmission submission,
        ReviewSchedulerSettings? scheduler)
    {
        var rating = scheduler is null
            ? null
            : (int?)FsrsRatingMapper.Map(
                answer.Correct,
                answer.Quality,
                answer.UsedHint,
                answer.DurationSeconds,
                scheduler.FastAnswerSeconds);
        var card = ToFsrsCard(current);
        return new FsrsReviewLog(
            rating,
            current.FsrsStability ?? 0,
            current.FsrsDifficulty ?? 0,
            card?.State ?? FsrsCardState.Review,
            current.NextReviewAt,
            current.LastReviewedAt,
            ElapsedDays(current.LastReviewedAt, submission.CompletedAt),
            card is null ? 0 : FsrsScheduler.Retrievability(card, submission.CompletedAt),
            current.IntervalDays,
            scheduler?.DesiredRetention ?? ReviewSchedulerSettings.DefaultDesiredRetention,
            false,
            false,
            "FSRS:EXTRA",
            ReviewLogKinds.Extra);
    }

    private static FsrsReviewLog BuildSm2Log(
        MasteryState current,
        MasteryState updated,
        ReviewAnswer answer,
        ReviewResultSubmission submission,
        ReviewSchedulerSettings? scheduler)
    {
        var card = ToFsrsCard(updated);
        return new FsrsReviewLog(
            null,
            updated.FsrsStability ?? 0,
            updated.FsrsDifficulty ?? 0,
            card?.State ?? FsrsCardState.Review,
            current.NextReviewAt,
            updated.LastReviewedAt,
            ElapsedDays(current.LastReviewedAt, submission.CompletedAt),
            card is null ? 0 : FsrsScheduler.Retrievability(card, submission.CompletedAt),
            updated.IntervalDays,
            scheduler?.DesiredRetention ?? ReviewSchedulerSettings.DefaultDesiredRetention,
            false,
            false,
            "SM2:" + answer.Quality.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ReviewLogKinds.Review);
    }

    /// <summary>
    /// 当日已经计入过掌握度的知识点。同一天里的后续作答都算 extra。
    /// </summary>
    private static HashSet<Guid> CountedPointIds(
        IReadOnlyList<FsrsReviewLog>? dayLogs,
        DateTimeOffset completedAt)
    {
        var counted = new HashSet<Guid>();
        if (dayLogs is null)
        {
            return counted;
        }

        var day = ReviewDay.From(completedAt);
        foreach (var log in dayLogs)
        {
            if (log.PointId == Guid.Empty ||
                !string.Equals(
                    log.Kind,
                    ReviewLogKinds.Review,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var instant = log.LastReview ?? log.CreatedAt;
            if (instant is null)
            {
                continue;
            }

            if (ReviewDay.From(instant.Value) == day)
            {
                counted.Add(log.PointId);
            }
        }

        return counted;
    }

    private static bool IsExtra(
        ReviewAnswer answer,
        HashSet<Guid> countedToday) =>
        string.Equals(
            answer.Kind,
            ReviewLogKinds.Extra,
            StringComparison.OrdinalIgnoreCase) ||
        countedToday.Contains(answer.KnowledgePointId);

    private static double ElapsedDays(
        DateTimeOffset? lastReview,
        DateTimeOffset now) =>
        lastReview is null ? 0 : Math.Max(0, (now - lastReview.Value).TotalDays);

    private static double IntervalDays(
        DateTimeOffset due,
        DateTimeOffset? lastReview) =>
        lastReview is null ? 0 : Math.Max(0, (due - lastReview.Value).TotalDays);

    private static FsrsCardState ParseState(string state) =>
        Enum.TryParse<FsrsCardState>(state, true, out var parsed)
            ? parsed
            : FsrsCardState.Review;

    private static void Validate(
        ReviewPlanGraph plan,
        KnowledgeGraph graph,
        ReviewResultSubmission submission,
        IReadOnlyDictionary<Guid, MasteryState> existing,
        DateTimeOffset now)
    {
        if (submission.SubmissionId == Guid.Empty ||
            submission.IdempotencyKey == Guid.Empty ||
            submission.UserId != plan.OwnerUserId ||
            submission.ReviewPlanId != Guid.Empty &&
            submission.ReviewPlanId != plan.ReviewPlanId)
        {
            throw new KnowledgeServiceException(
                422,
                "REVIEW_EVIDENCE_IDENTITY_INVALID",
                "resultId、idempotencyKey 或 userId 无效。");
        }

        if (!string.Equals(
                submission.SnapshotVersion,
                plan.SnapshotVersion,
                StringComparison.Ordinal))
        {
            throw new KnowledgeServiceException(
                409,
                "SNAPSHOT_VERSION_CONFLICT",
                "提交结果使用的图谱快照与计划不一致。");
        }

        if (plan.Status != ReviewPlanStatus.Open)
        {
            throw new KnowledgeServiceException(
                409,
                "REVIEW_PLAN_NOT_OPEN",
                "复习计划已结束或过期。");
        }

        if (submission.CompletedAt < plan.CreatedAt - AllowedClockSkew ||
            submission.CompletedAt > plan.ExpiresAt ||
            submission.CompletedAt > now + AllowedClockSkew)
        {
            throw new KnowledgeServiceException(
                422,
                "REVIEW_COMPLETION_TIME_INVALID",
                "completedAt 不在计划有效期内或超出允许的时钟偏差。");
        }

        if (plan.GraphId != graph.GraphId || plan.GraphVersion != graph.Version)
        {
            throw new KnowledgeServiceException(
                409,
                "GRAPH_VERSION_CONFLICT",
                "复习计划绑定的图谱版本不一致。");
        }

        if (submission.Answers.Count is < 1 or > 100 ||
            submission.Answers.Select(answer => answer.AttemptId).Distinct().Count() !=
            submission.Answers.Count ||
            submission.Answers.Select(answer => answer.KnowledgePointId).Distinct().Count() !=
            submission.Answers.Count)
        {
            throw new KnowledgeServiceException(
                400,
                "ANSWER_RESULTS_INVALID",
                "答题结果为空、重复或超过数量限制。");
        }

        if (submission.Answers.Any(answer =>
                answer.UsedHint && answer.Quality > 3))
        {
            throw new KnowledgeServiceException(
                422,
                "REVIEW_EVIDENCE_INVALID",
                "使用提示的答案 quality 不得高于 3。");
        }

        if (submission.Answers.Any(answer =>
                answer.Kind is not null &&
                !string.Equals(
                    answer.Kind,
                    ReviewLogKinds.Review,
                    StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(
                    answer.Kind,
                    ReviewLogKinds.Extra,
                    StringComparison.OrdinalIgnoreCase)))
        {
            throw new KnowledgeServiceException(
                422,
                "REVIEW_EVIDENCE_INVALID",
                "kind 只接受 review 或 extra。");
        }

        if (submission.Answers.Any(answer =>
                answer.Quality is < 0 or > 5 ||
                answer.DurationSeconds is < 0 or > 86_400 ||
                string.IsNullOrWhiteSpace(answer.AttemptId) ||
                (answer.Correct && answer.Quality < 3) ||
                (!answer.Correct && answer.Quality >= 3)))
        {
            throw new KnowledgeServiceException(
                422,
                "ANSWER_EVIDENCE_INCONSISTENT",
                "quality、correct、耗时或 attemptId 不一致。");
        }

        var stalePoint = submission.Answers
            .Select(answer => existing.GetValueOrDefault(
                answer.KnowledgePointId))
            .FirstOrDefault(state =>
                state?.LastReviewedAt > submission.CompletedAt);
        if (stalePoint is not null)
        {
            throw new KnowledgeServiceException(
                409,
                "STALE_REVIEW_EVIDENCE",
                "该结果早于知识点现有的直接复习记录，不能倒序覆盖掌握度。");
        }
    }
}
