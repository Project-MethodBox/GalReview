using KnowledgeService.Domain.Mastery;

namespace KnowledgeService.Application.Mastery;

/// <summary>
/// 把现有作答证据映射到 FSRS 四档评分（doc §6.2）。
/// 拒判不会走到这里：拒判本身不产生作答证据，沿用现有“拒判不写掌握度”的规则。
/// </summary>
internal static class FsrsRatingMapper
{
    /// <summary>
    /// fastAnswerSeconds 为空表示该册没有开启“用时短自动判 Easy”，
    /// 于是 Easy 永远不会被自动选中（默认关闭）。
    /// </summary>
    public static FsrsRating Map(
        bool correct,
        int quality,
        bool usedHint,
        int durationSeconds,
        int? fastAnswerSeconds = null)
    {
        if (!correct)
        {
            return FsrsRating.Again;
        }

        if (usedHint)
        {
            return FsrsRating.Hard;
        }

        // 必要事实命中但未全对：算部分正确，落到 Hard。
        if (quality < 5)
        {
            return FsrsRating.Hard;
        }

        if (fastAnswerSeconds is > 0 &&
            durationSeconds <= fastAnswerSeconds.Value)
        {
            return FsrsRating.Easy;
        }

        return FsrsRating.Good;
    }
}
