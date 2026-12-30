using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.App.Diagnostics;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.Core;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.ViewModels;

public sealed record DiagnosticRow(string Source, string Name, CheckStatus Status, string Message);

public partial class DiagnosticsViewModel : ObservableObject
{
    private const string OverlayCheckName = "In-game overlay";
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);
    private readonly PluginHost host;
    private readonly string mcpPath;
    private readonly string skillsDirectory;
    private readonly ILogsFolderOpener logsFolderOpener;
    private readonly string logsDirectory;
    public ObservableCollection<DiagnosticRow> Checks { get; } = [];
    public string VersionText { get; } = $"Version {ProjectVersion.Current}";
    [ObservableProperty] private string? openLogsError;
    private string? overlayMessage;
    private bool overlayRunning;

    public DiagnosticsViewModel(PluginHost host, string mcpPath, string skillsDirectory)
        : this(host, mcpPath, skillsDirectory, new ExplorerLogsFolderOpener(), AppPaths.LogsDirectory)
    {
    }

    internal DiagnosticsViewModel(
        PluginHost host,
        string mcpPath,
        string skillsDirectory,
        ILogsFolderOpener logsFolderOpener,
        string logsDirectory)
    {
        this.host = host;
        this.mcpPath = mcpPath;
        this.skillsDirectory = skillsDirectory;
        this.logsFolderOpener = logsFolderOpener;
        this.logsDirectory = logsDirectory;
    }

    public void SetOverlayStatus(string? message, bool running)
    {
        overlayMessage = message;
        overlayRunning = running;
        var shown = Checks.FirstOrDefault(row => row.Name == OverlayCheckName);
        if (shown is not null) Checks[Checks.IndexOf(shown)] = OverlayRow();
    }

    private DiagnosticRow OverlayRow() => new("Host", OverlayCheckName,
        overlayMessage is null ? CheckStatus.Ok : CheckStatus.Failed,
        overlayMessage ?? (overlayRunning ? "Overlay host running." : "Overlay disabled."));

    [RelayCommand]
    private void OpenLogsFolder()
    {
        OpenLogsError = null;
        try
        {
            Directory.CreateDirectory(logsDirectory);
            logsFolderOpener.Open(logsDirectory);
        }
        catch (Exception exception)
        {
            OpenLogsError = $"Could not open the diagnostic logs folder: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        Checks.Clear();
        if (OperatingSystem.IsWindows()) Checks.Add(OverlayRow());
        Checks.Add(new("Host", "MCP server", File.Exists(mcpPath) ? CheckStatus.Ok : CheckStatus.Failed, mcpPath));
        Checks.Add(new("Host", "Skills folder", Directory.Exists(skillsDirectory) ? CheckStatus.Ok : CheckStatus.Failed, skillsDirectory));
        foreach (var problem in host.Problems)
            Checks.Add(new(problem.Source, "Plugin loading", CheckStatus.Failed, problem.Message));
        foreach (var plugin in host.Plugins)
        {
            try
            {
                using var listingTimeout = new CancellationTokenSource(CheckTimeout);
                var checks = await Task.Run(() => plugin.ConnectionChecks.ToArray(), listingTimeout.Token)
                    .WaitAsync(CheckTimeout);
                foreach (var check in checks)
                {
                    CheckResult result;
                    using var timeout = new CancellationTokenSource(CheckTimeout);
                    try
                    {
                        result = await Task.Run(() => check.RunAsync(timeout.Token), timeout.Token).WaitAsync(CheckTimeout);
                    }
                    catch (Exception exception) when (exception is TimeoutException || exception is OperationCanceledException && timeout.IsCancellationRequested)
                    {
                        result = new(CheckStatus.Failed, "Connection check timed out after 10 seconds.");
                    }
                    catch (Exception exception) { result = new(CheckStatus.Failed, exception.Message); }
                    Checks.Add(new(plugin.DisplayName, check.Name, result.Status, result.Message));
                }
            }
            catch (TimeoutException) { Checks.Add(new(plugin.Id, "Connection checks", CheckStatus.Failed, "Listing checks timed out after 10 seconds.")); }
            catch (Exception exception) { Checks.Add(new(plugin.Id, "Connection checks", CheckStatus.Failed, exception.Message)); }
        }
    }
}
