using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.App.Tests;

public sealed partial class ShellTests
{
    private static async Task<ShellViewModel> Ready(ShellViewModel shell)
    {
        await (shell.Settings.Agents!.RefreshCommand.ExecutionTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(15));
        return shell;
    }

    private string WorkspaceFile(string name) => Path.Combine(root, "agents", "shell-agent", "workspaces", name);

    private static AgentSessionOptions StartedOptions(ChatViewModel chat) =>
        JsonSerializer.Deserialize<AgentSessionOptions>(File.ReadAllText(Path.Combine(chat.ActiveSession.Workspace!, "options.json")))!;

    private (ShellViewModel Shell, string Plugin) CreateVariantShell(params string[] markers)
    {
        var fixtures = InstallHeadlessVariant("variant");
        var plugin = Path.Combine(fixtures, "plugins", "shell");
        foreach (var marker in markers) File.WriteAllText(Path.Combine(plugin, marker), "");
        return (new ShellViewModel(new PluginHost([Path.Combine(fixtures, "plugins")]), Store, root,
            new("paradox-helper", Path.Combine(root, "ParadoxHelper.exe"), ["mcp"]), Path.Combine(root, "skills")), plugin);
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    [AvaloniaFact]
    public async Task AvailableAgentIsOfferedAndRememberedBetweenStarts()
    {
        await using (var first = await Ready(CreateShell()))
        {
            var window = new MainWindow(first);
            window.Show();
            first.SelectedPage = first.Pages.Single(page => page.Content == first.Chat);
            window.UpdateLayout();
            var box = Named<ComboBox>(window, "AgentBox");
            Assert.Null(box.SelectedItem);
            box.SelectedItem = Assert.Single(first.Chat.OfferedAgents);
            Assert.Null(Store.Load().SelectedAgentPluginId);
            await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Named<Button>(window, "StartButton").Command!).ExecuteAsync(null);
            Assert.Equal("shell-agent", Store.Load().SelectedAgentPluginId);
            Assert.Null(first.Chat.AgentNotice);
            Assert.Equal("Available", Assert.Single(first.Settings.Agents!.Entries).StatusText);
            window.Close();
        }
        await using var second = await Ready(CreateShell());
        Assert.Equal("shell-agent", second.Chat.SelectedAgent!.Id);
        Assert.Equal("shell-agent", second.Chat.PickedAgent!.Plugin.Id);
    }

    [AvaloniaFact]
    public async Task UnavailableRememberedAgentIsReportedKeptAndRecoversOnRecheck()
    {
        Store.Save(new AppSettings { SelectedAgentPluginId = "shell-agent" });
        var (shell, plugin) = CreateVariantShell("agent-unavailable");
        await using var cleanup = shell;
        await Ready(shell);
        Assert.Empty(shell.Chat.OfferedAgents);
        Assert.Null(shell.Chat.PickedAgent);
        Assert.Contains("No agent is available", shell.Chat.AgentNotice);
        Assert.Contains("Not logged in evidence.", shell.Chat.AgentNotice);
        Assert.Contains("Settings > Agents", shell.Chat.AgentNotice);
        Assert.Equal("Unavailable: Login: Not logged in evidence.", Assert.Single(shell.Settings.Agents!.Entries).StatusText);
        var window = new MainWindow(shell);
        window.Show();
        shell.SelectedPage = shell.Pages.Single(page => page.Content == shell.Chat);
        window.UpdateLayout();
        await shell.Chat.PostAsync("hello");
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Error && line.Text.Contains("Not logged in evidence."));
        Assert.Equal("shell-agent", Store.Load().SelectedAgentPluginId);
        Assert.Equal("shell-agent", shell.Chat.SelectedAgent!.Id);

        File.Delete(Path.Combine(plugin, "agent-unavailable"));
        await shell.Settings.Agents.RefreshCommand.ExecuteAsync(null);
        Assert.Null(shell.Chat.AgentNotice);
        Assert.Equal("shell-agent", shell.Chat.PickedAgent!.Plugin.Id);
        window.Close();
    }

    [AvaloniaFact]
    public async Task CheckingAgentIsNotReportedAsUnavailableAndAPromptWaitsForIt()
    {
        Store.Save(new AppSettings { SelectedAgentPluginId = "shell-agent" });
        var (shell, plugin) = CreateVariantShell("agent-checking");
        await using var cleanup = shell;
        var entry = Assert.Single(shell.Settings.Agents!.Entries);
        Assert.Equal("Checking…", entry.StatusText);
        Assert.Equal("Checking Test agent…", shell.Chat.AgentNotice);
        var turn = shell.Chat.PostAsync("hello");
        await Task.Delay(100);
        Assert.False(turn.IsCompleted);
        File.Delete(Path.Combine(plugin, "agent-checking"));
        await turn.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Assistant);
    }

    [AvaloniaFact]
    public async Task ModelAndEffortAreSavedPerAgentAndReachTheNextSession()
    {
        Store.Save(new AppSettings
        {
            SelectedAgentPluginId = "shell-agent",
            Agents = new() { ["other"] = new() { Model = "kept" } }
        });
        await using var shell = await Ready(CreateShell());
        var window = new MainWindow(shell);
        window.Show();
        shell.SelectedPage = shell.Pages.Single(page => page.Content == shell.Chat);
        window.UpdateLayout();
        var models = Named<ComboBox>(window, "ModelBox");
        var efforts = Named<ComboBox>(window, "EffortBox");
        Assert.Equal("Default (Test Default)", Assert.IsType<AgentOption>(models.SelectedItem).Label);
        Assert.Equal([null, "low", "high"], shell.Chat.EffortOptions.Select(option => option.Value));
        await shell.Chat.PostAsync("hello");
        Assert.Null(StartedOptions(shell.Chat).Model);
        Assert.Null(StartedOptions(shell.Chat).Effort);

        models.SelectedItem = shell.Chat.ModelOptions.Single(option => option.Value == "big");
        Assert.Equal([null, "low", "high", "max"], shell.Chat.EffortOptions.Select(option => option.Value));
        efforts.SelectedItem = shell.Chat.EffortOptions.Single(option => option.Value == "max");
        Assert.Equal(new AgentChoice { Model = "big", Effort = "max" }, Store.Load().Agents["shell-agent"]);
        Assert.Equal("kept", Store.Load().Agents["other"].Model);
        Assert.Contains("default model · default effort", shell.Chat.SessionText);
        Assert.Contains("apply from the next session", shell.Chat.SessionText);
        await shell.Chat.PostAsync("again");
        Assert.Null(StartedOptions(shell.Chat).Model);

        await shell.Chat.NewSessionCommand.ExecuteAsync(null);
        await shell.Chat.PostAsync("hello");
        Assert.Equal("big", StartedOptions(shell.Chat).Model);
        Assert.Equal("max", StartedOptions(shell.Chat).Effort);
        Assert.Equal("This session: Test agent · Big · effort max · language: auto.", shell.Chat.SessionText);

        models.SelectedItem = shell.Chat.ModelOptions.Single(option => option.Value == "small");
        Assert.Equal([null], shell.Chat.EffortOptions.Select(option => option.Value));
        Assert.Equal(new AgentChoice { Model = "small" }, Store.Load().Agents["shell-agent"]);
        Assert.Equal("small", Assert.IsType<AgentOption>(models.SelectedItem).Value);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("gone", null, "Saved model 'gone' is not offered")]
    [InlineData(null, "max", "Saved effort 'max' is not offered")]
    public async Task SavedChoiceThatIsNoLongerOfferedBlocksTheSession(string? model, string? effort, string message)
    {
        var saved = new AgentChoice { Model = model, Effort = effort };
        Store.Save(new AppSettings { SelectedAgentPluginId = "shell-agent", Agents = new() { ["shell-agent"] = saved } });
        await using var shell = await Ready(CreateShell());
        Assert.Contains(message, shell.Chat.AgentNotice);
        Assert.Equal(model, shell.Chat.PickedModel!.Value);
        Assert.Equal(effort, shell.Chat.PickedEffort!.Value);
        if (File.Exists(WorkspaceFile("starts.txt"))) File.Delete(WorkspaceFile("starts.txt"));
        await shell.Chat.PostAsync("hello");
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Error && line.Text.Contains(message));
        Assert.False(File.Exists(WorkspaceFile("starts.txt")));
        Assert.Equal(saved, Store.Load().Agents["shell-agent"]);
    }

    [AvaloniaFact]
    public async Task FailedModelListIsShownAndOnlyDefaultsStart()
    {
        Store.Save(new AppSettings { SelectedAgentPluginId = "shell-agent", Agents = new() { ["shell-agent"] = new() { Model = "big" } } });
        var (shell, _) = CreateVariantShell("catalog-fails");
        await using var cleanup = shell;
        await Ready(shell);
        Assert.Contains("Catalog failure evidence", shell.Chat.AgentNotice);
        await shell.Chat.PostAsync("hello");
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Error && line.Text.Contains("Cannot verify the saved model"));
        shell.Chat.PickedModel = shell.Chat.ModelOptions.Single(option => option.Value is null);
        await shell.Chat.PostAsync("hello");
        Assert.Contains(shell.Chat.Lines, line => line.Role == ChatRole.Assistant);
    }

    [Theory]
    [InlineData("{\"agents\":null}")]
    [InlineData("{\"agents\":{\"claude\":null}}")]
    [InlineData("{\"agents\":{\"claude\":{\"model\":\" \"}}}")]
    [InlineData("{\"agents\":{\"claude\":{\"unknown\":1}}}")]
    public void BrokenAgentChoiceFails(string json)
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, json);
        Assert.NotNull(new SettingsViewModel(Store).Error);
    }

    [Fact]
    public void SettingsWithoutAgentChoiceLoadAsDefaults()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, "{\"selectedAgentPluginId\":\"claude\"}");
        Assert.Empty(Store.Load().Agents);
    }
}
