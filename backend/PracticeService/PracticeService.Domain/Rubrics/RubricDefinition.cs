namespace PracticeService.Domain.Rubrics;

/// <summary>
/// 评分细则的一条：id、提问、权重与是否必需（方案 §10.1）。
/// </summary>
public sealed record RubricItem(
    string Id,
    string Question,
    double Weight,
    bool Required);

/// <summary>
/// 一份评分细则（rubric 是数据，不是代码；方案 §10.1）。
/// </summary>
public sealed record RubricDefinition(
    string Subject,
    string Version,
    IReadOnlyList<RubricItem> Items)
{
    /// <summary>
    /// 加载即校验：未知 id、缺字段、权重非法都不允许静默通过。
    /// rubric-kit 口径——「报错不静默」。
    /// </summary>
    public static RubricDefinition Create(
        string subject,
        string version,
        IReadOnlyList<RubricItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new RubricFormatException("rubric 缺少 subject。");
        }

        if (items.Count == 0)
        {
            throw new RubricFormatException("rubric 至少要有一个评分项。");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Id))
            {
                throw new RubricFormatException("rubric 评分项缺少 id。");
            }

            if (!seen.Add(item.Id))
            {
                throw new RubricFormatException($"rubric 评分项 id 重复：{item.Id}");
            }

            if (string.IsNullOrWhiteSpace(item.Question))
            {
                throw new RubricFormatException($"rubric 评分项 {item.Id} 缺少 question。");
            }

            if (!double.IsFinite(item.Weight) || item.Weight <= 0)
            {
                throw new RubricFormatException($"rubric 评分项 {item.Id} 的 weight 必须为正数。");
            }
        }

        if (!items.Any(item => item.Required))
        {
            throw new RubricFormatException("rubric 至少要有一个 required 评分项。");
        }

        return new RubricDefinition(subject.Trim(), version?.Trim() ?? "1.0", items);
    }

    public RubricItem? Find(string id) =>
        Items.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));
}

/// <summary>
/// rubric 格式错误：解析期就抛出，不允许带病继续。
/// </summary>
public sealed class RubricFormatException : Exception
{
    public RubricFormatException(string message)
        : base(message)
    {
    }
}
