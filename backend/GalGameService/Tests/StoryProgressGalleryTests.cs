using Xunit;

// ============================================================================
// §12.4 CG 与结局画廊 + §12.5 章节选择 + §12.9 多语言完成度 + §12.10 素材预载
// ============================================================================

public class StoryProgressGalleryTests
{
    private readonly InMemoryStoryProgressStore _store = new();

    [Fact]
    public void Apply_SameEventTwice_KeepsUnlockIdempotent()
    {
        var package = StoryTestData.CreatePackage();
        var update = new StoryProgressUpdate("scene-001", 0, "cg-002", null, null, null);

        var first = _store.Apply(package.PackageId, StoryTestData.OwnerUserId, update);
        var second = _store.Apply(package.PackageId, StoryTestData.OwnerUserId, update);

        Assert.Single(first.UnlockedCgIds);
        Assert.Single(second.UnlockedCgIds);
        Assert.Equal(first.UnlockedCgIds, second.UnlockedCgIds);
    }

    [Fact]
    public void Apply_DifferentUsers_KeepSeparateProgress()
    {
        var package = StoryTestData.CreatePackage();

        _store.Apply(package.PackageId, StoryTestData.OwnerUserId,
            new StoryProgressUpdate("scene-001", 0, "cg-002", null, null, null));

        var other = _store.Get(package.PackageId, StoryTestData.OtherUserId);
        Assert.Empty(other.UnlockedCgIds);
    }

    [Fact]
    public void Gallery_Cg_IsUnlockedWhenConditionSatisfied()
    {
        var package = StoryTestData.CreatePackage();
        _store.Apply(package.PackageId, StoryTestData.OwnerUserId,
            new StoryProgressUpdate("scene-002", 0, null, null, null, null));

        var gallery = StoryGallery.Build(package, _store.Get(package.PackageId, StoryTestData.OwnerUserId));

        var cg = Assert.Single(gallery.Cg, item => item.CgId == "cg-001");
        Assert.True(cg.Unlocked);
    }

    [Fact]
    public void Gallery_Cg_IsUnlockedWhenExplicitlyUnlocked()
    {
        var package = StoryTestData.CreatePackage();
        _store.Apply(package.PackageId, StoryTestData.OwnerUserId,
            new StoryProgressUpdate("scene-001", 0, "cg-002", null, null, null));

        var gallery = StoryGallery.Build(package, _store.Get(package.PackageId, StoryTestData.OwnerUserId));

        var cg = Assert.Single(gallery.Cg, item => item.CgId == "cg-002");
        Assert.True(cg.Unlocked);
    }

    [Fact]
    public void Gallery_Ending_IsUnlockedWhenChoiceWasTaken()
    {
        var package = StoryTestData.CreatePackage();
        _store.Apply(package.PackageId, StoryTestData.OwnerUserId,
            new StoryProgressUpdate("scene-002", 0, null, null, null, "c3"));

        var gallery = StoryGallery.Build(package, _store.Get(package.PackageId, StoryTestData.OwnerUserId));

        var ending = Assert.Single(gallery.Endings);
        Assert.True(ending.Unlocked);
    }

    [Fact]
    public void Gallery_Ending_LockedWithoutCondition()
    {
        var package = StoryTestData.CreatePackage();
        var gallery = StoryGallery.Build(package, _store.Get(package.PackageId, StoryTestData.OwnerUserId));

        Assert.False(Assert.Single(gallery.Endings).Unlocked);
    }

    [Fact]
    public void Chapters_MarkReadScenesAsReplayable()
    {
        var package = StoryTestData.CreatePackage();
        _store.Apply(package.PackageId, StoryTestData.OwnerUserId,
            new StoryProgressUpdate("scene-001", 0, null, null, null, null));

        var chapters = StoryChapters.Build(package, _store.Get(package.PackageId, StoryTestData.OwnerUserId));

        var first = chapters[0];
        Assert.True(first.Read);
        Assert.True(first.Replayable);
        Assert.False(chapters[1].Replayable);
    }

    [Fact]
    public void I18nCoverage_ReportsPercentagePerLocale()
    {
        var package = StoryTestData.CreatePackage();

        var coverage = StoryI18n.ComputeCoverage(package);

        var total = StoryI18n.BaseKeys(package).Count;
        Assert.Equal(2, coverage.Count);
        var en = coverage.Single(item => item.Locale == "en");
        var ja = coverage.Single(item => item.Locale == "ja");
        Assert.Equal(total, en.TotalKeys);
        Assert.Equal(2, en.TranslatedKeys);
        Assert.Equal(1, ja.TranslatedKeys);
        Assert.Equal(Math.Round(2d * 100 / total, 2), en.CompletionPercent);
    }

    [Fact]
    public void SceneAudioPlan_GroupsAudioAssetsByScene()
    {
        var package = StoryTestData.CreatePackage() with
        {
            Assets = new AssetRef[]
            {
                new("voice-000-000", AssetType.AUDIO, "/api/v1/game-packages/x/audio/voice-000-000"),
                new("voice-000-001", AssetType.AUDIO, "/api/v1/game-packages/x/audio/voice-000-001"),
                new("voice-001-000", AssetType.AUDIO, "/api/v1/game-packages/x/audio/voice-001-000"),
                new("bg-001", AssetType.BACKGROUND, "/assets/bg.png"),
            },
        };

        var plan = SceneAudioPlan.Build(package);

        Assert.Equal(2, plan.AssetsFor("scene-001").Count);
        Assert.Single(plan.AssetsFor("scene-002"));
        Assert.Empty(plan.AssetsFor("scene-003"));
    }

    [Fact]
    public void SceneAudioBudget_EvictsLeastRecentlyUsedScene()
    {
        var budget = new SceneAudioBudget(maxLoadedScenes: 2);

        budget.Load("scene-001");
        budget.Load("scene-002");
        var evicted = budget.Load("scene-003");

        Assert.Equal(new[] { "scene-001" }, evicted);
        Assert.Equal(new[] { "scene-002", "scene-003" }, budget.LoadedScenes.OrderBy(item => item));
    }
}
