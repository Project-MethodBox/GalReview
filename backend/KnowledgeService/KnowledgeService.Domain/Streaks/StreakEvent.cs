namespace KnowledgeService.Domain.Streaks;

/// <summary>
/// 复习事件类型。连续天数只认 <see cref="Review"/>：
/// 错题轮（<see cref="Extra"/>）属于额外练习，调度改期（<see cref="Adjust"/>）不是学习行为，
/// 两者都不该让用户「刷」出连续天数（方案 §8.1 / §8.3）。
/// </summary>
public enum StreakEventKind
{
    /// <summary>正式复习：进入掌握度计算的作答。</summary>
    Review = 0,

    /// <summary>额外练习（错题轮等）：不计入连续天数，也不改掌握度。</summary>
    Extra = 1,

    /// <summary>调度调整（改期等）：不计入连续天数。</summary>
    Adjust = 2
}

/// <summary>
/// 一次复习事件。<see cref="StreakService"/> 只依据它计算连续天数，不依赖任何数据库状态，
/// 因此时区 / DST / 幂等 / 迟到四类场景都能用纯单测覆盖。
/// </summary>
/// <param name="UserId">事件归属的用户。</param>
/// <param name="At">事件实际发生的时间（UTC 时刻）。折算本地日期时按用户时区处理，含 DST。</param>
/// <param name="RecordedAt">
/// 事件被记录下来的时间；为 null 表示与 <paramref name="At"/> 同时发生。
/// 「迟到」= 发生日早于记录日；「补记」开关打开时也只允许补昨天，更早的迟到永远不改写历史。
/// </param>
/// <param name="EventId">幂等键：同一 EventId 重复上报只记一次。</param>
/// <param name="PointId">知识点；与 <paramref name="At"/> 组合成第二重幂等键。</param>
/// <param name="Kind">事件类型。</param>
public sealed record StreakEvent(
    Guid UserId,
    DateTimeOffset At,
    DateTimeOffset? RecordedAt = null,
    string? EventId = null,
    Guid? PointId = null,
    StreakEventKind Kind = StreakEventKind.Review);
