namespace PracticeService.Domain.Evaluation;

/// <summary>
/// 单个格子（学科 × 题型）的判分统计（方案 §10.6 幻觉地图）。
/// </summary>
public sealed record HallucinationCell(
    string Subject,
    string QuestionKind,
    int SampleCount,
    int GroundedCount,
    int AbstainedCount,
    int UnsupportedCount)
{
    /// <summary>无依据率：判为「无依据」的样本占比。</summary>
    public double UnsupportedRate => SampleCount == 0 ? 0 : (double)UnsupportedCount / SampleCount;

    /// <summary>拒判率：证据不足未下结论的样本占比。</summary>
    public double AbstentionRate => SampleCount == 0 ? 0 : (double)AbstainedCount / SampleCount;

    /// <summary>有依据率：既能下结论又有依据的样本占比。</summary>
    public double GroundedRate => SampleCount == 0 ? 0 : (double)GroundedCount / SampleCount;
}

/// <summary>
/// 一次判分观测。
/// </summary>
public sealed record JudgeObservation(
    string Subject,
    string QuestionKind,
    bool Grounded,
    bool Abstained,
    bool Unsupported);

/// <summary>
/// 幻觉地图（方案 §10.6）。
///
/// 管理员观测台用：按学科 × 题型统计「无依据率 / 拒判率」。
/// 这里只做聚合，不做因果解释——热力图要能复现，就不能掺入隐式权重。
/// </summary>
public static class HallucinationMap
{
    public static IReadOnlyList<HallucinationCell> Build(IEnumerable<JudgeObservation> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);
        return observations
            .GroupBy(
                observation => (observation.Subject, observation.QuestionKind),
                ObservationKeyComparer.Instance)
            .Select(group =>
            {
                var samples = group.ToArray();
                return new HallucinationCell(
                    group.Key.Subject,
                    group.Key.QuestionKind,
                    samples.Length,
                    samples.Count(sample => sample.Grounded),
                    samples.Count(sample => sample.Abstained),
                    samples.Count(sample => sample.Unsupported));
            })
            .OrderBy(cell => cell.Subject, StringComparer.Ordinal)
            .ThenBy(cell => cell.QuestionKind, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// 整体无依据率与拒判率：给观测台顶部的两个总数用。
    /// </summary>
    public static (double UnsupportedRate, double AbstentionRate) Overall(
        IEnumerable<JudgeObservation> observations)
    {
        var samples = observations?.ToArray() ?? Array.Empty<JudgeObservation>();
        if (samples.Length == 0)
        {
            return (0, 0);
        }

        return (
            (double)samples.Count(sample => sample.Unsupported) / samples.Length,
            (double)samples.Count(sample => sample.Abstained) / samples.Length);
    }

    private sealed class ObservationKeyComparer : IEqualityComparer<(string Subject, string QuestionKind)>
    {
        public static ObservationKeyComparer Instance { get; } = new();

        public bool Equals((string Subject, string QuestionKind) x, (string Subject, string QuestionKind) y) =>
            string.Equals(x.Subject, y.Subject, StringComparison.Ordinal) &&
            string.Equals(x.QuestionKind, y.QuestionKind, StringComparison.Ordinal);

        public int GetHashCode((string Subject, string QuestionKind) obj) =>
            HashCode.Combine(
                obj.Subject is null ? 0 : StringComparer.Ordinal.GetHashCode(obj.Subject),
                obj.QuestionKind is null ? 0 : StringComparer.Ordinal.GetHashCode(obj.QuestionKind));
    }
}
