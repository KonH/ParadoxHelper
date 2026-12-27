using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using ParadoxHelper.App.Overlay;

namespace ParadoxHelper.App.Tests;

public sealed class OverlayControllerTests
{
    [AvaloniaFact]
    public void Start_on_non_windows_reports_unavailable()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var controller = new OverlayController();
        var error = controller.Start("eu5", new Border());
        Assert.Equal(OverlayController.UnavailableMessage, error);
        Assert.Equal(OverlayController.UnavailableMessage, controller.Error);
        Assert.False(controller.IsRunning);
    }

    [AvaloniaFact]
    public void ConfigureHotkeys_invalid_visibility_sets_error_on_windows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var source = new FakeForegroundWindowSource(new ForegroundInfo(IntPtr.Zero, null));
        using var controller = new OverlayController(source, registerHotkeys: false);
        Assert.NotNull(controller.ConfigureHotkeys("NotAHotkey", null));
        Assert.NotNull(controller.Error);

        var startError = controller.Start("notepad", new Border { Width = 100, Height = 100 });
        Assert.NotNull(startError);
        Assert.False(controller.IsRunning);
    }

    [AvaloniaFact]
    public void User_visibility_toggle_and_stop_transitions()
    {
        var source = new FakeForegroundWindowSource(new ForegroundInfo(new IntPtr(9), "notepad"));
        using var controller = new OverlayController(source, registerHotkeys: false);

        if (OperatingSystem.IsWindows())
        {
            Assert.Null(controller.Start("notepad", new Border { Width = 120, Height = 80 }, userWantsVisibleInitially: true));
            Assert.True(controller.IsRunning);
            Assert.True(controller.UserWantsVisible);

            controller.ToggleVisibility();
            Assert.False(controller.UserWantsVisible);

            controller.ToggleVisibility();
            Assert.True(controller.UserWantsVisible);

            controller.Stop();
            Assert.False(controller.IsRunning);
            Assert.False(controller.UserWantsVisible);
        }
        else
        {
            Assert.NotNull(controller.Start("notepad", new Border()));
        }
    }

    [AvaloniaFact]
    public void Foreground_source_drives_effective_visibility_on_windows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var source = new FakeForegroundWindowSource(new ForegroundInfo(new IntPtr(9), "notepad"));
        using var controller = new OverlayController(source, registerHotkeys: false);
        Assert.Null(controller.Start("notepad", new Border { Width = 120, Height = 80 }, userWantsVisibleInitially: true));
        controller.UpdateForegroundVisibility();
        Assert.True(controller.IsEffectivelyVisible);

        source.Set(new ForegroundInfo(new IntPtr(10), "chrome"));
        controller.UpdateForegroundVisibility();
        Assert.False(controller.IsEffectivelyVisible);

        var overlayHwnd = new IntPtr(0xBEEF);
        controller.SetOverlayWindowHandleForTests(overlayHwnd);
        controller.SetInteractiveModeForTests(interactive: true);
        source.Set(new ForegroundInfo(overlayHwnd, "ParadoxHelper"));
        controller.UpdateForegroundVisibility();
        Assert.True(controller.IsEffectivelyVisible);
    }
}