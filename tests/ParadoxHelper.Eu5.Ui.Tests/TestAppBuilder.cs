using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using ParadoxHelper.Core;

[assembly: AvaloniaTestApplication(typeof(ParadoxHelper.Eu5.Ui.Tests.TestApplication))]

namespace ParadoxHelper.Eu5.Ui.Tests;

internal static class TestHost
{
    internal static readonly string DataDirectory =
        Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Ui.Tests", Guid.NewGuid().ToString("N"));

    [ModuleInitializer]
    internal static void Init()
    {
        Directory.CreateDirectory(DataDirectory);
        Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, DataDirectory);
    }
}

public static class TestApplication
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<Application>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .AfterSetup(builder => builder.Instance!.Styles.Add(new FluentTheme()));
}
