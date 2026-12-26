using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PracticeService.Application;
using PracticeService.Domain;
using System.Net.Http.Json;
using System.Text.Json;

namespace PracticeService.Persistence;

public sealed class GatewayClient(IHttpClientFactory clients, IConfiguration configuration, ILogger<GatewayClient> logger) : IPracticeGateway, ICreditBilling
{
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private string ServiceName => configuration["Gateway:ServiceName"] ?? "PracticeService";
    private string ServiceKey => configuration["Gateway:ServiceKey"] ?? throw new InvalidOperationException("Gateway:ServiceKey must be configured.");
    public async Task<PlanGraphSnapshot> GetPlanAsync(Guid planId, string snapshot, CancellationToken ct)
    {
        using var request = Create(HttpMethod.Get, $"/internal/v1/review-plans/{planId:D}/graph?snapshotVersion={Uri.EscapeDataString(snapshot)}");
        using var response = await clients.CreateClient("gateway").SendAsync(request, ct); var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, body, "读取 PlanGraph 失败。");
        using var document = JsonDocument.Parse(body); var data = document.RootElement.GetProperty("data"); var points = new List<PlanGraphPoint>();
        foreach (var node in data.GetProperty("nodes").EnumerateArray())
        {
            if (node.TryGetProperty("questionTarget", out var target) && !target.GetBoolean()) continue;
            if (!node.GetProperty("pointId").TryGetGuid(out var id)) continue;
            points.Add(new PlanGraphPoint(
                id,
                node.GetProperty("chapterId").GetGuid(),
                node.GetProperty("title").GetString() ?? string.Empty,
                node.GetProperty("summary").GetString() ?? string.Empty,
                node.GetProperty("tags").EnumerateArray().Select(tag => tag.GetString() ?? string.Empty).Where(tag => tag.Length > 0).ToArray(),
                node.GetProperty("weight").GetDouble(),
                node.GetProperty("coversPointIds").EnumerateArray().Select(point => point.GetGuid()).ToArray()));
        }
        return new PlanGraphSnapshot(
            data.GetProperty("reviewPlanId").GetGuid(),
            data.GetProperty("snapshotVersion").GetString() ?? string.Empty,
            data.GetProperty("graphId").GetGuid(),
            data.GetProperty("ownerUserId").GetGuid(),
            data.GetProperty("status").GetString() ?? string.Empty,
            data.GetProperty("algorithmVersion").GetString() ?? string.Empty,
            points.OrderByDescending(point => point.Weight).ThenBy(point => point.KnowledgePointId).ToArray());
    }
    public async Task<object> SubmitEvidenceAsync(PracticeSession session, IReadOnlyList<PracticeQuestion> questions, Guid resultId, Guid key, CancellationToken ct)
    {
        if (session.ReviewPlanId is null || string.IsNullOrWhiteSpace(session.SnapshotVersion)) return new { skipped = true, reason = "NO_PLAN" };
        var decidedAnswers = session.Answers.Where(answer => answer.GradingStatus == GradingStatus.Decided).ToArray();
        if (decidedAnswers.Length == 0) return new { skipped = true, reason = "NO_DECISIVE_ANSWERS" };
        var completedAt = DateTimeOffset.UtcNow;
        var payload = new { resultId, idempotencyKey = key, reviewPlanId = session.ReviewPlanId, snapshotVersion = session.SnapshotVersion,
            sessionId = session.SessionId, packageId = session.QuestionBankId, userId = session.OwnerUserId, completedAt,
            durationSeconds = Math.Min(86400, Math.Max(0, session.Answers.Sum(x => x.ResponseTimeMs) / 1000)),
            answerResults = decidedAnswers.Select(answer => { var question = questions.Single(x => x.QuestionId == answer.QuestionId); return new {
                attemptId = answer.AttemptId, questionId = answer.QuestionId, knowledgePointId = question.KnowledgePointId,
                answerKind = question.Kind switch { PracticeQuestionKind.SingleChoice => "CHOICE", PracticeQuestionKind.FillBlank => "FILL_BLANK", PracticeQuestionKind.TrueFalse => "TRUE_FALSE", PracticeQuestionKind.Cloze => "CLOZE", _ => "SHORT_ANSWER" },
                kind = session.EvidenceKind,
                correct = answer.Correct, quality = answer.Quality, responseTimeMs = answer.ResponseTimeMs, hintsUsed = 0,
                attemptNumber = answer.AttemptNumber, occurredAt = answer.AnsweredAt }; }).ToArray() };
        using var request = Create(HttpMethod.Put, $"/internal/v1/review-evidence/{resultId:D}"); request.Content = JsonContent.Create(payload, options: _json);
        using var response = await clients.CreateClient("gateway").SendAsync(request, ct); var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, body, "提交学习证据失败。");
        return JsonSerializer.Deserialize<object>(body, _json) ?? new { };
    }
    public async Task<MaterialText> GetMaterialTextAsync(Guid materialId, CancellationToken ct)
    {
        using var request = Create(HttpMethod.Get, $"/internal/v1/materials/{materialId:D}/extracted-text");
        using var response = await clients.CreateClient("gateway").SendAsync(request, ct); var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, body, "读取资料规范化文本失败。");
        using var document = JsonDocument.Parse(body); var data = document.RootElement.GetProperty("data");
        return new MaterialText(data.GetProperty("materialId").GetGuid(), data.GetProperty("ownerUserId").GetGuid(), data.GetProperty("text").GetString() ?? string.Empty,
            data.GetProperty("textChecksum").GetString() ?? string.Empty, data.GetProperty("sourceMapVersion").GetString() ?? "1")
        {
            Spans = ReadSpans(data),
            Blocks = ReadBlocks(data),
            SourceFile = ReadOriginalFileName(data)
        };
    }

    /// <summary>解析资料来源片段：页码与来源标签是页级覆盖审计与引用页码的唯一依据。</summary>
    private static IReadOnlyList<MaterialTextSpan> ReadSpans(JsonElement data)
    {
        if (!data.TryGetProperty("sourceMap", out var raw) || raw.ValueKind != JsonValueKind.Array) return [];
        var spans = new List<MaterialTextSpan>();
        foreach (var span in raw.EnumerateArray())
        {
            var start = span.TryGetProperty("startOffset", out var startValue) && startValue.TryGetInt64(out var startOffset) ? startOffset : 0;
            var end = span.TryGetProperty("endOffset", out var endValue) && endValue.TryGetInt64(out var endOffset) ? endOffset : start;
            var page = span.TryGetProperty("pageNumber", out var pageValue) && pageValue.ValueKind == JsonValueKind.Number && pageValue.TryGetInt32(out var pageNumber) ? pageNumber : (int?)null;
            var label = span.TryGetProperty("sourceLabel", out var labelValue) && labelValue.ValueKind == JsonValueKind.String ? labelValue.GetString() : null;
            spans.Add(new(start, end, page, label));
        }
        return spans;
    }

    /// <summary>解析资料文档块：用于判断某页是纯图还是有文字层。</summary>
    private static IReadOnlyList<MaterialTextBlock> ReadBlocks(JsonElement data)
    {
        if (!data.TryGetProperty("blocks", out var raw) || raw.ValueKind != JsonValueKind.Array) return [];
        var blocks = new List<MaterialTextBlock>();
        foreach (var block in raw.EnumerateArray())
        {
            var kind = block.TryGetProperty("kind", out var kindValue) && kindValue.ValueKind == JsonValueKind.String ? kindValue.GetString() ?? "PARAGRAPH" : "PARAGRAPH";
            if (!block.TryGetProperty("source", out var source) || source.ValueKind != JsonValueKind.Object) continue;
            var start = source.TryGetProperty("startOffset", out var startValue) && startValue.TryGetInt64(out var startOffset) ? startOffset : 0;
            var end = source.TryGetProperty("endOffset", out var endValue) && endValue.TryGetInt64(out var endOffset) ? endOffset : start;
            var page = source.TryGetProperty("pageNumber", out var pageValue) && pageValue.ValueKind == JsonValueKind.Number && pageValue.TryGetInt32(out var pageNumber) ? pageNumber : (int?)null;
            blocks.Add(new(kind, start, end, page));
        }
        return blocks;
    }

    /// <summary>内部契约未提供原始文件名时返回 null，引用里退回用资料 id 作为来源标识。</summary>
    private static string? ReadOriginalFileName(JsonElement data) =>
        data.TryGetProperty("originalFileName", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public async Task<KnowledgeGraphScope> GetGraphScopeAsync(Guid graphId, Guid ownerUserId, CancellationToken ct)
    {
        using var request = Create(HttpMethod.Get, $"/internal/v1/knowledge-graphs/{graphId:D}/scope?ownerUserId={ownerUserId:D}");
        using var response = await clients.CreateClient("gateway").SendAsync(request, ct); var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, body, "读取研习册图谱归属失败。");
        using var document = JsonDocument.Parse(body); var data = document.RootElement.GetProperty("data");
        var points = data.TryGetProperty("points", out var rawPoints) && rawPoints.ValueKind == JsonValueKind.Array
            ? rawPoints.EnumerateArray().Select(point =>
            {
                var pointId = point.GetProperty("pointId").GetGuid();
                return new PlanGraphPoint(
                    pointId,
                    point.GetProperty("chapterId").GetGuid(),
                    point.GetProperty("title").GetString() ?? string.Empty,
                    point.GetProperty("summary").GetString() ?? string.Empty,
                    point.GetProperty("tags").EnumerateArray().Select(tag => tag.GetString() ?? string.Empty).Where(tag => tag.Length > 0).ToArray(),
                    0,
                    [pointId],
                    point.TryGetProperty("sourceReferences", out var rawSources) && rawSources.ValueKind == JsonValueKind.Array
                        ? rawSources.EnumerateArray().Select(source => new KnowledgePointSource(
                            source.GetProperty("materialId").GetGuid(),
                            source.GetProperty("startOffset").GetInt64(),
                            source.GetProperty("endOffset").GetInt64())).ToArray()
                        : []);
            }).ToArray()
            : [];
        return new KnowledgeGraphScope(data.GetProperty("graphId").GetGuid(), data.GetProperty("materialId").GetGuid(),
            data.TryGetProperty("studyProjectId", out var projectId) && projectId.ValueKind != JsonValueKind.Null ? projectId.GetGuid() : null,
            data.GetProperty("ownerUserId").GetGuid(), points);
    }
    public async Task ReserveAsync(Guid userId, Guid operationId, string operationType, long estimatedTokenUnits, CancellationToken ct)
    {
        using var request = Create(HttpMethod.Post, "/internal/v1/credits/reservations");
        request.Content = JsonContent.Create(new { userId, operationId, operationType, estimatedTokenUnits }, options: _json);
        await SendCreditAsync(request, ct, "credits 预授权失败。");
    }
    public async Task SettleAsync(Guid operationId, long actualTokenUnits, CancellationToken ct)
    {
        using var request = Create(HttpMethod.Post, $"/internal/v1/credits/reservations/{operationId:D}/settlement");
        request.Content = JsonContent.Create(new { actualTokenUnits }, options: _json);
        await SendCreditAsync(request, ct, "credits 结算失败。");
    }
    public async Task ReleaseAsync(Guid operationId, CancellationToken ct)
    {
        using var request = Create(HttpMethod.Post, $"/internal/v1/credits/reservations/{operationId:D}/release");
        await SendCreditAsync(request, ct, "credits 预授权释放失败。");
    }
    private async Task SendCreditAsync(HttpRequestMessage request, CancellationToken ct, string fallback)
    {
        using var response = await clients.CreateClient("gateway").SendAsync(request, ct); var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, body, fallback);
    }
    private HttpRequestMessage Create(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path); request.Headers.TryAddWithoutValidation("X-Service-Name", ServiceName); request.Headers.TryAddWithoutValidation("X-Service-Key", ServiceKey);
        // 跨服务透传：缺省取请求级 TraceFlow，后台任务未设置时生成新 id
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", TraceFlow.Current ?? Guid.NewGuid().ToString("N"));
        return request;
    }
    private PracticeDomainException Failure(System.Net.HttpStatusCode status, string body, string fallback)
    {
        logger.LogWarning("Gateway call failed: {Status} {Body}", (int)status, body.Length > 2000 ? body[..2000] : body);
        try { using var doc = JsonDocument.Parse(body); var error = doc.RootElement.GetProperty("error"); object details = error.TryGetProperty("details", out var rawDetails) ? rawDetails.Clone() : new { }; return new((int)status, error.GetProperty("code").GetString() ?? "UPSTREAM_ERROR", error.GetProperty("message").GetString() ?? fallback, details); }
        catch { return new((int)status, "UPSTREAM_ERROR", fallback); }
    }
}
