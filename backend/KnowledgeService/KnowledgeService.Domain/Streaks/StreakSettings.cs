namespace KnowledgeService.Domain.Streaks;

/// <summary>
/// 用户的连续天数设置。新用户没有设置节点时也能拿到默认值
/// （UTC 时区、开启冻结、每月 1 张、关闭补记），读取默认值不写库。
/// </summary>
public sealed record StreakSettings
{
    /// <summary>默认时区：未设置时按 UTC 计算，保证结果可复现。</summary>
    public const string DefaultTimezone = "UTC";

    /// <summary>默认冻结券张数：每月 1 张。</summary>
    public const int DefaultFreezeTokensPerMonth = 1;

    /// <summary>默认开启冻结券。</summary>
    public const bool DefaultFreezeEnabled = true;

    /// <summary>默认关闭补记：迟到事件不改写历史。</summary>
    public const bool DefaultBackfillEnabled = false;

    /// <summary>用户设置的 IANA 时区名。</summary>
    public string Timezone { get; init; } = DefaultTimezone;

    /// <summary>是否启用冻结券。</summary>
    public bool FreezeEnabled { get; init; } = DefaultFreezeEnabled;

    /// <summary>每月可用的冻结券张数，0 表示不用冻结券。</summary>
    public int FreezeTokensPerMonth { get; init; } = DefaultFreezeTokensPerMonth;

    /// <summary>是否允许补记昨天。关闭时迟到事件一律不改写历史。</summary>
    public bool BackfillEnabled { get; init; } = DefaultBackfillEnabled;

    /// <summary>冻结券消耗记录所在的自然月（yyyy-MM，按用户时区）。仅作存档。</summary>
    public string FreezeUsedMonth { get; init; } = string.Empty;

    /// <summary>
    /// 该自然月已消耗的冻结券张数。仅作存档，不参与计算：
    /// 消耗量由历史事件确定性地推导，写进库里再读回来会让同一次计算得到不同结果。
    /// </summary>
    public int FreezeUsedCount { get; init; }

    /// <summary>默认设置：读取没有设置节点的用户时直接返回，不写库。</summary>
    public static StreakSettings Default => new();

    /// <summary>把外部输入收敛到合法范围，避免空时区或负数张数破坏计算。</summary>
    public StreakSettings Normalize() =>
        this with
        {
            Timezone = string.IsNullOrWhiteSpace(Timezone)
                ? DefaultTimezone
                : Timezone.Trim(),
            FreezeTokensPerMonth = Math.Max(0, FreezeTokensPerMonth)
        };
}
