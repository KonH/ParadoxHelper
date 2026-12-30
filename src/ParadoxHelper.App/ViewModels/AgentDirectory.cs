using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.ViewModels;

public enum AgentAvailability { Checking, Available, Unavailable }

/// <summary>What is currently known about one agent plugin.</summary>
public partial class AgentEntry : ObservableObject
{
    private static readonly TimeSpan CatalogTimeout = TimeSpan.FromSeconds(30);
    private TaskCompletionSource checkedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource loadedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusText))] private AgentAvailability availability;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusText))] private string reason = "";
    [ObservableProperty] private AgentModelCatalog? catalog;
    [ObservableProperty] private string? catalogError;

    public AgentEntry(IAgentPlugin plugin) => Plugin = plugin;

    public IAgentPlugin Plugin { get; }
    public string DisplayName => Plugin.DisplayName;
    public string StatusText => Availability switch
    {
        AgentAvailability.Available => "Available",
        AgentAvailability.Unavailable => $"Unavailable: {Reason}",
        _ => "Checking…"
    };

    /// <summary>Completes when availability is known.</summary>
    public Task Checked => checkedSource.Task;
    /// <summary>Completes when the model list is loaded or has failed.</summary>
    public Task Loaded => loadedSource.Task;

    internal async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (checkedSource.Task.IsCompleted) checkedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (loadedSource.Task.IsCompleted) loadedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Availability = AgentAvailability.Checking;
        Reason = "";
        Catalog = null;
        CatalogError = null;
        try
        {
            var failure = await FindFailureAsync(cancellationToken);
            Reason = failure ?? "";
            Availability = failure is null ? AgentAvailability.Available : AgentAvailability.Unavailable;
            checkedSource.TrySetResult();
            if (Availability == AgentAvailability.Available) await LoadCatalogAsync(cancellationToken);
        }
        finally
        {
            checkedSource.TrySetCanceled();
            loadedSource.TrySetResult();
        }
    }

    private async Task<string?> FindFailureAsync(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var check in await ConnectionCheckRunner.ListAsync(Plugin, cancellationToken))
            {
                var result = await ConnectionCheckRunner.RunAsync(check, cancellationToken);
                // Later checks usually repeat the first failure (no CLI means no login either).
                if (result.Status == CheckStatus.Failed) return $"{check.Name}: {result.Message}";
            }
            return null;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested) { return exception.Message; }
    }

    private async Task LoadCatalogAsync(CancellationToken cancellationToken)
    {
        if (Plugin is not IAgentModelProvider provider) return;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CatalogTimeout);
        try
        {
            Catalog = await Task.Run(() => provider.ListModelsAsync(timeout.Token), timeout.Token)
                .WaitAsync(CatalogTimeout, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            CatalogError = exception is TimeoutException || timeout.IsCancellationRequested
                ? $"Cannot list models: no answer within {CatalogTimeout.TotalSeconds:0} seconds."
                : $"Cannot list models: {exception.Message}";
        }
    }
}

/// <summary>Availability and models of the agent plugins, shared by the chat and Settings.</summary>
public partial class AgentDirectory : ObservableObject, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    public IReadOnlyList<AgentEntry> Entries { get; }
    public bool HasNoEntries => Entries.Count == 0;
    /// <summary>Raised whenever an entry changes.</summary>
    public event Action? Changed;

    public AgentDirectory(IReadOnlyList<IAgentPlugin> agents)
    {
        Entries = [..agents.Select(agent => new AgentEntry(agent))];
        foreach (var entry in Entries) entry.PropertyChanged += (_, _) => Changed?.Invoke();
    }

    public AgentEntry? Find(string? id) => Entries.FirstOrDefault(entry => entry.Plugin.Id == id);

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try { await Task.WhenAll(Entries.Select(entry => entry.RefreshAsync(lifetime.Token))); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        if (lifetime.IsCancellationRequested) return;
        await lifetime.CancelAsync();
        if (RefreshCommand.ExecutionTask is { } running) await running.WaitAsync(TimeSpan.FromSeconds(5));
        lifetime.Dispose();
    }
}
