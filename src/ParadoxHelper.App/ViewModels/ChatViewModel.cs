using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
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
    public bool IsUser => Role == ChatRole.User;
    public bool IsError => Role == ChatRole.Error;
    [ObservableProperty] private bool startsUnread;
    [ObservableProperty] private string text = text;
}

/// <summary>An agent answer: Markdown that grows until <see cref="IsComplete"/>.</summary>
public sealed partial class AnswerLine() : ChatLine(ChatRole.Assistant, "")
{
    [ObservableProperty] private bool isComplete;
}

/// <summary>A model or effort in the chat pickers; a null value is the agent's own default.</summary>
public sealed record AgentOption(string? Value, string Label);

public partial class ChatViewModel : ObservableObject, IAsyncDisposable
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);
    private readonly string dataDirectory;
    private readonly string mcpPath;
    private readonly string skillsDirectory;
    private readonly SettingsViewModel settings;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Action<string> log;
    private readonly ObservableCollection<ChatSession> sessions = [];
    private bool disposed;
    private bool replacingOptions;
    private bool transcriptVisible = true;
    private readonly AgentDirectory directory;
    private ChatSession activeSession;
    [ObservableProperty] private IAgentPlugin? selectedAgent;
    [ObservableProperty] private string input = "";
    [ObservableProperty] private string? startError;

    public ChatViewModel(AgentDirectory directory, SettingsViewModel settings, string dataDirectory, string mcpPath,
        string skillsDirectory, Action<string>? log = null)
    {
        this.directory = directory;
        this.settings = settings;
        this.dataDirectory = dataDirectory;
        this.mcpPath = mcpPath;
        this.skillsDirectory = skillsDirectory;
        this.log = log ?? Console.Error.WriteLine;
        Sessions = new(sessions);
        activeSession = AddSession();
        NeedsSetup = settings.Current?.SelectedAgentPluginId is null;
        selectedAgent = directory.Find(settings.Current?.SelectedAgentPluginId)?.Plugin;
        directory.Changed += RefreshPickers;
        settings.Saved += RefreshPickers;
        RefreshPickers();
    }

    public ReadOnlyObservableCollection<ChatSession> Sessions { get; }
    public ChatSession ActiveSession
    {
        get => activeSession;
        set
        {
            if (value is null || value == activeSession || !sessions.Contains(value)) return;
            activeSession.ClearReadMarker();
            activeSession = value;
            if (transcriptVisible) activeSession.MarkRead();
            OnPropertyChanged(nameof(ActiveSession));
            OnPropertyChanged(nameof(Lines));
            OnPropertyChanged(nameof(SessionText));
            RefreshCommands();
        }
    }

    public ObservableCollection<ChatLine> Lines => ActiveSession.Lines;
    public bool IsBusy => ActiveSession.IsBusy;
    public bool HasBusySession => sessions.Any(session => session.IsBusy);
    public bool HasUnreadSession => sessions.Any(session => session.HasUnread);
    public bool NeedsSetup { get; private set; }
    public bool CanEditPickers => !NeedsSetup || !HasBusySession;

    public void SetTranscriptVisible(bool visible)
    {
        transcriptVisible = visible;
        if (!visible)
        {
            ActiveSession.ClearReadMarker();
            return;
        }
        if (!ActiveSession.HasUnread) return;
        ActiveSession.MarkRead();
        OnPropertyChanged(nameof(Lines));
    }

    private ChatSession AddSession()
    {
        var session = new ChatSession(sessions.Count + 1);
        session.PropertyChanged += OnSessionChanged;
        sessions.Add(session);
        return session;
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ChatSession.HasUnread))
            OnPropertyChanged(nameof(HasUnreadSession));
        if (args.PropertyName == nameof(ChatSession.IsBusy))
        {
            OnPropertyChanged(nameof(HasBusySession));
            if (sender == ActiveSession || NeedsSetup) RefreshCommands();
        }
    }

    // The lists keep their instances while unchanged: a ComboBox resets when its ItemsSource is replaced, even by its own pick.
    public IReadOnlyList<AgentEntry> OfferedAgents { get; private set; } = [];
    public IReadOnlyList<AgentOption> ModelOptions { get; private set; } = [];
    public IReadOnlyList<AgentOption> EffortOptions { get; private set; } = [];

    /// <summary>The picker entry of the selected agent. Null writes come from the control losing its item and are ignored.</summary>
    public AgentEntry? PickedAgent
    {
        get => OfferedAgents.FirstOrDefault(entry => entry.Plugin == SelectedAgent);
        set { if (value is not null) SelectedAgent = value.Plugin; }
    }

    private AgentEntry? SelectedEntry => directory.Find(SelectedAgent?.Id);
    private AgentChoice Choice => SelectedAgent is { } agent && settings.Current?.Agents.GetValueOrDefault(agent.Id) is { } saved
        ? saved : new();

    public bool HasModelChoice => SelectedEntry?.Plugin is IAgentModelProvider && SelectedEntry.Availability == AgentAvailability.Available;

    private List<AgentOption> BuildModelOptions()
    {
        var catalog = SelectedEntry?.Catalog;
        List<AgentOption> options = [new(null, catalog is null ? "Default model" : $"Default ({catalog.Default.DisplayName})")];
        if (catalog is not null) options.AddRange(catalog.Models.Select(model => new AgentOption(model.Id, model.DisplayName)));
        if (Choice.Model is { } saved && options.All(option => option.Value != saved))
        options.Add(new(saved, catalog is null ? saved : $"{saved} (not offered)"));
        return options;
    }

    private List<AgentOption> BuildEffortOptions()
    {
        var efforts = EffortsOf(Choice.Model);
        List<AgentOption> options = [new(null, "Default effort"), ..(efforts ?? []).Select(effort => new AgentOption(effort, effort))];
        if (Choice.Effort is { } saved && options.All(option => option.Value != saved))
        options.Add(new(saved, efforts is null ? saved : $"{saved} (not offered)"));
        return options;
    }

    public AgentOption? PickedModel
    {
        get => replacingOptions ? null : ModelOptions.FirstOrDefault(option => option.Value == Choice.Model);
        set
        {
            if (replacingOptions || value is null || value.Value == Choice.Model || SelectedAgent is not { } agent) return;
            // A new model keeps the effort only if it supports it.
            var efforts = EffortsOf(value.Value);
            settings.SelectModel(agent.Id, value.Value, effort => efforts?.Contains(effort) != false);
        }
    }

    public AgentOption? PickedEffort
    {
        get => replacingOptions ? null : EffortOptions.FirstOrDefault(option => option.Value == Choice.Effort);
        set
        {
            if (replacingOptions || value is null || value.Value == Choice.Effort || SelectedAgent is not { } agent) return;
            settings.SelectEffort(agent.Id, value.Value);
        }
    }

    /// <summary>Efforts of a model, or null while they are unknown.</summary>
    private IReadOnlyList<string>? EffortsOf(string? model)
    {
        if (SelectedEntry?.Catalog is not { } catalog) return null;
        return model is null ? catalog.Default.Efforts : catalog.Models.FirstOrDefault(item => item.Id == model)?.Efforts;
    }

    /// <summary>Why the chat cannot use the selected or any agent, or what is wrong with the saved choice.</summary>
    public string? AgentNotice
    {
        get
        {
            var entries = directory.Entries;
            if (entries.Count == 0) return "No agent plugins are available. See Diagnostics.";
            if (entries.All(entry => entry.Availability == AgentAvailability.Unavailable))
                return "No agent is available. " + string.Join(" ", entries.Select(entry => $"{entry.DisplayName}: {entry.Reason}")) +
                    " See Settings > Agents or Diagnostics, then check again.";
            var savedId = SelectedAgent?.Id ?? settings.Current?.SelectedAgentPluginId;
            if (savedId is not null && directory.Find(savedId) is null)
                return $"The saved agent '{savedId}' is not installed. Pick another one.";
            if (SelectedEntry is not { } selected)
                return entries.Any(entry => entry.Availability == AgentAvailability.Checking) ? "Checking agents…" : null;
            return selected.Availability switch
            {
                AgentAvailability.Checking => $"Checking {selected.DisplayName}…",
                AgentAvailability.Unavailable => Unavailable(selected),
                _ => selected.CatalogError ?? ChoiceProblem(selected, Choice)
            };
        }
    }

    private static string Unavailable(AgentEntry entry) =>
        $"{entry.DisplayName} is unavailable: {entry.Reason} It stays selected; pick another agent or see Settings > Agents.";

    private static string? ChoiceProblem(AgentEntry entry, AgentChoice choice)
    {
        if (entry.Catalog is not { } catalog) return null;
        var model = choice.Model is null ? catalog.Default : catalog.Models.FirstOrDefault(item => item.Id == choice.Model);
        if (model is null)
            return $"Saved model '{choice.Model}' is not offered by {entry.DisplayName}. Pick another model or the default.";
        return choice.Effort is not null && !model.Efforts.Contains(choice.Effort)
            ? $"Saved effort '{choice.Effort}' is not offered for {model.DisplayName}. Pick another effort or the default."
            : null;
    }

    /// <summary>What the running chat session uses, and whether the current choice differs.</summary>
    public string SessionText
    {
        get
        {
            if (ActiveSession.Setup is not { } running) return "No session yet: the next message starts one.";
            var text = $"This session: {running.Description}.";
            return running.Matches(SelectedAgent?.Id, Choice, settings.Current?.AgentLanguage)
                ? text : text + " Your changes apply from the next session (New session).";
        }
    }

    private void RefreshPickers()
    {
        // Lists go first, so each pick is looked up in its current list.
        List<AgentEntry> offered = [..directory.Entries.Where(entry => entry.Availability == AgentAvailability.Available)];
        if (!offered.SequenceEqual(OfferedAgents)) { OfferedAgents = offered; OnPropertyChanged(nameof(OfferedAgents)); }
        var models = BuildModelOptions();
        if (!models.SequenceEqual(ModelOptions))
            ReplaceOptions(() => ModelOptions = models, nameof(ModelOptions), nameof(PickedModel));
        var efforts = BuildEffortOptions();
        if (!efforts.SequenceEqual(EffortOptions))
            ReplaceOptions(() => EffortOptions = efforts, nameof(EffortOptions), nameof(PickedEffort));
        foreach (var name in new[] { nameof(PickedAgent), nameof(HasModelChoice), nameof(PickedModel), nameof(PickedEffort),
                     nameof(AgentNotice), nameof(SessionText), nameof(NeedsSetup) })
            OnPropertyChanged(name);
        RefreshCommands();
    }

    /// <summary>
    /// Empties the pick while its list changes. Otherwise the binding re-reads the new pick during the swap, takes it for shown
    /// and leaves the ComboBox empty.
    /// </summary>
    private void ReplaceOptions(Action replace, string options, string pick)
    {
        replacingOptions = true;
        try
        {
            OnPropertyChanged(pick);
            replace();
            OnPropertyChanged(options);
        }
        finally { replacingOptions = false; }
    }

    public System.Windows.Input.ICommand CheckAgentsCommand => directory.RefreshCommand;

    partial void OnSelectedAgentChanged(IAgentPlugin? value)
    {
        if (!NeedsSetup) settings.SelectAgent(value?.Id);
        RefreshPickers();
    }

    private void RefreshCommands()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanEditPickers));
        StartCommand.NotifyCanExecuteChanged();
        SendCommand.NotifyCanExecuteChanged();
        NewSessionCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }

    private bool CanStart() => NeedsSetup && !HasBusySession && !disposed && settings.CanEdit &&
        SelectedEntry?.Availability == AgentAvailability.Available;
    private bool CanSend() => !NeedsSetup && !IsBusy && !disposed;
    private bool CanNewSession() => !NeedsSetup && !disposed;
    private bool CanStop() => ActiveSession.TurnCancellation is not null && !disposed;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        await RunTurnAsync(ActiveSession, null, setup: true);
        if (NeedsSetup || disposed) return;
        await Task.WhenAll(sessions.Where(chat => chat.PendingPrompt is not null).Select(chat =>
        {
            var prompt = chat.PendingPrompt;
            chat.PendingPrompt = null;
            return RunTurnAsync(chat, prompt);
        }));
    }

    [RelayCommand(CanExecute = nameof(CanSend), AllowConcurrentExecutions = true)]
    private Task SendAsync()
    {
        var prompt = Input;
        if (!string.IsNullOrWhiteSpace(prompt)) Input = "";
        return PostAsync(prompt);
    }

    public Task PostAsync(string prompt, bool deferUntilSetup = false)
    {
        Dispatcher.UIThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(disposed, this);
        if (string.IsNullOrWhiteSpace(prompt)) return Task.CompletedTask;
        if (NeedsSetup)
        {
            if (deferUntilSetup)
            {
                ActiveSession.PendingPrompt = prompt;
                return Task.CompletedTask;
            }
            throw new InvalidOperationException("Choose an agent and select Start first.");
        }
        if (IsBusy)
        {
            const string message = "The agent is already answering. Wait for the turn to finish.";
            Lines.Add(new(ChatRole.Error, message));
            throw new InvalidOperationException(message);
        }
        return RunTurnAsync(ActiveSession, prompt);
    }

    private async Task RunTurnAsync(ChatSession chat, string? prompt, bool setup = false)
    {
        var agent = SelectedAgent;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        chat.TurnCancellation = cancellation;
        chat.TurnCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        chat.IsBusy = true;

        if (setup) StartError = null;
        if (prompt is not null)
        {
            chat.ClearReadMarker();
            chat.Lines.Add(new(ChatRole.User, prompt));
        }
        AnswerLine? answer = null;
        void EndAnswer()
        {
            if (answer is not null) answer.IsComplete = true;
            answer = null;
        }
        try
        {
            if (chat.Connection is null)
            {
                using var startup = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
                startup.CancelAfter(TimeSpan.FromMinutes(1));
                try
                {
                    chat.Connection = await StartSessionAsync(chat, agent, startup.Token);
                    if (startup.IsCancellationRequested)
                    {
                        await chat.CloseAsync();
                        startup.Token.ThrowIfCancellationRequested();
                    }
                }
                catch (OperationCanceledException exception) when (!cancellation.IsCancellationRequested && startup.IsCancellationRequested)
                {
                    throw new TimeoutException("The agent did not start within one minute.", exception);
                }
            }
            if (setup)
            {
                settings.SelectAgent(agent!.Id);
                if (settings.Current?.SelectedAgentPluginId != agent.Id)
                {
                    await chat.CloseAsync();
                    throw new InvalidOperationException(settings.Error);
                }
                NeedsSetup = false;
                RefreshPickers();
            }
            if (prompt is null) return;
            await foreach (var item in chat.Connection.SendAsync(prompt, cancellation.Token))
            {
                switch (item)
                {
                    case AgentMessageEvent message:
                        if (answer is null) chat.Lines.Add(answer = new());
                        answer.Text += message.Text;
                        MarkUnread(chat, answer);
                        break;
                    case AgentToolCallEvent tool:
                        EndAnswer();
                        var line = new ChatLine(ChatRole.Tool, FormatToolCall(tool));
                        chat.Lines.Add(line);
                        MarkUnread(chat, line);
                        break;
                    case AgentTurnCompletedEvent:
                        EndAnswer();
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            chat.Lines.Add(new(ChatRole.System, "Turn stopped."));
        }
        catch (Exception exception)
        {
            var stage = chat.Connection is null || NeedsSetup ? "Session could not start" : "Agent turn failed";
            log($"{stage} [{chat.Title}, {chat.Setup?.AgentId ?? agent?.Id}]: {exception}");
            if (setup && NeedsSetup) StartError = $"{stage}: {exception.Message}";
            else
            {
                var line = new ChatLine(ChatRole.Error, chat.Connection is null ? $"{stage}: {exception.Message}" : exception.Message);
                chat.Lines.Add(line);
                MarkUnread(chat, line);
            }
        }
        finally
        {
            EndAnswer();
            chat.TurnCancellation = null;
            chat.IsBusy = false;
            chat.TurnCompleted.TrySetResult();
        }
    }

    private void MarkUnread(ChatSession chat, ChatLine line)
    {
        if (!disposed && (!transcriptVisible || chat != ActiveSession)) chat.MarkUnread(line);
    }

    private static string FormatToolCall(AgentToolCallEvent tool)
    {
        var args = tool.InputJson.Trim();
        return args.Length == 0 ||
            (args.StartsWith('{') && args.EndsWith('}') && string.IsNullOrWhiteSpace(args[1..^1]))
            ? tool.ToolName : $"{tool.ToolName}  {args.ReplaceLineEndings(" ")}";
    }

    private async Task<IAgentSession> StartSessionAsync(ChatSession chat, IAgentPlugin? selected, CancellationToken cancellationToken)
    {
        var agent = selected ?? throw new InvalidOperationException(
            directory.Entries.Count > 0 && directory.Entries.All(entry => entry.Availability == AgentAvailability.Unavailable)
                ? AgentNotice : "Choose an agent plugin first.");
        if (agent.Id is "." or ".." || string.IsNullOrWhiteSpace(agent.Id) || agent.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException("Agent plugin id must be a directory name.");
        // Without the settings the session would silently run with the default language, model and effort.
        var saved = settings.Current ?? throw new InvalidOperationException(settings.Error);
        // Read the whole choice before waiting: the pickers may change meanwhile.
        var choice = Choice;
        var languageCode = saved.AgentLanguage;
        var language = AgentLanguage.FromCode(languageCode);
        var entry = directory.Find(agent.Id) ?? throw new InvalidOperationException($"{agent.DisplayName} is not installed.");
        await entry.Checked.WaitAsync(cancellationToken);
        if (entry.Availability != AgentAvailability.Available) throw new InvalidOperationException(Unavailable(entry));
        if (choice.Model is not null || choice.Effort is not null)
        {
            await entry.Loaded.WaitAsync(cancellationToken);
            if (entry.Catalog is null)
                throw new InvalidOperationException($"Cannot verify the saved model and effort. " +
                    (entry.CatalogError ?? $"{entry.DisplayName} offers no model choice.") + " Pick the defaults or check again.");
            if (ChoiceProblem(entry, choice) is { } problem) throw new InvalidOperationException(problem);
        }
        var workspace = Path.Combine(dataDirectory, "agents", agent.Id, "workspaces", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        chat.Workspace = workspace;
        IAgentSession started;
        try
        {
            started = await agent.StartSessionAsync(new(workspace, [new("paradox-helper", mcpPath, [])], skillsDirectory)
                { ResponseLanguage = language.EnglishName, Model = choice.Model, Effort = choice.Effort }, cancellationToken);
        }
        catch
        {
            await chat.CloseAsync();
            throw;
        }
        var model = choice.Model is null ? "default model" : ModelName(entry, choice.Model);
        chat.Setup = new(agent.Id, choice, languageCode,
            $"{agent.DisplayName} · {model} · {(choice.Effort is null ? "default effort" : "effort " + choice.Effort)} · " +
            $"{(languageCode is null ? "language: auto" : language.DisplayName)}");
        if (chat == ActiveSession) OnPropertyChanged(nameof(SessionText));
        return started;
    }

    [RelayCommand(CanExecute = nameof(CanStop), AllowConcurrentExecutions = true)]
    private async Task StopAsync()
    {
        if (ActiveSession.TurnCancellation is { } cancellation) await cancellation.CancelAsync();
    }

    [RelayCommand(CanExecute = nameof(CanNewSession))]
    private Task NewSessionAsync()
    {
        SelectNewSession();
        return Task.CompletedTask;
    }

    internal void SelectNewSession()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (ActiveSession.IsBusy || ActiveSession.Connection is not null || Lines.Count > 0 || ActiveSession.PendingPrompt is not null)
            ActiveSession = AddSession();
    }

    private static string ModelName(AgentEntry entry, string id) =>
        entry.Catalog?.Models.FirstOrDefault(model => model.Id == id)?.DisplayName ?? id;

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        directory.Changed -= RefreshPickers;
        settings.Saved -= RefreshPickers;
        RefreshCommands();
        var cancellation = lifetime.CancelAsync();
        var stopped = Task.WhenAll(sessions.Select(chat => chat.TurnCompleted?.Task ?? Task.CompletedTask).Append(cancellation));
        try { await WaitForShutdownAsync(stopped, "Agent turn did not stop within 5 seconds."); }
        finally
        {
            try
            {
                await WaitForShutdownAsync(Task.WhenAll(sessions
                    .Where(chat => chat.Connection is not null || chat.TurnCompleted?.Task.IsCompleted != false)
                    .Select(chat => chat.CloseAsync())), "Agent session disposal did not finish within 5 seconds.");
            }
            finally { lifetime.Dispose(); }
        }
    }

    private async Task WaitForShutdownAsync(Task task, string timeoutMessage)
    {
        try { await task.WaitAsync(ShutdownTimeout); }
        catch (TimeoutException)
        {
            Lines.Add(new(ChatRole.Error, timeoutMessage));
            log(timeoutMessage);
            _ = task.ContinueWith(failed => log(failed.Exception!.ToString()),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }
    }
}
