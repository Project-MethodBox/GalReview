using KnowledgeService.Domain.Reviews;

namespace KnowledgeService.API.Contracts;

public sealed record PlanGraphResponse(
    string SchemaVersion,
    Guid ReviewPlanId,
    ReviewPlanPurpose Type,
    ReviewPlanStatus Status,
    Guid GraphId,
    int GraphVersion,
    Guid OwnerUserId,
    IReadOnlyList<Guid> SelectedChapterIds,
    string SnapshotVersion,
    string AlgorithmVersion,
    IReadOnlyList<PlanNodeResponse> Nodes,
    IReadOnlyList<PlanEdge> Edges,
    IReadOnlyList<Guid> RootPointIds,
    int EstimatedQuestionCount,
    double EstimatedCoverage,
    double TotalWeight,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string Scheduler = "sm2",
    double DesiredRetention = 0.9,
    /// <summary>本次计划的排序选项：due（按到期，默认）/ hardest（按最难）/ prerequisite（按先修）。</summary>
    string Sort = "due")
{
    public static PlanGraphResponse From(ReviewPlanGraph plan)
    {
        var rootPointIds = plan.Nodes
            .Where(node => node.IsQuestionTarget)
            .Select(node => node.PointId)
            .ToArray();
        return new PlanGraphResponse(
            "1.0",
            plan.ReviewPlanId,
            plan.Purpose,
            plan.Status,
            plan.GraphId,
            plan.GraphVersion,
            plan.OwnerUserId,
            plan.RequestedChapterIds,
            plan.SnapshotVersion,
            plan.AlgorithmVersion,
            plan.Nodes.Select(PlanNodeResponse.From).ToArray(),
            plan.Edges,
            rootPointIds,
            rootPointIds.Length,
            plan.EstimatedCoverage,
            Math.Round(plan.Nodes.Sum(node => node.Weight), 6),
            plan.CreatedAt,
            plan.ExpiresAt,
            plan.Scheduler,
            plan.DesiredRetention,
            plan.Sort);
    }
}

/// <summary>
/// 评分按钮的间隔预览（天）。只对出题节点存在。
/// </summary>
public sealed record PreviewIntervalsResponse(
    double Again,
    double Hard,
    double Good,
    double Easy)
{
    public static PreviewIntervalsResponse From(PreviewIntervals intervals) =>
        new(
            intervals.Again,
            intervals.Hard,
            intervals.Good,
            intervals.Easy);
}

public sealed record PlanNodeResponse(
    Guid PointId,
    Guid ChapterId,
    string Title,
    string Summary,
    IReadOnlyList<string> Tags,
    double MasteryScore,
    string Role,
    double Weight,
    string SelectionReason,
    int DependencyDepth,
    bool QuestionTarget,
    bool OutsideRequestedChapters,
    IReadOnlyList<Guid> CoversPointIds,
    IReadOnlyList<Guid> SupportsPointIds,
    PreviewIntervalsResponse? PreviewIntervals = null)
{
    public static PlanNodeResponse From(PlanNode node) =>
        new(
            node.PointId,
            node.ChapterId,
            node.Title,
            node.Summary,
            node.Tags,
            node.MasteryScore,
            node.IsQuestionTarget
                ? "TARGET"
                : node.SupportsPointIds.Count > 0
                    ? "PREREQUISITE"
                    : "CONTEXT",
            node.Weight,
            node.Reason,
            node.DependencyDepth,
            node.IsQuestionTarget,
            node.IsOutsideRequestedChapters,
            node.CoversPointIds,
            node.SupportsPointIds,
            node.PreviewIntervals is null
                ? null
                : PreviewIntervalsResponse.From(node.PreviewIntervals));
}
