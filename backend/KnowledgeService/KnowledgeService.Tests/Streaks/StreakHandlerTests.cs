using KnowledgeService.Application.Exceptions;
using KnowledgeService.Application.Persistence;
using KnowledgeService.Application.Streaks;
using KnowledgeService.Application.Time;
using KnowledgeService.Domain.Streaks;
using KnowledgeService.Tests.Fixtures;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// 应用层处理器测试：把复习日志喂进去，确认接口拿到的形状与口径都对。
/// </summary>
public sealed class StreakHandlerTests
{
    private static readonly DateTimeOffset Now =
        DateTimeOffset.Parse("2026-03-10T12:00:00Z");

    [Fact]
    public async Task Handle_returns_the_streak_and_three_daily_tasks()
    {
        var repository = new StreakRepositoryStub
        {
            Entries =
            [
                StreakTestData.Entry(
                    StreakTestData.PointA,
                    DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                    DateTimeOffset.Parse("2026-03-10T10:00:00Z"))
            ]
        };
        var handler = new GetStreakQueryHandler(repository, new FixedClock(Now));

        var view = await handler.Handle(
            new GetStreakQuery(StreakTestData.UserId),
            CancellationToken.None);

        Assert.Equal(1, view.CurrentDays);
        Assert.Equal(1, view.LongestDays);
        Assert.Equal("2026-03-10", view.LastActiveDate);
        Assert.Equal("UTC", view.Timezone);
        Assert.Equal(3, view.DailyTasks.Count);
        Assert.Equal(
            new[]
            {
                DailyTaskEvaluator.ReviewDueTaskId,
                DailyTaskEvaluator.LearnNewPointTaskId,
                DailyTaskEvaluator.MockExamTaskId
            },
            view.DailyTasks.Select(task => task.Id).ToArray());
    }

    [Fact]
    public async Task Handle_returns_the_default_settings_without_writing_anything()
    {
        var repository = new StreakRepositoryStub();
        var handler = new GetStreakQueryHandler(repository, new FixedClock(Now));

        var view = await handler.Handle(
            new GetStreakQuery(StreakTestData.UserId),
            CancellationToken.None);

        Assert.Equal("UTC", view.Timezone);
        Assert.True(view.FreezeAvailable);
        Assert.Equal(0, view.FreezeUsedThisMonth);
        Assert.False(repository.SettingsSaved);
    }

    [Fact]
    public async Task Handle_rejects_a_timezone_it_cannot_resolve()
    {
        var repository = new StreakRepositoryStub
        {
            Settings = new StreakSettings { Timezone = "Mars/Olympus_Mons" }
        };
        var handler = new GetStreakQueryHandler(repository, new FixedClock(Now));

        var exception = await Assert.ThrowsAsync<KnowledgeServiceException>(
            () => handler.Handle(
                new GetStreakQuery(StreakTestData.UserId),
                CancellationToken.None));

        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("STREAK_TIMEZONE_INVALID", exception.Code);
    }

    [Fact]
    public async Task Handle_returns_the_three_tasks_of_a_study_project()
    {
        var repository = new StreakRepositoryStub
        {
            Entries =
            [
                StreakTestData.Entry(
                    StreakTestData.PointA,
                    DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                    DateTimeOffset.Parse("2026-03-10T10:00:00Z"),
                    due: DateTimeOffset.Parse("2026-03-10T00:00:00Z"))
            ]
        };
        var handler = new GetDailyTasksQueryHandler(
            repository,
            new KnowledgeRepositoryStub
            {
                CreateBuildJob = job => (job, true)
            },
            new FixedClock(Now));

        var view = await handler.Handle(
            new GetDailyTasksQuery(
                Guid.NewGuid(),
                StreakTestData.UserId),
            CancellationToken.None);

        Assert.Equal(3, view.Tasks.Count);
        Assert.Equal("复习到期 1", view.Tasks[0].Title);
        Assert.True(view.Tasks[0].Done);
        Assert.True(view.Tasks[1].Done);
        Assert.False(view.Tasks[2].Done);
    }

    private sealed class FixedClock : ISystemClock
    {
        public FixedClock(DateTimeOffset now)
        {
            UtcNow = now;
        }

        public DateTimeOffset UtcNow { get; }
    }

    private sealed class StreakRepositoryStub : IStreakRepository
    {
        public StreakSettings Settings { get; init; } = StreakSettings.Default;

        public IReadOnlyList<ReviewLogEntry> Entries { get; init; } = [];

        public bool SettingsSaved { get; private set; }

        public Task<StreakSettings> GetStreakSettingsAsync(
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Settings);

        public Task SaveStreakSettingsAsync(
            Guid userId,
            StreakSettings settings,
            CancellationToken cancellationToken)
        {
            SettingsSaved = true;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ReviewLogEntry>> ListReviewLogsAsync(
            Guid userId,
            Guid? studyProjectId,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult(Entries);
    }
}
