namespace PracticeService.Domain.Evaluation;

/// <summary>
/// 判分评测用的统计口径（方案 §10.4 / §10.5）。
///
/// 全部为纯函数：输入固定数据，输出固定结果，便于回放与审计。
/// 不依赖任何模型或网络，便于在测试报告里逐项复现。
/// </summary>
public static class ScoringStatistics
{
    /// <summary>
    /// Cohen's κ：两名评审在 N 个样本上的一致性，扣除随机一致的部分。
    /// 用于「双评审一致率」与「分歧清单」的判定（方案 §10.4）。
    /// </summary>
    public static double CohensKappa(
        IReadOnlyList<string> first,
        IReadOnlyList<string> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Count != second.Count)
        {
            throw new ArgumentException("两名评审的样本数必须一致。", nameof(second));
        }

        if (first.Count == 0)
        {
            return 0;
        }

        var categories = first
            .Concat(second)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var total = first.Count;
        var firstCounts = categories.ToDictionary(
            category => category,
            _ => 0,
            StringComparer.Ordinal);
        var secondCounts = categories.ToDictionary(
            category => category,
            _ => 0,
            StringComparer.Ordinal);
        var agreements = 0;
        for (var index = 0; index < total; index++)
        {
            firstCounts[first[index]] += 1;
            secondCounts[second[index]] += 1;
            if (string.Equals(first[index], second[index], StringComparison.Ordinal))
            {
                agreements += 1;
            }
        }

        var observed = (double)agreements / total;
        var expected = 0d;
        foreach (var category in categories)
        {
            expected += (double)firstCounts[category] / total * (double)secondCounts[category] / total;
        }

        if (Math.Abs(1 - expected) < 1e-12)
        {
            // 期望一致率为 1：两名评审都只用了同一个类别。
            // 此时 κ 无定义；完全一致记 1，否则记 0，避免返回 NaN。
            return observed >= 1 - 1e-12 ? 1 : 0;
        }

        return (observed - expected) / (1 - expected);
    }

    /// <summary>
    /// 成对比较的 Bradley–Terry 强度（MM 算法）。
    ///
    /// 只在「两份答案对比」场景使用；展示相对分时必须同时给出分差阈值，
    /// 不把相对分伪装成绝对分（方案 §10.4）。
    /// </summary>
    public static IReadOnlyDictionary<string, double> BradleyTerryStrengths(
        IReadOnlyList<(string Left, string Right, bool LeftWon)> comparisons)
    {
        ArgumentNullException.ThrowIfNull(comparisons);
        var players = comparisons
            .SelectMany(item => new[] { item.Left, item.Right })
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        if (players.Length == 0)
        {
            return new Dictionary<string, double>(StringComparer.Ordinal);
        }

        var strength = players.ToDictionary(player => player, _ => 1d, StringComparer.Ordinal);
        var wins = players.ToDictionary(player => player, _ => 0d, StringComparer.Ordinal);
        var matches = players.ToDictionary(player => player, _ => 0d, StringComparer.Ordinal);
        foreach (var (left, right, leftWon) in comparisons)
        {
            if (string.Equals(left, right, StringComparison.Ordinal))
            {
                continue;
            }

            wins[leftWon ? left : right] += 1;
            matches[left] += 1;
            matches[right] += 1;
        }

        // MM 迭代：p_i = w_i / Σ_j (n_ij / (p_i + p_j))，再做尺度归一（几何均值 = 1）。
        for (var iteration = 0; iteration < 200; iteration++)
        {
            var updated = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var player in players)
            {
                var denominator = 0d;
                foreach (var opponent in players)
                {
                    if (string.Equals(player, opponent, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var pairMatches = matches[player] + matches[opponent];
                    if (pairMatches <= 0)
                    {
                        continue;
                    }

                    denominator += pairMatches / (strength[player] + strength[opponent]);
                }

                updated[player] = denominator <= 0 ? strength[player] : wins[player] / denominator;
            }

            var scale = Math.Exp(updated.Values.Average(Math.Log));
            if (scale <= 0 || double.IsNaN(scale))
            {
                break;
            }

            foreach (var player in players)
            {
                strength[player] = updated[player] / scale;
            }
        }

        return strength;
    }

    /// <summary>
    /// 两方相对胜率：p_i / (p_i + p_j)。
    /// </summary>
    public static double WinProbability(
        IReadOnlyDictionary<string, double> strengths,
        string left,
        string right)
    {
        ArgumentNullException.ThrowIfNull(strengths);
        var leftStrength = strengths.TryGetValue(left, out var leftValue) ? leftValue : 0d;
        var rightStrength = strengths.TryGetValue(right, out var rightValue) ? rightValue : 0d;
        var total = leftStrength + rightStrength;
        return total <= 0 ? 0.5 : leftStrength / total;
    }

    /// <summary>
    /// 百分位 bootstrap 置信区间。
    ///
    /// 采样器使用固定种子：同一份评测集必须每次得到同一条区间，
    /// 否则测试报告里的数字无法复现（方案 §10.5）。
    /// </summary>
    public static (double Low, double High) BootstrapConfidenceInterval<T>(
        IReadOnlyList<T> samples,
        Func<IReadOnlyList<T>, double> metric,
        int iterations = 1000,
        double lowerPercentile = 2.5,
        double upperPercentile = 97.5,
        int seed = 20260101)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(metric);
        if (samples.Count == 0)
        {
            throw new ArgumentException("评测样本不能为空。", nameof(samples));
        }

        if (iterations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(iterations));
        }

        var random = new DeterministicRandom(seed);
        var results = new double[iterations];
        var buffer = new T[samples.Count];
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            for (var index = 0; index < samples.Count; index++)
            {
                buffer[index] = samples[random.Next(samples.Count)];
            }

            results[iteration] = metric(buffer);
        }

        Array.Sort(results);
        return (
            Percentile(results, lowerPercentile),
            Percentile(results, upperPercentile));
    }

    /// <summary>
    /// 分类评测口径：准确率、Macro-F1 与混淆矩阵（方案 §10.5）。
    /// </summary>
    public static ClassificationMetrics Evaluate(
        IReadOnlyList<string> expected,
        IReadOnlyList<string> actual,
        IReadOnlyList<string>? labels = null)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        if (expected.Count != actual.Count)
        {
            throw new ArgumentException("期望标签与实际标签数量必须一致。", nameof(actual));
        }

        if (expected.Count == 0)
        {
            return new ClassificationMetrics(0, 0, new Dictionary<string, int>(StringComparer.Ordinal), new Dictionary<string, double>(StringComparer.Ordinal));
        }

        var classes = (labels ?? expected.Concat(actual).Distinct(StringComparer.Ordinal).ToArray())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        var correct = 0;
        var truePositive = classes.ToDictionary(label => label, _ => 0, StringComparer.Ordinal);
        var falsePositive = classes.ToDictionary(label => label, _ => 0, StringComparer.Ordinal);
        var falseNegative = classes.ToDictionary(label => label, _ => 0, StringComparer.Ordinal);
        var confusion = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var index = 0; index < expected.Count; index++)
        {
            var truth = expected[index];
            var prediction = actual[index];
            var key = truth + "→" + prediction;
            confusion[key] = confusion.TryGetValue(key, out var count) ? count + 1 : 1;
            if (string.Equals(truth, prediction, StringComparison.Ordinal))
            {
                correct += 1;
                truePositive[truth] += 1;
            }
            else
            {
                if (falsePositive.ContainsKey(prediction))
                {
                    falsePositive[prediction] += 1;
                }

                if (falseNegative.ContainsKey(truth))
                {
                    falseNegative[truth] += 1;
                }
            }
        }

        var perClass = new Dictionary<string, double>(StringComparer.Ordinal);
        var f1Sum = 0d;
        var counted = 0;
        foreach (var label in classes)
        {
            var tp = truePositive[label];
            var fp = falsePositive[label];
            var fn = falseNegative[label];
            var precision = tp + fp == 0 ? 0 : (double)tp / (tp + fp);
            var recall = tp + fn == 0 ? 0 : (double)tp / (tp + fn);
            var f1 = precision + recall == 0 ? 0 : 2 * precision * recall / (precision + recall);
            perClass[label] = f1;
            f1Sum += f1;
            counted += 1;
        }

        var macroF1 = counted == 0 ? 0 : f1Sum / counted;
        return new ClassificationMetrics(
            (double)correct / expected.Count,
            macroF1,
            confusion,
            perClass);
    }

    private static double Percentile(double[] sorted, double percentile)
    {
        if (sorted.Length == 0)
        {
            return 0;
        }

        var rank = percentile / 100d * (sorted.Length - 1);
        var lower = (int)Math.Floor(rank);
        var upper = (int)Math.Ceiling(rank);
        if (lower == upper)
        {
            return sorted[lower];
        }

        var weight = rank - lower;
        return sorted[lower] * (1 - weight) + sorted[upper] * weight;
    }

    /// <summary>
    /// 固定种子的确定性随机源（xorshift32）。
    /// bootstrap 抽样必须可复现，否则 CI 每次都变，报告无法核对。
    /// </summary>
    private sealed class DeterministicRandom
    {
        private uint _state;

        public DeterministicRandom(int seed)
        {
            _state = (uint)(seed == 0 ? 1 : seed);
        }

        public int Next(int exclusiveUpperBound)
        {
            if (exclusiveUpperBound <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(exclusiveUpperBound));
            }

            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (int)(_state % (uint)exclusiveUpperBound);
        }
    }
}

/// <summary>
/// 分类评测结果（方案 §10.5）。
/// </summary>
public sealed record ClassificationMetrics(
    double Accuracy,
    double MacroF1,
    IReadOnlyDictionary<string, int> ConfusionCounts,
    IReadOnlyDictionary<string, double> PerClassF1);
