namespace PracticeService.Domain;

/// <summary>题目错误四类（MathDebugger 口径）：缺条件、自相矛盾、不合理、表达式。</summary>
public enum QuestionErrorClass { MissingCondition, Contradiction, Unrealistic, Expression }

/// <summary>答案错误三类：逻辑、计算、表达式。</summary>
public enum AnswerErrorClass { Logic, Computing, Expression }

/// <summary>scope 取 "question" 或 "answer"，class 取错误类别的 snake_case 名。</summary>
public sealed record QuestionValidationIssue(string Scope, string Class, string Message);

public sealed record QuestionValidationResult(bool Passed, IReadOnlyList<QuestionValidationIssue> Issues)
{
    public bool HasQuestionErrors => Issues.Any(issue => issue.Scope == "question");
    public bool HasAnswerErrors => Issues.Any(issue => issue.Scope == "answer");
}

/// <summary>
/// 校验器独立于生成器（MathDebugger：会解题不等于会核题）。
/// 它只看已经落地的题目、选项、答案、引用片段与验算表达式，判断这道题能不能进正式题库。
/// </summary>
public static class QuestionValidator
{
    public const int MinimumPromptLength = 4;
    public const decimal MaximumPlausibleNumber = 1_000_000_000_000m;

    public static QuestionValidationResult Validate(
        PracticeQuestionKind kind,
        string? prompt,
        IReadOnlyList<QuestionOption> options,
        IReadOnlyList<string> answers,
        string? evidence,
        string? verifyExpression = null)
    {
        var issues = new List<QuestionValidationIssue>();
        var text = (prompt ?? string.Empty).Trim();
        var normalizedEvidence = Normalize(evidence);

        // 题干自足：题干必须说明要回答什么，填空与挖空必须留下唯一的空格位置。
        if (text.Length < MinimumPromptLength)
            issues.Add(Question("missing_condition", "题干缺少必要的作答条件。"));
        if (kind == PracticeQuestionKind.FillBlank && !HasBlankMarker(text))
            issues.Add(Question("missing_condition", "填空题题干没有留下空格。"));
        if (kind == PracticeQuestionKind.Cloze && ClozeQuestion.CountBlanks(text) != 1)
            issues.Add(Question("missing_condition", "挖空题必须恰好包含一个 {{c1::答案}} 空格。"));
        if (answers.Count == 0)
            issues.Add(Question("missing_condition", "题目没有可判定的标准答案。"));

        // 选项互斥且答案在选项内。
        if (kind == PracticeQuestionKind.SingleChoice)
        {
            if (options.Count < 2) issues.Add(Question("missing_condition", "单选题至少需要两个选项。"));
            var duplicated = options.GroupBy(option => Normalize(option.Text)).Any(group => group.Count() > 1);
            if (duplicated) issues.Add(Question("contradiction", "单选题选项不互斥，存在重复选项。"));
            if (answers.Count != 1)
                issues.Add(Question("contradiction", "单选题只能有一个正确答案。"));
            else if (!options.Any(option => string.Equals(PracticeRules.NormalizeOptionId(option.Id),
                    PracticeRules.NormalizeOptionId(answers[0]), StringComparison.Ordinal)))
                issues.Add(Question("contradiction", "单选题答案不在选项内。"));
        }
        else if (options.Count > 0)
            issues.Add(Question("contradiction", "非选择题不应带有选项。"));

        // 引用片段确含答案线索。
        if (normalizedEvidence.Length > 0 && !EvidenceSupports(kind, options, answers, normalizedEvidence))
            issues.Add(Question("contradiction", "引用片段中没有可以支持标准答案的线索。"));

        // 数量类答案必须合理。
        foreach (var answer in answers)
        {
            if (!TryParseNumber(answer, out var numeric)) continue;
            if (numeric < 0m)
                issues.Add(Question("unrealistic", "数量类答案出现了负数，不可能是真实资料中的结论。"));
            else if (numeric > MaximumPlausibleNumber)
                issues.Add(Question("unrealistic", "数量类答案超出合理量级。"));
        }

        // 数值题验算：表达式本身必须是安全文法，且答案必须与表达式结果一致。
        if (!string.IsNullOrWhiteSpace(verifyExpression))
        {
            if (!SafeExpressionEvaluator.TryEvaluate(verifyExpression, out var computed, out var expressionError))
            {
                issues.Add(Question("expression", expressionError ?? "验算表达式无法求值。"));
                issues.Add(Answer("expression", "验算表达式无效，标准答案无法与表达式对照。"));
            }
            else
            {
                var numericAnswers = answers.Select(answer => TryParseNumber(answer, out var value) ? value : (decimal?)null).ToArray();
                if (numericAnswers.Any(value => value is null))
                    issues.Add(Answer("expression", "验算表达式得到数值，但标准答案不是数字，无法对照。"));
                else if (numericAnswers.Any(value => value != computed))
                    issues.Add(Answer("computing", "标准答案与验算表达式的结果不一致。"));
            }
        }

        // 答案自身的逻辑一致性。
        if (kind == PracticeQuestionKind.SingleChoice && answers.Count > 1)
            issues.Add(Answer("logic", "单选题声明了多个正确答案，答案逻辑不成立。"));
        if (answers.Count > 1 && answers.Select(Normalize).Distinct(StringComparer.Ordinal).Count() < answers.Count)
            issues.Add(Answer("logic", "同一道题给出了互相重复的标准答案。"));

        return new(issues.Count == 0, issues);
    }

    private static bool EvidenceSupports(
        PracticeQuestionKind kind,
        IReadOnlyList<QuestionOption> options,
        IReadOnlyList<string> answers,
        string normalizedEvidence)
    {
        if (answers.Count == 0) return false;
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

    private static bool HasBlankMarker(string prompt) =>
        prompt.Contains("____", StringComparison.Ordinal)
        || prompt.Contains("（ ）", StringComparison.Ordinal)
        || prompt.Contains("( )", StringComparison.Ordinal)
        || prompt.Contains("（  ）", StringComparison.Ordinal);

    private static bool TryParseNumber(string value, out decimal number) =>
        decimal.TryParse(value?.Trim(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out number);

    private static string Normalize(string? value) =>
        new((value ?? string.Empty).Normalize(System.Text.NormalizationForm.FormC)
            .Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static QuestionValidationIssue Question(string errorClass, string message) =>
        new("question", errorClass, message);

    private static QuestionValidationIssue Answer(string errorClass, string message) =>
        new("answer", errorClass, message);
}
