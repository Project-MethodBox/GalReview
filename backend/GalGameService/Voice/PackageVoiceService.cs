using System.Collections.Concurrent;
using System.Text.Json;

/// <summary>
/// 单句合成失败记录。失败的单句被跳过、已合成的音频保留，
/// 客户端据此提供「重试合成此句」的入口（§12.10）。
/// </summary>
public sealed record VoiceSynthesisFailure(
    string SceneId,
    int LineIndex,
    string SpeakerId,
    string Text,
    string FailureType);

public sealed record PackageVoiceResult(
    GamePackage Package,
    IReadOnlyList<GameAudioAsset> AudioAssets,
    IReadOnlyList<VoiceSynthesisFailure>? FailedLines = null)
{
    /// <summary>合成失败的句子；没有失败时为空集合。</summary>
    public IReadOnlyList<VoiceSynthesisFailure> Failures => FailedLines ?? Array.Empty<VoiceSynthesisFailure>();
}

/// <summary>单句合成结果（§12.10「重试合成此句」）。</summary>
public sealed record VoiceLineResult(
    bool Succeeded,
    GameAudioAsset? Audio,
    AssetRef? Reference,
    string? FailureType);

public sealed class PackageVoiceService
{
    private readonly ITtsClient _ttsClient;
    private readonly VoiceSynthesisOptions _options;
    private readonly CharacterVoiceCatalog _characterVoiceCatalog;
    private readonly ILogger<PackageVoiceService> _logger;

    public PackageVoiceService(
        ITtsClient ttsClient,
        VoiceSynthesisOptions options,
        ILogger<PackageVoiceService> logger)
        : this(ttsClient, options, CharacterVoiceCatalog.LoadDefault(), logger)
    {
    }

    public PackageVoiceService(
        ITtsClient ttsClient,
        VoiceSynthesisOptions options,
        CharacterVoiceCatalog characterVoiceCatalog,
        ILogger<PackageVoiceService> logger)
    {
        _ttsClient = ttsClient;
        _options = options;
        _characterVoiceCatalog = characterVoiceCatalog;
        _logger = logger;
    }

    public async Task<PackageVoiceResult> SynthesizeAsync(
        GamePackage package,
        Action<int>? reportProgress = null,
        CancellationToken cancellationToken = default,
        string? locale = null)
    {
        if (!_ttsClient.IsEnabled)
            return new PackageVoiceResult(package, Array.Empty<GameAudioAsset>());

        var lines = package.Scenes
            .SelectMany((scene, sceneIndex) => scene.Dialogue.Select((line, lineIndex) =>
                new PendingDialogue(sceneIndex, lineIndex, scene.SceneId, line)))
            .Where(item => ShouldSynthesize(item.Line))
            .ToArray();
        if (lines.Length == 0)
            return new PackageVoiceResult(package, Array.Empty<GameAudioAsset>());

        var generated = new ConcurrentBag<GeneratedVoice>();
        var failures = new ConcurrentBag<VoiceSynthesisFailure>();
        var completed = 0;
        using var gate = new SemaphoreSlim(Math.Clamp(_options.MaxConcurrency, 1, 6));

        var tasks = lines.Select(async item =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                var profile = _characterVoiceCatalog.ResolveVoice(item.Line.SpeakerId);
                var context = _characterVoiceCatalog.BuildVoiceContext(profile, item.Line.Emotion);
                // §12.9：包级 i18n 存在对应语言时只合成当前语言，音频 id 带语言后缀避免互相覆盖。
                var translated = ResolveTranslatedText(package, locale, item.SceneId, item.LineIndex);
                var audio = await _ttsClient.SynthesizeAsync(
                    translated ?? item.Line.Text,
                    profile.Voice,
                    context,
                    cancellationToken);
                var assetId = translated is null
                    ? VoiceAssetId(item.SceneIndex, item.LineIndex)
                    : VoiceAssetId(item.SceneIndex, item.LineIndex, locale!);
                var uri = $"/api/v1/game-packages/{package.PackageId}/audio/{assetId}";
                generated.Add(new GeneratedVoice(
                    item.SceneIndex,
                    item.LineIndex,
                    new AssetRef(assetId, AssetType.AUDIO, uri),
                    new GameAudioAsset(
                        package.PackageId,
                        assetId,
                        audio.ContentType,
                        audio.Data,
                        DateTimeOffset.UtcNow)));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is HttpRequestException
                    or JsonException
                    or InvalidDataException
                    or InvalidOperationException
                    or ArgumentException
                    or OperationCanceledException)
            {
                _logger.LogWarning(
                    "MiMo voice synthesis skipped package {PackageId}, scene {SceneId}, line {LineIndex}; failureType={FailureType}",
                    package.PackageId,
                    item.SceneId,
                    item.LineIndex,
                    exception.GetType().Name);

                failures.Add(new VoiceSynthesisFailure(
                    item.SceneId,
                    item.LineIndex,
                    item.Line.SpeakerId,
                    item.Line.Text,
                    exception.GetType().Name));
            }
            finally
            {
                gate.Release();
                var done = Interlocked.Increment(ref completed);
                reportProgress?.Invoke(86 + (int)Math.Floor(7d * done / lines.Length));
            }
        }).ToArray();

        await Task.WhenAll(tasks);

        var ordered = generated
            .OrderBy(item => item.SceneIndex)
            .ThenBy(item => item.LineIndex)
            .ToArray();
        if (ordered.Length == 0)
            return new PackageVoiceResult(package, Array.Empty<GameAudioAsset>());

        var packageAssets = package.Assets ?? Array.Empty<AssetRef>();
        var enriched = package with
        {
            Assets = packageAssets.Concat(ordered.Select(item => item.Reference)).ToArray(),
        };

        _logger.LogInformation(
            "MiMo voice synthesis completed for package {PackageId}; generated={Generated}; requested={Requested}; model={Model}",
            package.PackageId,
            ordered.Length,
            lines.Length,
            _ttsClient.ModelName);

        return new PackageVoiceResult(
            enriched,
            ordered.Select(item => item.Audio).ToArray(),
            failures.OrderBy(item => item.SceneId, StringComparer.Ordinal)
                .ThenBy(item => item.LineIndex)
                .ToArray());
    }

    public static string VoiceAssetId(int sceneIndex, int lineIndex, string? locale = null)
        => string.IsNullOrWhiteSpace(locale)
            ? $"voice-{sceneIndex:D3}-{lineIndex:D3}"
            : $"voice-{sceneIndex:D3}-{lineIndex:D3}-{locale.Trim()}";

    /// <summary>取该句在指定语言下的译文；没有译文时返回 null（回落到原文）。</summary>
    private static string? ResolveTranslatedText(
        GamePackage package,
        string? locale,
        string sceneId,
        int lineIndex)
    {
        if (string.IsNullOrWhiteSpace(locale) || package.I18n is null)
            return null;
        if (!package.I18n.TryGetValue(locale.Trim(), out var entries) || entries is null)
            return null;

        return entries.TryGetValue(StoryI18n.DialogueKey(sceneId, lineIndex), out var text)
               && !string.IsNullOrWhiteSpace(text)
            ? text
            : null;
    }

    private bool ShouldSynthesize(DialogueLine line) =>
        line is not null
        && !string.IsNullOrWhiteSpace(line.Text)
        && (_characterVoiceCatalog.ShouldSynthesize(line.SpeakerId) || _options.SynthesizeNarration);

    /// <summary>
    /// 单独合成一句（§12.10「重试合成此句」）。失败时返回 Succeeded=false 与失败类型，
    /// 不影响已经合成好的其它音频。
    /// </summary>
    public async Task<VoiceLineResult> SynthesizeLineAsync(
        GamePackage package,
        string sceneId,
        int dialogueIndex,
        bool includeNarration = false,
        CancellationToken cancellationToken = default,
        string? locale = null)
    {
        ArgumentNullException.ThrowIfNull(package);

        var scenes = package.Scenes ?? Array.Empty<Scene>();
        var sceneIndex = Array.FindIndex(
            scenes, scene => scene is not null && scene.SceneId == sceneId);
        if (sceneIndex < 0)
            return new VoiceLineResult(false, null, null, "SCENE_NOT_FOUND");

        var scene = scenes[sceneIndex];
        if (dialogueIndex < 0 || dialogueIndex >= scene.Dialogue.Length)
            return new VoiceLineResult(false, null, null, "DIALOGUE_INDEX_OUT_OF_RANGE");

        var line = scene.Dialogue[dialogueIndex];
        if (line is null || string.IsNullOrWhiteSpace(line.Text))
            return new VoiceLineResult(false, null, null, "EMPTY_DIALOGUE");

        if (!_ttsClient.IsEnabled)
            return new VoiceLineResult(false, null, null, "TTS_DISABLED");

        if (!includeNarration && !_characterVoiceCatalog.ShouldSynthesize(line.SpeakerId))
            return new VoiceLineResult(false, null, null, "SPEAKER_EXCLUDED");

        try
        {
            var profile = _characterVoiceCatalog.ResolveVoice(line.SpeakerId);
            var context = _characterVoiceCatalog.BuildVoiceContext(profile, line.Emotion);
            var translated = ResolveTranslatedText(package, locale, sceneId, dialogueIndex);
            var audio = await _ttsClient.SynthesizeAsync(
                translated ?? line.Text,
                profile.Voice,
                context,
                cancellationToken);

            var assetId = translated is null
                ? VoiceAssetId(sceneIndex, dialogueIndex)
                : VoiceAssetId(sceneIndex, dialogueIndex, locale!);
            var uri = $"/api/v1/game-packages/{package.PackageId}/audio/{assetId}";
            return new VoiceLineResult(
                true,
                new GameAudioAsset(
                    package.PackageId,
                    assetId,
                    audio.ContentType,
                    audio.Data,
                    DateTimeOffset.UtcNow),
                new AssetRef(assetId, AssetType.AUDIO, uri),
                null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is HttpRequestException
                or JsonException
                or InvalidDataException
                or InvalidOperationException
                or ArgumentException
                or OperationCanceledException)
        {
            _logger.LogWarning(
                "MiMo voice synthesis retry failed for package {PackageId}, scene {SceneId}, line {LineIndex}; failureType={FailureType}",
                package.PackageId,
                sceneId,
                dialogueIndex,
                exception.GetType().Name);
            return new VoiceLineResult(false, null, null, exception.GetType().Name);
        }
    }

    private sealed record PendingDialogue(int SceneIndex, int LineIndex, string SceneId, DialogueLine Line);
    private sealed record GeneratedVoice(
        int SceneIndex,
        int LineIndex,
        AssetRef Reference,
        GameAudioAsset Audio);
}
