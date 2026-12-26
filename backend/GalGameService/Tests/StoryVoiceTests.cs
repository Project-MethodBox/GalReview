using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

// ============================================================================
// §12.3 自读屏（旁白也合成）+ §12.10 单句重试
//
// 真实的 MiMo 合成需要外网；这里用测试替身验证「哪些句子会被合成」与
// 「失败的单句可单独重试」这两条服务端口径。
// ============================================================================

public class StoryVoiceTests
{
    [Fact]
    public async Task SynthesizeAsync_ByDefault_SkipsNarrationLines()
    {
        var tts = new RecordingTtsClient();
        var service = new PackageVoiceService(
            tts,
            new VoiceSynthesisOptions { Enabled = true, ApiKey = "test" },
            NullLogger<PackageVoiceService>.Instance);

        var result = await service.SynthesizeAsync(StoryTestData.CreatePackage());

        Assert.DoesNotContain(tts.Calls, call => call.Text == "故事结束。");
        Assert.Equal(3, result.AudioAssets.Count);
    }

    [Fact]
    public async Task SynthesizeAsync_WithNarrationEnabled_SynthesizesNarratorLines()
    {
        var tts = new RecordingTtsClient();
        var service = new PackageVoiceService(
            tts,
            new VoiceSynthesisOptions { Enabled = true, ApiKey = "test", SynthesizeNarration = true },
            NullLogger<PackageVoiceService>.Instance);

        var result = await service.SynthesizeAsync(StoryTestData.CreatePackage());

        Assert.Contains(tts.Calls, call => call.Text == "故事结束。");
        Assert.Equal(4, result.AudioAssets.Count);
    }

    [Fact]
    public async Task SynthesizeAsync_WhenLineFails_KeepsOtherAudioAndReportsFailure()
    {
        var tts = new RecordingTtsClient { FailingText = "第二句。" };
        var service = new PackageVoiceService(
            tts,
            new VoiceSynthesisOptions { Enabled = true, ApiKey = "test" },
            NullLogger<PackageVoiceService>.Instance);

        var result = await service.SynthesizeAsync(StoryTestData.CreatePackage());

        Assert.Equal(2, result.AudioAssets.Count);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("scene-001", failure.SceneId);
        Assert.Equal(1, failure.LineIndex);
    }

    [Fact]
    public async Task SynthesizeLineAsync_RetriesSingleLineOnly()
    {
        var tts = new RecordingTtsClient();
        var service = new PackageVoiceService(
            tts,
            new VoiceSynthesisOptions { Enabled = true, ApiKey = "test" },
            NullLogger<PackageVoiceService>.Instance);

        var result = await service.SynthesizeLineAsync(
            StoryTestData.CreatePackage(), "scene-003", 0, includeNarration: true);

        Assert.True(result.Succeeded);
        Assert.Single(tts.Calls);
        Assert.Equal("故事结束。", tts.Calls[0].Text);
        Assert.Equal("voice-002-000", result.Reference!.AssetId);
    }

    [Fact]
    public async Task SynthesizeAsync_WithLocale_SynthesizesOnlyTranslatedText()
    {
        var tts = new RecordingTtsClient();
        var service = new PackageVoiceService(
            tts,
            new VoiceSynthesisOptions { Enabled = true, ApiKey = "test" },
            NullLogger<PackageVoiceService>.Instance);

        var result = await service.SynthesizeAsync(
            StoryTestData.CreatePackage(), null, CancellationToken.None, "en");

        // 包内 i18n["en"] 只覆盖 scene-001 的第 0 句，其余句子回落到原文。
        Assert.Contains(tts.Calls, call => call.Text == "First line.");
        Assert.Contains(tts.Calls, call => call.Text == "第三句。");
        Assert.DoesNotContain(tts.Calls, call => call.Text == "第一句。");
        Assert.Contains(result.Package.Assets, asset => asset.AssetId == "voice-000-000-en");
    }

    [Fact]
    public async Task SynthesizeLineAsync_UnknownScene_ReportsFailureType()
    {
        var tts = new RecordingTtsClient();
        var service = new PackageVoiceService(
            tts,
            new VoiceSynthesisOptions { Enabled = true, ApiKey = "test" },
            NullLogger<PackageVoiceService>.Instance);

        var result = await service.SynthesizeLineAsync(StoryTestData.CreatePackage(), "scene-999", 0);

        Assert.False(result.Succeeded);
        Assert.Equal("SCENE_NOT_FOUND", result.FailureType);
        Assert.Empty(tts.Calls);
    }

    private sealed class RecordingTtsClient : ITtsClient
    {
        public bool IsEnabled { get; set; } = true;
        public string ModelName => "mimo-v2.5-tts";
        public string? FailingText { get; set; }
        public List<(string Text, string Voice, string Context)> Calls { get; } = [];

        public Task<SynthesizedAudio> SynthesizeAsync(
            string text,
            string voice,
            string context,
            CancellationToken cancellationToken = default)
        {
            lock (Calls)
                Calls.Add((text, voice, context));

            if (FailingText is not null && text == FailingText)
                throw new HttpRequestException("boom");

            return Task.FromResult(new SynthesizedAudio([82, 73, 70, 70], "audio/wav"));
        }
    }
}
