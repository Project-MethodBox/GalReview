using System.Text;

namespace PracticeService.Domain;

/// <summary>字符级比对结果：对、错、缺。diff 只做展示，不参与判分。</summary>
public enum AnswerDiffStatus { Correct, Wrong, Missing }

public sealed record AnswerDiffCharacter(char Character, AnswerDiffStatus Status);

public sealed record AnswerDiff(
    IReadOnlyList<AnswerDiffCharacter> Characters,
    int CorrectCount,
    int WrongCount,
    int MissingCount);

/// <summary>
/// 用最长公共子序列把用户答案与期望答案对齐：对齐上的字符记为「对」，未对齐的用户字符记为「错」，
/// 未对齐的期望字符记为「缺」。比较前做 NFKC 规范化并忽略大小写，全半角与大小写差异不会被误判为错，
/// 但真正用错的字符仍会显示为「错」。
/// </summary>
public static class AnswerCharacterDiff
{
    public static AnswerDiff Compute(string? actual, string? expected)
    {
        var left = Normalize(actual);
        var right = Normalize(expected);
        var characters = new List<AnswerDiffCharacter>(left.Length + right.Length);
        var table = BuildLcs(left, right);
        int i = 0, j = 0;
        while (i < left.Length && j < right.Length)
        {
            if (char.ToLowerInvariant(left[i]) == char.ToLowerInvariant(right[j]))
            {
                characters.Add(new(left[i], AnswerDiffStatus.Correct));
                i++; j++;
            }
            else if (table[i + 1, j] >= table[i, j + 1])
            {
                characters.Add(new(left[i], AnswerDiffStatus.Wrong));
                i++;
            }
            else
            {
                characters.Add(new(right[j], AnswerDiffStatus.Missing));
                j++;
            }
        }
        while (i < left.Length) { characters.Add(new(left[i], AnswerDiffStatus.Wrong)); i++; }
        while (j < right.Length) { characters.Add(new(right[j], AnswerDiffStatus.Missing)); j++; }
        return new(characters,
            characters.Count(x => x.Status == AnswerDiffStatus.Correct),
            characters.Count(x => x.Status == AnswerDiffStatus.Wrong),
            characters.Count(x => x.Status == AnswerDiffStatus.Missing));
    }

    private static int[,] BuildLcs(string left, string right)
    {
        var table = new int[left.Length + 1, right.Length + 1];
        for (var i = left.Length - 1; i >= 0; i--)
        {
            for (var j = right.Length - 1; j >= 0; j--)
            {
                table[i, j] = char.ToLowerInvariant(left[i]) == char.ToLowerInvariant(right[j])
                    ? table[i + 1, j + 1] + 1
                    : Math.Max(table[i + 1, j], table[i, j + 1]);
            }
        }
        return table;
    }

    private static string Normalize(string? value) =>
        (value ?? string.Empty).Normalize(NormalizationForm.FormKC);
}
