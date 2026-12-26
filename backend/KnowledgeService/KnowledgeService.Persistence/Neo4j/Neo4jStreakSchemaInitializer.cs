using Neo4j.Driver;

namespace KnowledgeService.Persistence.Neo4j;

/// <summary>
/// 连续天数所需的 Neo4j 约束与索引。
/// 单独成文件是为了不动 <c>Neo4jSchema</c>：那边的约束归其他同事维护。
/// </summary>
public static class Neo4jStreakSchemaInitializer
{
    private static readonly string[] Statements =
    [
        """
        CREATE CONSTRAINT streak_settings_user_unique IF NOT EXISTS
        FOR (settings:StreakSettings) REQUIRE settings.userId IS UNIQUE
        """,
        """
        CREATE INDEX streak_review_log_user IF NOT EXISTS
        FOR (log:ReviewLog) ON (log.userId)
        """,
        """
        CREATE INDEX streak_review_log_project IF NOT EXISTS
        FOR (log:ReviewLog) ON (log.studyProjectId)
        """
    ];

    /// <summary>
    /// 创建约束与索引。已存在的等价索引会被忽略：复习日志的节点与索引由另一位同事维护，
    /// 这里不能因为对方已经建过索引就启动失败。
    /// </summary>
    public static async Task CreateConstraintsAsync(
        IDriver driver,
        string database,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(driver);
        cancellationToken.ThrowIfCancellationRequested();
        await using var session = driver.AsyncSession(
            config => config.WithDatabase(database));

        foreach (var statement in Statements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var cursor = await session.RunAsync(statement);
                await cursor.ConsumeAsync();
            }
            catch (Neo4jException exception) when (IsAlreadyExists(exception))
            {
                // 等价索引已存在：忽略。
            }
        }
    }

    private static bool IsAlreadyExists(Neo4jException exception) =>
        exception.Code.Contains(
            "AlreadyExists",
            StringComparison.OrdinalIgnoreCase) ||
        exception.Code.Contains(
            "EquivalentSchema",
            StringComparison.OrdinalIgnoreCase);
}
