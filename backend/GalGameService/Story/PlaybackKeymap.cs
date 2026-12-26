// ============================================================================
// §12.3 无障碍：键盘操作契约
//
// 键盘全操作：空格 = 下一句，数字 = 选择第 N 个选项，H = 历史，Esc = 菜单。
// 契约放在服务端是为了让「可访问性说明」与实际行为一致，避免前后端各写一份。
// ============================================================================

/// <summary>播放器按键对应的命令。</summary>
public enum PlayerCommand
{
    None,
    NextLine,
    SelectOption,
    History,
    Menu,
}

/// <summary>键盘操作契约。</summary>
public static class PlaybackKeymap
{
    /// <summary>解析按键；数字键额外返回选项序号（0 基）。</summary>
    public static PlayerCommand Resolve(string? key, out int optionIndex)
    {
        optionIndex = -1;
        if (string.IsNullOrEmpty(key))
            return PlayerCommand.None;

        if (key == " " || key == "Space" || key == "Spacebar")
            return PlayerCommand.NextLine;

        if (key is "H" or "h")
            return PlayerCommand.History;

        if (key is "Esc" or "Escape")
            return PlayerCommand.Menu;

        if (key.Length == 1 && key[0] is >= '1' and <= '9')
        {
            optionIndex = key[0] - '1';
            return PlayerCommand.SelectOption;
        }

        return PlayerCommand.None;
    }

    /// <summary>只解析命令（不关心选项序号）。</summary>
    public static PlayerCommand Resolve(string? key) => Resolve(key, out _);

    /// <summary>契约说明，供接口与文档引用。</summary>
    public static IReadOnlyDictionary<string, string> Describe() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Space"] = "下一句",
        ["1-9"] = "选择第 N 个选项",
        ["H"] = "打开历史（对话日志）",
        ["Esc"] = "打开菜单",
    };
}
