using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.App.Settings;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.App.ViewModels;

public enum ChatRole { System, User, Assistant, Tool, Error }

public partial class ChatLine(ChatRole role, string text) : ObservableObject
{
    public ChatRole Role { get; } = role;
    public bool IsTool => Role == ChatRole.Tool;
    [ObservableProperty] private string text = text;
}

public partial class ChatViewModel : ObservableObject, IAsyncDisposable
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);
    private readonly string dataDirectory;
    private readonly string mcpPath;
    private readonly string skillsDirectory;
    private readonly SettingsViewModel settings;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? turnCancellation;
    private IAgentSession? session;
    private string? sessionAgentId;
    private TaskCompletionSource? turnCompleted;
    private bool disposed;
    public IReadOnlyList<IAgentPlugin> Agents { get; }
    public ObservableCollection<ChatLine> Lines { get; } = [];
    [ObservableProperty] private IAgentPlugin? selectedAgent;
    [ObservableProperty] private string input = "";
    [ObservableProperty] private bool isBusy;

    public ChatViewModel(IReadOnlyList<IAgentPlugin> agents, SettingsViewModel settings, string dataDirectory, string mcpPath, string skillsDirectory)
    {
        Agents = agents;
        this.settings = settings;
        this.dataDirectory = dataDirectory;
        this.mcpPath = mcpPath;
        this.skillsDirectory = skillsDirectory;
        selectedAgent = agents.FirstOrDefault(agent => agent.Id == settings.Current?.SelectedAgentPluginId);
        if (agents.Count == 0) Lines.Add(new(ChatRole.System, "No agent plugins are available. See Diagnostics."));
    }

    partial void OnSelectedAgentChanged(IAgentPlugin? value) => settings.SelectAgent(value?.Id);
    partial void OnIsBusyChanged(bool value)
    {
        SendCommand.NotifyCanExecuteChanged();
        NewSessionCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }
    private bool CanAct() => !IsBusy && !disposed;
    private bool CanStop() => IsBusy && turnCancellation is not null && !disposed;

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task SendAsync()
    {
        var prompt = Input;
        if (!IsBusy && !string.IsNullOrWhiteSpace(prompt)) Input = "";
        return PostAsync(prompt);
    }

    public async Task PostAsync(string prompt)
    {
        Avalonia.Threading.Dispatcher.UIThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy)
        {
            const string message = "The agent is already answering. Wait for the turn to finish.";
            Lines.Add(new(ChatRole.Error, message));
            throw new InvalidOperationException(message);
        }
        if (string.IsNullOrWhiteSpace(prompt)) return;
        Lines.Add(new(ChatRole.User, prompt));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        turnCancellation = cancellation;
        turnCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IsBusy = true;
        try
        {
            var agent = SelectedAgent ?? throw new InvalidOperationException("Choose an agent plugin first.");
            if (sessionAgentId != agent.Id) await CloseSessionAsync();
            if (session is null)
            {
                if (agent.Id is "." or ".." || string.IsNullOrWhiteSpace(agent.Id) || agent.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("Agent plugin id must be a directory name.");
                var workspace = Path.Combine(dataDirectory, "agents", agent.Id, "workspace");
                Directory.CreateDirectory(workspace);
                session = await agent.StartSessionAsync(new(workspace, [new("paradox-helper", mcpPath, [])], skillsDirectory)
                    { ResponseLanguage = AgentLanguage.FromCode(settings.Current?.AgentLanguage).EnglishName }, cancellation.Token);
                sessionAgentId = agent.Id;
            }
            ChatLine? assistant = null;
            await foreach (var item in session.SendAsync(prompt, cancellation.Token))
            {
                switch (item)
                {
                    case AgentMessageEvent message:
                        if (assistant is null) { assistant = new(ChatRole.Assistant, ""); Lines.Add(assistant); }
                        assistant.Text += message.Text;
                        break;
                    case AgentToolCallEvent tool:
                        Lines.Add(new(ChatRole.Tool, $"{tool.ToolName}  {tool.InputJson.ReplaceLineEndings(" ")}"));
                        assistant = null;
                        break;
                    case AgentTurnCompletedEvent:
                        assistant = null;
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Lines.Add(new(ChatRole.System, "Turn stopped."));
        }
        catch (Exception exception) { Lines.Add(new(ChatRole.Error, exception.Message)); }
        finally
        {
            turnCancellation = null;
            IsBusy = false;
            turnCompleted.TrySetResult();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private async Task StopAsync()
    {
        if (turnCancellation is not null) await turnCancellation.CancelAsync();
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task NewSessionAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        IsBusy = true;
        turnCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try { await CloseSessionAsync(); Lines.Clear(); }
        catch (Exception exception) { Lines.Add(new(ChatRole.Error, exception.Message)); }
        finally { IsBusy = false; turnCompleted.TrySetResult(); }
    }

    private async Task CloseSessionAsync()
    {
        var previous = session;
        session = null;
        sessionAgentId = null;
        if (previous is not null) await previous.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        OnIsBusyChanged(IsBusy);
        var cancellation = lifetime.CancelAsync();
        var stopped = Task.WhenAll(cancellation, turnCompleted?.Task ?? Task.CompletedTask);
        try { await WaitForShutdownAsync(stopped, "Agent turn did not stop within 5 seconds."); }
        finally
        {
            try { await WaitForShutdownAsync(CloseSessionAsync(), "Agent session disposal did not finish within 5 seconds."); }
            finally { lifetime.Dispose(); }
        }
    }

    private async Task WaitForShutdownAsync(Task task, string timeoutMessage)
    {
        try { await task.WaitAsync(ShutdownTimeout); }
        catch (TimeoutException)
        {
            Lines.Add(new(ChatRole.Error, timeoutMessage));
            Console.Error.WriteLine(timeoutMessage);
            _ = task.ContinueWith(failed => Console.Error.WriteLine(failed.Exception),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }
    }
}
