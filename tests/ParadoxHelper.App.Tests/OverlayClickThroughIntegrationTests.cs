using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.Overlay.Win32;

namespace ParadoxHelper.App.Tests;

[Trait("Category", "Integration")]
public sealed class OverlayClickThroughIntegrationTests
{
    private const int OpaquePanelColorRef = 0x00241814;

    [Fact]
    public void Overlay_passive_is_click_through_and_painted_interactive_hits_overlay()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                RunOnSta();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        })
        {
            IsBackground = true,
            Name = "OverlayClickThroughIntegration"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(45)), "Integration test timed out.");
        if (failure is not null)
        {
            throw failure;
        }
    }

    private static void RunOnSta()
    {
        var completion = new TaskCompletionSource();

        AppBuilder.Configure<IntegrationApp>()
            .UsePlatformDetect()
            .LogToTrace()
            .AfterSetup(_ =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        ExecuteScenario();
                        completion.TrySetResult();
                    }
                    catch (Exception exception)
                    {
                        completion.TrySetException(exception);
                    }
                    finally
                    {
                        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                        {
                            desktop.Shutdown();
                        }
                    }
                });
            })
            .StartWithClassicDesktopLifetime(Array.Empty<string>(), ShutdownMode.OnExplicitShutdown);

        completion.Task.GetAwaiter().GetResult();
    }

    private static void ExecuteScenario()
    {
        var background = new Window
        {
            Width = 640,
            Height = 480,
            Background = Brushes.DodgerBlue,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Title = "Overlay integration background"
        };

        var marker = new Border
        {
            Width = 320,
            Height = 200,
            Margin = new Thickness(40),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Background = new SolidColorBrush(Color.FromArgb(255, 20, 24, 36)),
            Child = new TextBlock { Text = "marker", Foreground = Brushes.White }
        };

        var overlay = new OverlayWindow { InteractiveMode = false };
        overlay.SetContent(new Panel { Children = { marker } });
        overlay.Width = 400;
        overlay.Height = 300;
        overlay.Position = new PixelPoint(80, 80);

        background.Show();
        background.Activate();
        var bgHwnd = background.TryGetPlatformHandle()!.Handle;
        if (bgHwnd != IntPtr.Zero)
        {
            Win32Native.SetForegroundWindow(bgHwnd);
        }

        overlay.ShowInactive();
        overlay.UpdateLayout();
        background.UpdateLayout();
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Thread.Sleep(400);
        overlay.RefreshWin32ClickThrough();

        var overlayHwnd = overlay.GetWindowHandle();
        Assert.NotEqual(IntPtr.Zero, overlayHwnd);

        var screen = overlay.PointToScreen(new Point(200, 140));
        var centerX = screen.X;
        var centerY = screen.Y;
        var screenPoint = new Win32Native.Point(centerX, centerY);

        var hitPassive = Win32Native.WindowFromPoint(screenPoint);
        Assert.False(Win32Native.IsSameOrDescendant(overlayHwnd, hitPassive));

        Assert.True(
            Win32Native.TrySampleClientPixel(overlayHwnd, 200, 140, out var clientPixel),
            "PrintWindow could not capture the overlay client area.");
        Assert.Equal(OpaquePanelColorRef, clientPixel & 0xFFFFFF);

        overlay.InteractiveMode = true;
        overlay.RefreshWin32ClickThrough();
        Thread.Sleep(200);
        var hitInteractive = Win32Native.WindowFromPoint(screenPoint);
        Assert.True(Win32Native.IsSameOrDescendant(overlayHwnd, hitInteractive));

        overlay.Close();
        background.Close();
    }

    private sealed class IntegrationApp : Application;
}