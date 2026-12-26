namespace PracticeService.Domain;

/// <summary>
/// 组合题（synthesis：单独都懂但从没一起考过）。
/// 只组合「各自单独练过、且没有一起练过」的知识点；每周最多 3 道，进「挑战」分区。
/// </summary>
public static class CombinationQuestionRules
{
    public const int MaxPerWeek = 3;
    public const string QuestionTag = "combination";
    public const string ChallengePartition = "challenge";

    public sealed record Pair(Guid FirstPointId, Guid SecondPointId);

    /// <summary>
    /// 选出本周还可以生成的组合题对：两个知识点必须属于同一层（同一章），
    /// 都单独练过，且这一对没有一起练过。
    /// </summary>
    public static IReadOnlyList<Pair> SelectPairs(
        IReadOnlyList<PlanGraphPoint> points,
        IReadOnlySet<Guid> practisedAlone,
        IReadOnlySet<string> practisedTogether,
        int existingThisWeek)
    {
        var budget = MaxPerWeek - Math.Max(0, existingThisWeek);
        if (budget <= 0) return [];
        var pairs = new List<Pair>();
        var ordered = points
            .Where(point => point.KnowledgePointId != Guid.Empty)
            .OrderBy(point => point.ChapterId).ThenBy(point => point.KnowledgePointId)
            .ToArray();
        for (var i = 0; i < ordered.Length && pairs.Count < budget; i++)
        {
            for (var j = i + 1; j < ordered.Length && pairs.Count < budget; j++)
            {
                var left = ordered[i]; var right = ordered[j];
                if (left.ChapterId != right.ChapterId) continue;
                if (!practisedAlone.Contains(left.KnowledgePointId) || !practisedAlone.Contains(right.KnowledgePointId)) continue;
                var key = PairKey(left.KnowledgePointId, right.KnowledgePointId);
                if (practisedTogether.Contains(key)) continue;
                pairs.Add(new(left.KnowledgePointId, right.KnowledgePointId));
            }
        }
        return pairs;
    }

    /// <summary>无序知识点对的稳定标识，用于判断「是否一起练过」。</summary>
    public static string PairKey(Guid first, Guid second)
    {
        var left = first.ToString("D"); var right = second.ToString("D");
        return string.CompareOrdinal(left, right) <= 0 ? left + "|" + right : right + "|" + left;
    }

    /// <summary>统计最近 7 天内已经生成的组合题数量。</summary>
    public static int CountThisWeek(IReadOnlyList<PracticeQuestion> questions, DateTimeOffset now)
    {
        var since = now.AddDays(-7);
        return questions.Count(question =>
            string.Equals(question.Tag, QuestionTag, StringComparison.Ordinal)
            && question.CreatedAt >= since);
    }
}
