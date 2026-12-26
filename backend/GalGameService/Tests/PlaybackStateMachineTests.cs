using Xunit;

// ============================================================================
// §12.1 任意句回跳：播放状态机单测
//
// 关键口径：
// - 「回到上一句」只回退播放位置，不撤销计分
// - 「回到上一个选择点」恢复快照（分支栈 + 作答状态回到当时）
// - 重新作答记为 extra，不新增计分
// ============================================================================

public class PlaybackStateMachineTests
{
    private static PlaybackStateMachine CreateMachine(PlaybackMode mode = PlaybackMode.Scored)
        => new(StoryTestData.CreatePackage(), mode);

    /// <summary>把机器推进到第一个选择点。</summary>
    private static PlaybackStateMachine AdvanceToFirstChoice(PlaybackStateMachine machine)
    {
        machine.Advance();
        machine.Advance();
        return machine;
    }

    [Fact]
    public void Advance_MovesDialogueIndexForward()
    {
        var machine = CreateMachine();

        var transition = machine.Advance();

        Assert.True(transition.Accepted);
        Assert.Equal(PlaybackOutcome.Advanced, transition.Outcome);
        Assert.Equal("scene-001", transition.State.SceneId);
        Assert.Equal(1, transition.State.DialogueIndex);
    }

    [Fact]
    public void Advance_AtLastLine_StopsAtChoicePoint()
    {
        var machine = CreateMachine();

        machine.Advance();
        var transition = machine.Advance();

        Assert.Equal(PlaybackOutcome.ChoiceRequired, transition.Outcome);
        Assert.True(transition.State.AwaitingChoice);
    }

    [Fact]
    public void SelectChoice_RecordsScoredAnswer_AndAdvancesScene()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());

        var transition = machine.SelectChoice("c1");

        Assert.Equal(PlaybackOutcome.ChoiceSelected, transition.Outcome);
        Assert.Equal("scene-002", transition.State.SceneId);
        Assert.Single(transition.State.Answers);
        Assert.False(transition.State.Answers[0].IsExtra);
        Assert.Equal(1d, transition.State.Score);
        Assert.Single(transition.State.BranchStack);
        Assert.Equal("c1", transition.State.BranchStack[0].ChoiceId);
    }

    [Fact]
    public void Back_RewindsPlaybackPosition_WithoutUndoingScore()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());
        machine.SelectChoice("c1");
        var scoreAfterChoice = machine.Score;

        var transition = machine.Back();

        Assert.Equal(PlaybackOutcome.Back, transition.Outcome);
        Assert.Equal("scene-001", transition.State.SceneId);
        Assert.Equal(scoreAfterChoice, transition.State.Score);
        Assert.Single(transition.State.Answers);
    }

    [Fact]
    public void Back_BeforeAnyChoice_KeepsAnsweredStateAndBranchStack()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());

        machine.Back();

        Assert.Equal(0, machine.State.DialogueIndex);
        Assert.Empty(machine.State.BranchStack);
        Assert.Empty(machine.State.Answers);
    }

    [Fact]
    public void RewindToChoice_RestoresSnapshot_AndKeepsScore()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());
        machine.SelectChoice("c1");

        var transition = machine.RewindToChoice();

        Assert.Equal(PlaybackOutcome.Rewound, transition.Outcome);
        Assert.Equal("scene-001", transition.State.SceneId);
        Assert.True(transition.State.AwaitingChoice);
        // 分支栈回到当时（还没做这个选择）
        Assert.Empty(transition.State.BranchStack);
        // 当时的作答状态 = 未答
        Assert.Empty(transition.State.AnsweredQuestions);
        // 计分不被撤销
        Assert.Equal(1d, transition.State.Score);
        Assert.Single(transition.State.Answers);
    }

    [Fact]
    public void RewindToChoice_ThenReAnswer_CountsAsExtraAnswer()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());
        machine.SelectChoice("c1");
        machine.RewindToChoice();

        var transition = machine.SelectChoice("c2");

        Assert.Equal(2, transition.State.Answers.Count);
        Assert.True(transition.State.Answers[1].IsExtra);
        // 重复作答不加分
        Assert.Equal(1d, transition.State.Score);
    }

    [Fact]
    public void RewindToChoice_RestoresBranchStackOfEarlierChoicePoint()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());
        machine.SelectChoice("c1");
        machine.Advance();
        machine.SelectChoice("c3");

        Assert.Equal(2, machine.BranchStack.Count);

        var transition = machine.RewindToChoice();

        Assert.Equal("scene-002", transition.State.SceneId);
        Assert.Single(transition.State.BranchStack);
        Assert.Equal("c1", transition.State.BranchStack[0].ChoiceId);
    }

    [Fact]
    public void RestoreSnapshot_RestoresBranchStackAndAnsweredState()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());
        var snapshot = new PlaybackSnapshot(
            machine.State.SceneId,
            machine.State.DialogueIndex,
            machine.State.AwaitingChoice,
            machine.State.BranchStack,
            machine.State.AnsweredQuestions);

        machine.SelectChoice("c1");
        machine.Advance();
        machine.SelectChoice("c3");

        var transition = machine.RestoreSnapshot(snapshot);

        Assert.Empty(transition.State.BranchStack);
        Assert.Empty(transition.State.AnsweredQuestions);
        // 计分账本保留
        Assert.Equal(3d, transition.State.Score);
    }

    [Fact]
    public void ReplayMode_DoesNotRecordScoredAnswers()
    {
        var machine = AdvanceToFirstChoice(CreateMachine(PlaybackMode.Replay));

        var transition = machine.SelectChoice("c1");

        Assert.Single(transition.State.Answers);
        Assert.True(transition.State.Answers[0].IsExtra);
        Assert.Equal(0d, transition.State.Score);
    }

    [Fact]
    public void Advance_SceneWithoutChoices_EndsStory()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());
        machine.SelectChoice("c1");
        machine.Advance();
        machine.SelectChoice("c3");

        var transition = machine.Advance();

        Assert.Equal(PlaybackOutcome.EndOfStory, transition.Outcome);
    }

    [Fact]
    public void SelectChoice_WithoutChoicePoint_IsRejected()
    {
        var machine = CreateMachine();

        var transition = machine.SelectChoice("c1");

        Assert.False(transition.Accepted);
        Assert.Equal(PlaybackOutcome.Rejected, transition.Outcome);
        Assert.Empty(transition.State.Answers);
    }

    [Fact]
    public void SelectChoice_UnknownChoiceId_IsRejected()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());

        var transition = machine.SelectChoice("does-not-exist");

        Assert.False(transition.Accepted);
        Assert.Empty(transition.State.Answers);
        Assert.Empty(transition.State.BranchStack);
    }

    [Fact]
    public void Restore_RebuildsMachineFromPersistedState()
    {
        var machine = AdvanceToFirstChoice(CreateMachine());
        machine.SelectChoice("c1");

        var restored = PlaybackStateMachine.Restore(
            StoryTestData.CreatePackage(),
            machine.State);

        Assert.Equal("scene-002", restored.State.SceneId);
        Assert.Equal(1d, restored.State.Score);
        Assert.Single(restored.State.BranchStack);
    }
}
