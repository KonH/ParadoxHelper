using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.Tests;

public sealed class AgentSwitchTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("paradox-agent-switch-").FullName;

    private (ChatViewModel Chat, AgentDirectory Directory) Create(params FakeAgent[] agents)
    {
        var store = new SettingsStore(root);
        store.Save(new AppSettings
        {
            SelectedAgentPluginId = agents[0].Id,
            Agents = agents.ToDictionary(agent => agent.Id, agent => new AgentChoice { Model = agent.Id + "-model" })
        });
        var directory = new AgentDirectory(agents);
        var settings = new SettingsViewModel(store, agents: directory);
        return (new ChatViewModel(directory, settings, root, "mcp.exe", "skills"), directory);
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
        Assert.True(first.Sessions[0].Disposed);
        Assert.Equal("b-model", Assert.Single(second.Sessions).Options.Model);
    }

    public void Dispose() => System.IO.Directory.Delete(root, true);

    private sealed class FakeAgent(string id) : IAgentPlugin, IAgentModelProvider, IConnectionCheck
    {
        public TaskCompletionSource Check { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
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
            Task.FromResult(new AgentModelCatalog(new("default", "Default", []), [new(id + "-model", id, [])]));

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
