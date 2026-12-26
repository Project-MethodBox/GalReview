// ============================================================================
// §12.8 钩子白名单
//
// 剧情包只能声明 onSceneEnter / onChoice 两类钩子，且只能引用内置动作
// （显示提示 / 记标记 / 解锁 CG）；不允许任意脚本。
// 导入的剧情包默认禁用钩子，需要用户显式确认后才激活（§12.6 / §17）。
// ============================================================================

/// <summary>剧情包钩子白名单策略。</summary>
public static class StoryHookPolicy
{
    /// <summary>允许声明的钩子名。</summary>
    public static readonly IReadOnlyList<string> AllowedHooks = ["onSceneEnter", "onChoice"];

    /// <summary>内置动作白名单：显示提示 / 记标记 / 解锁 CG。</summary>
    public static readonly IReadOnlyList<string> AllowedActions = ["showHint", "setMarker", "unlockCg"];

    /// <summary>钩子名是否在白名单内。</summary>
    public static bool IsHookAllowed(string? hookName)
        => !string.IsNullOrWhiteSpace(hookName)
           && AllowedHooks.Contains(hookName.Trim(), StringComparer.Ordinal);

    /// <summary>内置动作是否在白名单内。</summary>
    public static bool IsActionAllowed(string? actionId)
        => !string.IsNullOrWhiteSpace(actionId)
           && AllowedActions.Contains(actionId.Trim(), StringComparer.Ordinal);

    /// <summary>
    /// 解析钩子声明。格式为 <c>hookName</c> 或 <c>hookName:actionId</c>；
    /// 冒号之后是可选的内置动作引用。
    /// </summary>
    public static (string Hook, string? Action) Parse(string? entry)
    {
        if (string.IsNullOrWhiteSpace(entry))
            return (string.Empty, null);

        var trimmed = entry.Trim();
        var separator = trimmed.IndexOf(':');
        if (separator < 0)
            return (trimmed, null);

        return (trimmed[..separator].Trim(), trimmed[(separator + 1)..].Trim());
    }

    /// <summary>列出包内声明的全部钩子及其动作引用。</summary>
    public static IReadOnlyList<(string Hook, string? Action)> ParseAll(IEnumerable<string>? hooks)
        => (hooks ?? Array.Empty<string>())
            .Select(Parse)
            .ToArray();
}
