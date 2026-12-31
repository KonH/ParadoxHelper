using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.App.Views;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.Tests;
internal sealed class ChatHost : IAsyncDisposable
{
    private readonly FakeAgent agent = new();
    private readonly AgentDirectory directory;

    private ChatHost(string root)
    {
        var store = new SettingsStore(root);
        store.Save(new AppSettings { SelectedAgentPluginId = agent.Id });
        directory = new AgentDirectory([agent]);
        Model = new(directory, new SettingsViewModel(store, agents: directory), root, new("paradox-helper", "mcp.exe", []), "skills");
        Window = new() { Width = 800, Height = 2000, Content = new ChatView { DataContext = Model } };
    }

    public ChatViewModel Model { get; }
    public Window Window { get; }
    public IEnumerable<AnswerView> Answers => Window.GetVisualDescendants().OfType<AnswerView>();

    public static async Task<ChatHost> StartAsync(string root)
    {
        var host = new ChatHost(root);
        await host.directory.RefreshCommand.ExecuteAsync(null);
        host.Window.Show();
        return host;
    }

    public Task Send() => Model.PostAsync("hello");

    public async Task AnswerAsync(params string[] pieces)
    {
        var turn = Send();
        foreach (var piece in pieces) await DeltaAsync(piece);
        await EndTurnAsync(turn);
    }

    public async Task DeltaAsync(string text)
    {
        var expected = AnswerLength() + text.Length;
        await EmitAsync(new AgentMessageEvent(text));
        // A busy machine takes longer than the pause above to receive the text, to create its view and to render it.
        await WaitAsync(() => AnswerLength() == expected && (!Window.GetVisualDescendants().OfType<ChatView>().Any() ||
            Answers.LastOrDefault() is { } answer && answer.Text == Model.Lines.OfType<AnswerLine>().Last().Text &&
            answer.Markdown == answer.Text));
    }

    public async Task ToolAsync(string name, string input)
    {
        var expected = ToolCount() + 1;
        await EmitAsync(new AgentToolCallEvent(name, input));
        await WaitAsync(() => ToolCount() == expected);
    }

    private int AnswerLength() => Model.Lines.OfType<AnswerLine>().Sum(line => line.Text.Length);

    private int ToolCount() => Model.Lines.Count(line => line.IsTool);

    private async Task WaitAsync(Func<bool> condition)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            Window.UpdateLayout();
            if (condition()) return;
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "The chat did not show the agent event.");
            await Task.Delay(10);
        }
    }

    public void Fail(string message) => agent.Events.Writer.TryWrite(new InvalidOperationException(message));

    public async Task EndTurnAsync(Task turn)
    {
        agent.Events.Writer.TryWrite(new AgentTurnCompletedEvent());
        await turn.WaitAsync(TimeSpan.FromSeconds(30));
        Window.UpdateLayout();
    }

    private async Task EmitAsync(AgentEvent item)
    {
        agent.Events.Writer.TryWrite(item);
        // Longer than the viewer's update interval.
        await Task.Delay(50);
        Window.UpdateLayout();
    }

    public async ValueTask DisposeAsync()
    {
        Window.Close();
        await Model.DisposeAsync();
        await directory.DisposeAsync();
    }
}

internal sealed class FakeAgent : IAgentPlugin, IAgentSession, IConnectionCheck
{
    public Channel<object> Events { get; } = Channel.CreateUnbounded<object>();
    public string Id => "fake";
    public string DisplayName => "Fake";
    public string Name => "Check";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => [this];

    public Task<CheckResult> RunAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new CheckResult(CheckStatus.Ok, ""));

    public Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken) =>
        Task.FromResult<IAgentSession>(this);

    public async IAsyncEnumerable<AgentEvent> SendAsync(string message, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var item in Events.Reader.ReadAllAsync(cancellationToken))
        {
            if (item is Exception failure) throw failure;
            var next = (AgentEvent)item;
            yield return next;
            if (next is AgentTurnCompletedEvent) yield break;
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
