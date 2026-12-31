using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.Tests;

public sealed partial class ShellTests : IDisposable
{
    private static bool headlessFixturesInstalled;
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.App.Tests", Guid.NewGuid().ToString("N"));
    private SettingsStore Store => new(root);

    [AvaloniaFact]
    public async Task BackgroundPromptsAreSerializedOnUiThreadAndPreserveDraft()
    {
        await using var shell = CreateSelectedShell();
        shell.Chat.Input = "Unsent draft";
        var changes = new List<bool>();
        shell.PropertyChanged += (_, _) => changes.Add(Avalonia.Threading.Dispatcher.UIThread.CheckAccess());
        shell.Chat.PropertyChanged += (_, _) => changes.Add(Avalonia.Threading.Dispatcher.UIThread.CheckAccess());
        shell.Chat.Lines.CollectionChanged += (_, _) => changes.Add(Avalonia.Threading.Dispatcher.UIThread.CheckAccess());
        await Task.Run(() => shell.SendToAgentAsync("hello"));
        Assert.Equal("Agent chat", shell.SelectedPage!.Title);
        Assert.Equal("Unsent draft", shell.Chat.Input);
        var busy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Chat.PropertyChanged += (_, _) => { if (shell.Chat.IsBusy) busy.TrySetResult(); };
        var turn = Task.Run(() => shell.SendToAgentAsync("wait"));
        await busy.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => shell.SendToAgentAsync("overlap")));
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Error && line.Text.Contains("already answering"));
        Assert.Equal("Unsent draft", shell.Chat.Input);
        Assert.True(shell.Chat.StopCommand.CanExecute(null));
        await shell.Chat.StopCommand.ExecuteAsync(null);
        await turn;
        Assert.False(shell.Chat.IsBusy);
        Assert.Contains(shell.Chat.Lines, line => line.Text == "Turn stopped.");
        Assert.NotEmpty(changes);
        Assert.All(changes, Assert.True);
        await shell.Chat.SendCommand.ExecuteAsync(null);
        Assert.Equal("", shell.Chat.Input);
    }

    [AvaloniaFact]
    public async Task UncooperativeTurnCannotPreventWindowClosing()
    {
        var shell = CreateSelectedShell();
        var window = new MainWindow(shell);
        window.Show();
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        var turn = shell.Chat.PostAsync("hang");
        var hung = shell.Chat.SelectedAgent!.GetType().GetMethod("HasHungTurn")!;
        await WaitUntil(() => (bool)hung.Invoke(null, null)!);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(8));
            Assert.False(window.IsVisible);
            Assert.InRange(elapsed.Elapsed.TotalSeconds, 4, 8);
            Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Error && line.Text.Contains("did not stop within 5 seconds"));
            Assert.Single(File.ReadAllLines(WorkspaceFile("disposed.txt")));
        }
        finally
        {
            shell.Chat.SelectedAgent!.GetType().GetMethod("ReleaseHungTurns")!.Invoke(null, null);
            await turn;
        }
    }

    [AvaloniaFact]
    public async Task SynchronousDiagnosticsRunOffUiThreadAndTimeout()
    {
        var fixtures = InstallHeadlessVariant("slow-checks");
        var host = new PluginHost([Path.Combine(fixtures, "plugins")]);
        var model = new DiagnosticsViewModel(host, "missing.exe", "missing-skills");
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var refresh = model.RefreshCommand.ExecuteAsync(null);
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Assert.False(refresh.IsCompleted));
        await refresh.WaitAsync(TimeSpan.FromSeconds(13));
        Assert.InRange(elapsed.Elapsed.TotalSeconds, 9, 13);
        var result = Assert.Single(model.Checks, row => row.Name == "Slow synchronous check");
        Assert.Equal(CheckStatus.Failed, result.Status);
        Assert.Contains("timed out after 10 seconds", result.Message);
        Assert.DoesNotContain(model.Checks, row => row.Message.Contains("Late result"));
    }

    [AvaloniaFact]
    public async Task PairingAndViewFailuresBecomeVisibleDiagnostics()
    {
        var fixtures = InstallHeadlessVariant("throw-view");
        InstallPlugin("plugins", "missing-ui", "Existing", ["GamePlugin.dll"], [], fixtures);
        InstallPlugin("plugins", "orphan-ui", "Existing", ["UiPlugin.dll"], [], fixtures);
        // The orphan UI's test-game id would pair with missing-ui; use separate hosts for each failure.
        var missingRoot = Path.Combine(fixtures, "missing-root");
        Directory.CreateDirectory(missingRoot);
        Directory.Move(Path.Combine(fixtures, "plugins", "missing-ui"), Path.Combine(missingRoot, "game"));
        var missing = new PluginHost([missingRoot]);
        var missingDiagnostics = new DiagnosticsViewModel(missing, "missing.exe", "missing-skills");
        await missingDiagnostics.RefreshCommand.ExecuteAsync(null);
        Assert.Contains(missingDiagnostics.Checks, row => row.Message == "Game UI is missing.");
        var host = new PluginHost([Path.Combine(fixtures, "plugins")]);
        await using var shell = new ShellViewModel(host, Store, root, "missing.exe", "missing-skills");
        await shell.Diagnostics.RefreshCommand.ExecuteAsync(null);
        Assert.Contains(shell.Diagnostics.Checks, row => row.Message == "Game UI has no matching game plugin.");
        Assert.Contains(shell.Diagnostics.Checks, row => row.Message == "View failure evidence");
        InstallPlugin("plugins", "duplicate", "Shell", ["AppPlugin.dll"], [], fixtures);
        var duplicates = new PluginHost([Path.Combine(fixtures, "plugins")]);
        var duplicateDiagnostics = new DiagnosticsViewModel(duplicates, "missing.exe", "missing-skills");
        await duplicateDiagnostics.RefreshCommand.ExecuteAsync(null);
        Assert.Contains(duplicateDiagnostics.Checks, row => row.Message == "Duplicate plugin instance id.");
        Assert.Empty(duplicates.Games);
        Assert.Empty(duplicates.Agents);
    }

    [AvaloniaFact]
    public async Task TranscriptFollowsNewLinesAndStreamingText()
    {
        await using var shell = CreateSelectedShell();
        var window = new MainWindow(shell);
        window.Show();
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        shell.SelectedPage = shell.Pages.Single(page => page.Content == shell.Chat);
        window.UpdateLayout();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBox>(), box => box.PlaceholderText == "Ask about your game...");
        for (var index = 0; index < 40; index++) shell.Chat.Lines.Add(new(ChatRole.User, "Line " + index));
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
        window.UpdateLayout();
        var transcript = window.GetVisualDescendants().OfType<ScrollViewer>().Single(view => view.Name == "Transcript");
        Assert.True(transcript.Offset.Y > 0);
        var before = transcript.Offset.Y;
        shell.Chat.Lines[^1].Text += string.Concat(Enumerable.Repeat("\nMore streamed text", 20));
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
        window.UpdateLayout();
        Assert.True(transcript.Offset.Y > before);

        transcript.Offset = default;
        await shell.Chat.PostAsync("Send from the top");
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);
        Assert.True(transcript.Offset.Y > before);
        await Exit(window);
    }

    [AvaloniaTheory]
    [InlineData("page")]
    [InlineData("minimized")]
    [InlineData("hidden")]
    public async Task UnseenAnswersSetTheSidebarAndHeaderUntilTheChatIsVisible(string away)
    {
        var shell = CreateSelectedShell();
        var window = new MainWindow(shell);
        window.Show();
        await Ready(shell);
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        var chatPage = shell.Pages.Single(page => page.Chat == shell.Chat);
        shell.SelectedPage = chatPage;
        window.UpdateLayout();
        var sidebar = window.GetVisualDescendants().OfType<Views.ChatActivity>()
            .Single(activity => activity.Name == "NavigationChatActivity" && activity.IsEffectivelyVisible);
        var header = Named<Views.ChatActivity>(window, "HeaderChatActivity");

        if (away == "page") shell.SelectedPage = shell.Pages.Single(page => page.Content == shell.Settings);
        if (away == "minimized") window.WindowState = WindowState.Minimized;
        if (away == "hidden") window.Hide();
        var turn = shell.Chat.PostAsync("hello");
        Assert.True(sidebar.Busy);
        Assert.True(header.Busy);
        await turn;
        Assert.False(sidebar.Busy);
        Assert.True(sidebar.Unread);
        Assert.True(header.Unread);

        if (away == "page") shell.SelectedPage = chatPage;
        if (away == "minimized") window.WindowState = WindowState.Normal;
        if (away == "hidden") window.Show();
        window.UpdateLayout();
        Assert.False(sidebar.Unread);
        Assert.False(header.Unread);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == "NEW" && block.IsEffectivelyVisible);
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task OpeningAQuickPromptPreservesUnreadInTheSessionItReplaces()
    {
        var shell = CreateSelectedShell();
        var window = new MainWindow(shell);
        window.Show();
        await Ready(shell);
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        var previous = shell.Chat.ActiveSession;
        await shell.Chat.PostAsync("Answer while on the game page");
        Assert.True(previous.HasUnread);

        await shell.SendToAgentAsync("Quick prompt", newSession: true);

        Assert.Equal("Agent chat", shell.SelectedPage!.Title);
        Assert.NotSame(previous, shell.Chat.ActiveSession);
        Assert.True(previous.HasUnread);
        Assert.False(shell.Chat.ActiveSession.HasUnread);
        await Exit(window);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadDividerDisappearsAfterSendingOrLeaving(bool send)
    {
        var shell = CreateSelectedShell();
        var window = new MainWindow(shell);
        window.Show();
        await Ready(shell);
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        var game = shell.SelectedPage;
        var chat = shell.Pages.Single(page => page.Chat is not null);
        await shell.Chat.PostAsync("Answer while on the game page");
        shell.SelectedPage = chat;
        window.UpdateLayout();

        bool ShowsDivider() => window.GetVisualDescendants().OfType<TextBlock>()
            .Any(block => block.Text == "NEW" && block.IsEffectivelyVisible);
        Assert.True(ShowsDivider());
        if (send) await shell.Chat.PostAsync("Continue");
        else
        {
            shell.SelectedPage = game;
            shell.SelectedPage = chat;
        }
        window.UpdateLayout();
        Assert.False(ShowsDivider());
        await Exit(window);
    }

    private string InstallHeadlessVariant(string marker)
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "HeadlessVariants", Guid.NewGuid().ToString("N"));
        InstallPlugin("plugins", "shell", "Shell", ["AppPlugin.dll"], [], fixtures);
        File.WriteAllText(Path.Combine(fixtures, "plugins", "shell", marker), "");
        return fixtures;
    }

    [AvaloniaFact]
    public async Task SettingsPageShowsWhatAPluginDeclares()
    {
        await using var shell = CreateShell();
        var row = Assert.Single(shell.Settings.PluginGroups.SelectMany(group => group.Settings), row => row.Key == "testPath");
        Assert.Equal(("shell-game", "Test folder", "Declared by the plugin."), (row.PluginId, row.Label, row.Description));
    }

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
    [InlineData("{\"unknownSetting\":true}")]
    [InlineData("{\"agentLanguage\":\"xx\"}")]
    [InlineData("{\"SelectedAgentPluginId\":\"shell-agent\"}")]
    [InlineData("{\"overlayHotkeys\":{\"ToggleVisibility\":null}}")]
    public void BrokenSettingsStayVisibleAndAreNeverOverwritten(string content)
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, content);
        var model = new SettingsViewModel(Store);
        Assert.NotNull(model.Error);
        Assert.Null(model.Current);
        model.OverlayEnabled = true;
        model.SelectedLanguage = model.Languages[1];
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
        model.Hotkeys[0].Combination = "";
        Assert.NotNull(model.Hotkeys[0].Error);
        Assert.Equal(OverlayController.DefaultVisibilityHotkey, Store.Load().OverlayHotkeys["ToggleVisibility"]);
        File.Delete(Store.FilePath);
        Directory.CreateDirectory(Store.FilePath);
        model.Hotkeys[0].Combination = OverlayController.DefaultVisibilityHotkey;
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
        var shell = CreateSelectedShell();
        await using var cleanup = shell;
        await shell.Chat.PostAsync("hello");
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Assistant && line.Text == "Hello world");
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Tool && line.Text.Contains("read_save") && !line.Text.Contains('\n'));
        Assert.Equal([ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant], shell.Chat.Lines.Select(line => line.Role));
        Assert.Equal("Done", shell.Chat.Lines[3].Text);
        var workspace = shell.Chat.ActiveSession.Workspace!;
        var options = JsonSerializer.Deserialize<AgentSessionOptions>(File.ReadAllText(Path.Combine(workspace, "options.json")))!;
        Assert.Equal(workspace, options.WorkingDirectory);
        Assert.Equal("paradox-helper", Assert.Single(options.McpServers).Name);
        Assert.Equal(Path.Combine(root, "ParadoxHelper.Mcp.exe"), options.McpServers[0].Command);
        Assert.Equal(Path.Combine(root, "skills"), options.SkillsDirectory);
        Assert.Equal("shell-agent", Store.Load().SelectedAgentPluginId);
        await shell.Chat.PostAsync("/eu5-advisor");
        Assert.Equal("/eu5-advisor", File.ReadAllLines(Path.Combine(workspace, "messages.txt"))[^1]);
        await shell.Chat.PostAsync("fail");
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Error && line.Text == "Model failure evidence");
        Assert.False(shell.Chat.IsBusy);
        await shell.Chat.NewSessionCommand.ExecuteAsync(null);
        Assert.Empty(shell.Chat.Lines);
        Assert.False(File.Exists(WorkspaceFile("disposed.txt")));
        await ((IAsyncRelayCommand)Assert.IsType<Button>(shell.Pages[0].Content).Command!).ExecuteAsync(null);
        Assert.Equal("Agent chat", shell.SelectedPage!.Title);
        Assert.Equal(2, File.ReadAllLines(WorkspaceFile("starts.txt")).Length);
    }

    [AvaloniaFact]
    public async Task AgentLanguageChosenOnSettingsPageAppliesFromTheNextSession()
    {
        await using var shell = CreateSelectedShell();
        var window = new MainWindow(shell);
        window.Show();
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        await shell.Chat.PostAsync("hello");
        string? SessionLanguage() => StartedOptions(shell.Chat).ResponseLanguage;
        Assert.Null(SessionLanguage());

        shell.SelectedPage = shell.Pages.Single(page => page.Content == shell.Settings);
        window.UpdateLayout();
        var box = window.GetVisualDescendants().OfType<ComboBox>().Single(control => control.Name == "AgentLanguageBox");
        Assert.Equal("Auto", Assert.IsType<AgentLanguage>(box.SelectedItem).DisplayName);
        box.SelectedItem = shell.Settings.Languages.Single(language => language.DisplayName == "Русский");
        Assert.Equal("ru", Store.Load().AgentLanguage);

        await shell.Chat.PostAsync("/eu5-advisor");
        Assert.Null(SessionLanguage());
        Assert.Contains(shell.Chat.Lines, line => line.Text == "hello");
        await shell.Chat.NewSessionCommand.ExecuteAsync(null);
        await shell.Chat.PostAsync("Game prompt");
        Assert.Equal("Russian", SessionLanguage());
        Assert.Equal("Game prompt", shell.Chat.Lines[0].Text);
        Assert.Equal("Game prompt", File.ReadAllLines(Path.Combine(shell.Chat.ActiveSession.Workspace!, "messages.txt"))[^1]);
        window.Close();
    }

    [Fact]
    public void SettingsWithoutAgentLanguageLoadAsAuto()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, "{\"overlayEnabled\":true}");
        var model = new SettingsViewModel(Store);
        Assert.Null(model.Error);
        Assert.Null(model.Current!.AgentLanguage);
        Assert.Equal("Auto", model.SelectedLanguage.DisplayName);
        File.WriteAllText(Store.FilePath, "{\"agentLanguage\":\"xx\"}");
        model.ReloadCommand.Execute(null);
        Assert.Contains("Unknown agentLanguage 'xx'", model.Error);
    }

    [AvaloniaFact]
    public async Task ShutdownCancelsActiveTurnBeforeDisposingSession()
    {
        var shell = CreateSelectedShell();
        await Ready(shell);
        var turn = shell.Chat.PostAsync("wait");
        Assert.True(shell.Chat.IsBusy);
        Assert.True(shell.Chat.NewSessionCommand.CanExecute(null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => shell.Chat.PostAsync("overlap"));
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Error && line.Text.Contains("already answering"));
        // The session must exist before the shutdown, or there is nothing to dispose.
        await WaitUntil(() => shell.Chat.Lines.OfType<AnswerLine>().Any());
        Assert.False(turn.IsCompleted);
        await shell.DisposeAsync();
        await turn;
        Assert.False(shell.Chat.IsBusy);
        Assert.Single(File.ReadAllLines(WorkspaceFile("disposed.txt")));
    }

    [AvaloniaFact]
    public async Task MainWindowOpensAndNavigatesEveryPageAndRefreshesRealChecks()
    {
        var shell = CreateShell();
        var window = new MainWindow(shell);
        window.Show();
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        Assert.True(window.IsVisible);
        Assert.Equal(4, shell.Pages.Count);
        foreach (var page in shell.Pages)
        {
            shell.SelectedPage = page;
            window.UpdateLayout();
            Assert.Same(page.Content, window.GetVisualDescendants().OfType<ContentControl>().Single(control => ReferenceEquals(control.Content, page.Content)).Content);
        }
        await shell.Diagnostics.RefreshCommand.ExecuteAsync(null);
        var expectedChecks = OperatingSystem.IsWindows() ? 8 : 7;
        Assert.Equal(expectedChecks, shell.Diagnostics.Checks.Count);
        Assert.Contains(shell.Diagnostics.Checks, check => check.Status == CheckStatus.Failed && check.Message == "Check failure evidence");
        Assert.Equal(2, shell.Diagnostics.Checks.Count(check => check.Name == "Temporary directory" && check.Status == CheckStatus.Ok));
        Assert.Contains(shell.Diagnostics.Checks, check => check.Name == "Background thread" && check.Status == CheckStatus.Ok);
        window.Close();
        Assert.False(window.IsVisible);
    }

    [AvaloniaFact]
    public async Task SettingsButtonInstallsShippedServerAndSkillsIntoExternalAgent()
    {
        await using var shell = CreateShell();
        var window = new MainWindow(shell);
        window.Show();
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        shell.SelectedPage = shell.Pages.Single(page => page.Content == shell.Settings);
        window.UpdateLayout();
        var button = window.GetVisualDescendants().OfType<Button>().Single(control => control.Name == "InstallExternalAgentButton");
        Assert.Equal("Install in Test agent", button.Content);
        var agent = Assert.Single(shell.Settings.ExternalAgents);

        await ((IAsyncRelayCommand)button.Command!).ExecuteAsync(null);
        Assert.Contains("Install failure evidence", agent.Error);
        Assert.Null(agent.Status);

        var skills = Path.Combine(root, "skills");
        Directory.CreateDirectory(skills);
        await ((IAsyncRelayCommand)button.Command!).ExecuteAsync(null);
        Assert.Null(agent.Error);
        Assert.StartsWith("Installed.", agent.Status);
        Assert.Equal(Path.Combine(root, "ParadoxHelper.Mcp.exe"), File.ReadAllText(Path.Combine(skills, "installed.txt")));
        window.Close();
    }

    [AvaloniaFact]
    public async Task DiagnosticsOverlayRowFollowsSettings()
    {
        if (!OperatingSystem.IsWindows()) return;
        await using var shell = CreateShell();
        await shell.Diagnostics.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Overlay disabled.", Assert.Single(shell.Diagnostics.Checks, row => row.Name == "In-game overlay").Message);
        Store.Save(new AppSettings { OverlayEnabled = true, OverlayHotkeys = new() { ["ToggleVisibility"] = "NotAHotkey" } });
        shell.Settings.ReloadCommand.Execute(null);
        var row = Assert.Single(shell.Diagnostics.Checks, row => row.Name == "In-game overlay");
        Assert.Equal(CheckStatus.Failed, row.Status);
        Assert.Equal(shell.OverlayError, row.Message);
    }

    [AvaloniaFact]
    public async Task NoAgentsAndSettingsReadFailuresAreVisible()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, "{");
        await using var shell = new ShellViewModel(new PluginHost([]), Store, root, "missing.exe", "missing-skills");
        Assert.NotNull(shell.Settings.Error);
        Assert.Throws<InvalidOperationException>(() => { _ = shell.Chat.PostAsync("hello"); });
        Assert.Contains("No agent plugins", shell.Chat.AgentNotice);
        await shell.Diagnostics.RefreshCommand.ExecuteAsync(null);
        Assert.All(
            shell.Diagnostics.Checks.Where(row => row.Name != "In-game overlay"),
            row => Assert.Equal(CheckStatus.Failed, row.Status));
    }

    [Fact]
    public void BuildOutputContainsPayloadAndPluginsStayOutsideHostDependencyGraph()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "ParadoxHelper.slnx"))) directory = directory.Parent!;
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var output = Path.Combine(directory.FullName, "src", "ParadoxHelper.App", "bin", configuration, "net10.0");
        foreach (var relative in new[] { "ParadoxHelper.Mcp.exe", "ParadoxHelper.Mcp.deps.json", "ParadoxHelper.Mcp.runtimeconfig.json", "ModelContextProtocol.dll", "plugins/eu5/plugin.json", "plugins/eu5/ParadoxHelper.Eu5.dll", "plugins/eu5/ParadoxHelper.Eu5.Ui.dll", "plugins/claude/plugin.json", "plugins/codex/plugin.json" })
            Assert.True(File.Exists(Path.Combine(output, relative)), relative);
        Assert.True(Directory.Exists(Path.Combine(output, "skills")));
        Assert.DoesNotContain("ParadoxHelper.Eu5", File.ReadAllText(Path.Combine(output, "ParadoxHelper.deps.json")));
        Assert.DoesNotContain("ParadoxHelper.Agents", File.ReadAllText(Path.Combine(output, "ParadoxHelper.deps.json")));
    }

    private ShellViewModel CreateSelectedShell()
    {
        Store.Save(new AppSettings { SelectedAgentPluginId = "shell-agent" });
        return CreateShell();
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

    private static async Task WaitUntil(Func<bool> condition)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "The turn did not reach the expected state.");
            await Task.Delay(10);
        }
    }
}
