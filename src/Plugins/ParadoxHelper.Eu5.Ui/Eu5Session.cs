using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.Core;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Logs;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Ui;

namespace ParadoxHelper.Eu5.Ui;

public sealed partial class Eu5Session : ObservableObject, IDisposable
{
    public const int EventLimit = 50;

    public static IReadOnlyList<PromptItem> PromptCatalog { get; } =
    [
        new("Review my economy", "economy-debt"),
        new("Am I ready for war?", "war-readiness"),
        new("Stabilize estates", "estates-stability"),
        new("Expansion advice", "expansion"),
        new("Check diplomacy", "diplomacy"),
        new("Compare recent saves", "compare-saves"),
        new("Become a great power", "great-power"),
        new("Find the weakest enemy", "weakest-enemy"),
        new("Set up the best trade", "best-trade"),
        new("Set up the best export production", "best-export-production"),
        new("Produce for export from imports", "best-import-production"),
    ];

    private static readonly string[] DashboardMetrics =
        ["treasury", "balance", "debt", "loanCount", "stability", "population", "leviesAvailable", "regularTroops", "manpower", "warExhaustion", "locationCount", "lowestEstateSatisfaction"];

    private readonly Eu5Plugin plugin;
    private readonly IGameUiContext context;
    private readonly Eu5Catalog catalog;
    private readonly Eu5UiStateStore store;
    private readonly string saveGamesDirectory;
    private readonly DispatcherTimer ageTimer;
    private readonly DispatcherTimer gameRunningTimer;
    private readonly DispatcherTimer dataRefreshTimer;
    private Eu5SaveWatcher? watcher;
    private Task refreshTask = Task.CompletedTask;
    private bool started, disposed, suppressGoalSave, suppressSavePick, pickedDuringLoad, refreshQueued;
    private DateTimeOffset? saveWriteTimeUtc;
    private string? saveName, inGameDate;
    private SavePair? pickedPair;
    private IReadOnlyDictionary<string, double?>? metrics;
    private IReadOnlyDictionary<string, string?> unavailable = new Dictionary<string, string?>();
    private IReadOnlyList<GameLogEvent> allEvents = [];

    public Eu5Session(Eu5Plugin plugin, IGameUiContext context, Eu5SessionOptions? options = null)
    {
        this.plugin = plugin;
        this.context = context;
        store = options?.Store ?? new Eu5UiStateStore();
        saveGamesDirectory = options?.SaveGamesDirectory ?? Eu5Paths.SaveGamesDirectory;
        catalog = plugin.Catalog;
        Goals = catalog.Goals;
        EventCategories = ["All", ..Enum.GetNames<GameLogEventCategory>()];
        selectedEventCategory = "All";
        ageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        ageTimer.Tick += (_, _) => RefreshAgeText();
        gameRunningTimer = new DispatcherTimer { Interval = options?.GameRunningPollInterval ?? TimeSpan.FromSeconds(15) };
        gameRunningTimer.Tick += (_, _) => UpdateDataRefreshTimer();
        dataRefreshTimer = new DispatcherTimer { Interval = options?.DataRefreshInterval ?? TimeSpan.FromMinutes(1) };
        dataRefreshTimer.Tick += (_, _) => OnDataRefreshTick();
        LoadGoalSelection();
    }

    public IReadOnlyList<Eu5Goal> Goals { get; }
    public IReadOnlyList<string> EventCategories { get; }
    public IReadOnlyList<PromptItem> Prompts => PromptCatalog;
    public ObservableCollection<MetricRow> KeyMetrics { get; } = [];
    public ObservableCollection<WarRow> Wars { get; } = [];
    public ObservableCollection<MetricRow> Diplomacy { get; } = [];
    public ObservableCollection<RuleRow> GoalChecks { get; } = [];
    public ObservableCollection<RuleRow> HealthAlerts { get; } = [];
    public ObservableCollection<RuleRow> OverlayAlerts { get; } = [];
    public ObservableCollection<MetricRow> ComparisonMetrics { get; } = [];
    public ObservableCollection<ListChangeRow> ComparisonLists { get; } = [];
    public ObservableCollection<EventRow> Events { get; } = [];
    public ObservableCollection<string> RecentSaves { get; } = [];

    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private bool hasData;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? copyErrorStatus;
    [ObservableProperty] private string? stateError;
    [ObservableProperty] private string? watcherError;
    [ObservableProperty] private string? agentError;
    [ObservableProperty] private string? extensionError;
    [ObservableProperty] private string? comparisonError;
    [ObservableProperty] private string? eventsError;
    [ObservableProperty] private string gameStatus = "Game status unknown";
    [ObservableProperty] private string dataAge = "No save loaded";
    [ObservableProperty] private string? ironmanText;
    [ObservableProperty] private Eu5Goal? selectedGoal;
    [ObservableProperty] private string? olderSave;
    [ObservableProperty] private string? newerSave;
    [ObservableProperty] private string selectedEventCategory;
    [ObservableProperty] private int watcherStarts;
    [ObservableProperty] private int refreshStarts;
    public Eu5UiStateStore Store => store;
    public bool HasError => Error is not null;
    public bool HasCopyErrorStatus => !string.IsNullOrEmpty(CopyErrorStatus);
    public bool HasVisibleError => HasError || HasStateError || HasWatcherError || HasAgentError || HasExtensionError;
    public bool HasStateError => StateError is not null;
    public bool HasWatcherError => WatcherError is not null;
    public bool HasAgentError => AgentError is not null;
    public bool HasExtensionError => ExtensionError is not null;
    public string VisibleErrorText => string.Join(
        Environment.NewLine,
        new[] { Error, StateError, WatcherError, AgentError, ExtensionError }.Where(text => !string.IsNullOrWhiteSpace(text)));
    public bool HasComparisonError => ComparisonError is not null;
    public bool HasEventsError => EventsError is not null;
    public bool HasIronmanText => !string.IsNullOrEmpty(IronmanText);
    public string? GoalTitle => SelectedGoal?.Title;
    public string? GoalDescription => SelectedGoal?.Description;
    public Task RefreshTask => refreshTask;

    partial void OnErrorChanged(string? value)
    {
        CopyErrorStatus = null;
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(HasVisibleError));
        OnPropertyChanged(nameof(VisibleErrorText));
    }

    partial void OnCopyErrorStatusChanged(string? value) => OnPropertyChanged(nameof(HasCopyErrorStatus));
    partial void OnStateErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasStateError));
        OnPropertyChanged(nameof(HasVisibleError));
        OnPropertyChanged(nameof(VisibleErrorText));
    }

    partial void OnWatcherErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasWatcherError));
        OnPropertyChanged(nameof(HasVisibleError));
        OnPropertyChanged(nameof(VisibleErrorText));
    }

    partial void OnAgentErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasAgentError));
        OnPropertyChanged(nameof(HasVisibleError));
        OnPropertyChanged(nameof(VisibleErrorText));
    }

    partial void OnExtensionErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasExtensionError));
        OnPropertyChanged(nameof(HasVisibleError));
        OnPropertyChanged(nameof(VisibleErrorText));
    }

    partial void OnComparisonErrorChanged(string? value) => OnPropertyChanged(nameof(HasComparisonError));
    partial void OnEventsErrorChanged(string? value) => OnPropertyChanged(nameof(HasEventsError));
    partial void OnIronmanTextChanged(string? value) => OnPropertyChanged(nameof(HasIronmanText));

    public void EnsureStarted()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (started) return;
        started = true;
        ageTimer.Start();
        gameRunningTimer.Start();
        UpdateDataRefreshTimer();
        refreshTask = RefreshCoreAsync();
    }

    [RelayCommand]
    private Task RefreshAsync()
    {
        if (IsLoading)
        {
            refreshQueued = true;
            return refreshTask;
        }
        return refreshTask = RefreshCoreAsync();
    }

    [RelayCommand]
    private Task AskAdvisorAsync() => SendPromptAsync(SelectedGoal?.Playbook, SelectedGoal);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SendQuickPromptAsync(string? playbook)
    {
        var goal = playbook is null ? null : Goals.FirstOrDefault(item => item.Playbook == playbook);
        return SendPromptAsync(playbook, goal, newSession: true);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        ageTimer.Stop();
        gameRunningTimer.Stop();
        dataRefreshTimer.Stop();
        if (watcher is not null)
        {
            watcher.SaveReady -= OnSaveReady;
            watcher.Error -= OnWatcherError;
            watcher.Dispose();
        }
    }

    partial void OnSelectedGoalChanged(Eu5Goal? value)
    {
        OnPropertyChanged(nameof(GoalTitle));
        OnPropertyChanged(nameof(GoalDescription));
        BindGoal();
        if (suppressGoalSave || value is null) return;
        try
        {
            store.SaveSelectedGoalId(value.Id);
            StateError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StateError = $"Cannot save {store.FilePath}: {exception.Message}";
        }
    }

    partial void OnOlderSaveChanged(string? value) => OnSavePicked();

    partial void OnNewerSaveChanged(string? value) => OnSavePicked();

    private void OnSavePicked()
    {
        if (suppressSavePick || CurrentPair is not { } pair) return;
        pickedDuringLoad = true;
        // Picking the two latest saves goes back to following them.
        pickedPair = RecentSaves.Take(2).ToHashSet().SetEquals([pair.Older, pair.Newer]) ? null : pair;
        _ = CompareSelectedAsync();
    }

    partial void OnSelectedEventCategoryChanged(string value) => BindEvents();

    private void LoadGoalSelection()
    {
        suppressGoalSave = true;
        try
        {
            var id = store.LoadSelectedGoalId();
            if (id is null)
            {
                SelectedGoal = Goals[0];
                return;
            }
            var match = Goals.FirstOrDefault(goal => goal.Id == id);
            if (match is null)
            {
                StateError = $"Saved goal '{id}' is not in the EU5 goal list. Pick a goal; the file is not rewritten until you do.";
                return;
            }
            SelectedGoal = match;
        }
        catch (Exception exception)
        {
            StateError = exception.Message;
        }
        finally
        {
            suppressGoalSave = false;
        }
    }

    private void StartWatcher()
    {
        try
        {
            if (watcher is not null || !Directory.Exists(saveGamesDirectory)) return;
            watcher = new Eu5SaveWatcher(saveGamesDirectory);
            watcher.SaveReady += OnSaveReady;
            watcher.Error += OnWatcherError;
            WatcherStarts++;
            WatcherError = null;
        }
        catch (Exception exception)
        {
            ShowWatcherError(exception);
        }
    }

    private void OnSaveReady(object? sender, Eu5SaveInfo save) =>
        Dispatcher.UIThread.Post(() =>
        {
            WatcherError = null;
            _ = RefreshAsync();
        });

    private void OnWatcherError(object? sender, ErrorEventArgs args) =>
        Dispatcher.UIThread.Post(() => ShowWatcherError(args.GetException()));

    private void ShowWatcherError(Exception exception) =>
        WatcherError = $"New saves may not load automatically, use Refresh. Save folder watcher failed: {exception.Message}";

    private async Task RefreshCoreAsync()
    {
        IsLoading = true;
        RefreshStarts++;
        try
        {
            // The save folder may appear only after the first start.
            StartWatcher();
            pickedDuringLoad = false;
            var pick = pickedPair;
            var loaded = await Task.Run(() => LoadAll(pick));
            await Dispatcher.UIThread.InvokeAsync(() => Apply(loaded));
        }
        catch (Exception exception)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                ClearData();
                Error = exception.Message;
            });
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() => IsLoading = false);
            if (refreshQueued)
            {
                refreshQueued = false;
                refreshTask = RefreshCoreAsync();
            }
        }
    }

    private Loaded LoadAll(SavePair? pick)
    {
        var save = plugin.Snapshots.LoadLatest();
        var readings = catalog.Read(save.Snapshot);
        string status;
        try
        {
            var state = plugin.GetGameState();
            status = $"{(state.Running ? "Running" : "Not running")} · {state.Phase}";
        }
        catch (Exception exception)
        {
            status = exception.Message;
        }

        IReadOnlyList<GameLogEvent> events = [];
        string? logError = null;
        try { events = plugin.GetRecentEvents(null, EventLimit); }
        catch (Exception exception) { logError = exception.Message; }

        var recent = plugin.Snapshots.ListRecentSaves();
        if (!IsListed(pick, recent)) pick = null;
        Eu5SaveComparisonResult? comparison = null;
        string? compareError = null;
        try
        {
            comparison = Eu5SaveComparison.Compare(plugin.Snapshots, pick?.Older, pick?.Newer);
        }
        catch (Exception exception)
        {
            compareError = exception.Message;
        }

        return new Loaded(save, readings, status, events, logError, recent, pick, comparison, compareError);
    }

    private void Apply(Loaded loaded)
    {
        Error = null;
        HasData = true;
        metrics = loaded.Readings.Values;
        saveWriteTimeUtc = loaded.Save.Save.LastWriteTimeUtc;
        saveName = loaded.Save.Save.FileName;
        inGameDate = loaded.Save.Snapshot.Metadata.Date;
        GameStatus = loaded.GameStatus;
        IronmanText = loaded.Save.Snapshot.Metadata.Ironman switch
        {
            true => "Ironman",
            false => "Not ironman",
            null => "Ironman unknown"
        };
        RefreshAgeText();
        unavailable = loaded.Readings.Unavailable;
        ExtensionError = loaded.Readings.Errors.Count == 0 ? null : string.Join(Environment.NewLine, loaded.Readings.Errors);
        Replace(KeyMetrics, DashboardMetrics.Select(Eu5Metrics.Get).Concat(catalog.ExtensionMetrics)
            .Select(metric => Row(metric, loaded.Readings.Values, unavailable[metric.Id])));
        var wars = loaded.Save.Snapshot.Wars.Select(war =>
            new WarRow($"{war.Name} · {war.OriginalAttackerTag} vs {war.OriginalDefenderTag}")).ToArray();
        Replace(Wars, wars.Length == 0 ? [new WarRow("None")] : wars);
        var diplomacy = loaded.Save.Snapshot.Diplomacy;
        Replace(Diplomacy,
        [
            new MetricRow("Allies", Join(diplomacy.Allies.Select(row => row.Tag))),
            new MetricRow("Subjects", Join(diplomacy.Subjects.Select(row => $"{row.Tag}:{row.SubjectType}"))),
            new MetricRow("Rivals", Join(diplomacy.Rivals.Select(row => row.Tag))),
            new MetricRow("Overlord", diplomacy.Overlord?.Tag ?? "—"),
        ]);
        BindGoal();
        BindHealth(loaded.Readings.Values);
        allEvents = loaded.Events;
        EventsError = loaded.EventsError;
        BindEvents();
        // A pair picked while the load was running is compared by CompareSelectedAsync.
        var pickedMeanwhile = pickedDuringLoad && IsListed(CurrentPair, loaded.Recent) ? CurrentPair : null;
        if (pickedMeanwhile is null) pickedPair = loaded.PickedPair;
        SetSaves(loaded.Recent.Select(save => save.FileName),
            pickedMeanwhile?.Older ?? loaded.Comparison?.Older.Save.FileName ?? loaded.PickedPair?.Older ?? loaded.Recent.ElementAtOrDefault(1)?.FileName,
            pickedMeanwhile?.Newer ?? loaded.Comparison?.Newer.Save.FileName ?? loaded.PickedPair?.Newer ?? loaded.Recent.ElementAtOrDefault(0)?.FileName);
        if (pickedMeanwhile is null) BindComparison(loaded.Comparison, loaded.ComparisonError);
    }

    private void ClearData()
    {
        HasData = false;
        metrics = null;
        saveWriteTimeUtc = null;
        saveName = null;
        inGameDate = null;
        DataAge = "No save loaded";
        IronmanText = null;
        KeyMetrics.Clear();
        Wars.Clear();
        Diplomacy.Clear();
        GoalChecks.Clear();
        HealthAlerts.Clear();
        OverlayAlerts.Clear();
        ComparisonMetrics.Clear();
        ComparisonLists.Clear();
        Events.Clear();
        SetSaves([], null, null);
        allEvents = [];
        ComparisonError = null;
        EventsError = null;
        ExtensionError = null;
    }

    private SavePair? CurrentPair => OlderSave is { } older && NewerSave is { } newer ? new(older, newer) : null;

    private static bool IsListed(SavePair? pair, IReadOnlyList<Eu5SaveInfo> saves) =>
        pair is not null && saves.Any(save => save.FileName == pair.Older) && saves.Any(save => save.FileName == pair.Newer);

    private void SetSaves(IEnumerable<string> recent, string? older, string? newer)
    {
        suppressSavePick = true;
        Replace(RecentSaves, recent);
        OlderSave = older;
        NewerSave = newer;
        suppressSavePick = false;
    }

    private void BindGoal()
    {
        GoalChecks.Clear();
        if (SelectedGoal is null) return;
        foreach (var row in CheckRows(SelectedGoal)) GoalChecks.Add(row);
    }

    private IEnumerable<RuleRow> CheckRows(Eu5Goal goal) => metrics is not { } values ? [] : goal.Checks.Select(check =>
        new RuleRow(check.Id, check.Title, check.Evaluate(values).Outcome.ToString(), Tip(check), null));

    private void BindHealth(IReadOnlyDictionary<string, double?> values)
    {
        var rows = Eu5Rules.Health.Select(rule =>
        {
            var result = rule.Evaluate(values);
            return new RuleRow(rule.Id, rule.Title, result.Outcome.ToString(), Tip(rule), rule.Severity?.ToString());
        }).OrderBy(row => row.Outcome == nameof(Eu5RuleOutcome.Failed) ? 0 : 1)
            .ThenBy(row => row.Severity switch { "Critical" => 0, "Warning" => 1, "Info" => 2, _ => 3 }).ToArray();
        Replace(HealthAlerts, rows);
        Replace(OverlayAlerts, rows.Where(row => row.Outcome == nameof(Eu5RuleOutcome.Failed)).Take(5));
    }

    private void BindEvents()
    {
        Events.Clear();
        IEnumerable<GameLogEvent> rows = allEvents;
        if (SelectedEventCategory is not "All"
            && Enum.TryParse<GameLogEventCategory>(SelectedEventCategory, out var category))
            rows = rows.Where(item => item.Category == category);
        foreach (var item in rows)
            Events.Add(new(item.Category.ToString(), item.RawText));
    }

    private void BindComparison(Eu5SaveComparisonResult? comparison, string? error)
    {
        ComparisonError = error;
        ComparisonMetrics.Clear();
        ComparisonLists.Clear();
        if (comparison is null) return;
        foreach (var row in comparison.Metrics)
        {
            var metric = Eu5Metrics.Get(row.Metric);
            var change = Shown(metric, row.After) - Shown(metric, row.Before);
            var sign = change >= 0 ? "+" : "";
            ComparisonMetrics.Add(new MetricRow(metric.Title, $"{Format(metric, row.Before)} → {Format(metric, row.After)} ({sign}{Number(change)})"));
        }
        ComparisonLists.Add(new("Wars", Join(comparison.Wars.Added), Join(comparison.Wars.Removed)));
        ComparisonLists.Add(new("Allies", Join(comparison.Allies.Added), Join(comparison.Allies.Removed)));
        ComparisonLists.Add(new("Subjects", Join(comparison.Subjects.Added), Join(comparison.Subjects.Removed)));
        ComparisonLists.Add(new("Rivals", Join(comparison.Rivals.Added), Join(comparison.Rivals.Removed)));
    }

    private async Task CompareSelectedAsync()
    {
        if (CurrentPair is not { } pair || !HasData) return;
        Eu5SaveComparisonResult? comparison = null;
        string? compareError = null;
        try { comparison = await Task.Run(() => Eu5SaveComparison.Compare(plugin.Snapshots, pair.Older, pair.Newer)); }
        catch (Exception exception) { compareError = exception.Message; }
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (CurrentPair == pair) BindComparison(comparison, compareError);
        });
    }

    private async Task SendPromptAsync(string? playbook, Eu5Goal? goal, bool newSession = false)
    {
        if (playbook is null)
        {
            AgentError = "No playbook is selected.";
            return;
        }
        try
        {
            await context.SendToAgentAsync(BuildPrompt(playbook, goal), newSession);
            AgentError = null;
        }
        catch (Exception exception)
        {
            AgentError = exception.Message;
        }
    }

    internal string BuildPrompt(string playbook, Eu5Goal? goal)
    {
        var lines = new List<string>
        {
            "Advise from the EU5 advisor skill.",
            $"Use playbook: {playbook}.",
            $"Data age: {DataAge}."
        };
        if (goal is not null)
        {
            lines.Add($"Selected goal: {goal.Title} ({goal.Id}).");
            if (goal.Advice is { } advice) lines.Add($"Advice for this goal: {advice}");
            foreach (var row in CheckRows(goal).Where(item => item.Outcome != nameof(Eu5RuleOutcome.Passed)))
                lines.Add($"{row.Outcome}: {row.Title}. {row.Tip}");
        }
        return string.Join('\n', lines);
    }

    private void RefreshAgeText()
    {
        if (saveName is null || saveWriteTimeUtc is null || inGameDate is null)
        {
            DataAge = "No save loaded";
            return;
        }
        var age = DateTimeOffset.UtcNow - saveWriteTimeUtc.Value;
        DataAge = $"{saveName} · {inGameDate} · written {SaveAgeFormatter.FormatAgo(age)}";
    }

    private void OnDataRefreshTick()
    {
        if (disposed || IsLoading) return;
        _ = RefreshAsync();
    }

    private void UpdateDataRefreshTimer()
    {
        if (disposed) return;
        bool running;
        try { running = plugin.GetGameState().Running; }
        catch (Exception exception)
        {
            dataRefreshTimer.Stop();
            GameStatus = exception.Message;
            return;
        }
        if (running) dataRefreshTimer.Start();
        else dataRefreshTimer.Stop();
    }

    private string Tip(Eu5Rule rule) =>
        unavailable[rule.Metric] is { } reason ? $"Not checked: {reason}. {rule.Tip}" : rule.Tip;

    private static MetricRow Row(Eu5MetricDefinition metric, IReadOnlyDictionary<string, double?> values, string? reason) =>
        new(metric.Title, values[metric.Id] is { } value ? Format(metric, value) + Context(metric.Id, value, values) : $"— ({reason})");

    private static string Context(string metric, double value, IReadOnlyDictionary<string, double?> values) => metric switch
    {
        "leviesAvailable" => values["leviesMaximum"] is > 0 and var maximum
            ? $" ({(value / maximum).ToString("0%", CultureInfo.InvariantCulture)} of maximum)" : " (no population that gives levies)",
        "regularTroops" => " troops",
        "manpower" => values["maxManpower"] switch
        {
            null => "",
            0 => " (nothing in the country produces manpower now)",
            { } maximum => $" of {Number(maximum)} maximum"
        },
        _ => ""
    };

    private static string Format(Eu5MetricDefinition metric, double value) => (metric.Approximate ? "≈ " : "") + Number(Shown(metric, value));

    /// <summary>An estimate is a few percent off, so it is shown with three significant digits.</summary>
    private static double Shown(Eu5MetricDefinition metric, double value)
    {
        if (!metric.Approximate || value == 0) return value;
        var step = Math.Pow(10, Math.Max(0, Math.Floor(Math.Log10(Math.Abs(value))) - 2));
        return Math.Round(value / step) * step;
    }

    private static string Number(double value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);

    private static string Join(IEnumerable<string> values)
    {
        var list = values.ToArray();
        return list.Length == 0 ? "—" : string.Join(", ", list);
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    private sealed record SavePair(string Older, string Newer);

    private sealed record Loaded(
        Eu5SaveSnapshot Save,
        Eu5MetricReadings Readings,
        string GameStatus,
        IReadOnlyList<GameLogEvent> Events,
        string? EventsError,
        IReadOnlyList<Eu5SaveInfo> Recent,
        SavePair? PickedPair,
        Eu5SaveComparisonResult? Comparison,
        string? ComparisonError);
}
