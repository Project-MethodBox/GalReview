using MediatR;
using PracticeService.Domain;

namespace PracticeService.Application;

/// <summary>覆盖审计里的一页。</summary>
public sealed record CoveragePage(
    int PageNumber,
    bool Covered,
    string? Reason,
    int TextLength,
    int KnowledgePointCount);

public sealed record CoverageMaterial(
    Guid MaterialId,
    string? SourceFile,
    IReadOnlyList<CoveragePage> Pages,
    int CoveredPages,
    int TotalPages);

public sealed record CoverageAudit(
    IReadOnlyList<CoverageMaterial> Materials,
    int TotalPages,
    int CoveredPages,
    IReadOnlyList<string> UncoveredReasons);

public sealed record CoverageAuditQuery(Guid OwnerUserId, Guid ProjectId) : IRequest<CoverageAudit>;

/// <summary>
/// 覆盖审计（TermFinale 的页级溯源）：每页是否被至少一个知识点引用；
/// 未覆盖页给出原因：NO_TEXT_LAYER（无文字层）、IMAGE_ONLY（纯图）、TOO_SHORT（过短）、
/// NOT_REFERENCED（有正文但没有知识点引用它）。
/// </summary>
public sealed class CoverageAuditHandler(IPracticeRepository repository, IPracticeGateway gateway) :
    IRequestHandler<CoverageAuditQuery, CoverageAudit>
{
    internal const int MinimumMeaningfulTextLength = 30;

    public async Task<CoverageAudit> Handle(CoverageAuditQuery request, CancellationToken cancellationToken)
    {
        var project = PracticeOwnership.Project(request.ProjectId, request.OwnerUserId, repository);
        if (project.GraphId is not Guid graphId)
            throw new PracticeDomainException(422, "PROJECT_GRAPH_REQUIRED", "覆盖审计需要研习册先绑定知识图谱。");

        var scope = await gateway.GetGraphScopeAsync(graphId, request.OwnerUserId, cancellationToken);
        var pointSources = scope.Points
            .SelectMany(point => (point.SourceReferences ?? [])
                .Select(source => (point.KnowledgePointId, source.MaterialId, source.StartOffset, source.EndOffset)))
            .ToArray();

        var materials = await Task.WhenAll(project.MaterialIds.Select(id => gateway.GetMaterialTextAsync(id, cancellationToken)));
        var results = new List<CoverageMaterial>();
        foreach (var material in materials)
        {
            if (material.OwnerUserId != request.OwnerUserId) throw PracticeOwnership.NotFound();
            var sources = pointSources.Where(source => source.MaterialId == material.MaterialId).ToArray();
            var pages = BuildPages(material, sources);
            results.Add(new(material.MaterialId, material.SourceFile, pages,
                pages.Count(page => page.Covered), pages.Count));
        }

        var allPages = results.SelectMany(material => material.Pages).ToArray();
        return new(results, allPages.Length, allPages.Count(page => page.Covered),
            allPages.Where(page => !page.Covered).Select(page => page.Reason ?? "NOT_REFERENCED").Distinct().ToArray());
    }

    internal static IReadOnlyList<CoveragePage> BuildPages(
        MaterialText material,
        IReadOnlyList<(Guid KnowledgePointId, Guid MaterialId, long StartOffset, long EndOffset)> sources)
    {
        var pages = new List<(int Number, long Start, long End, int TextLength, bool HasImage)>();
        if (material.Spans.Count == 0)
        {
            // 没有页信息的资料（纯文本）整体算一页。
            pages.Add((1, 0, material.Text.Length, material.Text.Length,
                material.Blocks.Any(block => IsImage(block.Kind))));
        }
        else
        {
            foreach (var group in material.Spans.GroupBy(span => span.PageNumber ?? 1).OrderBy(group => group.Key))
            {
                var start = group.Min(span => span.StartOffset);
                var end = group.Max(span => span.EndOffset);
                var length = group.Sum(span => Math.Max(0, Math.Min(span.EndOffset, material.Text.Length) - Math.Min(span.StartOffset, material.Text.Length)));
                var page = group.Key;
                var hasImage = material.Blocks.Any(block => (block.PageNumber ?? 1) == page && IsImage(block.Kind));
                pages.Add((page, start, end, (int)length, hasImage));
            }
        }

        return pages.Select(page =>
        {
            var covered = sources.Count(source =>
                source.StartOffset < page.End && source.EndOffset > page.Start);
            return new CoveragePage(page.Number, covered > 0, covered > 0 ? null : Reason(page), page.TextLength, covered);
        }).ToArray();
    }

    private static string Reason((int Number, long Start, long End, int TextLength, bool HasImage) page)
    {
        if (page.TextLength <= 0) return page.HasImage ? "IMAGE_ONLY" : "NO_TEXT_LAYER";
        if (page.TextLength < MinimumMeaningfulTextLength) return "TOO_SHORT";
        return "NOT_REFERENCED";
    }

    private static bool IsImage(string kind) =>
        kind.Contains("image", StringComparison.OrdinalIgnoreCase)
        || kind.Contains("figure", StringComparison.OrdinalIgnoreCase)
        || kind.Contains("picture", StringComparison.OrdinalIgnoreCase);
}
