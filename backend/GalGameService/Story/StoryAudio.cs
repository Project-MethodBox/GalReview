// ============================================================================
// §12.10 素材：按场景预载 / 卸载音频
//
// 服务端给出「场景 → 音频资源」映射与预载预算，播放器据此决定预载与卸载
// （Monogatari 的资源预载 / 卸载控内存口径）。
// ============================================================================

/// <summary>单个场景的音频资源清单。</summary>
public sealed record SceneAudioAssets(string SceneId, IReadOnlyList<string> AssetIds);

/// <summary>按场景组织的音频计划。</summary>
public sealed class SceneAudioPlan
{
    private readonly Dictionary<string, SceneAudioAssets> _byScene;

    private SceneAudioPlan(Dictionary<string, SceneAudioAssets> byScene) => _byScene = byScene;

    /// <summary>
    /// 从游戏包构建音频计划。语音资源的 assetId 形如 voice-{场景序号:D3}-{对白序号:D3}。
    /// </summary>
    public static SceneAudioPlan Build(GamePackage package)
    {
        var scenes = (package.Scenes ?? Array.Empty<Scene>())
            .Where(scene => scene is not null)
            .ToArray();

        var byScene = new Dictionary<string, SceneAudioAssets>(StringComparer.Ordinal);
        foreach (var asset in package.Assets ?? Array.Empty<AssetRef>())
        {
            if (asset is null || asset.Type != AssetType.AUDIO)
                continue;
            if (!TryParseVoiceAssetId(asset.AssetId, out var sceneIndex))
                continue;
            if (sceneIndex < 0 || sceneIndex >= scenes.Length)
                continue;

            var sceneId = scenes[sceneIndex].SceneId;
            if (!byScene.TryGetValue(sceneId, out var entry))
            {
                entry = new SceneAudioAssets(sceneId, Array.Empty<string>());
                byScene[sceneId] = entry;
            }

            byScene[sceneId] = entry with { AssetIds = entry.AssetIds.Concat(new[] { asset.AssetId }).ToArray() };
        }

        return new SceneAudioPlan(byScene);
    }

    /// <summary>某场景需要的音频资源。</summary>
    public IReadOnlyList<string> AssetsFor(string sceneId)
        => _byScene.TryGetValue(sceneId, out var entry) ? entry.AssetIds : Array.Empty<string>();

    /// <summary>全部场景的音频计划。</summary>
    public IReadOnlyList<SceneAudioAssets> Scenes => _byScene.Values.ToArray();

    /// <summary>解析语音资源 id 中的场景序号。</summary>
    public static bool TryParseVoiceAssetId(string? assetId, out int sceneIndex)
    {
        sceneIndex = -1;
        if (string.IsNullOrWhiteSpace(assetId))
            return false;
        if (!assetId.StartsWith("voice-", StringComparison.Ordinal))
            return false;

        var parts = assetId.Split('-');
        if (parts.Length < 2)
            return false;

        return int.TryParse(parts[1], out sceneIndex);
    }
}

/// <summary>
/// 音频预载预算：超过上限时按「最久未使用」卸载场景，避免长篇剧情把内存吃满。
/// </summary>
public sealed class SceneAudioBudget
{
    private readonly int _maxLoadedScenes;
    private readonly Dictionary<string, long> _loaded = new(StringComparer.Ordinal);
    private long _clock;

    public SceneAudioBudget(int maxLoadedScenes = 2)
        => _maxLoadedScenes = Math.Max(1, maxLoadedScenes);

    /// <summary>当前已预载的场景。</summary>
    public IReadOnlyCollection<string> LoadedScenes => _loaded.Keys.ToArray();

    /// <summary>预载一个场景；超出预算时卸载最久未使用的场景。返回被卸载的场景。</summary>
    public IReadOnlyList<string> Load(string sceneId)
    {
        if (string.IsNullOrWhiteSpace(sceneId))
            return Array.Empty<string>();

        _clock++;
        _loaded[sceneId] = _clock;

        var evicted = new List<string>();
        while (_loaded.Count > _maxLoadedScenes)
        {
            var oldest = _loaded.OrderBy(pair => pair.Value).First();
            _loaded.Remove(oldest.Key);
            evicted.Add(oldest.Key);
        }

        return evicted;
    }

    /// <summary>卸载一个场景。</summary>
    public bool Unload(string sceneId) => _loaded.Remove(sceneId);
}
