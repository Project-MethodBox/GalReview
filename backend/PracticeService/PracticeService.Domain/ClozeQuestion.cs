using System.Text.RegularExpressions;

namespace PracticeService.Domain;

/// <summary>
/// 挖空题在渲染端需要三样东西：带空格的题干、期望答案与答后揭示的原文句子。
/// </summary>
public sealed record ClozePrompt(string BlankedPrompt, string ExpectedAnswer, string OriginalSentence);

/// <summary>
/// 挖空题只保留 <c>{{c1::答案}}</c> 一种语法（osr 的教训：多语法会让渲染端找不到唯一的空格，
/// 也会让判分端拿不到唯一的期望答案）。空格数量必须恰好为 1。
/// </summary>
public static class ClozeQuestion
{
    /// <summary>渲染端用下划线表示空格，答案不出现在题干里。</summary>
    public const string BlankMarker = "____";

    private static readonly Regex ClozePattern = new(@"\{\{c1::(?<answer>[^{}]*)\}\}", RegexOptions.Compiled);

    public static int CountBlanks(string? prompt) => ClozePattern.Matches(prompt ?? string.Empty).Count;

    /// <summary>解析挖空题干；空格不唯一、为空或语法错误时返回 null。</summary>
    public static ClozePrompt? Read(string? prompt)
    {
        if (string.IsNullOrEmpty(prompt)) return null;
        var matches = ClozePattern.Matches(prompt);
        if (matches.Count != 1) return null;
        var match = matches[0];
        var answer = match.Groups["answer"].Value.Trim();
        if (answer.Length == 0) return null;
        var blanked = prompt[..match.Index] + BlankMarker + prompt[(match.Index + match.Length)..];
        return new(blanked, answer, ExtractSentence(prompt, match.Index));
    }

    /// <summary>用一句原文与其中一个关键短语生成挖空题干；短语必须逐字出现在该句里，否则不生成。</summary>
    public static bool TryCreate(string? sentence, string? answer, out string prompt)
    {
        prompt = string.Empty;
        var term = (answer ?? string.Empty).Trim();
        if (term.Length == 0 || string.IsNullOrEmpty(sentence)) return false;
        var index = sentence.IndexOf(term, StringComparison.Ordinal);
        if (index < 0) return false;
        prompt = sentence[..index] + "{{c1::" + term + "}}" + sentence[(index + term.Length)..];
        return true;
    }

    private static string ExtractSentence(string prompt, int blankIndex)
    {
        var separators = new[] { '。', '！', '？', '\n', '\r', '；', ';' };
        var start = blankIndex;
        while (start > 0 && !separators.Contains(prompt[start - 1])) start--;
        var end = blankIndex;
        while (end < prompt.Length && !separators.Contains(prompt[end])) end++;
        return prompt[start..end].Trim();
    }
}
