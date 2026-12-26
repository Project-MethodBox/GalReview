using KnowledgeService.API.Infrastructure;
using KnowledgeService.Application.Streaks;
using MediatR;

namespace KnowledgeService.API.Endpoints;

/// <summary>
/// 连续天数 / 每日任务 / 阶段报告接口。
/// 全部按当前用户隔离（Gateway 注入 X-User-Id），不做排行榜、不做兑换、不返回积分。
/// </summary>
internal static class StreakEndpoints
{
    public static IEndpointRouteBuilder MapStreakEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/api/v1/streaks",
            async (
                HttpContext context,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var view = await sender.Send(
                    new GetStreakQuery(
                        RequestIdentity.RequireUserId(context)),
                    cancellationToken);
                return ApiResults.Success(context, view);
            });

        endpoints.MapGet(
            "/api/v1/study-projects/{studyProjectId:guid}/daily-tasks",
            async (
                Guid studyProjectId,
                HttpContext context,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var view = await sender.Send(
                    new GetDailyTasksQuery(
                        studyProjectId,
                        RequestIdentity.RequireUserId(context)),
                    cancellationToken);
                return ApiResults.Success(context, new { tasks = view.Tasks });
            });

        endpoints.MapGet(
            "/api/v1/study-projects/{studyProjectId:guid}/stage-reports",
            async (
                Guid studyProjectId,
                int? days,
                HttpContext context,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var report = await sender.Send(
                    new GetStageReportQuery(
                        studyProjectId,
                        RequestIdentity.RequireUserId(context),
                        days ?? 14),
                    cancellationToken);
                return ApiResults.Success(context, report);
            });

        endpoints.MapPut(
            "/api/v1/streaks/settings",
            async (
                UpdateStreakSettingsRequest request,
                HttpContext context,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var settings = await sender.Send(
                    new UpdateStreakSettingsCommand(
                        RequestIdentity.RequireUserId(context),
                        request.Timezone,
                        request.FreezeEnabled,
                        request.FreezeTokensPerMonth,
                        request.BackfillEnabled),
                    cancellationToken);
                return ApiResults.Success(context, settings);
            });

        return endpoints;
    }
}

/// <summary>
/// 连续天数设置请求。只传要改的字段，其余保持原值。
/// </summary>
/// <param name="Timezone">IANA 时区名，例如 Asia/Shanghai。</param>
/// <param name="FreezeEnabled">是否启用冻结券。</param>
/// <param name="FreezeTokensPerMonth">每月冻结券张数。</param>
/// <param name="BackfillEnabled">是否允许补记昨天。</param>
public sealed record UpdateStreakSettingsRequest(
    string? Timezone = null,
    bool? FreezeEnabled = null,
    int? FreezeTokensPerMonth = null,
    bool? BackfillEnabled = null);
