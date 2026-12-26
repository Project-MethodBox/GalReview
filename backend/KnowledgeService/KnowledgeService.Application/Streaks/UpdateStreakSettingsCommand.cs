using KnowledgeService.Domain.Streaks;
using MediatR;

namespace KnowledgeService.Application.Streaks;

/// <summary>
/// 更新连续天数设置（时区 / 冻结券 / 补记开关）。
/// 只有要改的字段才传，其余保持原值。
/// </summary>
/// <param name="UserId">当前用户。</param>
/// <param name="Timezone">IANA 时区名。</param>
/// <param name="FreezeEnabled">是否启用冻结券。</param>
/// <param name="FreezeTokensPerMonth">每月冻结券张数。</param>
/// <param name="BackfillEnabled">是否允许补记昨天。</param>
public sealed record UpdateStreakSettingsCommand(
    Guid UserId,
    string? Timezone = null,
    bool? FreezeEnabled = null,
    int? FreezeTokensPerMonth = null,
    bool? BackfillEnabled = null) : IRequest<StreakSettings>;
