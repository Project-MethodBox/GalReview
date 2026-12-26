namespace KnowledgeService.Domain.Mastery;

public sealed record MasteryState(
    Guid UserId,
    Guid PointId,
    double Score,
    double EasinessFactor,
    int IntervalDays,
    int Repetitions,
    int Lapses,
    DateTimeOffset NextReviewAt,
    DateTimeOffset? LastReviewedAt,
    string Reason,
    long Version,
    double? FsrsStability = null,
    double? FsrsDifficulty = null,
    string? FsrsState = null,
    bool? MigratedFromSm2 = null,
    string? Scheduler = null)
{
    /// <summary>
    /// 该卡是否已经切到 FSRS 调度。老卡没有这些属性时读回 null，
    /// 不影响既有 SM-2 行为。
    /// </summary>
    public bool UsesFsrs =>
        string.Equals(
            Scheduler,
            ReviewSchedulerSettings.SchedulerFsrs,
            StringComparison.OrdinalIgnoreCase);

    public static MasteryState Initial(Guid userId, Guid pointId, DateTimeOffset now) =>
        new(
            userId,
            pointId,
            0,
            2.5,
            0,
            0,
            0,
            now,
            null,
            "INITIAL",
            0);
}
