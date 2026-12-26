namespace PracticeService.Domain;

/// <summary>错题轮中的一道题及其连续答对次数。</summary>
public sealed record WrongQuestionRoundItem(Guid QuestionId, int CorrectStreak, bool Completed);

/// <summary>错题轮（Lecta：两对即出）：每轮最多 20 题，答对两次即出轮，答错重置计数。</summary>
public sealed record WrongQuestionRound(
    Guid RoundId,
    Guid ProjectId,
    Guid OwnerUserId,
    int RoundNumber,
    IReadOnlyList<WrongQuestionRoundItem> Items,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt)
{
    // 已经连续答对两次而离开错题池的题目：下一轮不再重复出现。
    public IReadOnlyList<Guid> ClearedQuestionIds { get; init; } = [];
}

/// <summary>错题轮规则：轮容量、答对出轮次数与计数重置。</summary>
public static class WrongQuestionRules
{
    public const int MaxQuestionsPerRound = 20;
    public const int CorrectAnswersToLeaveRound = 2;

    /// <summary>按最近未答对的错题顺序开一轮，超出 20 题的部分留到下一轮。</summary>
    public static WrongQuestionRound Start(
        Guid projectId,
        Guid ownerUserId,
        int roundNumber,
        IReadOnlyList<Guid> wrongQuestionIds,
        DateTimeOffset now,
        IReadOnlyList<Guid>? clearedQuestionIds = null)
    {
        var cleared = (clearedQuestionIds ?? []).ToHashSet();
        var items = wrongQuestionIds
            .Where(questionId => !cleared.Contains(questionId))
            .Distinct()
            .Take(MaxQuestionsPerRound)
            .Select(questionId => new WrongQuestionRoundItem(questionId, 0, false))
            .ToArray();
        return new(Guid.NewGuid(), projectId, ownerUserId, roundNumber, items, now, null)
        {
            ClearedQuestionIds = cleared.ToArray()
        };
    }

    /// <summary>
    /// 记录一次作答：答对计数加一，达到两次即出轮；答错立刻把计数清零。
    /// 题目不在本轮时返回 null，调用方按「不是本轮题目」处理。
    /// </summary>
    public static WrongQuestionRound? Apply(WrongQuestionRound round, Guid questionId, bool correct)
    {
        var index = round.Items.ToList().FindIndex(item => item.QuestionId == questionId);
        if (index < 0) return null;
        var items = round.Items.ToArray();
        var current = items[index];
        if (current.Completed) return round;
        IReadOnlyList<Guid> cleared = round.ClearedQuestionIds;
        if (correct)
        {
            var streak = current.CorrectStreak + 1;
            var left = streak >= CorrectAnswersToLeaveRound;
            items[index] = current with { CorrectStreak = streak, Completed = left };
            if (left) cleared = cleared.Contains(questionId) ? cleared : cleared.Append(questionId).ToArray();
        }
        else
        {
            items[index] = current with { CorrectStreak = 0 };
        }
        var remaining = items.Count(item => !item.Completed);
        DateTimeOffset? completed = remaining == 0 ? round.CompletedAt ?? DateTimeOffset.UtcNow : null;
        return round with { Items = items, CompletedAt = completed, ClearedQuestionIds = cleared };
    }

    public static int RemainingCount(WrongQuestionRound round) => round.Items.Count(item => !item.Completed);
}
