using System.Collections.Concurrent;

// ============================================================================
// §12.4 / §12.5 故事进度：用户播放进度、CG 与结局解锁、章节选择
//
// 进度是「集合语义」：同一事件重复上报不会重复解锁，天然幂等。
// 进度表按 (packageId, userId) 存放，是画廊解锁状态的唯一事实源。
// ============================================================================

/// <summary>用户在一个剧情包上的进度快照。</summary>
public sealed record StoryProgressSnapshot(
    Guid PackageId,
    string UserId,
    string SceneId,
    int DialogueIndex,
    IReadOnlyCollection<string> ReadLines,
    IReadOnlyCollection<string> VisitedScenes,
    IReadOnlyCollection<string> ChosenChoices,
    IReadOnlyCollection<string> Markers,
    IReadOnlyCollection<string> UnlockedCgIds,
    IReadOnlyCollection<string> UnlockedEndingIds,
    bool HooksEnabled)
{
    /// <summary>空进度。</summary>
    public static StoryProgressSnapshot Empty(Guid packageId, string userId) => new(
        packageId,
        userId,
        string.Empty,
        -1,
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        HooksEnabled: false);
}

/// <summary>一次进度上报。缺失字段表示「本次不涉及」。</summary>
public sealed record StoryProgressUpdate(
    string? SceneId,
    int? DialogueIndex,
    string? CgId,
    string? EndingId,
    string? Marker,
    string? ChoiceId);

/// <summary>
/// 播放档案：3 个存档槽 + 播放设置（§12.2）。与进度一起按 (packageId, userId) 存放。
/// </summary>
public sealed record StoryPlaybackProfile(
    IReadOnlyList<SaveSlot?> Slots,
    PlaybackSettings Settings)
{
    /// <summary>空档案：3 个空槽 + 默认设置。</summary>
    public static StoryPlaybackProfile Empty() => new(
        new SaveSlot?[SaveSlotManager.SlotCount],
        new PlaybackSettings());
}

/// <summary>故事进度存储。</summary>
public interface IStoryProgressStore
{
    /// <summary>读取进度（不存在时返回空进度）。</summary>
    StoryProgressSnapshot Get(Guid packageId, string userId);

    /// <summary>应用一次进度上报（幂等）。</summary>
    StoryProgressSnapshot Apply(Guid packageId, string userId, StoryProgressUpdate update);

    /// <summary>整体覆盖进度（导入剧情包时使用）。</summary>
    StoryProgressSnapshot Replace(Guid packageId, string userId, StoryProgressSnapshot snapshot);

    /// <summary>设置钩子启用状态（导入包默认禁用，需用户确认后启用）。</summary>
    void SetHooksEnabled(Guid packageId, string userId, bool enabled);

    /// <summary>读取播放档案（存档槽 + 设置）。</summary>
    StoryPlaybackProfile GetProfile(Guid packageId, string userId);

    /// <summary>保存播放档案（整体覆盖）。</summary>
    StoryPlaybackProfile SaveProfile(Guid packageId, string userId, StoryPlaybackProfile profile);
}

/// <summary>内存实现（Mock 模式与单测使用）。</summary>
public sealed class InMemoryStoryProgressStore : IStoryProgressStore
{
    private readonly ConcurrentDictionary<(Guid PackageId, string UserId), StoryProgressSnapshot> _progress = new();
    private readonly ConcurrentDictionary<(Guid PackageId, string UserId), StoryPlaybackProfile> _profiles = new();
    private readonly object _gate = new();

    public StoryProgressSnapshot Get(Guid packageId, string userId)
        => _progress.TryGetValue((packageId, userId), out var snapshot)
            ? snapshot
            : StoryProgressSnapshot.Empty(packageId, userId);

    public StoryProgressSnapshot Apply(Guid packageId, string userId, StoryProgressUpdate update)
    {
        lock (_gate)
        {
            var current = Get(packageId, userId);

            var readLines = new HashSet<string>(current.ReadLines, StringComparer.Ordinal);
            var visitedScenes = new HashSet<string>(current.VisitedScenes, StringComparer.Ordinal);
            var chosenChoices = new HashSet<string>(current.ChosenChoices, StringComparer.Ordinal);
            var markers = new HashSet<string>(current.Markers, StringComparer.Ordinal);
            var cgIds = new HashSet<string>(current.UnlockedCgIds, StringComparer.Ordinal);
            var endingIds = new HashSet<string>(current.UnlockedEndingIds, StringComparer.Ordinal);

            var sceneId = string.IsNullOrWhiteSpace(update.SceneId) ? current.SceneId : update.SceneId!;
            var dialogueIndex = update.DialogueIndex ?? current.DialogueIndex;

            if (!string.IsNullOrWhiteSpace(update.SceneId))
            {
                visitedScenes.Add(update.SceneId!);
                if (update.DialogueIndex is >= 0)
                    readLines.Add(SkipReadController.LineKey(update.SceneId!, update.DialogueIndex.Value));
            }

            if (!string.IsNullOrWhiteSpace(update.ChoiceId))
                chosenChoices.Add(update.ChoiceId!);

            if (!string.IsNullOrWhiteSpace(update.Marker))
                markers.Add(update.Marker!);

            if (!string.IsNullOrWhiteSpace(update.CgId))
                cgIds.Add(update.CgId!);

            if (!string.IsNullOrWhiteSpace(update.EndingId))
                endingIds.Add(update.EndingId!);

            var updated = current with
            {
                SceneId = sceneId,
                DialogueIndex = dialogueIndex,
                ReadLines = readLines.ToArray(),
                VisitedScenes = visitedScenes.ToArray(),
                ChosenChoices = chosenChoices.ToArray(),
                Markers = markers.ToArray(),
                UnlockedCgIds = cgIds.ToArray(),
                UnlockedEndingIds = endingIds.ToArray(),
            };

            _progress[(packageId, userId)] = updated;
            return updated;
        }
    }

    public StoryProgressSnapshot Replace(Guid packageId, string userId, StoryProgressSnapshot snapshot)
    {
        lock (_gate)
        {
            _progress[(packageId, userId)] = snapshot with { PackageId = packageId, UserId = userId };
            return _progress[(packageId, userId)];
        }
    }

    public void SetHooksEnabled(Guid packageId, string userId, bool enabled)
    {
        lock (_gate)
        {
            var current = Get(packageId, userId);
            _progress[(packageId, userId)] = current with { HooksEnabled = enabled };
        }
    }

    public StoryPlaybackProfile GetProfile(Guid packageId, string userId)
        => _profiles.TryGetValue((packageId, userId), out var profile)
            ? profile
            : StoryPlaybackProfile.Empty();

    public StoryPlaybackProfile SaveProfile(Guid packageId, string userId, StoryPlaybackProfile profile)
    {
        lock (_gate)
        {
            _profiles[(packageId, userId)] = profile;
            return profile;
        }
    }
}
