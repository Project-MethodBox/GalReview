using KnowledgeService.API.Endpoints;
using KnowledgeService.Application.Exceptions;
using KnowledgeService.Application.Features.Scheduling;
using KnowledgeService.Application.Scheduling;
using KnowledgeService.Application.Time;
using KnowledgeService.Domain.Mastery;
using KnowledgeService.Tests.Fixtures;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace KnowledgeService.Tests.Scheduling;

/// <summary>
/// 研习册级调度设置、复习选择与四个新接口的校验路径。
/// </summary>
public sealed class ReviewSchedulerTests
{
    private static readonly DateTimeOffset Now =
        DateTimeOffset.Parse("2026-07-29T00:00:00Z");

    [Fact]
    public void Due_points_are_ordered_by_retrievability_ascending()
    {
        var settings = Settings();
        var candidates = new[]
        {
            Candidate(new Guid("00000000-0000-0000-0000-000000000001"), 0.9),
            Candidate(new Guid("00000000-0000-0000-0000-000000000002"), 0.4),
            Candidate(new Guid("00000000-0000-0000-0000-000000000003"), 0.7)
        };

        var selection = ReviewPlanSelection.Select(candidates, settings);

        Assert.Equal(
            new[]
            {
                new Guid("00000000-0000-0000-0000-000000000002"),
                new Guid("00000000-0000-0000-0000-000000000003"),
                new Guid("00000000-0000-0000-0000-000000000001")
            },
            selection.Due);
    }

    [Fact]
    public void Points_below_the_retention_margin_move_to_the_early_review_partition()
    {
        var settings = Settings();
        var candidates = new[]
        {
            Candidate(new Guid("00000000-0000-0000-0000-000000000001"), 0.85, false),
            Candidate(new Guid("00000000-0000-0000-0000-000000000002"), 0.5, false)
        };

        var selection = ReviewPlanSelection.Select(candidates, settings);

        Assert.Empty(selection.Due);
        Assert.Equal(
            new[] { new Guid("00000000-0000-0000-0000-000000000002") },
            selection.EarlyReview);
    }

    [Fact]
    public void Daily_review_budget_truncates_the_due_set_and_defers_the_rest()
    {
        var settings = Settings() with { DailyReview = 2 };
        var candidates = new[]
        {
            Candidate(new Guid("00000000-0000-0000-0000-000000000001"), 0.9),
            Candidate(new Guid("00000000-0000-0000-0000-000000000002"), 0.8),
            Candidate(new Guid("00000000-0000-0000-0000-000000000003"), 0.7)
        };

        var selection = ReviewPlanSelection.Select(candidates, settings);

        Assert.Equal(2, selection.Due.Count);
        Assert.Equal(
            new Guid("00000000-0000-0000-0000-000000000001"),
            selection.Deferred.Single());
    }

    [Fact]
    public void Daily_new_budget_limits_the_new_points()
    {
        var settings = Settings() with { DailyNew = 1 };
        var candidates = new[]
        {
            NewCandidate(new Guid("00000000-0000-0000-0000-000000000001")),
            NewCandidate(new Guid("00000000-0000-0000-0000-000000000002"))
        };

        var selection = ReviewPlanSelection.Select(candidates, settings);

        Assert.Single(selection.New);
        Assert.Single(selection.Deferred);
    }

    [Fact]
    public void Hardest_sort_puts_high_lapse_high_difficulty_points_first()
    {
        var settings = Settings();
        var candidates = new[]
        {
            new ReviewCandidate(
                new Guid("00000000-0000-0000-0000-000000000001"),
                false,
                true,
                0.9,
                2,
                1,
                0),
            new ReviewCandidate(
                new Guid("00000000-0000-0000-0000-000000000002"),
                false,
                true,
                0.8,
                9,
                5,
                0)
        };

        var selection = ReviewPlanSelection.Select(
            candidates,
            settings,
            ReviewPlanSelection.SortByHardest);

        Assert.Equal(
            new Guid("00000000-0000-0000-0000-000000000002"),
            selection.Due.First());
    }

    [Fact]
    public void Prerequisite_sort_puts_shallow_dependencies_first()
    {
        var settings = Settings();
        var candidates = new[]
        {
            new ReviewCandidate(
                new Guid("00000000-0000-0000-0000-000000000001"),
                false,
                true,
                0.2,
                5,
                0,
                4),
            new ReviewCandidate(
                new Guid("00000000-0000-0000-0000-000000000002"),
                false,
                true,
                0.9,
                5,
                0,
                1)
        };

        var selection = ReviewPlanSelection.Select(
            candidates,
            settings,
            ReviewPlanSelection.SortByPrerequisite);

        Assert.Equal(
            new Guid("00000000-0000-0000-0000-000000000002"),
            selection.Due.First());
    }

    [Fact]
    public void Unknown_sort_option_is_not_accepted()
    {
        Assert.False(ReviewPlanSelection.IsKnownSort("random"));
        Assert.True(ReviewPlanSelection.IsKnownSort(ReviewPlanSelection.SortByDue));
        Assert.True(ReviewPlanSelection.IsKnownSort(ReviewPlanSelection.SortByHardest));
        Assert.True(ReviewPlanSelection.IsKnownSort(ReviewPlanSelection.SortByPrerequisite));
    }

    [Fact]
    public void Scheduler_settings_reject_an_unknown_scheduler()
    {
        var exception = Assert.Throws<KnowledgeServiceException>(() =>
            ReviewSchedulerSettingsValidator.Validate(
                Settings(),
                "anki",
                null,
                null,
                null));

        Assert.Equal("REVIEW_SCHEDULER_SETTINGS_INVALID", exception.Code);
        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public void Scheduler_settings_reject_an_out_of_range_retention()
    {
        var exception = Assert.Throws<KnowledgeServiceException>(() =>
            ReviewSchedulerSettingsValidator.Validate(
                Settings(),
                null,
                0.5,
                null,
                null));

        Assert.Equal("REVIEW_SCHEDULER_SETTINGS_INVALID", exception.Code);
    }

    [Fact]
    public void Scheduler_settings_reject_an_out_of_range_daily_new()
    {
        var exception = Assert.Throws<KnowledgeServiceException>(() =>
            ReviewSchedulerSettingsValidator.Validate(
                Settings(),
                null,
                null,
                0,
                null));

        Assert.Equal("REVIEW_SCHEDULER_SETTINGS_INVALID", exception.Code);
    }

    [Fact]
    public void Scheduler_settings_reject_an_out_of_range_daily_review()
    {
        var exception = Assert.Throws<KnowledgeServiceException>(() =>
            ReviewSchedulerSettingsValidator.Validate(
                Settings(),
                null,
                null,
                null,
                500));

        Assert.Equal("REVIEW_SCHEDULER_SETTINGS_INVALID", exception.Code);
    }

    [Fact]
    public void Scheduler_settings_fall_back_to_sm2_defaults_when_unset()
    {
        var defaults = ReviewSchedulerSettings.Default(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Now);

        Assert.Equal("sm2", defaults.Scheduler);
        Assert.Equal(0.9, defaults.DesiredRetention);
        Assert.Equal(10, defaults.DailyNew);
        Assert.Equal(50, defaults.DailyReview);
        Assert.False(defaults.UsesFsrs);
    }

    [Fact]
    public async Task Scheduler_settings_are_read_from_the_project_scope()
    {
        var stored = Settings() with { Scheduler = "fsrs", DesiredRetention = 0.95 };
        var handler = new GetReviewSchedulerSettingsQueryHandler(
            Repository(() => stored),
            new SystemClock());

        var result = await handler.Handle(
            new GetReviewSchedulerSettingsQuery(stored.StudyProjectId, stored.OwnerUserId),
            CancellationToken.None);

        Assert.Equal("fsrs", result.Scheduler);
        Assert.Equal(0.95, result.DesiredRetention);
    }

    [Fact]
    public async Task Updating_scheduler_settings_persists_the_new_values()
    {
        ReviewSchedulerSettings? saved = null;
        var handler = new UpdateReviewSchedulerSettingsCommandHandler(
            Repository(
                read: () => Settings(),
                write: value =>
                {
                    saved = value;
                    return Task.CompletedTask;
                }),
            new SystemClock());

        var result = await handler.Handle(
            new UpdateReviewSchedulerSettingsCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "fsrs",
                0.85,
                20,
                60),
            CancellationToken.None);

        Assert.Equal("fsrs", result.Scheduler);
        Assert.Equal(0.85, result.DesiredRetention);
        Assert.Equal(20, result.DailyNew);
        Assert.Equal(60, result.DailyReview);
        Assert.NotNull(saved);
        Assert.Equal("fsrs", saved!.Scheduler);
    }

    [Fact]
    public async Task Adjustment_rejects_a_non_positive_postpone()
    {
        var handler = new CreateReviewAdjustmentCommandHandler(
            Repository(),
            new SystemClock());

        var exception = await Assert.ThrowsAsync<KnowledgeServiceException>(
            async () => await handler.Handle(
                new CreateReviewAdjustmentCommand(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    0,
                    null),
                CancellationToken.None));

        Assert.Equal("REVIEW_ADJUSTMENT_INVALID", exception.Code);
        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public async Task Calendar_rejects_an_inverted_range()
    {
        var handler = new GetReviewCalendarQueryHandler(Repository());

        var exception = await Assert.ThrowsAsync<KnowledgeServiceException>(
            async () => await handler.Handle(
                new GetReviewCalendarQuery(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    new DateOnly(2026, 7, 29),
                    new DateOnly(2026, 7, 1)),
                CancellationToken.None));

        Assert.Equal("REVIEW_CALENDAR_RANGE_INVALID", exception.Code);
    }

    [Fact]
    public async Task Calendar_rejects_a_range_longer_than_a_year()
    {
        var handler = new GetReviewCalendarQueryHandler(Repository());

        var exception = await Assert.ThrowsAsync<KnowledgeServiceException>(
            async () => await handler.Handle(
                new GetReviewCalendarQuery(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    new DateOnly(2025, 1, 1),
                    new DateOnly(2026, 7, 1)),
                CancellationToken.None));

        Assert.Equal("REVIEW_CALENDAR_RANGE_INVALID", exception.Code);
    }

    [Fact]
    public async Task Calendar_counts_answers_and_overdue_points_per_day()
    {
        var userId = Guid.NewGuid();
        var pointId = Guid.NewGuid();
        var late = new FsrsReviewLog(
            3,
            6,
            3,
            FsrsCardState.Review,
            new DateTimeOffset(2026, 7, 2, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 7, 4, 0, 0, 0, TimeSpan.Zero),
            2,
            0.9,
            3,
            0.9,
            false,
            false,
            "FSRS:Good",
            ReviewLogKinds.Review,
            "log-1",
            userId,
            pointId,
            Guid.NewGuid());
        var handler = new GetReviewCalendarQueryHandler(
            Repository(logs: new[] { late }));

        var calendar = await handler.Handle(
            new GetReviewCalendarQuery(
                Guid.NewGuid(),
                userId,
                new DateOnly(2026, 7, 1),
                new DateOnly(2026, 7, 5)),
            CancellationToken.None);

        Assert.Equal(5, calendar.Days.Count);
        Assert.Equal(0, calendar.Days[0].AnsweredCount);
        Assert.Equal(1, calendar.Days[1].OverdueCount);
        Assert.Equal(1, calendar.Days[2].OverdueCount);
        Assert.Equal(1, calendar.Days[3].AnsweredCount);
        Assert.Equal(0, calendar.Days[3].OverdueCount);
        Assert.Equal(0, calendar.Days[4].OverdueCount);
    }

    [Fact]
    public void Scheduler_endpoints_are_registered_on_the_expected_routes()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddMediatR(configuration => configuration
            .RegisterServicesFromAssemblyContaining<
                KnowledgeService.Application.Features.Builds.CreateGraphBuildCommand>());
        var app = builder.Build();
        app.MapReviewSchedulerEndpoints();

        var routes = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText)
            .ToArray();

        Assert.Contains(
            "/api/v1/study-projects/{studyProjectId:guid}/review-scheduler",
            routes);
        Assert.Contains(
            "/api/v1/study-projects/{studyProjectId:guid}/review-adjustments",
            routes);
        Assert.Contains(
            "/api/v1/study-projects/{studyProjectId:guid}/review-calendar",
            routes);
    }

    private static ReviewSchedulerSettings Settings() =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "fsrs",
            0.9,
            10,
            50,
            Now);

    private static ReviewCandidate Candidate(
        Guid pointId,
        double retrievability,
        bool isDue = true) =>
        new(pointId, false, isDue, retrievability, 5, 0, 0);

    private static ReviewCandidate NewCandidate(Guid pointId) =>
        new(pointId, true, false, 0, 0, 0, 0);

    private static KnowledgeRepositoryStub Repository(
        Func<ReviewSchedulerSettings?>? read = null,
        Func<ReviewSchedulerSettings, Task>? write = null,
        IReadOnlyList<FsrsReviewLog>? logs = null) =>
        new()
        {
            ReadReviewSchedulerSettings = read is null
                ? null
                : (_, _, _) => Task.FromResult(read()),
            WriteReviewSchedulerSettings = write is null
                ? null
                : (settings, _) => write(settings),
            ReadReviewLogs = (_, _, _, _, _, _) => Task.FromResult(logs ?? [])
        };

}
