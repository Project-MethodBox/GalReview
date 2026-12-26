// ============================================================================
// §12.2 播放控制：设置、存档槽、对话日志、快进、自动播放、打字机
//
// 这些模型都是纯数据 + 纯函数：播放器在前端持有同一套口径，服务端只提供
// 持久化与校验，避免「前端一套规则、后端另一套规则」的漂移。
// ============================================================================

/// <summary>
/// 播放设置。默认值与播放器一致：打字机 30 CPS、禁止跳过未读默认开启。
/// </summary>
public sealed record PlaybackSettings
{
    /// <summary>打字机默认速度（字符/秒），§12.2 规定为 30。</summary>
    public const int DefaultCharactersPerSecond = 30;

    /// <summary>文本速度（字符/秒）。</summary>
    public int TextSpeedCps { get; init; } = DefaultCharactersPerSecond;

    /// <summary>是否启用打字机效果；关闭后整句立即显示。</summary>
    public bool TypewriterEnabled { get; init; } = true;

    /// <summary>是否自动播放。</summary>
    public bool AutoPlayEnabled { get; init; }

    /// <summary>语音音量（0-1）。</summary>
    public double VoiceVolume { get; init; } = 1d;

    /// <summary>是否禁止跳过未读文本（默认禁止）。</summary>
    public bool ForbidSkippingUnread { get; init; } = true;

    /// <summary>自读屏：旁白是否也合成语音（默认关闭，§12.3）。</summary>
    public bool SynthesizeNarration { get; init; }

    /// <summary>自动播放的额外停顿。</summary>
    public int AutoPlayPauseMilliseconds { get; init; } = 1000;

    /// <summary>归一化到合法区间，避免前端传入非法值导致播放器行为异常。</summary>
    public PlaybackSettings Normalized() => this with
    {
        TextSpeedCps = Math.Clamp(TextSpeedCps, 1, 200),
        VoiceVolume = Math.Clamp(VoiceVolume, 0d, 1d),
        AutoPlayPauseMilliseconds = Math.Clamp(AutoPlayPauseMilliseconds, 0, 10_000),
    };
}

/// <summary>打字机效果时长计算。</summary>
public static class TypewriterEffect
{
    /// <summary>按字符数与 CPS 计算整句显示时长；关闭打字机时为 0。</summary>
    public static TimeSpan DurationFor(string? text, PlaybackSettings settings)
    {
        if (!settings.TypewriterEnabled)
            return TimeSpan.Zero;

        var cps = Math.Clamp(settings.TextSpeedCps, 1, 200);
        var length = (text ?? string.Empty).Length;
        if (length == 0)
            return TimeSpan.Zero;

        return TimeSpan.FromSeconds(length / (double)cps);
    }
}

/// <summary>自动播放节奏：TTS 时长 + 停顿。</summary>
public static class AutoPlayPacer
{
    /// <summary>默认停顿（毫秒）。</summary>
    public const int DefaultPauseMilliseconds = 1000;

    /// <summary>下一句的等待时长 = 语音时长 + 停顿。没有语音时只保留停顿。</summary>
    public static TimeSpan DelayFor(TimeSpan audioDuration, int pauseMilliseconds = DefaultPauseMilliseconds)
    {
        var pause = TimeSpan.FromMilliseconds(Math.Clamp(pauseMilliseconds, 0, 10_000));
        var audio = audioDuration < TimeSpan.Zero ? TimeSpan.Zero : audioDuration;
        return audio + pause;
    }

    /// <summary>下一句的等待时长（按设置）。</summary>
    public static TimeSpan DelayFor(TimeSpan audioDuration, PlaybackSettings settings)
        => DelayFor(audioDuration, settings.AutoPlayPauseMilliseconds);
}

/// <summary>对话日志的一行。</summary>
public sealed record StoryDialogueLogEntry(
    string SceneId,
    int DialogueIndex,
    string SpeakerId,
    string Text,
    DateTimeOffset At);

/// <summary>
/// 对话日志：只保留最近 50 行（可滚动查看），更早的行被丢弃。
/// </summary>
public sealed class StoryDialogueLog
{
    /// <summary>日志容量上限，§12.2 规定为 50 行。</summary>
    public const int MaxLines = 50;

    private readonly Queue<StoryDialogueLogEntry> _entries = new();
    private readonly object _gate = new();

    /// <summary>当前日志（按时间正序）。</summary>
    public IReadOnlyList<StoryDialogueLogEntry> Entries
    {
        get
        {
            lock (_gate)
                return _entries.ToArray();
        }
    }

    /// <summary>追加一行，超出容量时丢弃最早的一行。</summary>
    public void Append(StoryDialogueLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_gate)
        {
            _entries.Enqueue(entry);
            while (_entries.Count > MaxLines)
                _entries.Dequeue();
        }
    }

    /// <summary>清空日志。</summary>
    public void Clear()
    {
        lock (_gate)
            _entries.Clear();
    }

    /// <summary>日志中是否出现过某一句（用于「跳过已读」判定）。</summary>
    public bool Contains(string sceneId, int dialogueIndex)
    {
        lock (_gate)
            return _entries.Any(entry =>
                entry.SceneId == sceneId && entry.DialogueIndex == dialogueIndex);
    }
}

/// <summary>存档槽内容：场景标题 + 首行对白（§12.2）。</summary>
public sealed record SaveSlot(
    int Slot,
    string SceneId,
    string SceneTitle,
    string FirstDialogueText,
    string? BranchSummary,
    double Score,
    DateTimeOffset SavedAt);

/// <summary>
/// 存档槽管理器：固定 3 个槽位，保存即覆盖（overwrite semantics）。
/// </summary>
public sealed class SaveSlotManager
{
    /// <summary>存档槽数量，§12.2 规定为 3 个。</summary>
    public const int SlotCount = 3;

    private readonly SaveSlot?[] _slots = new SaveSlot?[SlotCount];
    private readonly object _gate = new();

    /// <summary>当前所有槽位（空槽为 null）。</summary>
    public IReadOnlyList<SaveSlot?> Slots
    {
        get
        {
            lock (_gate)
                return _slots.ToArray();
        }
    }

    /// <summary>写入槽位（覆盖同槽旧内容）。槽号必须是 1-3。</summary>
    public SaveSlot Save(
        int slot,
        string sceneId,
        string? sceneTitle,
        string? firstDialogueText,
        string? branchSummary,
        double score,
        DateTimeOffset savedAt)
    {
        if (slot is < 1 or > SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slot), "存档槽编号必须是 1-3。");

        var record = new SaveSlot(
            slot,
            sceneId,
            string.IsNullOrWhiteSpace(sceneTitle) ? sceneId : sceneTitle!,
            firstDialogueText ?? string.Empty,
            branchSummary,
            score,
            savedAt);

        lock (_gate)
            _slots[slot - 1] = record;

        return record;
    }

    /// <summary>读取槽位。</summary>
    public SaveSlot? Load(int slot)
    {
        if (slot is < 1 or > SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slot), "存档槽编号必须是 1-3。");

        lock (_gate)
            return _slots[slot - 1];
    }

    /// <summary>清空槽位。</summary>
    public bool Clear(int slot)
    {
        if (slot is < 1 or > SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slot), "存档槽编号必须是 1-3。");

        lock (_gate)
        {
            if (_slots[slot - 1] is null)
                return false;
            _slots[slot - 1] = null;
            return true;
        }
    }
}

/// <summary>快进（跳过已读）判定。</summary>
public static class SkipReadController
{
    /// <summary>已读行的键：sceneId:dialogueIndex。</summary>
    public static string LineKey(string sceneId, int dialogueIndex) => sceneId + ":" + dialogueIndex;

    /// <summary>
    /// 是否允许跳过这一句。默认设置下「禁止跳过未读」开启，只有已读文本才能被跳过。
    /// </summary>
    public static bool CanSkip(
        string sceneId,
        int dialogueIndex,
        IReadOnlySet<string> readLines,
        PlaybackSettings settings)
    {
        if (readLines.Contains(LineKey(sceneId, dialogueIndex)))
            return true;

        return !settings.ForbidSkippingUnread;
    }
}
