using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.Overlay.Win32;

namespace ParadoxHelper.App.Tests;

[Trait("Category", "Integration")]
[Collection(nameof(AvaloniaIntegrationCollection))]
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
        Process? helperProcess = null;
        var thread = new Thread(() =>
        {
            try
            {
                RunOnSta(helper => helperProcess = helper);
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
        var joined = thread.Join(TimeSpan.FromSeconds(45));
        try
        {
            Assert.True(joined, "Integration test timed out.");
            if (failure is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
        finally
        {
            if (!joined)
            {
                KillHelperProcess(helperProcess);
            }
        }
    }

    private static void KillHelperProcess(Process? helperProcess)
    {
        if (helperProcess is null)
        {
            return;
        }

        try
        {
            if (!helperProcess.HasExited)
            {
                helperProcess.Kill(entireProcessTree: true);
                helperProcess.WaitForExit(5000);
            }
        }
        catch
        {
        }
    }

    private static void RunOnSta(Action<Process>? onHelperStarted = null)
    {
        var completion = new TaskCompletionSource();

        AppBuilder.Configure<IntegrationApp>()
            .UsePlatformDetect()
            .LogToTrace()
            .AfterSetup(_ =>
            {
                Dispatcher.UIThread.Post(async () =>
                {
                    try
                    {
                        await ExecuteScenario(onHelperStarted);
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

    private static async Task ExecuteScenario(Action<Process>? onHelperStarted = null)
    {
        using var background = Process.Start(new ProcessStartInfo(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Overlay", "ParadoxHelper.Overlay.TestProcess.exe"))
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException("Cannot start cross-process background.");
        onHelperStarted?.Invoke(background);
        try
        {
            var bgHwnd = new IntPtr(long.Parse(await background.StandardOutput.ReadLineAsync()
                .WaitAsync(TimeSpan.FromSeconds(10)) ?? throw new InvalidOperationException("Helper exited before ready.")));
            Win32Native.GetWindowThreadProcessId(bgHwnd, out var backgroundPid);
            Assert.Equal((uint)background.Id, backgroundPid);
            Assert.NotEqual(Environment.ProcessId, background.Id);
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

            overlay.ShowInactive();
            overlay.UpdateLayout();
            await Task.Delay(200);

            var overlayHwnd = overlay.GetWindowHandle();
            Assert.NotEqual(IntPtr.Zero, overlayHwnd);

            async Task AssertHit(IntPtr expected)
            {
                var screen = overlay.PointToScreen(new Point(200, 140));
                await background.StandardInput.WriteLineAsync($"{screen.X} {screen.Y}");
                await background.StandardInput.FlushAsync();
                var hit = new IntPtr(long.Parse(await background.StandardOutput.ReadLineAsync()
                    .WaitAsync(TimeSpan.FromSeconds(5)) ?? throw new InvalidOperationException("Helper exited.")));
                Assert.True(hit == expected, $"Cross-process WindowFromPoint expected {expected}, got {hit} (overlay {overlayHwnd}, styles {Win32Native.GetWindowLongPtr(overlayHwnd, Win32Native.GwlExstyle).ToInt64():X}).");
            }

            try
            {
                for (var i = 0; i < 40; i++)
                {
                    overlay.Width = 400 + i % 2 * 20;
                    marker.Height = 200 + i % 2 * 10;
                    overlay.UpdateLayout();
                    if (i == 10)
                    {
                        overlay.Hide();
                        overlay.ShowInactive();
                    }
                    // Simulate Avalonia replacing extended styles during a platform update.
                    var style = (uint)Win32Native.GetWindowLongPtr(overlayHwnd, Win32Native.GwlExstyle).ToInt64();
                    Win32Native.SetWindowLongPtr(overlayHwnd, Win32Native.GwlExstyle,
                        new IntPtr(style & ~(Win32Native.WsExTransparent | Win32Native.WsExLayered)));
                    await AssertHit(bgHwnd);
                    await Task.Delay(50);
                }

                Assert.True(
                    Win32Native.TrySampleClientPixel(overlayHwnd, 200, 140, out var clientPixel),
                    "PrintWindow could not capture the overlay client area.");
                Assert.Equal(OpaquePanelColorRef, clientPixel & 0xFFFFFF);

                overlay.InteractiveMode = true;
                await Task.Delay(200);
                await AssertHit(overlayHwnd);
                overlay.InteractiveMode = false;
                await AssertHit(bgHwnd);
            }
            finally
            {
                overlay.Close();
            }
        }
        finally
        {
            background.StandardInput.Close();
            if (!background.WaitForExit(5000))
            {
                background.Kill(entireProcessTree: true);
                background.WaitForExit();
            }
        }
    }

    private sealed class IntegrationApp : Application;
}