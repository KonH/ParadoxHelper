using Avalonia;
using Avalonia.Headless;
using ParadoxHelper.App;

[assembly: AvaloniaTestApplication(typeof(ParadoxHelper.App.Tests.TestApplication))]

namespace ParadoxHelper.App.Tests;

public static class TestApplication
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}