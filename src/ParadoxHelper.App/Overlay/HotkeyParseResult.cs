namespace ParadoxHelper.App.Overlay;

public sealed record HotkeyParseResult(bool Success, uint Modifiers, uint VirtualKey, string? Error)
{
    public static HotkeyParseResult Ok(uint modifiers, uint virtualKey) => new(true, modifiers, virtualKey, null);

    public static HotkeyParseResult Fail(string error) => new(false, 0, 0, error);
}