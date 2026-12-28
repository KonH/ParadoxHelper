using ParadoxHelper.App.Overlay;

namespace ParadoxHelper.App.Tests;

public sealed class HotkeyParserTests
{
    [Theory]
    [InlineData("Ctrl+Shift+O", 0x0006, 'O')]
    [InlineData("Ctrl+Shift+I", 0x0006, 'I')]
    [InlineData("Alt+Ctrl+F12", 0x0003, 0x7B)]
    public void TryParse_valid_strings(string text, uint expectedMods, uint expectedKey)
    {
        var result = HotkeyParser.TryParse(text);
        Assert.True(result.Success);
        Assert.Equal(expectedMods, result.Modifiers);
        Assert.Equal(expectedKey, result.VirtualKey);
        Assert.Null(result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("O")]
    [InlineData("Shift+O")]
    [InlineData("Ctrl+Unknown")]
    [InlineData("Foo+Bar+O")]
    public void TryParse_invalid_strings(string? text)
    {
        var result = HotkeyParser.TryParse(text);
        Assert.False(result.Success);
        Assert.NotNull(result.Error);
    }

    [Theory]
    [InlineData("Ctrl+Shift+O", "Ctrl+Shift+O")]
    [InlineData("Shift+Ctrl+O", "Ctrl+Shift+O")]
    [InlineData("Alt+Ctrl+F12", "Ctrl+Alt+F12")]
    [InlineData("control+shift+i", "Ctrl+Shift+I")]
    public void Format_and_normalize_round_trip(string text, string expected)
    {
        var parsed = HotkeyParser.TryParse(text);
        Assert.True(parsed.Success);
        Assert.Equal(expected, HotkeyParser.Format(parsed.Modifiers, parsed.VirtualKey));
        Assert.Equal(expected, HotkeyParser.Normalize(text));
    }
}
