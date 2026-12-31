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
    private CancellationTokenSource? turnCancellation;
    private IAgentSession? session;
    private SessionSetup? sessionSetup;
    private TaskCompletionSource? turnCompleted;
    private bool disposed;
    private bool replacingOptions;
    private readonly AgentDirectory directory;
    public ObservableCollection<ChatLine> Lines { get; } = [];
    [ObservableProperty] private IAgentPlugin? selectedAgent;
    [ObservableProperty] private string input = "";
    [ObservableProperty] private bool isBusy;

    public ChatViewModel(AgentDirectory directory, SettingsViewModel settings, string dataDirectory, string mcpPath, string skillsDirectory)
    {
        this.directory = directory;
        this.settings = settings;
        this.dataDirectory = dataDirectory;
        this.mcpPath = mcpPath;
        this.skillsDirectory = skillsDirectory;
        selectedAgent = directory.Find(settings.Current?.SelectedAgentPluginId)?.Plugin;
        if (directory.Entries.Count == 0) Lines.Add(new(ChatRole.System, "No agent plugins are available. See Diagnostics."));
        directory.Changed += RefreshPickers;
        settings.Saved += RefreshPickers;
        RefreshPickers();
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
            var effort = Choice.Effort is { } current && EffortsOf(value.Value)?.Contains(current) == false ? null : Choice.Effort;
            settings.SelectModel(agent.Id, new() { Model = value.Value, Effort = effort });
        }
    }

    public AgentOption? PickedEffort
    {
        get => replacingOptions ? null : EffortOptions.FirstOrDefault(option => option.Value == Choice.Effort);
        set
        {
            if (replacingOptions || value is null || value.Value == Choice.Effort || SelectedAgent is not { } agent) return;
            settings.SelectModel(agent.Id, Choice with { Effort = value.Value });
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
            if (entries.Count == 0) return null;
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
            if (sessionSetup is not { } running) return "No session yet: the next message starts one.";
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
                     nameof(AgentNotice), nameof(SessionText) })
            OnPropertyChanged(name);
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
        settings.SelectAgent(value?.Id);
        RefreshPickers();
    }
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
        AnswerLine? answer = null;
        void EndAnswer()
        {
            if (answer is not null) answer.IsComplete = true;
            answer = null;
        }
        try
        {
            // A running session keeps its agent; a changed choice waits for New session.
            session ??= await StartSessionAsync(cancellation.Token);
            await foreach (var item in session.SendAsync(prompt, cancellation.Token))
            {
                switch (item)
                {
                    case AgentMessageEvent message:
                        if (answer is null) Lines.Add(answer = new());
                        answer.Text += message.Text;
                        break;
                    case AgentToolCallEvent tool:
                        EndAnswer();
                        Lines.Add(new(ChatRole.Tool, $"{tool.ToolName}  {tool.InputJson.ReplaceLineEndings(" ")}"));
                        break;
                    case AgentTurnCompletedEvent:
                        EndAnswer();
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
            EndAnswer();
            turnCancellation = null;
            IsBusy = false;
            turnCompleted.TrySetResult();
        }
    }

    private async Task<IAgentSession> StartSessionAsync(CancellationToken cancellationToken)
    {
        var agent = SelectedAgent ?? throw new InvalidOperationException(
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
        var workspace = Path.Combine(dataDirectory, "agents", agent.Id, "workspace");
        Directory.CreateDirectory(workspace);
        var started = await agent.StartSessionAsync(new(workspace, [new("paradox-helper", mcpPath, [])], skillsDirectory)
            { ResponseLanguage = language.EnglishName, Model = choice.Model, Effort = choice.Effort }, cancellationToken);
        var model = choice.Model is null ? "default model" : ModelName(entry, choice.Model);
        sessionSetup = new(agent.Id, choice, languageCode,
            $"{agent.DisplayName} · {model} · {(choice.Effort is null ? "default effort" : "effort " + choice.Effort)} · " +
            $"{(languageCode is null ? "language: auto" : language.DisplayName)}");
        OnPropertyChanged(nameof(SessionText));
        return started;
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

    private static string ModelName(AgentEntry entry, string id) =>
        entry.Catalog?.Models.FirstOrDefault(model => model.Id == id)?.DisplayName ?? id;

    private sealed record SessionSetup(string AgentId, AgentChoice Choice, string? Language, string Description)
    {
        public bool Matches(string? agentId, AgentChoice choice, string? language) =>
            AgentId == agentId && Choice == choice && Language == language;
    }

    private async Task CloseSessionAsync()
    {
        var previous = session;
        session = null;
        sessionSetup = null;
        OnPropertyChanged(nameof(SessionText));
        if (previous is not null) await previous.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        directory.Changed -= RefreshPickers;
        settings.Saved -= RefreshPickers;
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
