using System.Globalization;
using KnowledgeService.API.Contracts;
using KnowledgeService.API.Infrastructure;
using KnowledgeService.Application.Exceptions;
using KnowledgeService.Application.Features.Scheduling;
using MediatR;

namespace KnowledgeService.API.Endpoints;

/// <summary>
/// 研习册级调度设置、改期与复习日历。
/// 全部按用户隔离：同一册在不同用户下各自独立。
/// </summary>
internal static class ReviewSchedulerEndpoints
{
    public static IEndpointRouteBuilder MapReviewSchedulerEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/api/v1/study-projects/{studyProjectId:guid}/review-scheduler",
            async (
                Guid studyProjectId,
                HttpContext context,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var settings = await sender.Send(
                    new GetReviewSchedulerSettingsQuery(
                        studyProjectId,
                        RequestIdentity.RequireUserId(context)),
                    cancellationToken);
                return ApiResults.Success(
                    context,
                    ReviewSchedulerSettingsResponse.From(settings));
            });

        endpoints.MapPut(
            "/api/v1/study-projects/{studyProjectId:guid}/review-scheduler",
            async (
                Guid studyProjectId,
                UpdateReviewSchedulerSettingsRequest request,
                HttpContext context,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var settings = await sender.Send(
                    new UpdateReviewSchedulerSettingsCommand(
                        studyProjectId,
                        RequestIdentity.RequireUserId(context),
                        request.Scheduler,
                        request.DesiredRetention,
                        request.DailyNew,
                        request.DailyReview,
                        request.FastAnswerSeconds),
                    cancellationToken);
                return ApiResults.Success(
                    context,
                    ReviewSchedulerSettingsResponse.From(settings));
            });

        endpoints.MapPost(
            "/api/v1/study-projects/{studyProjectId:guid}/review-adjustments",
            async (
                Guid studyProjectId,
                ReviewAdjustmentRequest request,
                HttpContext context,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new CreateReviewAdjustmentCommand(
                        studyProjectId,
                        RequestIdentity.RequireUserId(context),
                        request.PointId,
                        request.PostponeDays,
                        request.Reason),
                    cancellationToken);
                return ApiResults.Success(
                    context,
                    ReviewAdjustmentResponse.From(result));
            });

        endpoints.MapGet(
            "/api/v1/study-projects/{studyProjectId:guid}/review-calendar",
            async (
                Guid studyProjectId,
                string? from,
                string? to,
                HttpContext context,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var calendar = await sender.Send(
                    new GetReviewCalendarQuery(
                        studyProjectId,
                        RequestIdentity.RequireUserId(context),
                        ParseDate(from, "from"),
                        ParseDate(to, "to")),
                    cancellationToken);
                return ApiResults.Success(
                    context,
                    calendar.Days
                        .Select(ReviewCalendarDayResponse.From)
                        .ToArray());
            });

        return endpoints;
    }

    private static DateOnly ParseDate(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new KnowledgeServiceException(
                400,
                "REVIEW_CALENDAR_RANGE_INVALID",
                $"{name} 必须是 YYYY-MM-DD。");
        }

        if (!DateOnly.TryParseExact(
                value.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            throw new KnowledgeServiceException(
                400,
                "REVIEW_CALENDAR_RANGE_INVALID",
                $"{name} 必须是 YYYY-MM-DD。");
        }

        return parsed;
    }
}
