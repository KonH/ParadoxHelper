using Avalonia.Headless.XUnit;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.Settings;
using ParadoxHelper.Ui;

namespace ParadoxHelper.App.Tests;

public sealed class OverlayAppServiceTests
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.App.Tests", Guid.NewGuid().ToString("N"));

    [AvaloniaFact]
    public void Enabled_overlay_starts_when_plugin_exposes_view()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        InstallShellPlugin();
        var host = new PluginHost([Path.Combine(root, "plugins")]);
        using var service = new OverlayAppService(new OverlayController(foregroundSource: new FakeForegroundWindowSource(new ForegroundInfo(IntPtr.Zero, "eu5")), registerHotkeys: false));
        service.Apply(host, new NullUiContext(), new AppSettings { OverlayEnabled = true });
        Assert.True(service.IsRunning);
        Assert.Null(service.LastError);
    }

    [AvaloniaFact]
    public void Applying_settings_again_keeps_the_overlay_shown()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        InstallShellPlugin();
        var host = new PluginHost([Path.Combine(root, "plugins")]);
        var controller = new OverlayController(new FakeForegroundWindowSource(new ForegroundInfo(IntPtr.Zero, "shell-game")), registerHotkeys: false);
        using var service = new OverlayAppService(controller);
        var settings = new AppSettings { OverlayEnabled = true };
        service.Apply(host, new NullUiContext(), settings);
        Assert.False(controller.IsEffectivelyVisible);
        controller.ToggleVisibility();
        Assert.True(controller.IsEffectivelyVisible);

        service.Apply(host, new NullUiContext(), settings with { SelectedAgentPluginId = "claude" });
        Assert.True(controller.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Disabled_overlay_does_not_start()
    {
        InstallShellPlugin();
        var host = new PluginHost([Path.Combine(root, "plugins")]);
        using var service = new OverlayAppService();
        service.Apply(host, new NullUiContext(), new AppSettings { OverlayEnabled = false });
        Assert.False(service.IsRunning);
    }

    private void InstallShellPlugin()
    {
        var target = Path.Combine(root, "plugins", "shell");
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Shell")))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
        }

        File.WriteAllText(
            Path.Combine(target, "plugin.json"),
            """{"id":"shell","coreAssemblies":["AppPlugin.dll"],"uiAssemblies":[]}""");
    }

    private sealed class NullUiContext : IGameUiContext
    {
        public Task SendToAgentAsync(string prompt, bool newSession = false) => Task.CompletedTask;
    }
}