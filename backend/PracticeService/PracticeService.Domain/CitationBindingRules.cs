namespace PracticeService.Domain;

/// <summary>引用三要素（PrepPilot）：上下文 id、来源文件、页码或幻灯片号。</summary>
public sealed record CitationRef(string ContextId, string SourceFile, int? Page, int? Slide);

public sealed record CitationBindingResult(CitationRef? Citation, bool EvidenceSupported, string? FailureReason)
{
    public bool Bound => Citation is not null;
}

/// <summary>
/// 每道题都必须绑定到一段真实的检索结果：渲染端只展示检索到的原文片段，
/// 不展示模型自己写的引用句（PrepPilot）。绑定不上证据的题只能进待复核，不能进正式题库。
/// </summary>
public static class CitationBindingRules
{
    public const string EvidenceWarning = "evidence_warning";

    public static CitationBindingResult Bind(
        PracticeQuestionKind kind,
        IReadOnlyList<QuestionOption> options,
        IReadOnlyList<string> answers,
        string? evidence,
        Guid materialId,
        string? sourceFile,
        long startOffset,
        long endOffset,
        IReadOnlyList<MaterialTextSpan> spans)
    {
        if (materialId == Guid.Empty)
            return new(null, false, "缺少可绑定的资料上下文。");
        var citation = new CitationRef(
            materialId.ToString("D"),
            string.IsNullOrWhiteSpace(sourceFile) ? materialId.ToString("D") : sourceFile.Trim(),
            ResolvePage(spans, startOffset, endOffset),
            ResolveSlide(spans, startOffset, endOffset));
        var supported = EvidenceSupports(kind, options, answers, evidence);
        return new(citation, supported, supported ? null : "引用片段中没有可以支持标准答案的线索。");
    }

    /// <summary>找出覆盖该引用区间的片段所对应的页码；没有页信息时返回 null，不猜测页码。</summary>
    public static int? ResolvePage(IReadOnlyList<MaterialTextSpan> spans, long startOffset, long endOffset)
    {
        if (spans is null || spans.Count == 0) return null;
        var covering = spans.FirstOrDefault(span =>
            span.StartOffset < endOffset && span.EndOffset > startOffset && span.PageNumber.HasValue);
        return covering?.PageNumber;
    }

    /// <summary>幻灯片号只有来源明确标注 slide 时才给出，否则为 null。</summary>
    public static int? ResolveSlide(IReadOnlyList<MaterialTextSpan> spans, long startOffset, long endOffset)
    {
        if (spans is null || spans.Count == 0) return null;
        foreach (var span in spans.Where(span => span.StartOffset < endOffset && span.EndOffset > startOffset))
        {
            var label = span.SourceLabel;
            if (string.IsNullOrWhiteSpace(label)) continue;
            if (!label.Contains("slide", StringComparison.OrdinalIgnoreCase)) continue;
            var digits = new string(label.Where(char.IsDigit).ToArray());
            if (digits.Length > 0 && int.TryParse(digits, out var slide)) return slide;
        }
        return null;
    }

    /// <summary>引用片段是否确含答案线索；与校验器使用同一套口径，避免两处判断互相打架。</summary>
    public static bool EvidenceSupports(
        PracticeQuestionKind kind,
        IReadOnlyList<QuestionOption> options,
        IReadOnlyList<string> answers,
        string? evidence)
    {
        var normalizedEvidence = Normalize(evidence);
        if (normalizedEvidence.Length == 0 || answers.Count == 0) return false;
        if (kind == PracticeQuestionKind.SingleChoice)
        {
            var answerId = PracticeRules.NormalizeOptionId(answers[0]);
            var answerOption = options.SingleOrDefault(option =>
                string.Equals(PracticeRules.NormalizeOptionId(option.Id), answerId, StringComparison.Ordinal));
            if (answerOption is null) return false;
            var normalizedText = Normalize(answerOption.Text);
            return (normalizedText.Length > 0 && normalizedEvidence.Contains(normalizedText, StringComparison.Ordinal))
                || normalizedEvidence.Contains(Normalize(answerId), StringComparison.Ordinal);
        }
        return answers.All(answer => Normalize(answer).Length > 0
            && normalizedEvidence.Contains(Normalize(answer), StringComparison.Ordinal));
    }

    private static string Normalize(string? value) =>
        new((value ?? string.Empty).Normalize(System.Text.NormalizationForm.FormC)
            .Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
