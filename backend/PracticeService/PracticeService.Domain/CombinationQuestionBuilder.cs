namespace PracticeService.Domain;

/// <summary>
/// 组合题构造（synthesis：单独都懂但从没一起考过）。
/// 只用资料里同时出现两个知识点的句子，把其中一个概念挖空：
/// 这样题目必须同时调动两个知识点，而且答案仍然可以逐字回到原文。
/// </summary>
public static class CombinationQuestionBuilder
{
    private static readonly char[] SentenceSeparators = ['。', '！', '？', '；', '\n', '\r'];

    public static QuestionDraft? TryBuild(PlanGraphPoint first, PlanGraphPoint second, MaterialText material)
    {
        if (first.KnowledgePointId == second.KnowledgePointId) return null;
        var sentence = FindSentence(material.Text, first.Title, second.Title);
        if (sentence is null) return null;
        var start = material.Text.IndexOf(sentence, StringComparison.Ordinal);
        if (start < 0) return null;
        var end = start + sentence.Length;
        var prompt = sentence.Replace(second.Title, "____", StringComparison.Ordinal);
        if (prompt.Contains(second.Title, StringComparison.Ordinal)) return null;
        var source = new SourceReference(material.MaterialId, start, end, material.SourceMapVersion,
            PracticeRules.Sha256(sentence));
        return new QuestionDraft(PracticeQuestionKind.FillBlank, prompt, [], [second.Title],
            $"把「{first.Title}」与「{second.Title}」放在一起考。", 3, 3, second.KnowledgePointId, [source],
            QuestionStatus.Ready)
        {
            Tag = CombinationQuestionRules.QuestionTag,
            Partition = CombinationQuestionRules.ChallengePartition,
            CombinedKnowledgePointIds = [first.KnowledgePointId, second.KnowledgePointId]
        };
    }

    /// <summary>找出同时包含两个知识点标题的句子；标题是子串关系时取较短的那个。</summary>
    internal static string? FindSentence(string text, string firstTitle, string secondTitle)
    {
        var first = (firstTitle ?? string.Empty).Trim();
        var second = (secondTitle ?? string.Empty).Trim();
        if (first.Length < 2 || second.Length < 2) return null;
        var sentences = SplitSentences(text);
        foreach (var sentence in sentences)
        {
            if (sentence.Contains(first, StringComparison.Ordinal) && sentence.Contains(second, StringComparison.Ordinal))
                return sentence;
        }
        return null;
    }

    private static IEnumerable<string> SplitSentences(string text)
    {
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (!SentenceSeparators.Contains(text[index])) continue;
            var sentence = text[start..(index + 1)].Trim();
            if (sentence.Length > 0) yield return sentence;
            start = index + 1;
        }
        var tail = text[start..].Trim();
        if (tail.Length > 0) yield return tail;
    }
}
