using Xunit;

// ============================================================================
// §12.2 播放控制 + §12.3 键盘契约：单测
// ============================================================================

public class PlaybackControlsTests
{
    [Fact]
    public void PlaybackSettings_Defaults_MatchSpecification()
    {
        var settings = new PlaybackSettings();

        Assert.Equal(30, settings.TextSpeedCps);
        Assert.Equal(30, PlaybackSettings.DefaultCharactersPerSecond);
        Assert.True(settings.TypewriterEnabled);
        Assert.True(settings.ForbidSkippingUnread);
        Assert.False(settings.AutoPlayEnabled);
        Assert.Equal(1d, settings.VoiceVolume);
    }

    [Fact]
    public void TypewriterEffect_DefaultCpsIs30()
    {
        var settings = new PlaybackSettings();
        var text = new string('字', 30);

        var duration = TypewriterEffect.DurationFor(text, settings);

        Assert.Equal(TimeSpan.FromSeconds(1), duration);
    }

    [Fact]
    public void TypewriterEffect_FasterCps_ShortensDuration()
    {
        var text = new string('字', 60);

        var slow = TypewriterEffect.DurationFor(text, new PlaybackSettings { TextSpeedCps = 30 });
        var fast = TypewriterEffect.DurationFor(text, new PlaybackSettings { TextSpeedCps = 60 });

        Assert.Equal(slow.TotalSeconds / 2, fast.TotalSeconds, 3);
    }

    [Fact]
    public void TypewriterEffect_Disabled_ReturnsZero()
    {
        var duration = TypewriterEffect.DurationFor("任意文本", new PlaybackSettings { TypewriterEnabled = false });

        Assert.Equal(TimeSpan.Zero, duration);
    }

    [Fact]
    public void AutoPlayPacer_DelayIsAudioDurationPlusPause()
    {
        var delay = AutoPlayPacer.DelayFor(TimeSpan.FromSeconds(2.5), 1000);

        Assert.Equal(TimeSpan.FromSeconds(3.5), delay);
    }

    [Fact]
    public void AutoPlayPacer_WithoutAudio_KeepsPauseOnly()
    {
        var delay = AutoPlayPacer.DelayFor(TimeSpan.Zero, 800);

        Assert.Equal(TimeSpan.FromMilliseconds(800), delay);
    }

    [Fact]
    public void DialogueLog_CapsAtFiftyLines()
    {
        var log = new StoryDialogueLog();

        for (var index = 0; index < 80; index++)
            log.Append(new StoryDialogueLogEntry("scene-001", index, "林澈", "第 " + index + " 句", DateTimeOffset.UtcNow));

        Assert.Equal(50, log.Entries.Count);
        Assert.Equal(30, log.Entries[0].DialogueIndex);
        Assert.Equal(79, log.Entries[^1].DialogueIndex);
    }

    [Fact]
    public void SaveSlotManager_Save_StoresInSlot_AndOverwritesSameSlot()
    {
        var manager = new SaveSlotManager();

        manager.Save(1, "scene-001", "开篇", "第一句。", null, 0, DateTimeOffset.UtcNow);
        manager.Save(2, "scene-002", "第二幕", "第三句。", null, 1, DateTimeOffset.UtcNow);
        manager.Save(3, "scene-003", "结局", "故事结束。", null, 2, DateTimeOffset.UtcNow);
        var overwritten = manager.Save(1, "scene-004", "终幕", "最后一句。", null, 3, DateTimeOffset.UtcNow);

        Assert.Equal(3, SaveSlotManager.SlotCount);
        Assert.Equal(3, manager.Slots.Count(slot => slot is not null));
        Assert.Equal("scene-004", manager.Load(1)!.SceneId);
        Assert.Equal("终幕", overwritten.SceneTitle);
        Assert.Equal("最后一句。", manager.Load(1)!.FirstDialogueText);
    }

    [Fact]
    public void SaveSlotManager_Save_WithInvalidSlot_Throws()
    {
        var manager = new SaveSlotManager();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            manager.Save(4, "scene-001", "开篇", "第一句。", null, 0, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void SkipReadController_ReadLine_CanBeSkipped()
    {
        var read = new HashSet<string> { SkipReadController.LineKey("scene-001", 0) };

        var canSkip = SkipReadController.CanSkip("scene-001", 0, read, new PlaybackSettings());

        Assert.True(canSkip);
    }

    [Fact]
    public void SkipReadController_UnreadLine_IsBlockedByDefault()
    {
        var canSkip = SkipReadController.CanSkip(
            "scene-001", 1, new HashSet<string>(), new PlaybackSettings());

        Assert.False(canSkip);
    }

    [Fact]
    public void SkipReadController_UnreadLine_AllowedWhenForbidSkippingUnreadDisabled()
    {
        var settings = new PlaybackSettings { ForbidSkippingUnread = false };

        var canSkip = SkipReadController.CanSkip("scene-001", 1, new HashSet<string>(), settings);

        Assert.True(canSkip);
    }

    [Fact]
    public void PlaybackKeymap_SpaceMapsToNextLine()
    {
        Assert.Equal(PlayerCommand.NextLine, PlaybackKeymap.Resolve(" "));
    }

    [Fact]
    public void PlaybackKeymap_DigitMapsToOptionIndex()
    {
        var command = PlaybackKeymap.Resolve("3", out var index);

        Assert.Equal(PlayerCommand.SelectOption, command);
        Assert.Equal(2, index);
    }

    [Fact]
    public void PlaybackKeymap_HMapsToHistory()
    {
        Assert.Equal(PlayerCommand.History, PlaybackKeymap.Resolve("H"));
    }

    [Fact]
    public void PlaybackKeymap_EscapeMapsToMenu()
    {
        Assert.Equal(PlayerCommand.Menu, PlaybackKeymap.Resolve("Esc"));
    }

    [Fact]
    public void PlaybackKeymap_UnknownKeyMapsToNone()
    {
        Assert.Equal(PlayerCommand.None, PlaybackKeymap.Resolve("q"));
    }
}
