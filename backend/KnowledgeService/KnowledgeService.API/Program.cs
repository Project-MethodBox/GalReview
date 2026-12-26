using KnowledgeService.API.Background;
using KnowledgeService.API.Endpoints;
using KnowledgeService.API.Infrastructure;
using KnowledgeService.Application.Extraction;
using KnowledgeService.Application.Features.Builds;
using KnowledgeService.Application.Materials;
using KnowledgeService.Application.Mastery;
using KnowledgeService.Application.Persistence;
using KnowledgeService.Application.Planning;
using KnowledgeService.Application.Projects;
using KnowledgeService.Application.Segmentation;
using KnowledgeService.Application.Time;
using KnowledgeService.Persistence.Materials;
using KnowledgeService.Persistence.Neo4j;
using KnowledgeService.Persistence.Options;
using KnowledgeService.Persistence.Projects;
using KnowledgeService.Persistence.Repositories;
using Neo4j.Driver;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddJsonStructuredLogging();

var neo4jOptions = builder.Configuration
    .GetSection(Neo4jOptions.SectionName)
    .Get<Neo4jOptions>() ?? new Neo4jOptions();
var materialTextOptions = builder.Configuration
    .GetSection(GatewayMaterialTextOptions.SectionName)
    .Get<GatewayMaterialTextOptions>() ?? new GatewayMaterialTextOptions();
var gatewayTrustOptions = builder.Configuration
    .GetSection(GatewayTrustOptions.SectionName)
    .Get<GatewayTrustOptions>() ?? new GatewayTrustOptions();
neo4jOptions.Validate();
materialTextOptions.Validate();
gatewayTrustOptions.Validate();
if (builder.Environment.IsProduction() &&
    string.Equals(gatewayTrustOptions.ServiceKey, "moonstone-local-gateway-key", StringComparison.Ordinal))
{
    throw new InvalidOperationException(
        "Gateway:ServiceKey must be changed from the development default in production.");
}

builder.Services.ConfigureHttpJsonOptions(options =>
{
    KnowledgeJsonOptions.Configure(options.SerializerOptions);
});
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(
    options => options.ThrowOnBadRequest = true);
builder.Services.AddMediatR(configuration =>
    configuration.RegisterServicesFromAssemblyContaining<
        CreateGraphBuildCommand>());

builder.Services.AddSingleton(neo4jOptions);
builder.Services.AddSingleton(materialTextOptions);
builder.Services.AddSingleton(gatewayTrustOptions);
builder.Services.AddSingleton<IDriver>(_ =>
    Neo4jDriverFactory.Create(neo4jOptions));
builder.Services.AddSingleton<IKnowledgeRepository, Neo4jKnowledgeRepository>();
// 连续天数、每日任务与阶段报告的读路径（独立接口，不扩 IKnowledgeRepository）
builder.Services.AddSingleton<IStreakRepository, Neo4jKnowledgeRepository>();
builder.Services.AddHttpClient<IMaterialTextClient, GatewayMaterialTextClient>();
builder.Services.AddHttpClient<IStudyProjectScopeClient, GatewayStudyProjectScopeClient>();

builder.Services.AddSingleton<ISystemClock, SystemClock>();
builder.Services.AddSingleton<IChapterSegmenter, ChapterSegmenter>();
builder.Services.AddSingleton<IKnowledgeExtractor, RuleBasedKnowledgeExtractor>();
builder.Services.AddSingleton<AssessmentPlanner>();
builder.Services.AddSingleton<LearningPlanner>();
builder.Services.AddSingleton<MasteryEvidenceUpdater>();

builder.Services.AddSingleton<IGraphBuildQueue, GraphBuildQueue>();
builder.Services.AddHostedService<Neo4jSchemaInitializer>();
// 连续天数相关的自有索引（ReviewLog / StreakSettings）
builder.Services.AddHostedService<Neo4jStreakSchemaHostedService>();
builder.Services.AddHostedService<GraphBuildWorker>();
// 重启会清空内存队列：把上一次运行遗留的 Queued/Running 任务重新排队，
// 否则它们的状态永远停在 RUNNING（详见 GraphBuildRecoveryService）
builder.Services.AddHostedService<GraphBuildRecoveryService>();

var app = builder.Build();
app.UseMiddleware<TraceContextMiddleware>();
app.UseRequestLogging("KnowledgeService");
app.UseMiddleware<ApiExceptionMiddleware>();
app.UseMiddleware<GatewayTrustMiddleware>();

app.MapGet("/", () => Results.Ok(new
{
    service = "KnowledgeService",
    status = "running"
}));
app.MapHealthEndpoints();
app.MapGraphBuildEndpoints();
app.MapKnowledgeGraphEndpoints();
app.MapReviewPlanEndpoints();
app.MapStreakEndpoints();
// 复习调度设置、改期与复习日历（方案 §6.1 / §6.6 / §7.4）
app.MapReviewSchedulerEndpoints();

app.Run();

public partial class Program;
