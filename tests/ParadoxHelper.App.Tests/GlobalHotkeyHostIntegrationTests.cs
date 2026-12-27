using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.Overlay.Win32;

namespace ParadoxHelper.App.Tests;

[Trait("Category", "Integration")]
[Collection(nameof(AvaloniaIntegrationCollection))]
public sealed class GlobalHotkeyHostIntegrationTests
{
    [AvaloniaFact]
    public void RegisterHotKey_succeeds_and_disposes_cleanly()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var parsed = HotkeyParser.TryParse(OverlayController.DefaultVisibilityHotkey);
        Assert.True(parsed.Success);
        using var host = GlobalHotkeyHost.Create(action => Dispatcher.UIThread.Post(action));
        Assert.Null(host.TryRegister(parsed.Modifiers, parsed.VirtualKey, () => { }));
    }
}