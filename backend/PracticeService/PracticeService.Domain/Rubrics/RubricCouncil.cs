namespace PracticeService.Domain.Rubrics;

/// <summary>
/// 单个 rubric 项的判定结果。与既有 NLI 语义一致：蕴含 / 矛盾 / 不确定。
/// </summary>
public enum RubricVerdict
{
    Entailed,
    Contradicted,
    Uncertain
}

/// <summary>
/// 单项判定：结论 + 置信度 + 可选证据片段。
/// </summary>
public sealed record RubricItemDecision(
    RubricVerdict Verdict,
    double Confidence,
    string? Evidence = null);

/// <summary>
/// 评审会的整体结论。
/// </summary>
public enum RubricDecisionStatus
{
    /// <summary>两套评审一致认可。</summary>
    Accepted,

    /// <summary>两套评审分歧，标记待人工，不强行平均。</summary>
    NeedsReview,

    /// <summary>安全门拦截或两套评审一致否定。</summary>
    Rejected
}

/// <summary>
/// 每个评分项的展开结果，便于生成分歧清单。
/// </summary>
public sealed record RubricItemOutcome(
    string ItemId,
    bool Required,
    double Weight,
    RubricItemDecision Decision);

/// <summary>
/// 评审会的最终结论。
/// </summary>
public sealed record RubricCouncilResult(
    RubricDecisionStatus Status,
    double StrictScore,
    double LenientScore,
    IReadOnlyList<RubricItemOutcome> Items,
    string Reason,
    bool ReviewerOrderSwapped);

/// <summary>
/// 安全门参数：禁词、空答与答非所问。
/// </summary>
public sealed record RubricSafetyGate(
    IReadOnlyList<string> ForbiddenTerms,
    double MinimumAnswerLength = 1)
{
    public static RubricSafetyGate Default { get; } = new(Array.Empty<string>());
}

/// <summary>
/// 评审会参数。阈值显式给出，便于校准与回放。
/// </summary>
public sealed record RubricCouncilOptions(
    double StrictThreshold = 1.0,
    double LenientThreshold = 0.7,
    double RequiredConfidence = 0.75,
    bool SwapReviewerOrder = false)
{
    public static RubricCouncilOptions Default { get; } = new();
}

/// <summary>
/// 单项判定委托。生产环境由 NLI 链路提供（PracticeService → ModelService），
/// 测试环境可用确定性桩。
/// </summary>
public delegate RubricItemDecision RubricItemJudge(RubricItem item, string answer);

/// <summary>
/// 确定性评审会（方案 §10.3）。
///
/// 两位「评审」= 两套 rubric 权重：
///   - 严格评审：所有 required 项都必须被蕴含，且置信度达标；
///   - 宽松评审：加权覆盖率达标即可。
/// 外加一道安全门（禁词 / 空答 / 答非所问）。
/// 两套评审结论不一致时标「待人工」，不做平均、不强行选一个。
/// </summary>
public static class RubricCouncil
{
    public static RubricCouncilResult Review(
        RubricDefinition rubric,
        string answer,
        RubricItemJudge judge,
        RubricSafetyGate? safetyGate = null,
        RubricCouncilOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(rubric);
        ArgumentNullException.ThrowIfNull(judge);
        var gate = safetyGate ?? RubricSafetyGate.Default;
        var settings = options ?? RubricCouncilOptions.Default;

        var trimmed = answer?.Trim() ?? string.Empty;
        if (trimmed.Length < gate.MinimumAnswerLength)
        {
            return new RubricCouncilResult(
                RubricDecisionStatus.Rejected,
                0,
                0,
                Array.Empty<RubricItemOutcome>(),
                "SAFETY_EMPTY_ANSWER",
                settings.SwapReviewerOrder);
        }

        foreach (var term in gate.ForbiddenTerms)
        {
            if (!string.IsNullOrWhiteSpace(term) &&
                trimmed.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return new RubricCouncilResult(
                    RubricDecisionStatus.Rejected,
                    0,
                    0,
                    Array.Empty<RubricItemOutcome>(),
                    "SAFETY_FORBIDDEN_TERM",
                    settings.SwapReviewerOrder);
            }
        }

        var outcomes = rubric.Items
            .Select(item =>
            {
                var decision = judge(item, trimmed);
                return new RubricItemOutcome(item.Id, item.Required, item.Weight, decision);
            })
            .ToArray();

        if (outcomes.All(outcome => outcome.Decision.Verdict == RubricVerdict.Uncertain))
        {
            return new RubricCouncilResult(
                RubricDecisionStatus.Rejected,
                0,
                0,
                outcomes,
                "SAFETY_OFF_TOPIC",
                settings.SwapReviewerOrder);
        }

        var strict = StrictVerdict(outcomes, settings);
        var lenient = LenientVerdict(outcomes, settings);
        var strictScore = WeightedCoverage(outcomes);
        var lenientScore = WeightedCoverage(outcomes, requiredOnly: false);

        // 换位：把「先严格后宽松」的顺序对调，结果必须一致，但记录用哪一顺序，
        // 以便回放与审计（方案 §10.4「每次评审可换位、可回放」）。
        var order = settings.SwapReviewerOrder
            ? new[] { lenient, strict }
            : new[] { strict, lenient };

        var status = order[0] == order[1]
            ? order[0]
            : RubricDecisionStatus.NeedsReview;
        var reason = status switch
        {
            RubricDecisionStatus.Accepted => "COUNCIL_AGREED_ACCEPT",
            RubricDecisionStatus.Rejected => "COUNCIL_AGREED_REJECT",
            _ => "COUNCIL_DISAGREEMENT"
        };

        return new RubricCouncilResult(
            status,
            strictScore,
            lenientScore,
            outcomes,
            reason,
            settings.SwapReviewerOrder);
    }

    private static RubricDecisionStatus StrictVerdict(
        IReadOnlyList<RubricItemOutcome> outcomes,
        RubricCouncilOptions options)
    {
        foreach (var outcome in outcomes.Where(item => item.Required))
        {
            if (outcome.Decision.Verdict == RubricVerdict.Contradicted)
            {
                return RubricDecisionStatus.Rejected;
            }

            if (outcome.Decision.Verdict != RubricVerdict.Entailed ||
                outcome.Decision.Confidence < options.RequiredConfidence)
            {
                return RubricDecisionStatus.NeedsReview;
            }
        }

        return outcomes.Sum(outcome => outcome.Weight * Score(outcome)) / outcomes.Sum(outcome => outcome.Weight)
            >= options.StrictThreshold
            ? RubricDecisionStatus.Accepted
            : RubricDecisionStatus.NeedsReview;
    }

    private static RubricDecisionStatus LenientVerdict(
        IReadOnlyList<RubricItemOutcome> outcomes,
        RubricCouncilOptions options)
    {
        var score = WeightedCoverage(outcomes, requiredOnly: false);
        if (score >= options.LenientThreshold)
        {
            return RubricDecisionStatus.Accepted;
        }

        return outcomes.Any(outcome =>
                outcome.Required && outcome.Decision.Verdict == RubricVerdict.Contradicted)
            ? RubricDecisionStatus.Rejected
            : RubricDecisionStatus.NeedsReview;
    }

    private static double WeightedCoverage(
        IReadOnlyList<RubricItemOutcome> outcomes,
        bool requiredOnly = true)
    {
        var considered = outcomes
            .Where(outcome => !requiredOnly || outcome.Required)
            .ToArray();
        if (considered.Length == 0)
        {
            return 0;
        }

        var total = considered.Sum(outcome => outcome.Weight);
        if (total <= 0)
        {
            return 0;
        }

        return considered.Sum(outcome => outcome.Weight * Score(outcome)) / total;
    }

    private static double Score(RubricItemOutcome outcome) =>
        outcome.Decision.Verdict switch
        {
            RubricVerdict.Entailed => 1,
            RubricVerdict.Contradicted => 0,
            _ => 0
        };
}
