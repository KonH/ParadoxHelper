using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

[assembly: AvaloniaTestApplication(typeof(ParadoxHelper.App.Tests.TestApplication))]

namespace ParadoxHelper.App.Tests;

public static class TestApplication
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public sealed class ShellTests : IDisposable
{
    private static bool headlessFixturesInstalled;
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.App.Tests", Guid.NewGuid().ToString("N"));
    private SettingsStore Store => new(root);

    [Fact]
    public void SettingsRoundTripPreservesPluginBagsAndHotkeys()
    {
        Assert.Null(Store.Load().SelectedAgentPluginId);
        var settings = new AppSettings
        {
            SelectedAgentPluginId = "shell-agent",
            OverlayHotkeys = new() { ["ToggleVisibility"] = "Alt+F8" },
            PluginSettings = new() { ["eu5"] = new() { ["country"] = JsonSerializer.SerializeToElement("BYZ") } }
        };
        Store.Save(settings);
        var loaded = Store.Load();
        Assert.Equal("shell-agent", loaded.SelectedAgentPluginId);
        Assert.Equal("Alt+F8", loaded.OverlayHotkeys["ToggleVisibility"]);
        Assert.Equal("BYZ", loaded.PluginSettings["eu5"]["country"].GetString());
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"overlayHotkeys\":null}")]
    [InlineData("{\"pluginSettings\":{\"eu5\":null}}")]
    public void BrokenSettingsStayVisibleAndAreNeverOverwritten(string content)
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, content);
        var model = new SettingsViewModel(Store);
        Assert.NotNull(model.Error);
        Assert.Null(model.Current);
        model.SaveCommand.Execute(null);
        model.SelectAgent("shell-agent");
        Assert.Equal(content, File.ReadAllText(Store.FilePath));
        File.WriteAllText(Store.FilePath, "{}");
        model.ReloadCommand.Execute(null);
        Assert.Null(model.Error);
        Assert.NotNull(model.Current);
    }

    [Fact]
    public void SettingsIoErrorsAndInvalidEditsAreVisible()
    {
        Directory.CreateDirectory(Store.FilePath);
        var model = new SettingsViewModel(Store);
        Assert.Contains("Cannot read", model.Error);
        Directory.Delete(Store.FilePath);
        model.ReloadCommand.Execute(null);
        model.PluginSettingsJson = "null";
        model.SaveCommand.Execute(null);
        Assert.NotNull(model.Error);
        model.PluginSettingsJson = "{}";
        Directory.CreateDirectory(Store.FilePath);
        model.SaveCommand.Execute(null);
        Assert.Contains("Cannot save", model.Error);
    }

    [Fact]
    public void HostingUsesRealLoaderAcrossBuiltInAndUserRootsAndReportsFailures()
    {
        InstallPlugin("built-in", "shell", "Shell", ["AppPlugin.dll"], []);
        InstallPlugin("user", "existing", "Existing", ["GamePlugin.dll"], ["UiPlugin.dll"]);
        var bad = Path.Combine(root, "user", "bad");
        Directory.CreateDirectory(bad);
        File.WriteAllText(Path.Combine(bad, "plugin.json"), "{");
        var host = new PluginHost([Path.Combine(root, "built-in"), Path.Combine(root, "user")]);
        Assert.Equal(2, host.Games.Count);
        Assert.All(host.Games, game => Assert.Equal(game.Plugin.Id, game.Ui!.GameId));
        Assert.Single(host.Agents);
        Assert.Contains(host.Games, game => game.Plugin.DisplayName == "Private dependency loaded");
        Assert.Contains(host.Problems, problem => problem.Message.Contains("MissingConstructorAgent"));
        Assert.Contains(host.Problems, problem => problem.Message.Contains("Invalid manifest"));
    }

    [AvaloniaFact]
    public async Task ChatStreamsToolsErrorsOptionsAndNewSessionsThroughRealPlugin()
    {
        var shell = CreateShell();
        await using var cleanup = shell;
        shell.Chat.SelectedAgent = Assert.Single(shell.Host.Agents);
        await shell.Chat.PostAsync("hello");
        Assert.Contains(shell.Chat.Lines, line => line.Role == "Assistant" && line.Text == "Hello world");
        Assert.Contains(shell.Chat.Lines, line => line.Role == "Tool" && line.Text.Contains("read_save") && !line.Text.Contains('\n'));
        var workspace = Path.Combine(root, "agents", "shell-agent", "workspace");
        var options = JsonSerializer.Deserialize<AgentSessionOptions>(File.ReadAllText(Path.Combine(workspace, "options.json")))!;
        Assert.Equal(workspace, options.WorkingDirectory);
        Assert.Equal("paradox-helper", Assert.Single(options.McpServers).Name);
        Assert.Equal(Path.Combine(root, "ParadoxHelper.Mcp.exe"), options.McpServers[0].Command);
        Assert.Equal(Path.Combine(root, "skills"), options.SkillsDirectory);
        Assert.Equal("shell-agent", Store.Load().SelectedAgentPluginId);
        await shell.Chat.PostAsync("fail");
        Assert.Contains(shell.Chat.Lines, line => line.Role == "Error" && line.Text == "Model failure evidence");
        Assert.False(shell.Chat.IsBusy);
        await shell.Chat.NewSessionCommand.ExecuteAsync(null);
        Assert.Empty(shell.Chat.Lines);
        Assert.Single(File.ReadAllLines(Path.Combine(workspace, "disposed.txt")));
        await ((IAsyncRelayCommand)Assert.IsType<Button>(shell.Pages[0].View).Command!).ExecuteAsync(null);
        Assert.Equal("Agent chat", shell.SelectedPage!.Title);
        Assert.Equal(2, File.ReadAllLines(Path.Combine(workspace, "starts.txt")).Length);
    }

    [AvaloniaFact]
    public async Task ShutdownCancelsActiveTurnBeforeDisposingSession()
    {
        var shell = CreateShell();
        shell.Chat.SelectedAgent = Assert.Single(shell.Host.Agents);
        var turn = shell.Chat.PostAsync("wait");
        Assert.True(shell.Chat.IsBusy);
        Assert.False(shell.Chat.NewSessionCommand.CanExecute(null));
        await shell.Chat.PostAsync("overlap");
        Assert.Contains(shell.Chat.Lines, line => line.Role == "Error" && line.Text.Contains("already answering"));
        await Task.Yield();
        Assert.False(turn.IsCompleted);
        await shell.DisposeAsync();
        await turn;
        Assert.False(shell.Chat.IsBusy);
        Assert.Single(File.ReadAllLines(Path.Combine(root, "agents", "shell-agent", "workspace", "disposed.txt")));
    }

    [AvaloniaFact]
    public async Task MainWindowOpensAndNavigatesEveryPageAndRefreshesRealChecks()
    {
        var shell = CreateShell();
        var window = new MainWindow(shell);
        window.Show();
        Assert.True(window.IsVisible);
        Assert.Equal(4, shell.Pages.Count);
        foreach (var page in shell.Pages)
        {
            shell.SelectedPage = page;
            window.UpdateLayout();
            Assert.Same(page.View, window.GetVisualDescendants().OfType<ContentControl>().Single(control => ReferenceEquals(control.Content, page.View)).Content);
        }
        await shell.Diagnostics.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(5, shell.Diagnostics.Checks.Count);
        Assert.Contains(shell.Diagnostics.Checks, check => check.Status == CheckStatus.Failed && check.Message == "Check failure evidence");
        Assert.Equal(2, shell.Diagnostics.Checks.Count(check => check.Name == "Temporary directory" && check.Status == CheckStatus.Ok));
        window.Close();
        Assert.False(window.IsVisible);
    }

    [AvaloniaFact]
    public async Task NoAgentsAndSettingsReadFailuresAreVisible()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, "{");
        await using var shell = new ShellViewModel(new PluginHost([]), Store, root, "missing.exe", "missing-skills");
        Assert.NotNull(shell.Settings.Error);
        await shell.Chat.PostAsync("hello");
        Assert.Contains(shell.Chat.Lines, line => line.Role == "Error" && line.Text.Contains("Choose an agent"));
        await shell.Diagnostics.RefreshCommand.ExecuteAsync(null);
        Assert.All(shell.Diagnostics.Checks, row => Assert.Equal(CheckStatus.Failed, row.Status));
    }

    [Fact]
    public void BuildOutputContainsPayloadAndPluginsStayOutsideHostDependencyGraph()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "ParadoxHelper.slnx"))) directory = directory.Parent!;
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var output = Path.Combine(directory.FullName, "src", "ParadoxHelper.App", "bin", configuration, "net10.0");
        foreach (var relative in new[] { "ParadoxHelper.Mcp.exe", "ParadoxHelper.Mcp.deps.json", "ParadoxHelper.Mcp.runtimeconfig.json", "ModelContextProtocol.dll", "plugins/eu5/plugin.json", "plugins/eu5/ParadoxHelper.Eu5.dll", "plugins/eu5/ParadoxHelper.Eu5.Ui.dll", "plugins/claude/plugin.json" })
            Assert.True(File.Exists(Path.Combine(output, relative)), relative);
        Assert.True(Directory.Exists(Path.Combine(output, "skills")));
        Assert.DoesNotContain("ParadoxHelper.Eu5", File.ReadAllText(Path.Combine(output, "ParadoxHelper.deps.json")));
        Assert.DoesNotContain("ParadoxHelper.Agents.Claude", File.ReadAllText(Path.Combine(output, "ParadoxHelper.deps.json")));
    }

    private ShellViewModel CreateShell()
    {
        var pluginRoot = Path.Combine(AppContext.BaseDirectory, "HeadlessPlugins");
        // Avalonia retains plugin types; UI fixture files live for the test process.
        if (!headlessFixturesInstalled)
        {
            InstallPlugin("plugins", "shell", "Shell", ["AppPlugin.dll"], [], pluginRoot);
            headlessFixturesInstalled = true;
        }
        return new(new PluginHost([Path.Combine(pluginRoot, "plugins")]), Store, root, Path.Combine(root, "ParadoxHelper.Mcp.exe"), Path.Combine(root, "skills"));
    }

    private void InstallPlugin(string folder, string id, string fixture, string[] core, string[] ui, string? pluginRoot = null)
    {
        var target = Path.Combine(pluginRoot ?? root, folder, id);
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture)))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
        File.WriteAllText(Path.Combine(target, "plugin.json"), JsonSerializer.Serialize(new { id, coreAssemblies = core, uiAssemblies = ui }));
    }

    public void Dispose()
    {
        var references = UnloadContexts();
        for (var attempt = 0; attempt < 10 && references.Any(reference => reference.IsAlive); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference[] UnloadContexts()
    {
        var contexts = System.Runtime.Loader.AssemblyLoadContext.All.Where(context => context.IsCollectible && context.Assemblies.Any(assembly => assembly.Location.StartsWith(root, StringComparison.OrdinalIgnoreCase))).ToArray();
        var references = contexts.Select(context => new WeakReference(context)).ToArray();
        foreach (var context in contexts) context.Unload();
        return references;
    }
}
