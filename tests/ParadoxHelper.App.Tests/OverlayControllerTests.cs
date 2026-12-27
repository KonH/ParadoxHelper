using Avalonia.Controls;
using ParadoxHelper.App.Overlay;

namespace ParadoxHelper.App.Tests;

public sealed class OverlayControllerTests
{
    public OverlayControllerTests() => AvaloniaTestRuntime.EnsureInitialized();

    [Fact]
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

    [Fact]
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

    [Fact]
    public void User_visibility_toggle_and_stop_transitions()
    {
        var source = new FakeForegroundWindowSource(new ForegroundInfo(new IntPtr(9), "notepad"));
        using var controller = new OverlayController(source, registerHotkeys: false);

        if (OperatingSystem.IsWindows())
        {
            Assert.Null(controller.Start("notepad", new Border { Width = 120, Height = 80 }));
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
}