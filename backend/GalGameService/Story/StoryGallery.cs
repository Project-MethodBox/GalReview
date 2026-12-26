// ============================================================================
// §12.4 CG 与结局画廊：解锁条件由播放事件判定，解锁结果落进度表
//
// 条件语法（包内 cg[].condition / endings[].condition）：
//   scene:{sceneId}    玩家进入过该场景
//   choice:{choiceId}  玩家做过该选项
//   marker:{name}      玩家设置过该标记
// 多项用 &（全部满足）或 |（任一满足）组合。
// ============================================================================

/// <summary>画廊中的一条 CG。</summary>
public sealed record GalleryCg(string CgId, string? Title, string AssetId, bool Unlocked);

/// <summary>画廊中的一条结局。</summary>
public sealed record GalleryEnding(string EndingId, string Title, bool Unlocked);

/// <summary>画廊视图。</summary>
public sealed record GalleryView(GalleryCg[] Cg, GalleryEnding[] Endings);

/// <summary>解锁条件求值器。</summary>
public static class StoryUnlockEvaluator
{
    /// <summary>求值：条件为空表示不自动解锁（只能由进度接口显式解锁）。</summary>
    public static bool Evaluate(string? condition, StoryProgressSnapshot progress)
    {
        if (string.IsNullOrWhiteSpace(condition))
            return false;

        var anyGroup = condition.Split('|').Any(group =>
            group.Split('&').All(term => EvaluateTerm(term.Trim(), progress)));
        return anyGroup;
    }

    private static bool EvaluateTerm(string term, StoryProgressSnapshot progress)
    {
        if (term.Length == 0)
            return false;

        var separator = term.IndexOf(':');
        if (separator <= 0)
            return false;

        var kind = term[..separator].Trim();
        var value = term[(separator + 1)..].Trim();
        if (value.Length == 0)
            return false;

        return kind switch
        {
            "scene" => progress.VisitedScenes.Contains(value, StringComparer.Ordinal),
            "choice" => progress.ChosenChoices.Contains(value, StringComparer.Ordinal),
            "marker" => progress.Markers.Contains(value, StringComparer.Ordinal),
            _ => false,
        };
    }
}

/// <summary>画廊构建。</summary>
public static class StoryGallery
{
    /// <summary>按包与进度构建画廊：显式解锁或条件满足即为已解锁。</summary>
    public static GalleryView Build(GamePackage package, StoryProgressSnapshot progress)
    {
        var cg = (package.Cg ?? Array.Empty<Cg>())
            .Where(item => item is not null)
            .Select(item => new GalleryCg(
                item.CgId,
                item.Title,
                item.AssetId,
                progress.UnlockedCgIds.Contains(item.CgId, StringComparer.Ordinal)
                || StoryUnlockEvaluator.Evaluate(item.Condition, progress)))
            .ToArray();

        var endings = (package.Endings ?? Array.Empty<Ending>())
            .Where(item => item is not null)
            .Select(item => new GalleryEnding(
                item.EndingId,
                item.Title,
                progress.UnlockedEndingIds.Contains(item.EndingId, StringComparer.Ordinal)
                || StoryUnlockEvaluator.Evaluate(item.Condition, progress)))
            .ToArray();

        return new GalleryView(cg, endings);
    }
}

/// <summary>章节选择（§12.5）：已读场景可以从菜单直接回看，不计分。</summary>
public sealed record StoryChapter(
    string SceneId,
    string? Title,
    int DialogueCount,
    bool Read,
    bool Replayable);

/// <summary>章节列表构建。</summary>
public static class StoryChapters
{
    /// <summary>构建章节列表；已读场景才允许回看。</summary>
    public static IReadOnlyList<StoryChapter> Build(GamePackage package, StoryProgressSnapshot progress)
        => (package.Scenes ?? Array.Empty<Scene>())
            .Where(scene => scene is not null)
            .Select(scene =>
            {
                var read = progress.VisitedScenes.Contains(scene.SceneId, StringComparer.Ordinal);
                return new StoryChapter(scene.SceneId, scene.Title, scene.Dialogue.Length, read, read);
            })
            .ToArray();
}
