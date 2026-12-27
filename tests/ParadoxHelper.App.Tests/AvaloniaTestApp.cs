using Avalonia;
using Avalonia.Headless;

namespace ParadoxHelper.App.Tests;

internal static class AvaloniaTestRuntime
{
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        AppBuilder.Configure<AvaloniaTestApp>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions())
            .SetupWithoutStarting();
        _initialized = true;
    }

    private sealed class AvaloniaTestApp : Application;
}