using System.Text.Json;
using Xunit;

// ============================================================================
// §12 扩展字段与 JSON Schema 的兼容性
//
// 规范 JSON 会把新增字段一并写出（null 也写），因此包顶层属性必须都在
// schema 里声明过，否则消费侧（RenderService / CI）会判定为非法包。
// ============================================================================

public class StoryPackageSchemaCompatibilityTests
{
    private const string SchemaFileName = "game-package-1.0.schema.json";

    private static JsonDocument LoadSchema()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "schema", SchemaFileName);
        Assert.True(File.Exists(path), "Schema 文件未找到：" + path);
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CanonicalJson_OnlyUsesPropertiesDeclaredBySchema(bool withStoryFields)
    {
        using var schema = LoadSchema();
        var declared = schema.RootElement.GetProperty("properties")
            .EnumerateObject()
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        var package = withStoryFields
            ? StoryTestData.CreatePackage()
            : StoryTestData.CreateLegacyPackage();

        using var canonical = JsonDocument.Parse(GamePackageValidator.SerializeCanonical(package));

        foreach (var property in canonical.RootElement.EnumerateObject())
        {
            Assert.True(declared.Contains(property.Name),
                "规范 JSON 出现了 schema 未声明的顶层属性：" + property.Name);
        }
    }

    [Fact]
    public void Schema_DeclaresStoryFields_AsOptional()
    {
        using var schema = LoadSchema();
        var properties = schema.RootElement.GetProperty("properties");
        var required = schema.RootElement.GetProperty("required")
            .EnumerateArray()
            .Select(item => item.GetString()!)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in new[] { "cg", "endings", "hooks", "i18n", "author", "sourceUrl", "unreviewed" })
        {
            Assert.True(properties.TryGetProperty(name, out _), "schema 缺少属性 " + name);
            Assert.False(required.Contains(name), name + " 不应是必填字段（旧包必须继续合法）");
        }
    }
}
