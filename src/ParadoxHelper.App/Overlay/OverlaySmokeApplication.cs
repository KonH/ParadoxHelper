using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace ParadoxHelper.App.Overlay;

internal sealed class OverlaySmokeApplication : Application
{
    private OverlayController? _controller;

    public required string TargetProcessName { get; init; }

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.Exit += (_, _) => _controller?.Dispose();
            _controller = new OverlayController();
            try
            {
                var error = _controller.Start(TargetProcessName, OverlaySmokeSample.CreatePanel(), userWantsVisibleInitially: true);
                if (error != null)
                {
                    Console.Error.WriteLine(error);
                    Environment.Exit(1);
                    return;
                }

                _controller.UpdateForegroundVisibility();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Environment.Exit(1);
                return;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}