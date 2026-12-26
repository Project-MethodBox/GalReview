namespace PracticeService.Domain;

/// <summary>学习者对知识点的自评：记住了 / 模糊 / 忘了。</summary>
public enum KnowledgeReviewRating { Remembered, Fuzzy, Forgotten }

/// <summary>知识点复习记录：自评、笔记与复习次数（编辑笔记也算一次复习）。</summary>
public sealed record KnowledgePointReview(
    Guid ProjectId,
    Guid KnowledgePointId,
    Guid OwnerUserId,
    string? Note,
    KnowledgeReviewRating? Rating,
    int ReviewCount,
    DateTimeOffset UpdatedAt);

/// <summary>自评 token：remembered（记住了）/ fuzzy（模糊）/ forgotten（忘了）。</summary>
public static class KnowledgeReviewRules
{
    public const string Remembered = "remembered";
    public const string Fuzzy = "fuzzy";
    public const string Forgotten = "forgotten";

    /// <summary>解析自评 token；无法识别时返回 null，由调用方返回校验错误。</summary>
    public static KnowledgeReviewRating? Parse(string? token) => token?.Trim().ToLowerInvariant() switch
    {
        Remembered => KnowledgeReviewRating.Remembered,
        Fuzzy => KnowledgeReviewRating.Fuzzy,
        Forgotten => KnowledgeReviewRating.Forgotten,
        _ => null
    };
}

/// <summary>四档自评的解析与质量映射（§6.2：Again=答错、Hard=部分要点对、Good=首答全对、Easy=首答全对且用时短）。</summary>
public enum PracticeSelfRating { Again, Hard, Good, Easy }

public static class SelfRatingRules
{
    public const string Again = "again";
    public const string Hard = "hard";
    public const string Good = "good";
    public const string Easy = "easy";

    /// <summary>解析自评 token；无法识别时返回 null，由调用方返回校验错误。</summary>
    public static PracticeSelfRating? Parse(string? token) => token?.Trim().ToLowerInvariant() switch
    {
        Again => PracticeSelfRating.Again,
        Hard => PracticeSelfRating.Hard,
        Good => PracticeSelfRating.Good,
        Easy => PracticeSelfRating.Easy,
        _ => null
    };

    /// <summary>答对时的质量分：hard=3、good=4、easy=5，都不低于契约要求的 3。</summary>
    public static int QualityFor(PracticeSelfRating rating, int? automaticQuality) => rating switch
    {
        PracticeSelfRating.Hard => 3,
        PracticeSelfRating.Good => 4,
        PracticeSelfRating.Easy => 5,
        _ => Math.Clamp(automaticQuality ?? 0, 0, 2)
    };
}
