using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.Core.Diagnostics;

namespace ParadoxHelper.App.ViewModels;

public sealed record DiagnosticRow(string Source, string Name, CheckStatus Status, string Message);

public partial class DiagnosticsViewModel(PluginHost host, string mcpPath, string skillsDirectory) : ObservableObject
{
    public ObservableCollection<DiagnosticRow> Checks { get; } = [];
    private string? overlayMessage;
    private bool overlayRunning;

    public void SetOverlayStatus(string? message, bool running)
    {
        overlayMessage = message;
        overlayRunning = running;
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        Checks.Clear();
        if (OperatingSystem.IsWindows())
        {
            var overlayStatus = overlayRunning && overlayMessage is null
                ? CheckStatus.Ok
                : overlayMessage is not null
                    ? CheckStatus.Failed
                    : CheckStatus.Ok;
            var overlayText = overlayMessage ?? (overlayRunning ? "Overlay host running." : "Overlay disabled.");
            Checks.Add(new("Host", "In-game overlay", overlayStatus, overlayText));
        }
        Checks.Add(new("Host", "MCP server", File.Exists(mcpPath) ? CheckStatus.Ok : CheckStatus.Failed, mcpPath));
        Checks.Add(new("Host", "Skills folder", Directory.Exists(skillsDirectory) ? CheckStatus.Ok : CheckStatus.Failed, skillsDirectory));
        foreach (var problem in host.Problems)
            Checks.Add(new(problem.Source, "Plugin loading", CheckStatus.Failed, problem.Message));
        foreach (var plugin in host.Plugins)
        {
            try
            {
                foreach (var check in plugin.ConnectionChecks)
                {
                    try
                    {
                        var result = await check.RunAsync(CancellationToken.None);
                        Checks.Add(new(plugin.DisplayName, check.Name, result.Status, result.Message));
                    }
                    catch (Exception exception) { Checks.Add(new(plugin.DisplayName, check.Name, CheckStatus.Failed, exception.Message)); }
                }
            }
            catch (Exception exception) { Checks.Add(new(plugin.Id, "Connection checks", CheckStatus.Failed, exception.Message)); }
        }
    }
}
