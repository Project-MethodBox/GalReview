using System.Globalization;

namespace PracticeService.Domain.Rubrics;

/// <summary>
/// 极小 YAML 子集解析器（方案 §10.1）。
///
/// 只支持 rubric 需要的那点结构：
///   key: value
///   items:
///     - id: x
///       question: "…"
///       weight: 1.0
///       required: true
///
/// 不引入任何第三方依赖（本机无外网，且 CI 必须可还原）。
/// 遇到不支持的结构一律抛 <see cref="RubricFormatException"/>，不做「尽力解析」。
/// </summary>
public static class RubricYamlParser
{
    public static RubricDefinition Parse(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        var lines = yaml
            .Split('\n')
            .Select((line, index) => (Line: line, Number: index + 1))
            .Where(entry => !IsBlank(entry.Line) && !IsComment(entry.Line))
            .ToArray();

        string? subject = null;
        string? version = null;
        var items = new List<RubricItem>();
        var current = new Dictionary<string, string>(StringComparer.Ordinal);
        var currentIndent = -1;
        var inItems = false;

        foreach (var (line, number) in lines)
        {
            var indent = CountIndent(line);
            var trimmed = line.TrimEnd();
            var content = trimmed.TrimStart();

            if (indent == 0)
            {
                FlushItem(items, current, currentIndent);
                current.Clear();
                currentIndent = -1;

                if (content.StartsWith("items:", StringComparison.Ordinal))
                {
                    inItems = true;
                    continue;
                }

                inItems = false;
                var separator = content.IndexOf(':');
                if (separator <= 0)
                {
                    throw new RubricFormatException($"第 {number} 行不是合法的 key: value。");
                }

                var key = content[..separator].Trim();
                var value = Unquote(content[(separator + 1)..].Trim());
                switch (key)
                {
                    case "subject":
                        subject = value;
                        break;
                    case "version":
                        version = value;
                        break;
                    default:
                        throw new RubricFormatException($"第 {number} 行出现未知字段：{key}");
                }

                continue;
            }

            if (!inItems)
            {
                throw new RubricFormatException($"第 {number} 行缩进内容缺少 items 段。");
            }

            if (content.StartsWith("- ", StringComparison.Ordinal))
            {
                FlushItem(items, current, currentIndent);
                current.Clear();
                currentIndent = indent;
                var rest = content[2..].Trim();
                var separator = rest.IndexOf(':');
                if (separator <= 0)
                {
                    throw new RubricFormatException($"第 {number} 行的列表项不是 key: value。");
                }

                current[rest[..separator].Trim()] = Unquote(rest[(separator + 1)..].Trim());
                EnsureKnownItemKey(current.Keys.Last(), number);
                continue;
            }

            if (currentIndent < 0)
            {
                throw new RubricFormatException($"第 {number} 行的列表项缺少 '- ' 前缀。");
            }

            var keySeparator = content.IndexOf(':');
            if (keySeparator <= 0)
            {
                throw new RubricFormatException($"第 {number} 行不是合法的 key: value。");
            }

            current[content[..keySeparator].Trim()] = Unquote(content[(keySeparator + 1)..].Trim());
            EnsureKnownItemKey(current.Keys.Last(), number);
        }

        FlushItem(items, current, currentIndent);

        if (items.Count == 0)
        {
            throw new RubricFormatException("rubric 没有解析到任何评分项。");
        }

        return RubricDefinition.Create(subject ?? string.Empty, version ?? "1.0", items);
    }

    /// <summary>
    /// 评分项只允许这四个键：出现别的键说明写错了，必须报错而不是静默忽略
    /// （rubric-kit 口径：未知 id / 缺字段都要报错）。
    /// </summary>
    private static void EnsureKnownItemKey(string key, int lineNumber)
    {
        if (key is "id" or "question" or "weight" or "required")
        {
            return;
        }

        throw new RubricFormatException($"第 {lineNumber} 行出现未知评分项字段：{key}");
    }

    private static void FlushItem(
        List<RubricItem> items,
        Dictionary<string, string> current,
        int currentIndent)
    {
        if (currentIndent < 0 || current.Count == 0)
        {
            return;
        }

        if (!current.TryGetValue("id", out var id))
        {
            throw new RubricFormatException("rubric 评分项缺少 id。");
        }

        if (!current.TryGetValue("question", out var question))
        {
            throw new RubricFormatException($"rubric 评分项 {id} 缺少 question。");
        }

        if (!current.TryGetValue("weight", out var weightText))
        {
            throw new RubricFormatException($"rubric 评分项 {id} 缺少 weight。");
        }

        if (!double.TryParse(weightText, NumberStyles.Float, CultureInfo.InvariantCulture, out var weight))
        {
            throw new RubricFormatException($"rubric 评分项 {id} 的 weight 不是数字：{weightText}");
        }

        var required = false;
        if (current.TryGetValue("required", out var requiredText))
        {
            if (!bool.TryParse(requiredText, out required))
            {
                throw new RubricFormatException($"rubric 评分项 {id} 的 required 不是布尔值：{requiredText}");
            }
        }

        items.Add(new RubricItem(id, question, weight, required));
    }

    private static bool IsBlank(string line) => string.IsNullOrWhiteSpace(line);

    private static bool IsComment(string line) => line.TrimStart().StartsWith('#');

    private static int CountIndent(string line) => line.Length - line.TrimStart().Length;

    /// <summary>是否为引号（单引号 39 或双引号 34）。</summary>
    private static bool IsQuote(char value) => value == '"' || value == 39;

    private static string Unquote(string value)
    {
        if (value.Length >= 2 && IsQuote(value[0]) && value[0] == value[^1])
        {
            return value[1..^1];
        }

        return value;
    }
}
