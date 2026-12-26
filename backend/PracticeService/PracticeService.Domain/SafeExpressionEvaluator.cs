using System.Globalization;

namespace PracticeService.Domain;

/// <summary>
/// 数值题的验算表达式只允许数字、四则运算符、小数点与括号。
/// 这里刻意不引入表达式引擎，也不做任何动态编译：只做字符级白名单校验 + 递归下降求值，
/// 任何白名单之外的字符都会直接被拒绝，不存在任意代码执行的口子。
/// </summary>
public static class SafeExpressionEvaluator
{
    public const int MaxLength = 200;
    public const int MaxDepth = 32;

    /// <summary>求值失败时 error 给出中文原因，调用方据此把题目判为 expression 类错误。</summary>
    public static bool TryEvaluate(string? expression, out decimal value, out string? error)
    {
        value = 0m;
        error = null;
        if (string.IsNullOrWhiteSpace(expression)) { error = "验算表达式为空。"; return false; }
        var text = expression.Trim();
        if (text.Length > MaxLength) { error = "验算表达式过长。"; return false; }
        foreach (var character in text)
        {
            if (char.IsDigit(character) || character is '.' or '+' or '-' or '*' or '/' or '(' or ')' or ' ') continue;
            error = "验算表达式只允许数字、四则运算符、小数点与括号。";
            return false;
        }
        var parser = new Parser(text);
        var parsed = parser.TryParse(out value);
        if (!parsed) error = parser.Error ?? "验算表达式无法求值。";
        return parsed;
    }

    private sealed class Parser(string text)
    {
        private int _position;

        public string? Error { get; private set; }

        public bool TryParse(out decimal value)
        {
            value = 0m;
            if (!TryExpression(0, out value)) return false;
            SkipWhitespace();
            if (_position != text.Length) { Error = "验算表达式存在多余字符。"; return false; }
            return true;
        }

        private bool TryExpression(int depth, out decimal value)
        {
            value = 0m;
            if (depth > MaxDepth) { Error = "验算表达式嵌套过深。"; return false; }
            if (!TryTerm(depth, out value)) return false;
            while (true)
            {
                SkipWhitespace();
                if (_position >= text.Length) return true;
                var operation = text[_position];
                if (operation is not ('+' or '-')) return true;
                _position++;
                if (!TryTerm(depth + 1, out var right)) return false;
                value = operation == '+' ? value + right : value - right;
            }
        }

        private bool TryTerm(int depth, out decimal value)
        {
            value = 0m;
            if (depth > MaxDepth) { Error = "验算表达式嵌套过深。"; return false; }
            if (!TryFactor(depth, out value)) return false;
            while (true)
            {
                SkipWhitespace();
                if (_position >= text.Length) return true;
                var operation = text[_position];
                if (operation is not ('*' or '/')) return true;
                _position++;
                if (!TryFactor(depth + 1, out var right)) return false;
                if (operation == '*') { value *= right; continue; }
                if (right == 0m) { Error = "验算表达式出现除以零。"; return false; }
                value /= right;
            }
        }

        private bool TryFactor(int depth, out decimal value)
        {
            value = 0m;
            SkipWhitespace();
            if (_position >= text.Length) { Error = "验算表达式不完整。"; return false; }
            var current = text[_position];
            if (current == '-')
            {
                _position++;
                if (!TryFactor(depth + 1, out var inner)) return false;
                value = -inner;
                return true;
            }
            if (current == '+')
            {
                _position++;
                if (!TryFactor(depth + 1, out var plusValue)) return false;
                value = plusValue;
                return true;
            }
            if (current == '(')
            {
                _position++;
                if (!TryExpression(depth + 1, out value)) return false;
                SkipWhitespace();
                if (_position >= text.Length || text[_position] != ')') { Error = "验算表达式括号不匹配。"; return false; }
                _position++;
                return true;
            }
            var start = _position;
            while (_position < text.Length && (char.IsDigit(text[_position]) || text[_position] == '.')) _position++;
            if (_position == start) { Error = "验算表达式包含无法识别的符号。"; return false; }
            if (!decimal.TryParse(text[start.._position], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                Error = "验算表达式中的数字无法解析。";
                return false;
            }
            return true;
        }

        private void SkipWhitespace()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position])) _position++;
        }
    }
}
