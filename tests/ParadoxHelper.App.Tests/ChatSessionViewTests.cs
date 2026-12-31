using System.Diagnostics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.Agents.Codex;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.App.Views;
using ParadoxHelper.Core;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Tests;

namespace ParadoxHelper.App.Tests;

public sealed class ChatSessionViewTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("paradox-chat-tests-").FullName;
    private static string FakeCli => Path.Combine(AppContext.BaseDirectory, "fake-codex.exe");
    private SettingsStore Store => new(root);

    private AgentDirectory CreateAgents()
    {
        return new([new CodexAgentPlugin(arguments =>
        {
            var command = AgentProcess.CreateStartInfo(FakeCli, arguments, root);
            command.Environment["FAKE_CODEX_STATE"] = root;
            return command;
        }, Path.Combine(root, "skills"))]);
    }

    private ChatViewModel CreateChat(AgentDirectory agents, DiagnosticLog log) =>
        new(agents, new SettingsViewModel(Store, agents: agents), root, new("paradox-helper", FakeCli, []),
            Path.Combine(AppContext.BaseDirectory, "skills"), log.Write);

    private void Scenario(bool unavailable = false) => File.WriteAllText(Path.Combine(root, "scenario.json"),
        unavailable ? """{"account":{"type":"chatgpt"},"unavailableServer":true}""" : """{"account":{"type":"chatgpt"}}""");

    [AvaloniaFact]
    public async Task FirstRunRequiresStartAndReportsARealFailedHandshake()
    {
        Scenario(unavailable: true);
        using var log = DiagnosticLog.Open(Path.Combine(root, "logs"));
        await using var agents = CreateAgents();
        await using var chat = CreateChat(agents, log);
        await agents.RefreshCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(15));
        var window = Open(chat);
        try
        {
            Assert.False(Named<Button>(window, "StartButton").IsEffectivelyEnabled);
            Assert.False(Named<TextBox>(window, "ChatInput").IsEffectivelyVisible);
            Assert.False(Named<Button>(window, "StopButton").IsEffectivelyVisible);
            Assert.False(Named<Button>(window, "NewSessionButton").IsEffectivelyVisible);
            Named<ComboBox>(window, "AgentBox").SelectedItem = Assert.Single(chat.OfferedAgents);
            Named<ComboBox>(window, "EffortBox").SelectedItem = chat.EffortOptions.Single(option => option.Value == "medium");
            Assert.Null(Store.Load().SelectedAgentPluginId);
            Assert.Empty(Requests("thread/start"));

            await Click(window, "StartButton");
            var error = Named<SelectableTextBlock>(window, "StartError");
            Assert.True(error.IsEffectivelyVisible);
            Assert.Contains("Session could not start", error.Text);
            Assert.Contains("paradox-helper-app", error.Text);
            using (var logReader = new StreamReader(File.Open(log.CurrentPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                Assert.Contains("Session could not start [Session 1, codex]", logReader.ReadToEnd());
            Assert.Null(Store.Load().SelectedAgentPluginId);

            Scenario();
            await Click(window, "StartButton");
            Assert.False(Named<Button>(window, "StartButton").IsEffectivelyVisible);
            Assert.True(Named<TextBox>(window, "ChatInput").IsEffectivelyVisible);
            Assert.Equal("codex", Store.Load().SelectedAgentPluginId);
            Assert.Equal(new AgentChoice { Effort = "medium" }, Store.Load().Agents["codex"]);
            Assert.Empty(Requests("turn/start"));
            await Send(window, "two messages");
            Assert.Equal("Checking.\n\nDone.", Assert.Single(chat.Lines.OfType<AnswerLine>()).Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task HistoryKeepsTwoRealCodexProcessesAndStopTargetsTheShownSession()
    {
        Scenario();
        Store.Save(new AppSettings { SelectedAgentPluginId = "codex", Agents = new() { ["codex"] = new() { Effort = "medium" } } });
        using var log = DiagnosticLog.Open(Path.Combine(root, "logs"));
        await using var agents = CreateAgents();
        await using var chat = CreateChat(agents, log);
        await agents.RefreshCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(15));
        var window = Open(chat);
        var release = Path.Combine(root, "release-turn");
        try
        {
            Assert.False(Named<Button>(window, "StartButton").IsEffectivelyVisible);
            var first = chat.ActiveSession;
            var firstTurn = Send(window, "gated");
            await WaitUntil(() => File.Exists(Path.Combine(root, "turn-waiting")));
            var dots = Named<TextBlock>(window, "WaitingDots");
            Assert.True(dots.IsEffectivelyVisible);
            var frame = dots.Text;
            await WaitUntil(() => dots.Text != frame);
            Assert.Contains(dots.Text, new[] { ".", "..", "..." });

            await Click(window, "NewSessionButton");
            var second = chat.ActiveSession;
            var secondTurn = Send(window, "hang");
            await WaitUntil(() => second.Lines.OfType<AnswerLine>().Any(line => line.Text == "ready"),
                () => string.Join(" | ", second.Lines.Select(line => line.Text)));
            Assert.True(first.IsBusy);
            Assert.True(second.IsBusy);
            Assert.NotEqual(first.Workspace, second.Workspace);
            Assert.Equal(2, Requests("thread/start").Length);

            File.WriteAllText(release, "");
            await firstTurn.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(first.HasUnread);
            Assert.True(chat.HasUnreadSession);
            Assert.True(second.IsBusy);

            await Click(window, "StopButton");
            await secondTurn.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Contains(second.Lines, line => line.Text == "Turn stopped.");
            Assert.DoesNotContain(first.Lines, line => line.Text == "Turn stopped.");
            var history = Named<ComboBox>(window, "SessionBox");
            Assert.Equal(2, history.ItemCount);
            history.SelectedItem = first;
            window.UpdateLayout();
            Assert.False(first.HasUnread);
            Assert.False(chat.HasUnreadSession);
            Assert.False(dots.IsEffectivelyVisible);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == "NEW" && block.IsEffectivelyVisible);
            await Send(window, "two messages");
            Assert.Equal(2, Requests("thread/start").Length);
            Assert.Equal(["gated", "two messages"], first.Lines.Where(line => line.IsUser).Select(line => line.Text));
        }
        finally
        {
            if (!File.Exists(release)) File.WriteAllText(release, "");
            window.Close();
        }

        await using var restarted = CreateChat(agents, log);
        Assert.Single(restarted.Sessions);
        Assert.Empty(restarted.Lines);
    }

    private JsonElement[] Requests(string method)
    {
        var path = Path.Combine(root, "requests.jsonl");
        return File.Exists(path)
            ? [.. File.ReadLines(path).Select(line => JsonSerializer.Deserialize<JsonElement>(line))
                .Where(request => request.TryGetProperty("method", out var value) && value.GetString() == method)]
            : [];
    }

    private static Window Open(ChatViewModel chat)
    {
        var window = new Window { Width = 950, Height = 650, Content = new ChatView { DataContext = chat } };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static Task Click(Window window, string name)
    {
        var button = Named<Button>(window, name);
        Assert.True(button.IsEffectivelyEnabled);
        return ((IAsyncRelayCommand)button.Command!).ExecuteAsync(null);
    }

    private static Task Send(Window window, string prompt)
    {
        Named<TextBox>(window, "ChatInput").Text = prompt;
        return Click(window, "SendButton");
    }

    private static async Task WaitUntil(Func<bool> condition, Func<string>? state = null)
    {
        var clock = Stopwatch.StartNew();
        while (!condition() && clock.Elapsed < TimeSpan.FromSeconds(30))
            await Task.Delay(20);
        Assert.True(condition(), $"The chat did not reach the expected state. {state?.Invoke()}");
    }

    public void Dispose() => ReleasedDirectory.Delete(root);
}
