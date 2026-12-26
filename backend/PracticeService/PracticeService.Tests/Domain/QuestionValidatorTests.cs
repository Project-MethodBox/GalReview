using PracticeService.Domain;
using Xunit;

namespace PracticeService.Tests.Domain;

/// <summary>
/// 校验器（核题 ≠ 解题，方案 §9.4）：题目错误四类、答案错误三类，
/// 以及只允许数字与四则运算的安全表达式求值。
/// </summary>
public sealed class QuestionValidatorTests
{
    [Fact]
    public void Missing_condition_is_detected_when_the_prompt_has_no_answer_slot()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.FillBlank, "这道题没有留下任何空格", [], ["答案"], "证据包含答案");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "question" && issue.Class == "missing_condition");
    }

    [Fact]
    public void Contradiction_is_detected_when_options_are_not_mutually_exclusive()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.SingleChoice, "下列哪项正确？",
            [new QuestionOption("A", "甲"), new QuestionOption("B", "甲")], ["A"], "证据包含甲");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "question" && issue.Class == "contradiction");
    }

    [Fact]
    public void Contradiction_is_detected_when_the_answer_is_not_among_the_options()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.SingleChoice, "下列哪项正确？",
            [new QuestionOption("A", "甲"), new QuestionOption("B", "乙")], ["C"], "证据包含甲");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "question" && issue.Class == "contradiction");
    }

    [Fact]
    public void Contradiction_is_detected_when_the_cited_snippet_has_no_answer_clue()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.FillBlank, "二叉树是指____。", [], ["平衡树"], "二叉树是一种常用数据结构");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "question" && issue.Class == "contradiction");
    }

    [Fact]
    public void Unrealistic_is_detected_for_an_impossible_numeric_answer()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.FillBlank, "共有 ____ 个子节点。", [], ["-5"], "共有 -5 个子节点");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "question" && issue.Class == "unrealistic");
    }

    [Fact]
    public void Expression_is_detected_for_an_unsafe_or_broken_verify_expression()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.FillBlank, "共有 ____ 个子节点。", [], ["4"], "共有 4 个子节点", "2 +");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "question" && issue.Class == "expression");
    }

    [Fact]
    public void Logic_is_detected_when_a_single_choice_question_declares_two_answers()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.SingleChoice, "下列哪项正确？",
            [new QuestionOption("A", "甲"), new QuestionOption("B", "乙")], ["A", "B"], "证据包含甲与乙");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "answer" && issue.Class == "logic");
    }

    [Fact]
    public void Computing_is_detected_when_the_answer_differs_from_the_verify_expression()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.FillBlank, "共有 ____ 个子节点。", [], ["5"], "共有 5 个子节点", "2+2");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "answer" && issue.Class == "computing");
    }

    [Fact]
    public void Expression_is_detected_when_the_answer_cannot_be_compared_with_the_expression()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.FillBlank, "共有 ____ 个子节点。", [], ["五个"], "共有 五个 子节点", "2+2");

        Assert.False(result.Passed);
        Assert.Contains(result.Issues, issue => issue.Scope == "answer" && issue.Class == "expression");
    }

    [Fact]
    public void Valid_question_passes_every_gate()
    {
        var result = QuestionValidator.Validate(PracticeQuestionKind.FillBlank, "二叉树是指____。", [], ["一种常用数据结构"], "二叉树是一种常用数据结构");

        Assert.True(result.Passed);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Safe_expression_evaluates_arithmetic_and_rejects_anything_outside_the_grammar()
    {
        Assert.True(SafeExpressionEvaluator.TryEvaluate("(2+3)*4", out var value, out _));
        Assert.Equal(20m, value);
        Assert.True(SafeExpressionEvaluator.TryEvaluate(" 10 / 4 ", out var division, out _));
        Assert.Equal(2.5m, division);

        Assert.False(SafeExpressionEvaluator.TryEvaluate("2/0", out _, out var divideByZero));
        Assert.NotNull(divideByZero);
        Assert.False(SafeExpressionEvaluator.TryEvaluate("System.IO.File.Exists('x')", out _, out var unsafeCall));
        Assert.NotNull(unsafeCall);
        Assert.False(SafeExpressionEvaluator.TryEvaluate("import os", out _, out var keyword));
        Assert.NotNull(keyword);
        Assert.False(SafeExpressionEvaluator.TryEvaluate("(1+2", out _, out var unbalanced));
        Assert.NotNull(unbalanced);
    }
}
