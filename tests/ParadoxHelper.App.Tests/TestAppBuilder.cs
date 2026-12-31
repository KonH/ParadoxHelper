using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Headless;
using ParadoxHelper.App;
using ParadoxHelper.Core;

[assembly: AvaloniaTestApplication(typeof(ParadoxHelper.App.Tests.TestApplication))]

namespace ParadoxHelper.App.Tests;

/// <summary>The real EU5 plugin must not read this machine. The App caches these paths, so they are set once per run.</summary>
internal static class TestHost
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.App.Tests.Host", Guid.NewGuid().ToString("N"));
    internal static readonly string DataDirectory = Path.Combine(Root, "data");
    internal static readonly string GameDirectory = Path.Combine(Root, "eu5");

    [ModuleInitializer]
    internal static void Init()
    {
        foreach (var directory in new[] { DataDirectory, Path.Combine(GameDirectory, "save games"), Path.Combine(GameDirectory, "logs") })
            Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(DataDirectory, "settings.json"),
            JsonSerializer.Serialize(new { pluginSettings = new { eu5 = new { installPath = Path.Combine(Root, "nothing") } } }));
        Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, DataDirectory);
        Environment.SetEnvironmentVariable("PARADOX_HELPER_EU5_DIR", GameDirectory);
    }
}

public static class TestApplication
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}