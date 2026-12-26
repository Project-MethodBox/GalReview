namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 复习日志查询的条数上限：连续天数需要全量历史才能算准最长连续，
/// 但也不能让一次读取无限膨胀。上限约等于每天 50 次作答、一年多的历史。
/// </summary>
internal static class ReviewLogQueryLimits
{
    /// <summary>单次查询最多返回的日志条数。</summary>
    public const int Maximum = 20_000;
}
