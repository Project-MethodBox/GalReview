using KnowledgeService.Persistence.Neo4j;
using KnowledgeService.Persistence.Options;
using Neo4j.Driver;

namespace KnowledgeService.API.Background;

/// <summary>
/// 启动时创建连续天数相关的约束与索引。
/// 单独一个 HostedService，是为了不动 <c>Neo4jSchemaInitializer</c>。
/// </summary>
internal sealed class Neo4jStreakSchemaHostedService : IHostedService
{
    private readonly IDriver _driver;
    private readonly Neo4jOptions _options;
    private readonly ILogger<Neo4jStreakSchemaHostedService> _logger;

    public Neo4jStreakSchemaHostedService(
        IDriver driver,
        Neo4jOptions options,
        ILogger<Neo4jStreakSchemaHostedService> logger)
    {
        _driver = driver;
        _options = options;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await Neo4jStreakSchemaInitializer.CreateConstraintsAsync(
            _driver,
            _options.Database,
            cancellationToken);
        _logger.LogInformation("Neo4j streak schema is initialized.");
    }

    public Task StopAsync(CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
