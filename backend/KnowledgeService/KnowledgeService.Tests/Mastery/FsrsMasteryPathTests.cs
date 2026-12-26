using KnowledgeService.Application.Exceptions;
using KnowledgeService.Application.Mastery;
using KnowledgeService.Domain.Graphs;
using KnowledgeService.Domain.Mastery;
using KnowledgeService.Domain.Reviews;
using KnowledgeService.Tests.Fixtures;

namespace KnowledgeService.Tests.Mastery;

/// <summary>
/// FSRS 调度器接进掌握度更新路径后的行为：
/// 迁移、评分映射、首答防刷与 extra 作答。
/// </summary>
public sealed class FsrsMasteryPathTests
{
    private static readonly DateTimeOffset Now =
        DateTimeOffset.Parse("2026-07-29T00:00:00Z");

    [Fact]
    public void Fsrs_project_writes_stability_and_difficulty_instead_of_sm2_fields()
    {
        var (graph, plan, point) = SinglePointPlan();
        var submission = Submission(plan, point.PointId, Now);

        var batch = new MasteryEvidenceUpdater().Calculate(
            plan,
            graph,
            new Dictionary<Guid, MasteryState>(),
            submission,
            Now,
            FsrsSettings(),
            Array.Empty<FsrsReviewLog>());

        var state = Assert.Single(batch.States);
        Assert.NotNull(state.FsrsStability);
        Assert.NotNull(state.FsrsDifficulty);
        Assert.Equal("Learning", state.FsrsState);
        Assert.Equal("fsrs", state.Scheduler);
        Assert.Equal("FSRS:Good", state.Reason);
        var log = Assert.Single(batch.ReviewLogs!);
        Assert.Equal(ReviewLogKinds.Review, log.Kind);
        Assert.Equal(3, log.Rating);
        Assert.False(string.IsNullOrEmpty(log.ReviewLogId));
        Assert.Equal(Now, log.CreatedAt);
        Assert.Equal("Learning", log.PlanPurpose);
    }

    [Fact]
    public void Legacy_sm2_card_is_migrated_once_and_records_a_migration_log()
    {
        var (graph, plan, point) = SinglePointPlan();
        var legacy = new MasteryState(
            graph.OwnerUserId,
            point.PointId,
            80,
            2.5,
            6,
            2,
            0,
            Now.AddDays(6),
            Now.AddDays(-6),
            "TEST_LEGACY",
            1);
        var submission = Submission(plan, point.PointId, Now);

        var batch = new MasteryEvidenceUpdater().Calculate(
            plan,
            graph,
            new Dictionary<Guid, MasteryState> { [point.PointId] = legacy },
            submission,
            Now,
            FsrsSettings(),
            Array.Empty<FsrsReviewLog>());

        var migration = Assert.Single(
            batch.ReviewLogs!,
            log => log.Migrated);
        Assert.Null(migration.Rating);
        Assert.Equal(6, migration.Stability, 6);
        Assert.Equal(3, migration.Difficulty, 6);
        var state = Assert.Single(batch.States);
        Assert.True(state.MigratedFromSm2);
        Assert.Equal("Review", state.FsrsState);
    }

    [Fact]
    public void Extra_answer_leaves_stability_unchanged_but_is_still_recorded()
    {
        var (graph, plan, point) = SinglePointPlan();
        var existing = new MasteryState(
            graph.OwnerUserId,
            point.PointId,
            80,
            2.5,
            6,
            2,
            0,
            Now.AddDays(6),
            Now.AddDays(-6),
            "TEST_FSRS",
            1,
            FsrsStability: 12.5,
            FsrsDifficulty: 4.25,
            FsrsState: "Review",
            MigratedFromSm2: true,
            Scheduler: "fsrs");
        var submission = Submission(plan, point.PointId, Now, kind: "extra");

        var batch = new MasteryEvidenceUpdater().Calculate(
            plan,
            graph,
            new Dictionary<Guid, MasteryState> { [point.PointId] = existing },
            submission,
            Now,
            FsrsSettings(),
            Array.Empty<FsrsReviewLog>());

        Assert.Empty(batch.States);
        var log = Assert.Single(batch.ReviewLogs!);
        Assert.Equal(ReviewLogKinds.Extra, log.Kind);
        Assert.Equal(12.5, log.Stability, 9);
        Assert.Equal(4.25, log.Difficulty, 9);
        Assert.Equal(1, batch.IgnoredEvidenceCount);
        Assert.False(string.IsNullOrEmpty(log.ReviewLogId));
        Assert.Equal(Now, log.CreatedAt);
    }

    [Fact]
    public void Second_answer_in_the_same_local_day_is_recorded_as_extra()
    {
        var (graph, plan, point) = SinglePointPlan();
        var dayLog = new FsrsReviewLog(
            3,
            6,
            3,
            FsrsCardState.Review,
            Now.AddDays(3),
            Now,
            6,
            0.9,
            3,
            0.9,
            false,
            false,
            "FSRS:Good",
            ReviewLogKinds.Review,
            "day-log",
            graph.OwnerUserId,
            point.PointId,
            graph.GraphId);
        var submission = Submission(plan, point.PointId, Now);

        var batch = new MasteryEvidenceUpdater().Calculate(
            plan,
            graph,
            new Dictionary<Guid, MasteryState>(),
            submission,
            Now,
            FsrsSettings(),
            new[] { dayLog });

        Assert.Empty(batch.States);
        var log = Assert.Single(batch.ReviewLogs!);
        Assert.Equal(ReviewLogKinds.Extra, log.Kind);
        Assert.Equal(1, batch.IgnoredEvidenceCount);
    }

    [Fact]
    public void First_answer_of_the_local_day_updates_mastery_once()
    {
        var (graph, plan, point) = SinglePointPlan();
        var previousDay = new FsrsReviewLog(
            3,
            6,
            3,
            FsrsCardState.Review,
            Now.AddDays(-3),
            Now.AddDays(-1),
            6,
            0.9,
            3,
            0.9,
            false,
            false,
            "FSRS:Good",
            ReviewLogKinds.Review,
            "yesterday-log",
            graph.OwnerUserId,
            point.PointId,
            graph.GraphId);
        var submission = Submission(plan, point.PointId, Now);

        var batch = new MasteryEvidenceUpdater().Calculate(
            plan,
            graph,
            new Dictionary<Guid, MasteryState>(),
            submission,
            Now,
            FsrsSettings(),
            new[] { previousDay });

        Assert.Single(batch.States);
        var log = Assert.Single(batch.ReviewLogs!);
        Assert.Equal(ReviewLogKinds.Review, log.Kind);
        Assert.Equal(0, batch.IgnoredEvidenceCount);
    }

    [Fact]
    public void Extra_answer_outside_the_plan_is_still_rejected()
    {
        var (graph, plan, _) = SinglePointPlan();
        var submission = Submission(plan, Guid.NewGuid(), Now, kind: "extra");

        var exception = Assert.Throws<KnowledgeServiceException>(() =>
            new MasteryEvidenceUpdater().Calculate(
                plan,
                graph,
                new Dictionary<Guid, MasteryState>(),
                submission,
                Now,
                FsrsSettings(),
                Array.Empty<FsrsReviewLog>()));

        Assert.Equal("ANSWER_POINT_NOT_IN_PLAN", exception.Code);
    }

    [Fact]
    public void Sm2_project_keeps_the_existing_behaviour_without_fsrs_fields()
    {
        var (graph, plan, point) = SinglePointPlan();
        var submission = Submission(plan, point.PointId, Now);

        var batch = new MasteryEvidenceUpdater().Calculate(
            plan,
            graph,
            new Dictionary<Guid, MasteryState>(),
            submission,
            Now,
            null,
            Array.Empty<FsrsReviewLog>());

        var state = Assert.Single(batch.States);
        Assert.Null(state.FsrsStability);
        Assert.Null(state.FsrsState);
        Assert.Equal("DIRECT:LEARNING:quality=5", state.Reason);
        Assert.Equal(1, state.IntervalDays);
    }

    private static ReviewSchedulerSettings FsrsSettings() =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "fsrs",
            0.9,
            10,
            50,
            Now);

    private static ReviewResultSubmission Submission(
        ReviewPlanGraph plan,
        Guid pointId,
        DateTimeOffset completedAt,
        string? kind = null) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            plan.OwnerUserId,
            plan.SnapshotVersion,
            new[]
            {
                new ReviewAnswer(
                    pointId,
                    $"attempt-{Guid.NewGuid():N}",
                    true,
                    5,
                    10,
                    false,
                    Kind: kind)
            },
            completedAt);

    private static (
        KnowledgeGraph Graph,
        ReviewPlanGraph Plan,
        KnowledgePoint Point) SinglePointPlan()
    {
        var graph = GraphFixture.CreateHubGraph(Now);
        var point = graph.Points.Single(item => item.Title == "生态学");
        var plan = new ReviewPlanGraph(
            Guid.NewGuid(),
            graph.GraphId,
            graph.OwnerUserId,
            graph.Version,
            $"test:{graph.GraphId:N}:learning",
            ReviewPlanPurpose.Learning,
            ReviewPlanStatus.Open,
            new[] { point.ChapterId },
            new[]
            {
                new PlanNode(
                    point.PointId,
                    point.ChapterId,
                    point.Title,
                    point.Summary,
                    point.Tags,
                    0,
                    1,
                    true,
                    false,
                    0,
                    Array.Empty<Guid>(),
                    Array.Empty<Guid>(),
                    "TEST")
            },
            Array.Empty<PlanEdge>(),
            1,
            "test",
            Now.AddDays(-1),
            Now.AddDays(7));
        return (graph, plan, point);
    }
}
