using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Media;
using ParadoxHelper.Core;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Ui;

namespace AppPlugin;

public sealed class ShellTestGame : IGamePlugin
{
    public string Id => "shell-game";
    public string DisplayName => "Test game";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => [new WorkspaceCheck(), new ThrowingCheck()];
}

public sealed class ShellTestUi : IGameUi
{
    public string GameId => "shell-game";
    public Control CreateMainView(IGamePlugin game, IGameUiContext context) => new Button
    {
        Content = "Send game prompt",
        Command = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => context.SendToAgentAsync("Game prompt"))
    };
    public Control? CreateOverlayView(IGamePlugin game, IGameUiContext context) => new Border
    {
        Background = new SolidColorBrush(Color.FromArgb(200, 30, 60, 90)),
        Child = new TextBlock { Text = "Shell test overlay", Foreground = Brushes.White }
    };
}

public sealed class ShellTestAgent : IAgentPlugin
{
    public string Id => "shell-agent";
    public string DisplayName => "Test agent";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => [new WorkspaceCheck()];

    public Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        File.WriteAllText(Path.Combine(options.WorkingDirectory, "options.json"), JsonSerializer.Serialize(options));
        File.AppendAllText(Path.Combine(options.WorkingDirectory, "starts.txt"), "start\n");
        return Task.FromResult<IAgentSession>(new FakeModelSession(options.WorkingDirectory));
    }
}

internal sealed class WorkspaceCheck : IConnectionCheck
{
    public string Name => "Temporary directory";
    public Task<CheckResult> RunAsync(CancellationToken cancellationToken) => Task.FromResult(
        new CheckResult(Directory.Exists(Path.GetTempPath()) ? CheckStatus.Ok : CheckStatus.Failed, Path.GetTempPath()));
}

internal sealed class ThrowingCheck : IConnectionCheck
{
    public string Name => "Throwing check";
    public Task<CheckResult> RunAsync(CancellationToken cancellationToken) => throw new IOException("Check failure evidence");
}

internal sealed class FakeModelSession(string workspace) : IAgentSession
{
    public async IAsyncEnumerable<AgentEvent> SendAsync(string message, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return new AgentMessageEvent("Hello ");
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        if (message == "wait") await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        if (message == "fail") throw new IOException("Model failure evidence");
        yield return new AgentMessageEvent("world");
        yield return new AgentToolCallEvent("read_save", "{\n\"readOnly\":true}");
        yield return new AgentMessageEvent("Done");
        yield return new AgentTurnCompletedEvent();
    }

    public ValueTask DisposeAsync()
    {
        File.AppendAllText(Path.Combine(workspace, "disposed.txt"), "disposed\n");
        return ValueTask.CompletedTask;
    }
}
