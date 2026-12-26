using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Application.Streaks;

/// <summary>把复习日志投影成连续天数事件。</summary>
internal static class StreakEventMapper
{
    /// <summary>
    /// 转换规则：
    /// 发生时间取 lastReview（缺失时退回 createdAt），记录时间取 createdAt，
    /// 于是「补记窗口内发生的迟到事件」和「老卡片被更新」能被区分开。
    /// 还没复习过的待复习卡片不产生事件，否则每张待办卡都会凭空贡献一天连续。
    /// </summary>
    public static StreakEvent? ToEvent(ReviewLogEntry entry)
    {
        if (!entry.HasReview)
        {
            return null;
        }

        return new StreakEvent(
            entry.UserId,
            entry.ReviewedAt,
            entry.CreatedAt,
            entry.ReviewLogId,
            entry.PointId,
            ToKind(entry.Kind));
    }

    private static StreakEventKind ToKind(string? kind) =>
        kind?.Trim().ToLowerInvariant() switch
        {
            "extra" => StreakEventKind.Extra,
            "adjust" => StreakEventKind.Adjust,
            _ => StreakEventKind.Review
        };
}
