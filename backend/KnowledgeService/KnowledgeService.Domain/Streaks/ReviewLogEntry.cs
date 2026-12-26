namespace KnowledgeService.Domain.Streaks;

/// <summary>
/// 复习日志（Neo4j <c>ReviewLog</c> 节点）的只读投影。
/// 连续天数、每日任务、阶段报告都从它派生，保证三者口径一致且可追溯到原始日志。
/// </summary>
/// <param name="ReviewLogId">日志唯一标识，同时充当重放幂等键。</param>
/// <param name="UserId">归属用户。</param>
/// <param name="PointId">知识点。</param>
/// <param name="GraphId">所属图谱。</param>
/// <param name="StudyProjectId">所属研习册。</param>
/// <param name="PlanId">所属学习计划。</param>
/// <param name="PlanPurpose">学习计划用途（Assessment = 模拟卷）。</param>
/// <param name="Rating">评分（1 = Again，2 = Hard，3 = Good，4 = Easy）。</param>
/// <param name="State">卡片状态。</param>
/// <param name="Due">到期时间。</param>
/// <param name="LastReview">最近一次复习时间。</param>
/// <param name="CreatedAt">日志写入时间。</param>
/// <param name="Kind">事件类型：review / extra / adjust。</param>
public sealed record ReviewLogEntry(
    string ReviewLogId,
    Guid UserId,
    Guid? PointId,
    Guid? GraphId,
    Guid? StudyProjectId,
    Guid? PlanId,
    string? PlanPurpose,
    int? Rating,
    string? State,
    DateTimeOffset? Due,
    DateTimeOffset? LastReview,
    DateTimeOffset CreatedAt,
    string? Kind)
{
    /// <summary>只有正式复习（kind = review）计入连续天数与统计。</summary>
    public bool IsCountedReview =>
        string.IsNullOrEmpty(Kind) ||
        string.Equals(Kind, "review", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 是否真的发生过一次作答。复习日志同时承担「待复习卡片」与「已复习记录」两种职责，
    /// <c>lastReview</c> 为空表示这张卡还没被复习过，它不能算成一次学习事件。
    /// </summary>
    public bool HasReview => LastReview is not null;

    /// <summary>实际作答时间：优先取 lastReview，缺失时退回 createdAt。</summary>
    public DateTimeOffset ReviewedAt => LastReview ?? CreatedAt;

    /// <summary>该日志所属学习计划是否为模拟卷（评估用途）。</summary>
    public bool IsMockExamPlan =>
        string.Equals(PlanPurpose, "Assessment", StringComparison.OrdinalIgnoreCase);
}
