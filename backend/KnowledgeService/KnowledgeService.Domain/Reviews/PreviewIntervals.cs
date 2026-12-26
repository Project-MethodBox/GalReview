namespace KnowledgeService.Domain.Reviews;

/// <summary>
/// 四个评分按钮各自的间隔预览（天）。
/// </summary>
public sealed record PreviewIntervals(
    double Again,
    double Hard,
    double Good,
    double Easy);
