using KnowledgeService.Application.Exceptions;
using KnowledgeService.Domain.Mastery;

namespace KnowledgeService.Application.Scheduling;

/// <summary>
/// 研习册级调度设置的校验（doc §6.1）。
/// 越界一律 400 REVIEW_SCHEDULER_SETTINGS_INVALID，不做静默纠正。
/// </summary>
internal static class ReviewSchedulerSettingsValidator
{
    public static ReviewSchedulerSettings Validate(
        ReviewSchedulerSettings current,
        string? scheduler,
        double? desiredRetention,
        int? dailyNew,
        int? dailyReview,
        int? fastAnswerSeconds = null)
    {
        var nextScheduler = scheduler ?? current.Scheduler;
        if (!string.Equals(
                nextScheduler,
                ReviewSchedulerSettings.SchedulerSm2,
                StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(
                nextScheduler,
                ReviewSchedulerSettings.SchedulerFsrs,
                StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid("scheduler 只接受 sm2 或 fsrs。");
        }

        var retention = desiredRetention ?? current.DesiredRetention;
        if (retention is <
                ReviewSchedulerSettings.MinimumDesiredRetention or >
                ReviewSchedulerSettings.MaximumDesiredRetention)
        {
            throw Invalid(
                "desiredRetention 必须落在 0.8 与 0.97 之间。");
        }

        var newCount = dailyNew ?? current.DailyNew;
        if (newCount is <
                ReviewSchedulerSettings.MinimumDailyNew or >
                ReviewSchedulerSettings.MaximumDailyNew)
        {
            throw Invalid("dailyNew 必须落在 1 与 100 之间。");
        }

        var reviewCount = dailyReview ?? current.DailyReview;
        if (reviewCount is <
                ReviewSchedulerSettings.MinimumDailyReview or >
                ReviewSchedulerSettings.MaximumDailyReview)
        {
            throw Invalid("dailyReview 必须落在 1 与 200 之间。");
        }

        // 快答阈值：null 表示「不启用 Easy 档的自动判定」（方案 §6.2 默认不启用）。
        var fastSeconds = fastAnswerSeconds ?? current.FastAnswerSeconds;
        if (fastSeconds is not null && (fastSeconds < 1 || fastSeconds > 600))
        {
            throw Invalid("fastAnswerSeconds 必须落在 1 与 600 秒之间，或不传表示关闭。");
        }

        return current with
        {
            Scheduler = nextScheduler.Trim().ToLowerInvariant(),
            DesiredRetention = retention,
            DailyNew = newCount,
            DailyReview = reviewCount,
            FastAnswerSeconds = fastSeconds
        };
    }

    private static KnowledgeServiceException Invalid(string message) =>
        new(
            400,
            "REVIEW_SCHEDULER_SETTINGS_INVALID",
            message);
}
