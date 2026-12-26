// ============================================================================
// §12.7 预览与轻编辑
//
// 生成后进入「预览」：场景列表 + 对白可改 + 选项可改 + 重新校验。
// 不做可视化拖拽编辑器，编辑只允许改文本，改完必须重新通过校验器。
// ============================================================================

/// <summary>预览中的一行对白。</summary>
public sealed record StoryPreviewLine(int Index, string SpeakerId, string Text, string? Emotion);

/// <summary>预览中的一个选项。</summary>
public sealed record StoryPreviewChoice(string ChoiceId, string Text, string? NextSceneId);

/// <summary>预览中的一个场景。</summary>
public sealed record StoryPreviewScene(
    string SceneId,
    string? Title,
    IReadOnlyList<StoryPreviewLine> Lines,
    IReadOnlyList<StoryPreviewChoice> Choices);

/// <summary>预览视图。</summary>
public sealed record StoryPreview(
    StoryPreviewScene[] Scenes,
    int SceneCount,
    bool Unreviewed,
    string? Author,
    string? SourceUrl,
    string? HooksDeclaration);

/// <summary>一次文本编辑。</summary>
public sealed record StoryTextEdit(string SceneId, int? DialogueIndex, string? ChoiceId, string Text);

/// <summary>预览与轻编辑。</summary>
public static class StoryPreviewEditor
{
    /// <summary>构建预览视图。</summary>
    public static StoryPreview Build(GamePackage package)
    {
        var scenes = (package.Scenes ?? Array.Empty<Scene>())
            .Where(scene => scene is not null)
            .Select(scene => new StoryPreviewScene(
                scene.SceneId,
                scene.Title,
                scene.Dialogue.Select((line, index) =>
                    new StoryPreviewLine(index, line.SpeakerId, line.Text, line.Emotion)).ToArray(),
                scene.Choices.Where(choice => choice is not null)
                    .Select(choice => new StoryPreviewChoice(choice.ChoiceId, choice.Text, choice.NextSceneId))
                    .ToArray()))
            .ToArray();

        return new StoryPreview(
            scenes,
            scenes.Length,
            package.Unreviewed,
            package.Author,
            package.SourceUrl,
            package.Hooks is null ? null : string.Join(',', package.Hooks));
    }

    /// <summary>
    /// 应用文本编辑。目标不存在时返回失败，不抛异常，便于端点直接映射错误码。
    /// </summary>
    public static (GamePackage? Package, string? Error) Apply(GamePackage package, IReadOnlyList<StoryTextEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(edits);

        var scenes = (package.Scenes ?? Array.Empty<Scene>()).ToArray();
        var updated = scenes.ToArray();

        foreach (var edit in edits)
        {
            if (edit is null)
                return (null, "编辑项不能为空。");

            var sceneIndex = Array.FindIndex(updated, scene => scene is not null && scene.SceneId == edit.SceneId);
            if (sceneIndex < 0)
                return (null, $"场景不存在：{edit.SceneId}");

            var scene = updated[sceneIndex];

            if (edit.DialogueIndex is not null)
            {
                var index = edit.DialogueIndex.Value;
                if (index < 0 || index >= scene.Dialogue.Length)
                    return (null, $"对白下标越界：{edit.SceneId}[{index}]");

                var dialogue = scene.Dialogue.ToArray();
                dialogue[index] = dialogue[index] with { Text = edit.Text };
                updated[sceneIndex] = scene with { Dialogue = dialogue };
                continue;
            }

            if (!string.IsNullOrWhiteSpace(edit.ChoiceId))
            {
                var choiceIndex = Array.FindIndex(
                    scene.Choices, choice => choice is not null && choice.ChoiceId == edit.ChoiceId);
                if (choiceIndex < 0)
                    return (null, $"选项不存在：{edit.ChoiceId}");

                var choices = scene.Choices.ToArray();
                choices[choiceIndex] = choices[choiceIndex] with { Text = edit.Text };
                updated[sceneIndex] = scene with { Choices = choices };
                continue;
            }

            return (null, "编辑项必须指定 dialogueIndex 或 choiceId。");
        }

        return (package with { Scenes = updated }, null);
    }
}
