using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.Core.Agents;

namespace ParadoxHelper.App.ViewModels;

/// <summary>Installs the shipped MCP server and skills into the user's own agent, for use outside the App.</summary>
public partial class ExternalAgentViewModel(string agentName, IExternalAgentInstaller installer, McpServerSpec mcpServer, string skillsDirectory) : ObservableObject
{
    private static readonly TimeSpan InstallTimeout = TimeSpan.FromMinutes(1);

    public string Title => $"Use in {agentName}";
    public string Description => $"Adds the paradox-helper MCP server and the advisor skills to your own {agentName}, outside this app.";
    public string ButtonText => $"Install in {agentName}";
    [ObservableProperty] private string? status;
    [ObservableProperty] private string? error;

    [RelayCommand]
    private async Task InstallAsync()
    {
        Error = null;
        Status = "Installing...";
        using var timeout = new CancellationTokenSource(InstallTimeout);
        try
        {
            await Task.Run(() => installer.InstallAsync(mcpServer, skillsDirectory, timeout.Token));
            Status = $"Installed. Start a new {agentName} session to use it. It runs {mcpServer.Command}, so install again after moving, renaming or deleting that file.";
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested) { Fail($"no answer within {InstallTimeout.TotalSeconds:0} seconds."); }
        catch (Exception exception) { Fail(exception.Message); }
    }

    private void Fail(string reason)
    {
        Status = null;
        Error = $"Install failed: {reason}";
    }
}
