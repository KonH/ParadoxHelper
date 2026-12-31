using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Media;
using ParadoxHelper.Core;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;
using ParadoxHelper.Ui;

namespace AppPlugin;

public sealed class ShellTestGame : IGamePlugin, IConfigurablePlugin
{
    public IReadOnlyList<PluginSettingDefinition> Settings { get; } = [new("testPath", "Test folder", "Declared by the plugin.")];
    public string Id => "shell-game";
    public string DisplayName => "Test game";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => File.Exists(Path.Combine(Path.GetDirectoryName(typeof(ShellTestGame).Assembly.Location)!, "slow-checks"))
        ? [new SlowCheck()] : [new WorkspaceCheck(), new ThrowingCheck(), new ThreadCheck()];
}

public sealed class ShellTestUi : IGameUi
{
    public string GameId => "shell-game";
    public Control CreateMainView(IGamePlugin game, IGameUiContext context)
    {
        if (File.Exists(Path.Combine(Path.GetDirectoryName(typeof(ShellTestUi).Assembly.Location)!, "throw-view")))
            throw new InvalidOperationException("View failure evidence");
        return new Button
        {
            Content = "Send game prompt",
            Command = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => context.SendToAgentAsync("Game prompt"))
        };
    }
    public Control? CreateOverlayView(IGamePlugin game, IGameUiContext context) => new Border
    {
        Background = new SolidColorBrush(Color.FromArgb(200, 30, 60, 90)),
        Child = new TextBlock { Text = "Shell test overlay", Foreground = Brushes.White }
    };
}

public sealed class ShellTestAgent : IAgentPlugin, IExternalAgentInstaller, IAgentModelProvider
{
    public static void ReleaseHungTurns() => FakeModelSession.ReleaseHungTurns();
    public static bool HasHungTurn() => FakeModelSession.HasHungTurn;
    public string Id => "shell-agent";
    public string DisplayName => "Test agent";
    public IReadOnlyList<IConnectionCheck> ConnectionChecks => [new WorkspaceCheck(), new AgentCheck()];

    public Task<AgentModelCatalog> ListModelsAsync(CancellationToken cancellationToken) =>
        File.Exists(Marker("catalog-fails"))
            ? throw new IOException("Catalog failure evidence")
            : Task.FromResult(new AgentModelCatalog(new("default", "Test Default", ["low", "high"]),
                [new("big", "Big", ["low", "high", "max"]), new("small", "Small", [])]));

    internal static string Marker(string name) =>
        Path.Combine(Path.GetDirectoryName(typeof(ShellTestAgent).Assembly.Location)!, name);

    public Task InstallAsync(McpServerSpec mcpServer, string skillsDirectory, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(skillsDirectory)) throw new DirectoryNotFoundException("Install failure evidence");
        File.WriteAllLines(Path.Combine(skillsDirectory, "installed.txt"), [mcpServer.Command, .. mcpServer.Arguments]);
        return Task.CompletedTask;
    }

    public Task<IAgentSession> StartSessionAsync(AgentSessionOptions options, CancellationToken cancellationToken)
    {
        File.WriteAllText(Path.Combine(options.WorkingDirectory, "options.json"), JsonSerializer.Serialize(options));
        File.AppendAllText(Path.Combine(Path.GetDirectoryName(options.WorkingDirectory)!, "starts.txt"), "start\n");
        return Task.FromResult<IAgentSession>(new FakeModelSession(options.WorkingDirectory));
    }
}

/// <summary>Stays pending while <c>agent-checking</c> exists and fails while <c>agent-unavailable</c> exists.</summary>
internal sealed class AgentCheck : IConnectionCheck
{
    public string Name => "Login";
    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        while (File.Exists(ShellTestAgent.Marker("agent-checking"))) await Task.Delay(20, cancellationToken);
        return File.Exists(ShellTestAgent.Marker("agent-unavailable"))
            ? new(CheckStatus.Failed, "Not logged in evidence.")
            : new(CheckStatus.Ok, "Logged in.");
    }
}

internal sealed class ThreadCheck : IConnectionCheck
{
    public string Name => "Background thread";
    public Task<CheckResult> RunAsync(CancellationToken cancellationToken) => Task.FromResult(new CheckResult(
        Avalonia.Threading.Dispatcher.UIThread.CheckAccess() ? CheckStatus.Failed : CheckStatus.Ok, "Thread check evidence"));
}

internal sealed class SlowCheck : IConnectionCheck
{
    public string Name => "Slow synchronous check";
    public Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        Thread.Sleep(11000);
        return Task.FromResult(new CheckResult(CheckStatus.Ok, "Late result must not replace timeout"));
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
    private static readonly System.Collections.Concurrent.ConcurrentBag<TaskCompletionSource> hungTurns = [];

    public static bool HasHungTurn => !hungTurns.IsEmpty;

    public static void ReleaseHungTurns()
    {
        while (hungTurns.TryTake(out var completion)) completion.TrySetResult();
    }
    public async IAsyncEnumerable<AgentEvent> SendAsync(string message, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        File.AppendAllText(Path.Combine(workspace, "messages.txt"), message + "\n");
        yield return new AgentMessageEvent("Hello ");
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        if (message == "wait") await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        if (message == "hang")
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            hungTurns.Add(completion);
            await completion.Task;
        }
        if (message == "fail") throw new IOException("Model failure evidence");
        yield return new AgentMessageEvent("world");
        yield return new AgentToolCallEvent("read_save", "{\n\"readOnly\":true}");
        yield return new AgentMessageEvent("Done");
        yield return new AgentTurnCompletedEvent();
    }

    public ValueTask DisposeAsync()
    {
        File.AppendAllText(Path.Combine(Path.GetDirectoryName(workspace)!, "disposed.txt"), "disposed\n");
        return ValueTask.CompletedTask;
    }
}
