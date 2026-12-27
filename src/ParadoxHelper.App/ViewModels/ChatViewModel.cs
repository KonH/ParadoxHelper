using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.App.ViewModels;

public partial class ChatLine(string role, string text) : ObservableObject
{
    public string Role { get; } = role;
    public bool IsTool => Role == "Tool";
    [ObservableProperty] private string text = text;
}

public partial class ChatViewModel : ObservableObject, IAsyncDisposable
{
    private readonly string dataDirectory;
    private readonly string mcpPath;
    private readonly string skillsDirectory;
    private readonly SettingsViewModel settings;
    private readonly CancellationTokenSource lifetime = new();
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
        if (agents.Count == 0) Lines.Add(new("System", "No agent plugins are available. See Diagnostics."));
    }

    partial void OnSelectedAgentChanged(IAgentPlugin? value) => settings.SelectAgent(value?.Id);
    partial void OnIsBusyChanged(bool value)
    {
        SendCommand.NotifyCanExecuteChanged();
        NewSessionCommand.NotifyCanExecuteChanged();
    }
    private bool CanAct() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task SendAsync() => PostAsync(Input);

    public async Task PostAsync(string prompt)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy)
        {
            Lines.Add(new("Error", "The agent is already answering. Wait for the turn to finish."));
            return;
        }
        if (string.IsNullOrWhiteSpace(prompt)) return;
        Lines.Add(new("You", prompt));
        Input = "";
        IsBusy = true;
        turnCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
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
                session = await agent.StartSessionAsync(new(workspace, [new("paradox-helper", mcpPath, [])], skillsDirectory), lifetime.Token);
                sessionAgentId = agent.Id;
            }
            ChatLine? assistant = null;
            await foreach (var item in session.SendAsync(prompt, lifetime.Token))
            {
                switch (item)
                {
                    case AgentMessageEvent message:
                        if (assistant is null) { assistant = new("Assistant", ""); Lines.Add(assistant); }
                        assistant.Text += message.Text;
                        break;
                    case AgentToolCallEvent tool:
                        Lines.Add(new("Tool", $"{tool.ToolName}  {tool.InputJson.ReplaceLineEndings(" ")}"));
                        assistant = null;
                        break;
                    case AgentTurnCompletedEvent:
                        assistant = null;
                        break;
                }
            }
        }
        catch (Exception exception) { Lines.Add(new("Error", exception.Message)); }
        finally { IsBusy = false; turnCompleted.TrySetResult(); }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task NewSessionAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        IsBusy = true;
        turnCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try { await CloseSessionAsync(); Lines.Clear(); }
        catch (Exception exception) { Lines.Add(new("Error", exception.Message)); }
        finally { IsBusy = false; turnCompleted.TrySetResult(); }
    }

    private async Task CloseSessionAsync()
    {
        if (session is not null) await session.DisposeAsync();
        session = null;
        sessionAgentId = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await lifetime.CancelAsync();
        if (turnCompleted is not null) await turnCompleted.Task;
        await CloseSessionAsync();
        lifetime.Dispose();
    }
}
