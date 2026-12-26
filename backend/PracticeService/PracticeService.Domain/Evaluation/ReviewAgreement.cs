using PracticeService.Domain.Evaluation;

namespace PracticeService.Domain.Evaluation;

/// <summary>
/// 评审间一致性（IAA）报告（方案 §10.4 / §10.5）。
///
/// 含一致率、Cohen's κ 与分歧清单；分歧清单用于人工复核，不做自动平均。
/// </summary>
public sealed record ReviewAgreementReport(
    int SampleCount,
    double AgreementRate,
    double CohensKappa,
    IReadOnlyList<ReviewDisagreement> Disagreements)
{
    /// <summary>是否存在需要人工处理的分歧。</summary>
    public bool HasDisagreement => Disagreements.Count > 0;
}

/// <summary>
/// 一条分歧。
/// </summary>
public sealed record ReviewDisagreement(
    int Index,
    string FirstVerdict,
    string SecondVerdict);

/// <summary>
/// 双评审一致性报告的构造。
/// </summary>
public static class ReviewAgreement
{
    /// <summary>
    /// 比较两位评审的逐条结论。
    /// </summary>
    /// <param name="first">第一位评审的逐条结论。</param>
    /// <param name="second">第二位评审的逐条结论。</param>
    /// <param name="disagreementLimit">分歧清单最多保留多少条（避免报告爆炸）。</param>
    public static ReviewAgreementReport Build(
        IReadOnlyList<string> first,
        IReadOnlyList<string> second,
        int disagreementLimit = 50)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Count != second.Count)
        {
            throw new ArgumentException("两位评审的结论数量必须一致。", nameof(second));
        }

        if (first.Count == 0)
        {
            return new ReviewAgreementReport(0, 0, 0, Array.Empty<ReviewDisagreement>());
        }

        var agreements = 0;
        var disagreements = new List<ReviewDisagreement>();
        for (var index = 0; index < first.Count; index++)
        {
            if (string.Equals(first[index], second[index], StringComparison.Ordinal))
            {
                agreements += 1;
            }
            else if (disagreements.Count < disagreementLimit)
            {
                disagreements.Add(new ReviewDisagreement(index, first[index], second[index]));
            }
        }

        return new ReviewAgreementReport(
            first.Count,
            (double)agreements / first.Count,
            ScoringStatistics.CohensKappa(first, second),
            disagreements);
    }
}
