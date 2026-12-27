using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ParadoxHelper.Eu5;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Ui;

namespace ParadoxHelper.Eu5.Ui.Tests;

[Trait("Category", "Integration")]
public sealed class Eu5UiIntegrationTests
{
    public static readonly string ScreenshotDirectory =
        @"C:\Users\KonH\.bb\thread-storage\thr_6jfq624jsr\handoff\eu5-ui-screenshots";

    [AvaloniaFact]
    public async Task RendersMainAndOverlayFromRealLatestSave()
    {
        if (!Directory.Exists(Eu5Paths.SaveGamesDirectory))
            throw new DirectoryNotFoundException($"EU5 save folder was not found: {Eu5Paths.SaveGamesDirectory}");
        if (new Eu5SaveLocator().GetLatest() is null)
            throw new InvalidOperationException($"No EU5 saves in '{Eu5Paths.SaveGamesDirectory}'.");
        if (!File.Exists(RakalyRunner.ResolveDefaultRakalyPath()))
            throw new FileNotFoundException("Bundled rakaly is missing. Copy tools/rakaly/rakaly.exe into this worktree.",
                RakalyRunner.ResolveDefaultRakalyPath());

        Directory.CreateDirectory(ScreenshotDirectory);
        var plugin = new Eu5Plugin();
        var context = new RecordingContext();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(plugin, context);
        var main = Assert.IsType<Eu5MainView>(ui.CreateMainView(plugin, context));
        var overlay = Assert.IsType<Eu5OverlayView>(ui.CreateOverlayView(plugin, context));
        await session.RefreshTask.WaitAsync(TimeSpan.FromMinutes(2));
        if (!session.HasData)
            throw new InvalidOperationException(session.Error ?? "EU5 UI loaded no snapshot from the latest save.");

        var tabs = main.FindControl<TabControl>("Sections") ?? throw new InvalidOperationException("Sections tab control is missing.");
        var names = new[] { "dashboard", "goals", "health", "diff", "events", "prompts" };
        var host = Show(main, 1100, 800);
        try
        {
            for (var i = 0; i < names.Length; i++)
            {
                tabs.SelectedIndex = i;
                await Pump();
                Capture(host, Path.Combine(ScreenshotDirectory, $"main-{names[i]}.png"));
            }
        }
        finally { host.Close(); }

        var overlayHost = Show(overlay, 420, 520);
        try
        {
            await Pump();
            Capture(overlayHost, Path.Combine(ScreenshotDirectory, "overlay.png"));
        }
        finally { overlayHost.Close(); }
        Assert.True(File.Exists(Path.Combine(ScreenshotDirectory, "overlay.png")));
    }

    private static Window Show(Control content, double width, double height)
    {
        var window = new Window
        {
            Width = width,
            Height = height,
            Background = Brushes.White,
            Content = content
        };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static async Task Pump()
    {
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Capture(Window window, string path)
    {
        window.InvalidateVisual();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(16);
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException($"Headless capture produced no frame for '{path}' (size {window.Bounds}).");
        using (var stream = File.Create(path))
            frame.Save(stream, PngBitmapEncoderOptions.Default);
        if (new FileInfo(path).Length == 0)
            throw new InvalidOperationException($"Headless capture wrote an empty PNG for '{path}'.");
    }
}
