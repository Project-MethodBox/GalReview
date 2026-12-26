namespace KnowledgeService.Domain.Mastery;

/// <summary>
/// 研习册级复习调度设置。每册独立保存，不做全局开关：
/// 不同资料可以各自选择 SM-2 或 FSRS、各自的目标保留率与每日预算。
/// </summary>
public sealed record ReviewSchedulerSettings(
    Guid StudyProjectId,
    Guid OwnerUserId,
    string Scheduler,
    double DesiredRetention,
    int DailyNew,
    int DailyReview,
    DateTimeOffset UpdatedAt,
    int? FastAnswerSeconds = null)
{
    public const string SchedulerSm2 = "sm2";
    public const string SchedulerFsrs = "fsrs";

    public const double MinimumDesiredRetention = 0.8;
    public const double MaximumDesiredRetention = 0.97;
    public const double DefaultDesiredRetention = 0.9;
    public const int MinimumDailyNew = 1;
    public const int MaximumDailyNew = 100;
    public const int DefaultDailyNew = 10;
    public const int MinimumDailyReview = 1;
    public const int MaximumDailyReview = 200;
    public const int DefaultDailyReview = 50;

    public bool UsesFsrs =>
        string.Equals(Scheduler, SchedulerFsrs, StringComparison.OrdinalIgnoreCase);

    public static ReviewSchedulerSettings Default(
        Guid studyProjectId,
        Guid ownerUserId,
        DateTimeOffset now) =>
        new(
            studyProjectId,
            ownerUserId,
            SchedulerSm2,
            DefaultDesiredRetention,
            DefaultDailyNew,
            DefaultDailyReview,
            now);
}

/// <summary>
/// 复习日志的种类。review 计入调度，extra 只记录不动 D/S，adjust 只改期不改历史。
/// </summary>
public static class ReviewLogKinds
{
    public const string Review = "review";
    public const string Extra = "extra";
    public const string Adjust = "adjust";
}

/// <summary>
/// 复习日志的“本地日”边界。当前服务还没有用户时区资料（S3 才引入），
/// 因此统一按 UTC 日切分；接入用户时区后只需替换这里的换算。
/// </summary>
public static class ReviewDay
{
    public static DateOnly From(DateTimeOffset value) =>
        DateOnly.FromDateTime(value.UtcDateTime);
}
