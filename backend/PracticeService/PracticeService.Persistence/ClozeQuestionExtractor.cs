using PracticeService.Application;
using PracticeService.Domain;

namespace PracticeService.Persistence;

/// <summary>
/// 挖空题生成（osr 的一种语法：{{c1::答案}}）。
/// 只在有引用的陈述句上挖一个空：把知识点标题换成空格，答案仍然是原文里的词，
/// 因此判分可以复用 FillBlankAnswerEquivalence，渲染也可以在答后揭示原句。
/// </summary>
internal static class ClozeQuestionExtractor
{
    private static readonly char[] SentenceSeparators = ['。', '！', '？', '；', '\n', '\r'];

    internal static IReadOnlyList<QuestionDraft> Extract(
        IReadOnlyList<MaterialText> materials,
        IReadOnlyList<PlanGraphPoint> points,
        List<PracticeJobDiagnostic> diagnostics)
    {
        var drafts = new List<QuestionDraft>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var material in materials)
        {
            foreach (var sentence in SplitSentences(material.Text))
            {
                foreach (var point in points)
                {
                    var title = (point.Title ?? string.Empty).Trim();
                    if (title.Length < 2 || !sentence.Contains(title, StringComparison.Ordinal)) continue;
                    if (!ClozeQuestion.TryCreate(sentence, title, out var prompt)) continue;
                    var key = $"{point.KnowledgePointId:D}:{title}";
                    if (!seen.Add(key)) continue;
                    var start = material.Text.IndexOf(sentence, StringComparison.Ordinal);
                    if (start < 0) continue;
                    var end = start + sentence.Length;
                    var source = new SourceReference(material.MaterialId, start, end, material.SourceMapVersion,
                        PracticeRules.Sha256(sentence));
                    drafts.Add(new QuestionDraft(PracticeQuestionKind.Cloze, prompt, [], [title],
                        "按资料原文挖空。", 2, 2, point.KnowledgePointId, [source], QuestionStatus.Ready));
                }
            }
        }
        if (drafts.Count == 0)
            diagnostics.Add(new(null, "CLOZE_SOURCE_NOT_FOUND",
                "资料里没有同时带有知识点标题的可挖空句子，未生成挖空题。", false));
        return drafts;
    }

    private static IEnumerable<string> SplitSentences(string text)
    {
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (!SentenceSeparators.Contains(text[index])) continue;
            var sentence = text[start..(index + 1)].Trim();
            if (sentence.Length >= 8) yield return sentence;
            start = index + 1;
        }
        var tail = text[start..].Trim();
        if (tail.Length >= 8) yield return tail;
    }
}
