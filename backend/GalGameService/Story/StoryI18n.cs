// ============================================================================
// §12.9 多语言：包级 i18n 与翻译完成度
//
// 键格式：scene:{sceneId}:{dialogueIndex} 或 choice:{choiceId}。
// 完成度 = 已翻译键数 / 基础包的可翻译键总数（tuesday-js 的翻译完成度口径）。
// ============================================================================

/// <summary>单个语言的翻译完成度。</summary>
public sealed record LocaleCoverage(string Locale, int TranslatedKeys, int TotalKeys, double CompletionPercent);

/// <summary>i18n 键与完成度计算。</summary>
public static class StoryI18n
{
    /// <summary>对白键：scene:{sceneId}:{dialogueIndex}。</summary>
    public static string DialogueKey(string sceneId, int dialogueIndex) => $"scene:{sceneId}:{dialogueIndex}";

    /// <summary>选项键：choice:{choiceId}。</summary>
    public static string ChoiceKey(string choiceId) => $"choice:{choiceId}";

    /// <summary>键格式是否合法（不检查目标是否存在）。</summary>
    public static bool IsWellFormedKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;

        if (key.StartsWith("scene:", StringComparison.Ordinal))
        {
            var parts = key.Split(':');
            if (parts.Length != 3)
                return false;
            return !string.IsNullOrWhiteSpace(parts[1])
                   && int.TryParse(parts[2], out var index)
                   && index >= 0;
        }

        if (key.StartsWith("choice:", StringComparison.Ordinal))
        {
            var parts = key.Split(':');
            return parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[1]);
        }

        return false;
    }

    /// <summary>键是否指向包内真实存在的对白 / 选项。</summary>
    public static bool IsKnownKey(GamePackage package, string key)
    {
        if (!IsWellFormedKey(key))
            return false;

        var parts = key.Split(':');
        if (parts[0] == "scene")
        {
            var scene = (package.Scenes ?? Array.Empty<Scene>())
                .FirstOrDefault(item => item is not null && item.SceneId == parts[1]);
            if (scene is null)
                return false;
            var index = int.Parse(parts[2]);
            return index < scene.Dialogue.Length;
        }

        return (package.Scenes ?? Array.Empty<Scene>())
            .Any(scene => scene is not null
                && scene.Choices.Any(choice => choice is not null && choice.ChoiceId == parts[1]));
    }

    /// <summary>基础包中所有可翻译的键。</summary>
    public static IReadOnlyList<string> BaseKeys(GamePackage package)
    {
        var keys = new List<string>();
        foreach (var scene in package.Scenes ?? Array.Empty<Scene>())
        {
            if (scene is null)
                continue;
            for (var index = 0; index < scene.Dialogue.Length; index++)
                keys.Add(DialogueKey(scene.SceneId, index));
            foreach (var choice in scene.Choices)
            {
                if (choice is not null)
                    keys.Add(ChoiceKey(choice.ChoiceId));
            }
        }

        return keys;
    }

    /// <summary>各语言的翻译完成度。</summary>
    public static IReadOnlyList<LocaleCoverage> ComputeCoverage(GamePackage package)
    {
        var baseKeys = BaseKeys(package);
        var total = baseKeys.Count;
        var baseSet = baseKeys.ToHashSet(StringComparer.Ordinal);

        var coverages = new List<LocaleCoverage>();
        foreach (var (locale, entries) in package.I18n ?? new Dictionary<string, Dictionary<string, string>>())
        {
            var translated = entries.Keys.Count(key => baseSet.Contains(key));
            coverages.Add(new LocaleCoverage(
                locale,
                translated,
                total,
                total == 0 ? 100d : Math.Round(translated * 100d / total, 2)));
        }

        return coverages
            .OrderBy(item => item.Locale, StringComparer.Ordinal)
            .ToArray();
    }
}
