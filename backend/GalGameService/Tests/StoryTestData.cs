// ============================================================================
// §12 故事回响引擎测试夹具
//
// 一个 3 幕的小剧情包：scene-001（2 句对白 + 2 个选项）→ scene-002（1 句 + 1 个选项）
// → scene-003（1 句，无选项 = 故事结束），同时带 CG / 结局 / 钩子 / i18n 扩展字段。
// ============================================================================

internal static class StoryTestData
{
    public const string GatewayKey = "story-test-gateway-key";
    public const string OwnerUserId = "7bc4918a-9079-4ea2-9e8e-369ad79a9f20";
    public const string OtherUserId = "1b6f0a2c-9d3e-4f5a-8b7c-6d5e4f3a2b1c";

    public static readonly Guid PackageId = Guid.Parse("7b2c0f5e-8a1d-4c3b-9f2e-1a2b3c4d5e6f");
    public static readonly Guid ReviewPlanId = Guid.Parse("44444444-5555-4666-8777-888888888888");
    public static readonly Guid QuestionId = Guid.Parse("11111111-2222-4333-8444-555555555555");
    public static readonly Guid SecondQuestionId = Guid.Parse("22222222-3333-4444-8555-666666666666");
    public static readonly Guid PointId = Guid.Parse("33333333-4444-4555-8666-777777777777");

    /// <summary>构造用于测试的剧情包（默认带全部 §12 扩展字段）。</summary>
    public static GamePackage CreatePackage() => new(
        SchemaVersion: "1.0",
        PackageId: PackageId,
        GeneratorVersion: "gala-0.1.0",
        ReviewPlanId: ReviewPlanId,
        SnapshotVersion: "plan-graph-1.0:story-test",
        EntrySceneId: "scene-001",
        Scenes: new Scene[]
        {
            new(
                SceneId: "scene-001",
                Title: "开篇",
                Dialogue: new DialogueLine[]
                {
                    new("林澈", "第一句。", null),
                    new("林澈", "第二句。", null),
                },
                Choices: new Choice[]
                {
                    new("c1", QuestionId, "选项一", "scene-002", 1, PointId, AnswerKind.CHOICE, true),
                    new("c2", QuestionId, "选项二", "scene-002", 0, PointId, AnswerKind.CHOICE, false),
                },
                KnowledgeBindings: new KnowledgeBinding[]
                {
                    new(PointId, QuestionId, KnowledgePurpose.QUESTION),
                }),
            new(
                SceneId: "scene-002",
                Title: "第二幕",
                Dialogue: new DialogueLine[]
                {
                    new("周岚", "第三句。", null),
                },
                Choices: new Choice[]
                {
                    new("c3", SecondQuestionId, "继续", "scene-003", 2, PointId, AnswerKind.CHOICE, true),
                },
                KnowledgeBindings: new KnowledgeBinding[]
                {
                    new(PointId, SecondQuestionId, KnowledgePurpose.QUESTION),
                }),
            new(
                SceneId: "scene-003",
                Title: "结局",
                Dialogue: new DialogueLine[]
                {
                    new("旁白", "故事结束。", null),
                },
                Choices: Array.Empty<Choice>(),
                KnowledgeBindings: Array.Empty<KnowledgeBinding>()),
        },
        Assets: Array.Empty<AssetRef>(),
        Cg: new Cg[]
        {
            new("cg-001", "第一张 CG", "asset-cg-001", "scene:scene-002"),
            new("cg-002", "第二张 CG", "asset-cg-002", null),
        },
        Endings: new Ending[]
        {
            new("ending-good", "好结局", "choice:c3"),
        },
        Hooks: new[] { "onSceneEnter", "onChoice:setMarker" },
        I18n: new Dictionary<string, Dictionary<string, string>>
        {
            ["en"] = new Dictionary<string, string>
            {
                ["scene:scene-001:0"] = "First line.",
                ["choice:c1"] = "Option one",
            },
            ["ja"] = new Dictionary<string, string>
            {
                ["scene:scene-001:0"] = "最初の台詞。",
            },
        },
        Author: "测试作者",
        SourceUrl: "https://example.invalid/story",
        Unreviewed: false);

    /// <summary>构造不带任何 §12 扩展字段的旧包（验证向后兼容）。</summary>
    public static GamePackage CreateLegacyPackage() => new(
        SchemaVersion: "1.0",
        PackageId: PackageId,
        GeneratorVersion: "gala-0.1.0",
        ReviewPlanId: ReviewPlanId,
        SnapshotVersion: "plan-graph-1.0:story-test",
        EntrySceneId: "scene-001",
        Scenes: new Scene[]
        {
            new(
                SceneId: "scene-001",
                Title: null,
                Dialogue: new DialogueLine[]
                {
                    new("heroine", "水稻分蘖期最关键的管理目标是什么？", "curious"),
                },
                Choices: new Choice[]
                {
                    new("c1", QuestionId, "协调群体数量与个体生长", null, 1, PointId,
                        AnswerKind.CHOICE, true),
                },
                KnowledgeBindings: new KnowledgeBinding[]
                {
                    new(PointId, QuestionId, KnowledgePurpose.QUESTION),
                }),
        },
        Assets: Array.Empty<AssetRef>());
}
