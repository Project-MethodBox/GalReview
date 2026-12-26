namespace PracticeService.Domain;

/// <summary>
/// 资料内容哈希过期（LearnAgent 的 book_id 口径）：资料改版后，
/// 依据旧版资料生成的题目与知识点必须标记为 stale，提示「资料已改版，请重建」。
/// </summary>
public static class SourceHashRules
{
    public const string StaleWarning = "stale";
    public const string StaleMessage = "资料已改版，请重建";

    /// <summary>记录当前资料的内容哈希。哈希直接复用资料服务已经返回的校验值，不另造一套算法。</summary>
    public static IReadOnlyList<MaterialSourceBinding> Bind(
        IReadOnlyList<MaterialText> materials,
        DateTimeOffset now) =>
        materials.Select(material => new MaterialSourceBinding(
            material.MaterialId, material.TextChecksum ?? string.Empty, material.SourceFile, now)).ToArray();

    /// <summary>题目所依据的资料哈希与当前哈希不一致时即为过期。</summary>
    public static bool IsStale(PracticeQuestion question, IReadOnlyDictionary<Guid, string> currentHashes)
    {
        if (question.SourceHash is null || question.SourceHash.Length == 0) return false;
        var materialId = question.SourceReferences.FirstOrDefault()?.MaterialId;
        if (materialId is null) return false;
        if (!currentHashes.TryGetValue(materialId.Value, out var current)) return false;
        return !string.Equals(current, question.SourceHash, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>把过期题目标记为 stale；已经标记过的题目不重复写入。</summary>
    public static PracticeQuestion MarkStale(PracticeQuestion question, string message = StaleMessage)
    {
        if (question.Warnings.Contains(StaleWarning)) return question;
        return question with
        {
            Warnings = question.Warnings.Append(StaleWarning).ToArray(),
            StaleReason = message,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }
}
