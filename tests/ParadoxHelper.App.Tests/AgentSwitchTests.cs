using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.App.Views;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.Tests;

public sealed class AgentSwitchTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("paradox-agent-switch-").FullName;

    private (ChatViewModel Chat, AgentDirectory Directory) Create(params FakeAgent[] agents) =>
        Create(agents, [.. agents.Select(agent => agent.Id + "-model")]);

    private (ChatViewModel Chat, AgentDirectory Directory) Create(FakeAgent[] agents, string?[] models)
    {
        var store = new SettingsStore(root);
        store.Save(new AppSettings
        {
            SelectedAgentPluginId = agents[0].Id,
            Agents = agents.Zip(models).ToDictionary(pair => pair.First.Id, pair => new AgentChoice { Model = pair.Second })
        });
        var directory = new AgentDirectory(agents);
        var settings = new SettingsViewModel(store, agents: directory);
        return (new ChatViewModel(directory, settings, root, new("paradox-helper", "mcp.exe", []), "skills"), directory);
    }

    [AvaloniaFact]
    public async Task PendingSendKeepsTheAgentAndChoiceItWasSentWith()
    {
        var first = new FakeAgent("a");
        var second = new FakeAgent("b");
        second.Check.TrySetResult();
        var (chat, directory) = Create(first, second);
        await using var chatCleanup = chat;
        await using var directoryCleanup = directory;
        var refresh = directory.RefreshCommand.ExecuteAsync(null);

        var turn = chat.PostAsync("hello");
        await directory.Entries[1].Checked.WaitAsync(TimeSpan.FromSeconds(5));
        chat.SelectedAgent = second;
        first.Check.SetResult();
        await turn.WaitAsync(TimeSpan.FromSeconds(5));
        await refresh;

        Assert.Equal("a-model", Assert.Single(first.Sessions).Options.Model);
        Assert.Equal(["hello"], first.Sessions[0].Messages);
        Assert.Empty(second.Sessions);
        Assert.DoesNotContain(chat.Lines, line => line.Role == ChatRole.Error);
    }

    [AvaloniaFact]
    public async Task AnotherAgentTakesOverOnlyWithANewSession()
    {
        var first = new FakeAgent("a");
        var second = new FakeAgent("b");
        first.Check.TrySetResult();
        second.Check.TrySetResult();
        var (chat, directory) = Create(first, second);
        await using var chatCleanup = chat;
        await using var directoryCleanup = directory;
        await directory.RefreshCommand.ExecuteAsync(null);

        await chat.PostAsync("one");
        chat.SelectedAgent = second;
        Assert.Contains("This session: a", chat.SessionText);
        Assert.Contains("apply from the next session", chat.SessionText);
        await chat.PostAsync("two");
        Assert.Equal(["one", "two"], Assert.Single(first.Sessions).Messages);
        Assert.False(first.Sessions[0].Disposed);
        Assert.Empty(second.Sessions);

        await chat.NewSessionCommand.ExecuteAsync(null);
        await chat.PostAsync("three");
        Assert.False(first.Sessions[0].Disposed);
        chat.ActiveSession = chat.Sessions[0];
        await chat.PostAsync("four");
        Assert.Equal(["one", "two", "four"], first.Sessions[0].Messages);
        Assert.Equal("b-model", Assert.Single(second.Sessions).Options.Model);
    }

    [AvaloniaTheory]
    [InlineData("a-model", null)]
    [InlineData(null, null)]
    [InlineData(null, "b-model")]
    [InlineData("a-model", "b-model")]
    public async Task PickersShowTheChoiceOfTheAgentPickedInTheList(string? firstModel, string? secondModel)
    {
        var first = new FakeAgent("a") { ModelCount = 9 };
        var second = new FakeAgent("b") { ModelCount = 3 };
        first.Check.TrySetResult();
        second.Check.TrySetResult();
        var (chat, directory) = Create([first, second], [firstModel, secondModel]);
        await using var chatCleanup = chat;
        await using var directoryCleanup = directory;
        await directory.RefreshCommand.ExecuteAsync(null);
        var window = new Window { Content = new ChatView { DataContext = chat } };
        window.Show();
        window.UpdateLayout();
        T Named<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        foreach (var (agent, model) in new[] { (second, secondModel), (first, firstModel), (second, secondModel) })
        {
            Named<ComboBox>("AgentBox").SelectedItem = chat.OfferedAgents.Single(entry => entry.Plugin == agent);
            window.UpdateLayout();
            Assert.Equal(model, Assert.IsType<AgentOption>(Named<ComboBox>("ModelBox").SelectedItem).Value);
            Assert.Null(Assert.IsType<AgentOption>(Named<ComboBox>("EffortBox").SelectedItem).Value);
        }
        window.Close();
        var saved = new SettingsStore(root).Load().Agents;
        Assert.Equal((firstModel, secondModel), (saved["a"].Model, saved["b"].Model));
    }

    public void Dispose() => System.IO.Directory.Delete(root, true);

    private sealed class FakeAgent(string id) : IAgentPlugin, IAgentModelProvider, IConnectionCheck
    {
        public TaskCompletionSource Check { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int ModelCount { get; init; } = 1;
        public List<FakeSession> Sessions { get; } = [];
        public string Id => id;
        public string DisplayName => id;
        public string Name => "Check";
        public IReadOnlyList<IConnectionCheck> ConnectionChecks => [this];

        public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
        {
            await Check.Task.WaitAsync(cancellationToken);
            return new(CheckStatus.Ok, "");
        }

        public Task<AgentModelCatalog> ListModelsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new AgentModelCatalog(new("default", "Default", []),
                [.. Enumerable.Range(2, ModelCount - 1).Select(number => new AgentModel($"{id}-{number}", $"{id} {number}", ["low"])), new(id + "-model", id, ["low"])]));

        public Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken)
        {
            var session = new FakeSession(options);
            Sessions.Add(session);
            return Task.FromResult<IAgentSession>(session);
        }
    }

    private sealed class FakeSession(AgentSessionOptions options) : IAgentSession
    {
        public AgentSessionOptions Options => options;
        public List<string> Messages { get; } = [];
        public bool Disposed { get; private set; }

        public async IAsyncEnumerable<AgentEvent> SendAsync(string message, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Messages.Add(message);
            await Task.Yield();
            yield return new AgentTurnCompletedEvent();
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
