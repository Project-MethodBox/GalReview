namespace PracticeService.Domain.Rubrics;

/// <summary>
/// 内置评分细则目录（方案 §10.1：rubrics/{subject}.yaml）。
///
/// 以 YAML 文本随代码分发：文件放在文件系统里会丢失在部署与测试之间，
/// 而 rubric 的形状本身必须与解析器保持一致。后续要按学科扩展时，
/// 追加新的 YAML 文本即可，解析逻辑不变。
/// </summary>
public static class RubricCatalog
{
    /// <summary>名词解释通用细则：主语 / 关系 / 关键条件三项。</summary>
    public const string TermDefinitionYaml = """
        subject: default
        version: "1.0"
        items:
          - id: subject
            question: 是否说明了被解释概念的主语？
            weight: 1.0
            required: true
          - id: relation
            question: 是否说明了主语与概念之间的关系？
            weight: 1.0
            required: true
          - id: condition
            question: 是否给出了关键条件或适用边界？
            weight: 0.5
            required: false
        """;

    /// <summary>简答题细则：要点覆盖 + 解释链 + 边界。</summary>
    public const string EssayYaml = """
        subject: default
        version: "1.0"
        items:
          - id: key-points
            question: 是否覆盖了全部关键要点？
            weight: 1.0
            required: true
          - id: reasoning
            question: 是否给出了可核对的推导或依据？
            weight: 0.8
            required: true
          - id: boundary
            question: 是否说明了适用条件或例外？
            weight: 0.4
            required: false
        """;

    private static readonly Dictionary<string, RubricDefinition> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 取某个学科（rubric 名）的细则；未知名字报错，不静默回落到空细则。
    /// </summary>
    public static RubricDefinition Get(string rubricName)
    {
        var key = string.IsNullOrWhiteSpace(rubricName) ? "default" : rubricName.Trim();
        if (Cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var yaml = key.ToLowerInvariant() switch
        {
            "essay" or "default-essay" => EssayYaml,
            _ => TermDefinitionYaml
        };
        var parsed = RubricYamlParser.Parse(yaml);
        Cache[key] = parsed;
        return parsed;
    }
}
