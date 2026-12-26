using Xunit;

// ============================================================================
// §12 剧情包扩展字段的校验规则（只增不减：旧包必须继续合法）
// ============================================================================

public class StoryPackageValidationTests
{
    private readonly GamePackageValidator _validator = new();

    [Fact]
    public void LegacyPackage_WithoutStoryFields_IsStillValid()
    {
        var result = _validator.Validate(StoryTestData.CreateLegacyPackage());

        Assert.True(result.Valid, FormatErrors(result));
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void PackageWithAllowedHooksAndBuiltInActions_IsValid()
    {
        var result = _validator.Validate(StoryTestData.CreatePackage());

        Assert.True(result.Valid, FormatErrors(result));
    }

    [Fact]
    public void HookOutsideAllowlist_IsRejected()
    {
        var pkg = StoryTestData.CreatePackage() with { Hooks = new[] { "onFinish" } };

        var result = _validator.Validate(pkg);

        Assert.False(result.Valid);
        Assert.Contains(result.Errors, error => error.Code == "HOOK_NOT_ALLOWED");
    }

    [Fact]
    public void HookReferencingNonBuiltInAction_IsRejected()
    {
        var pkg = StoryTestData.CreatePackage() with { Hooks = new[] { "onChoice:runScript" } };

        var result = _validator.Validate(pkg);

        Assert.False(result.Valid);
        Assert.Contains(result.Errors, error => error.Code == "HOOK_ACTION_NOT_ALLOWED");
    }

    [Fact]
    public void DuplicateCgId_IsRejected()
    {
        var pkg = StoryTestData.CreatePackage() with
        {
            Cg = new[]
            {
                new Cg("cg-001", "第一张", "asset-1", null),
                new Cg("cg-001", "重复", "asset-2", null),
            },
        };

        var result = _validator.Validate(pkg);

        Assert.False(result.Valid);
        Assert.Contains(result.Errors, error => error.Code == "DUPLICATE_CG_ID");
    }

    [Fact]
    public void EndingWithoutTitle_IsRejected()
    {
        var pkg = StoryTestData.CreatePackage() with
        {
            Endings = new[] { new Ending("ending-x", "", null) },
        };

        var result = _validator.Validate(pkg);

        Assert.False(result.Valid);
        Assert.Contains(result.Errors, error => error.Code == "MISSING_ENDING_TITLE");
    }

    [Fact]
    public void I18nWithMalformedKey_IsRejected()
    {
        var pkg = StoryTestData.CreatePackage() with
        {
            I18n = new Dictionary<string, Dictionary<string, string>>
            {
                ["en"] = new Dictionary<string, string> { ["dialogue:0"] = "bad key" },
            },
        };

        var result = _validator.Validate(pkg);

        Assert.False(result.Valid);
        Assert.Contains(result.Errors, error => error.Code == "INVALID_I18N_KEY");
    }

    [Fact]
    public void I18nPointingToUnknownScene_IsRejected()
    {
        var pkg = StoryTestData.CreatePackage() with
        {
            I18n = new Dictionary<string, Dictionary<string, string>>
            {
                ["en"] = new Dictionary<string, string> { ["scene:scene-999:0"] = "ghost" },
            },
        };

        var result = _validator.Validate(pkg);

        Assert.False(result.Valid);
        Assert.Contains(result.Errors, error => error.Code == "UNKNOWN_I18N_TARGET");
    }

    [Fact]
    public void HookPolicy_OnlyAllowsBuiltInActions()
    {
        Assert.True(StoryHookPolicy.IsHookAllowed("onSceneEnter"));
        Assert.True(StoryHookPolicy.IsHookAllowed("onChoice"));
        Assert.False(StoryHookPolicy.IsHookAllowed("onSave"));
        Assert.True(StoryHookPolicy.IsActionAllowed("showHint"));
        Assert.True(StoryHookPolicy.IsActionAllowed("setMarker"));
        Assert.True(StoryHookPolicy.IsActionAllowed("unlockCg"));
        Assert.False(StoryHookPolicy.IsActionAllowed("exec"));
    }

    private static string FormatErrors(ValidationResult result)
        => result.Errors.Length == 0
            ? "(no errors)"
            : string.Join("; ", result.Errors.Select(error => error.Path + ":" + error.Code));
}
