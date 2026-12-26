using System.Globalization;
using KnowledgeService.Domain.Streaks;
using Neo4j.Driver;

namespace KnowledgeService.Persistence.Mapping;

/// <summary>
/// 把 Neo4j 的复习日志 / 连续天数设置节点映射成领域只读模型。
/// 映射只做「读」，不写库，保证连续天数的计算口径只有一处。
/// </summary>
internal static class Neo4jStreakMapper
{
    /// <summary>映射复习日志节点。</summary>
    /// <param name="node">ReviewLog 节点。</param>
    /// <param name="planPurpose">所属学习计划的用途（Assessment = 模拟卷）。</param>
    public static ReviewLogEntry ReviewLog(INode node, string? planPurpose)
    {
        var properties = node.Properties;
        return new ReviewLogEntry(
            Neo4jPropertyReader.String(properties, "reviewLogId"),
            Neo4jPropertyReader.NullableGuid(properties, "userId") ?? Guid.Empty,
            Neo4jPropertyReader.NullableGuid(properties, "pointId"),
            Neo4jPropertyReader.NullableGuid(properties, "graphId"),
            Neo4jPropertyReader.NullableGuid(properties, "studyProjectId"),
            Neo4jPropertyReader.NullableGuid(properties, "planId"),
            planPurpose,
            NullableInt32(properties, "rating"),
            Neo4jPropertyReader.NullableString(properties, "state"),
            Neo4jPropertyReader.NullableDateTimeOffset(properties, "due"),
            Neo4jPropertyReader.NullableDateTimeOffset(properties, "lastReview"),
            Neo4jPropertyReader.DateTimeOffset(properties, "createdAt"),
            Neo4jPropertyReader.NullableString(properties, "kind"));
    }

    /// <summary>映射连续天数设置节点；缺字段时用默认值兜底。</summary>
    public static StreakSettings Settings(INode node)
    {
        var properties = node.Properties;
        return new StreakSettings
        {
            Timezone = Neo4jPropertyReader.String(
                properties,
                "timezone",
                StreakSettings.DefaultTimezone),
            FreezeEnabled = Neo4jPropertyReader.Boolean(
                properties,
                "freezeEnabled",
                StreakSettings.DefaultFreezeEnabled),
            FreezeTokensPerMonth = Neo4jPropertyReader.Int32(
                properties,
                "freezeTokensPerMonth",
                StreakSettings.DefaultFreezeTokensPerMonth),
            BackfillEnabled = Neo4jPropertyReader.Boolean(
                properties,
                "backfillEnabled",
                StreakSettings.DefaultBackfillEnabled),
            FreezeUsedMonth = Neo4jPropertyReader.String(
                properties,
                "freezeUsedMonth"),
            FreezeUsedCount = Neo4jPropertyReader.Int32(
                properties,
                "freezeUsedCount")
        }.Normalize();
    }

    private static int? NullableInt32(
        IReadOnlyDictionary<string, object> properties,
        string key)
    {
        if (!properties.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        try
        {
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (
            exception is FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }
}
