// ============================================================================
// §12.1 任意句回跳：纯播放状态机
//
// 播放状态 = 场景 + 对白下标 + 已选分支栈；计分账本（Answers）与播放位置解耦，
// 因此「回到上一句」只回退播放位置，永远不撤销计分；
// 「回到上一个选择点」恢复当时的快照（分支栈 + 当时的作答状态 = 未答），
// 重新作答记为 extra 而不是新的计分答案（与 §8.3 首答防刷同口径）。
//
// 本文件不依赖存储与网络，可单测覆盖每一条状态迁移。
// ============================================================================

/// <summary>播放模式。计分模式记录得分；回看模式（§12.5 章节选择）只走分支不计分。</summary>
public enum PlaybackMode
{
    Scored,
    Replay,
}

/// <summary>分支栈中的一步：玩家在某场景选择了某个选项。</summary>
public sealed record PlaybackBranchStep(string SceneId, string ChoiceId, string? NextSceneId);

/// <summary>
/// 一条作答记录。IsExtra=true 表示重复作答或回看模式下的作答：只记录，不计入分数。
/// </summary>
public sealed record PlaybackAnswer(
    string QuestionKey,
    string ChoiceId,
    string SceneId,
    double ScoreDelta,
    bool Correct,
    bool IsExtra,
    int Order);

/// <summary>选择点快照：记录「当时」的分支栈、作答状态与播放位置。</summary>
public sealed record PlaybackSnapshot(
    string SceneId,
    int DialogueIndex,
    bool AwaitingChoice,
    IReadOnlyList<PlaybackBranchStep> BranchStack,
    IReadOnlyDictionary<string, string> AnsweredQuestions);

/// <summary>播放状态（可序列化，用于存档槽与跨端恢复）。</summary>
public sealed record PlaybackState(
    string SceneId,
    int DialogueIndex,
    bool AwaitingChoice,
    IReadOnlyList<PlaybackBranchStep> BranchStack,
    IReadOnlyDictionary<string, string> AnsweredQuestions,
    IReadOnlyList<PlaybackAnswer> Answers,
    double Score);

/// <summary>状态机操作的结果类型。</summary>
public enum PlaybackOutcome
{
    Advanced,
    Back,
    Rewound,
    ChoiceSelected,
    ChoiceRequired,
    EndOfStory,
    Rejected,
}

/// <summary>状态机操作结果。</summary>
public sealed record PlaybackTransition(PlaybackState State, PlaybackOutcome Outcome, string? Message = null)
{
    public bool Accepted => Outcome != PlaybackOutcome.Rejected;
}

/// <summary>
/// 剧情播放状态机。纯逻辑，不做持久化：调用方负责把 <see cref="State"/> 落库。
/// </summary>
public sealed class PlaybackStateMachine
{
    private readonly GamePackage _package;
    private readonly IReadOnlyDictionary<string, Scene> _scenes;
    private readonly List<PlaybackBranchStep> _branchStack = [];
    private readonly Dictionary<string, string> _answered = new(StringComparer.Ordinal);
    private readonly List<PlaybackAnswer> _answers = [];
    private readonly List<PlaybackSnapshot> _choiceSnapshots = [];
    private readonly List<PlaybackPosition> _history = [];
    private readonly PlaybackMode _mode;

    private string _sceneId;
    private int _dialogueIndex;
    private bool _awaitingChoice;

    public PlaybackStateMachine(GamePackage package, PlaybackMode mode = PlaybackMode.Scored)
    {
        _package = package ?? throw new ArgumentNullException(nameof(package));
        _mode = mode;
        _scenes = (package.Scenes ?? Array.Empty<Scene>())
            .Where(scene => scene is not null && !string.IsNullOrWhiteSpace(scene.SceneId))
            .GroupBy(scene => scene.SceneId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        _sceneId = package.EntrySceneId;
        _dialogueIndex = 0;
        _history.Add(new PlaybackPosition(_sceneId, 0, false));
    }

    /// <summary>当前播放状态。</summary>
    public PlaybackState State => new(
        _sceneId,
        _dialogueIndex,
        _awaitingChoice,
        _branchStack.ToArray(),
        new Dictionary<string, string>(_answered, StringComparer.Ordinal),
        _answers.ToArray(),
        Score);

    /// <summary>当前分支栈。</summary>
    public IReadOnlyList<PlaybackBranchStep> BranchStack => _branchStack;

    /// <summary>作答账本（含 extra 记录）。</summary>
    public IReadOnlyList<PlaybackAnswer> Answers => _answers;

    /// <summary>累计得分：只统计首次（Primary）作答，回看与重复作答不加分。</summary>
    public double Score => _answers.Where(answer => !answer.IsExtra).Sum(answer => answer.ScoreDelta);

    /// <summary>当前是否停在选择点。</summary>
    public bool AwaitingChoice => _awaitingChoice;

    /// <summary>
    /// 前进一句。到场景末尾且该场景有选项时停在选择点；无选项的场景视为故事结束。
    /// </summary>
    public PlaybackTransition Advance()
    {
        var scene = CurrentScene();
        if (scene is null)
            return Reject("当前场景不存在：" + _sceneId);
        if (_awaitingChoice)
            return new PlaybackTransition(State, PlaybackOutcome.ChoiceRequired, "需要先选择一个选项。");

        if (_dialogueIndex + 1 < scene.Dialogue.Length)
        {
            MoveTo(scene.SceneId, _dialogueIndex + 1, awaitingChoice: false);
            return new PlaybackTransition(State, PlaybackOutcome.Advanced);
        }

        if (scene.Choices.Length > 0)
        {
            // 选择点不新增历史行：位置没变，只是等待玩家做选择，
            // 这样「回到上一句」会退到上一句而不是同一句。
            _awaitingChoice = true;
            return new PlaybackTransition(State, PlaybackOutcome.ChoiceRequired, "到达选择点。");
        }

        return new PlaybackTransition(State, PlaybackOutcome.EndOfStory, "故事结束。");
    }

    /// <summary>
    /// 回到上一句：只回退播放位置，分支栈与计分账本都不动。
    /// </summary>
    public PlaybackTransition Back()
    {
        if (_history.Count <= 1)
            return Reject("已经是最早的一句。");

        _history.RemoveAt(_history.Count - 1);
        var previous = _history[^1];
        _sceneId = previous.SceneId;
        _dialogueIndex = previous.DialogueIndex;
        _awaitingChoice = previous.AwaitingChoice;
        return new PlaybackTransition(State, PlaybackOutcome.Back);
    }

    /// <summary>
    /// 回到上一个选择点：恢复当时的快照（分支栈 + 当时的作答状态 = 未答）。
    /// 计分账本不截断，因此已得的分数不会被撤销；重新作答会被记为 extra。
    /// </summary>
    public PlaybackTransition RewindToChoice()
    {
        if (_choiceSnapshots.Count == 0)
            return Reject("没有可以回跳的选择点。");

        var snapshot = _choiceSnapshots[^1];
        _choiceSnapshots.RemoveAt(_choiceSnapshots.Count - 1);
        RestoreSnapshotCore(snapshot);
        return new PlaybackTransition(State, PlaybackOutcome.Rewound, "已回到上一个选择点。");
    }

    /// <summary>
    /// 选择一个选项。首次作答记为计分答案；同一题重复作答记为 extra（不加分）。
    /// </summary>
    public PlaybackTransition SelectChoice(string choiceId)
    {
        if (!_awaitingChoice)
            return Reject("当前不在选择点。");

        var scene = CurrentScene();
        if (scene is null)
            return Reject("当前场景不存在：" + _sceneId);

        var choice = scene.Choices.FirstOrDefault(item => item.ChoiceId == choiceId);
        if (choice is null)
            return Reject("选项不存在：" + choiceId);

        // 快照：记录「作答之前」的状态，回跳时据此恢复。
        _choiceSnapshots.Add(CaptureSnapshot());

        var questionKey = QuestionKey(scene, choice);
        var alreadyAnswered = _answers.Any(answer => answer.QuestionKey == questionKey && !answer.IsExtra);
        var isExtra = alreadyAnswered || _mode == PlaybackMode.Replay;
        var scoreDelta = isExtra ? 0d : choice.ScoreDelta;

        _answers.Add(new PlaybackAnswer(
            questionKey,
            choice.ChoiceId,
            scene.SceneId,
            scoreDelta,
            choice.Correct ?? false,
            isExtra,
            _answers.Count + 1));
        _answered[questionKey] = choice.ChoiceId;

        _branchStack.Add(new PlaybackBranchStep(scene.SceneId, choice.ChoiceId, choice.NextSceneId));

        if (!string.IsNullOrWhiteSpace(choice.NextSceneId) && _scenes.ContainsKey(choice.NextSceneId))
        {
            MoveTo(choice.NextSceneId, 0, awaitingChoice: false);
            return new PlaybackTransition(State, PlaybackOutcome.ChoiceSelected);
        }

        _awaitingChoice = false;
        return new PlaybackTransition(State, PlaybackOutcome.EndOfStory, "故事结束。");
    }

    /// <summary>
    /// 恢复到指定快照。分支栈与作答状态回到快照时刻，计分账本保留（回跳不撤销计分）。
    /// </summary>
    public PlaybackTransition RestoreSnapshot(PlaybackSnapshot snapshot)
    {
        if (snapshot is null)
            return Reject("快照不能为空。");

        RestoreSnapshotCore(snapshot);
        return new PlaybackTransition(State, PlaybackOutcome.Rewound, "已恢复快照。");
    }

    /// <summary>从持久化的状态重建状态机（存档槽 / 跨端恢复）。</summary>
    public static PlaybackStateMachine Restore(
        GamePackage package,
        PlaybackState state,
        PlaybackMode mode = PlaybackMode.Scored)
    {
        var machine = new PlaybackStateMachine(package, mode);
        machine._sceneId = state.SceneId;
        machine._dialogueIndex = state.DialogueIndex;
        machine._awaitingChoice = state.AwaitingChoice;
        machine._branchStack.Clear();
        foreach (var step in state.BranchStack)
            machine._branchStack.Add(step);
        machine._answered.Clear();
        foreach (var pair in state.AnsweredQuestions)
            machine._answered[pair.Key] = pair.Value;
        machine._answers.Clear();
        foreach (var answer in state.Answers)
            machine._answers.Add(answer);
        machine._history.Clear();
        machine._history.Add(new PlaybackPosition(state.SceneId, state.DialogueIndex, state.AwaitingChoice));
        return machine;
    }

    // -----------------------------------------------------------------------
    // 内部实现
    // -----------------------------------------------------------------------

    private Scene? CurrentScene()
        => _scenes.TryGetValue(_sceneId, out var scene) ? scene : null;

    private PlaybackTransition Reject(string message)
        => new(State, PlaybackOutcome.Rejected, message);

    private void MoveTo(string sceneId, int dialogueIndex, bool awaitingChoice)
    {
        _sceneId = sceneId;
        _dialogueIndex = dialogueIndex;
        _awaitingChoice = awaitingChoice;
        PushHistory();
    }

    private void PushHistory()
        => _history.Add(new PlaybackPosition(_sceneId, _dialogueIndex, _awaitingChoice));

    private PlaybackSnapshot CaptureSnapshot() => new(
        _sceneId,
        _dialogueIndex,
        _awaitingChoice,
        _branchStack.ToArray(),
        new Dictionary<string, string>(_answered, StringComparer.Ordinal));

    private void RestoreSnapshotCore(PlaybackSnapshot snapshot)
    {
        _branchStack.Clear();
        foreach (var step in snapshot.BranchStack)
            _branchStack.Add(step);

        _answered.Clear();
        foreach (var pair in snapshot.AnsweredQuestions)
            _answered[pair.Key] = pair.Value;

        _sceneId = snapshot.SceneId;
        _dialogueIndex = snapshot.DialogueIndex;
        _awaitingChoice = snapshot.AwaitingChoice;

        // 历史回退到快照位置；找不到时以快照位置重建历史。
        var index = _history.FindLastIndex(position =>
            position.SceneId == snapshot.SceneId && position.DialogueIndex == snapshot.DialogueIndex);
        if (index >= 0)
            _history.RemoveRange(index + 1, _history.Count - index - 1);
        else
        {
            _history.Clear();
            _history.Add(new PlaybackPosition(snapshot.SceneId, snapshot.DialogueIndex, snapshot.AwaitingChoice));
        }
    }

    private static string QuestionKey(Scene scene, Choice choice)
        => choice.QuestionId != Guid.Empty
            ? choice.QuestionId.ToString("D")
            : scene.SceneId + ":" + choice.ChoiceId;

    private sealed record PlaybackPosition(string SceneId, int DialogueIndex, bool AwaitingChoice);
}
