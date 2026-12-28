namespace ParadoxHelper.App.Overlay;

public static class HotkeyParser
{
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;

    public static HotkeyParseResult TryParse(string? hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey))
        {
            return HotkeyParseResult.Fail("Hotkey string is empty.");
        }

        var parts = hotkey.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return HotkeyParseResult.Fail("Hotkey must include modifiers and a key (e.g. Ctrl+Shift+O).");
        }

        uint modifiers = 0;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (!TryParseModifier(parts[i], out var mod))
            {
                return HotkeyParseResult.Fail($"Unknown modifier: {parts[i]}");
            }

            modifiers |= mod;
        }

        if (modifiers == 0)
        {
            return HotkeyParseResult.Fail("Hotkey must include at least one modifier.");
        }

        if ((modifiers & (ModControl | ModAlt | ModWin)) == 0)
        {
            return HotkeyParseResult.Fail("Hotkey must include Ctrl, Alt, or Win.");
        }

        var keyPart = parts[^1];
        if (!TryParseKey(keyPart, out var virtualKey))
        {
            return HotkeyParseResult.Fail($"Unknown key: {keyPart}");
        }

        return HotkeyParseResult.Ok(modifiers, virtualKey);
    }

    public static string Format(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>(5);
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(FormatKey(virtualKey));
        return string.Join("+", parts);
    }

    public static string Normalize(string hotkey)
    {
        var parsed = TryParse(hotkey);
        if (!parsed.Success)
            throw new InvalidDataException(parsed.Error);
        return Format(parsed.Modifiers, parsed.VirtualKey);
    }

    private static string FormatKey(uint virtualKey) => virtualKey switch
    {
        >= 0x70 and <= 0x7B => "F" + (virtualKey - 0x6F),
        0x20 => "Space",
        0x09 => "Tab",
        0x1B => "Escape",
        >= 'A' and <= 'Z' => ((char)virtualKey).ToString(),
        >= '0' and <= '9' => ((char)virtualKey).ToString(),
        _ => throw new InvalidDataException($"Unknown virtual key: {virtualKey}")
    };

    private static bool TryParseModifier(string name, out uint modifier)
    {
        modifier = name.ToLowerInvariant() switch
        {
            "ctrl" or "control" => ModControl,
            "shift" => ModShift,
            "alt" => ModAlt,
            "win" or "windows" => ModWin,
            _ => 0,
        };
        return modifier != 0;
    }

    private static bool TryParseKey(string name, out uint virtualKey)
    {
        virtualKey = 0;
        if (name.Length == 1)
        {
            var c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z')
            {
                virtualKey = c;
                return true;
            }

            if (c is >= '0' and <= '9')
            {
                virtualKey = c;
                return true;
            }

            return false;
        }

        virtualKey = name.ToUpperInvariant() switch
        {
            "F1" => 0x70,
            "F2" => 0x71,
            "F3" => 0x72,
            "F4" => 0x73,
            "F5" => 0x74,
            "F6" => 0x75,
            "F7" => 0x76,
            "F8" => 0x77,
            "F9" => 0x78,
            "F10" => 0x79,
            "F11" => 0x7A,
            "F12" => 0x7B,
            "SPACE" => 0x20,
            "TAB" => 0x09,
            "ESCAPE" or "ESC" => 0x1B,
            _ => 0,
        };
        return virtualKey != 0;
    }
}