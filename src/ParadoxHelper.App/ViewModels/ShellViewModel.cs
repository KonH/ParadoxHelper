using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.Settings;
using ParadoxHelper.Core;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Ui;

namespace ParadoxHelper.App.ViewModels;

public sealed record NavigationPage(string Title, object Content)
{
    public ChatViewModel? Chat => Content as ChatViewModel;
}

public partial class ShellViewModel : ObservableObject, IGameUiContext, IAsyncDisposable
{
    public PluginHost Host { get; }
    public SettingsViewModel Settings { get; }
    public ChatViewModel Chat { get; }
    public DiagnosticsViewModel Diagnostics { get; }
    public string VersionText { get; }
    public IReadOnlyList<NavigationPage> Pages { get; }
    [ObservableProperty] private NavigationPage? selectedPage;
    private readonly NavigationPage chatPage;
    private bool windowVisible;
    private readonly OverlayAppService overlay = new();
    private readonly AgentDirectory agents;

    public ShellViewModel(PluginHost host, SettingsStore settingsStore, string dataDirectory, McpServerSpec mcpServer, string skillsDirectory, Action<string>? log = null)
    {
        Host = host;
        agents = new(host.Agents);
        Settings = new(settingsStore, [..host.Plugins.Select(plugin => new PluginSettingsCatalogEntry(plugin.Id, plugin.DisplayName, (plugin as IConfigurablePlugin)?.Settings))],
            [..host.Agents.OfType<IExternalAgentInstaller>().Select(installer =>
                new ExternalAgentViewModel(((IAgentPlugin)installer).DisplayName, installer, mcpServer, skillsDirectory))],
            agents);
        Settings.OverlaySettingsChanged += ApplyOverlayFromSettings;
        Chat = new(agents, Settings, dataDirectory, mcpServer, skillsDirectory, log);
        Diagnostics = new(host, mcpServer.Command, skillsDirectory);
        VersionText = Diagnostics.VersionText;
        var pages = new List<NavigationPage>();
        foreach (var game in host.Games)
        {
            Control view;
            try
            {
                view = game.Ui?.CreateMainView(game.Plugin, this)
                    ?? new TextBlock { Text = "Game UI unavailable. See Diagnostics." };
            }
            catch (Exception exception)
            {
                host.ReportProblem(game.Plugin.Id, exception);
                view = new TextBlock { Text = $"Game UI failed: {exception.Message}" };
            }
            pages.Add(new(game.Plugin.DisplayName, WithProblems(view, game.ExtensionProblems)));
        }
        chatPage = new("Agent chat", Chat);
        pages.Add(chatPage);
        pages.Add(new("Diagnostics", Diagnostics));
        pages.Add(new("Settings", Settings));
        Pages = pages;
        SelectedPage = pages[0];
        ApplyOverlayFromSettings();
        _ = agents.RefreshCommand.ExecuteAsync(null);
    }

    public static ShellViewModel CreateDefault()
    {
        var host = new PluginHost([AppPaths.BuiltInPluginsDirectory, AppPaths.UserPluginsDirectory]);
        try { PluginSdk.Export(AppContext.BaseDirectory, AppPaths.DataDirectory); }
        catch (Exception exception) { host.ReportProblem("Plugin SDK", exception); }
        // The exe itself, not the folder it extracts to: agents keep this path.
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("The path of ParadoxHelper.exe is unknown.");
        var shell = new ShellViewModel(host, SettingsStore.Default(), AppPaths.DataDirectory,
            new McpServerSpec("paradox-helper", executable, [Program.McpArgument]), AppPaths.SkillsDirectory, DiagnosticLog.Current.Write);
        foreach (var extension in host.AttachedExtensions)
            DiagnosticLog.Current.Write(extension);
        foreach (var problem in host.Problems)
            DiagnosticLog.Current.Write($"Plugin problem [{problem.Source}]: {problem.Message}");
        return shell;
    }

    /// <summary>A rejected extension is reported on the page where its additions are missing.</summary>
    private static Control WithProblems(Control view, IReadOnlyList<string> problems)
    {
        if (problems.Count == 0) return view;
        var text = new TextBlock
        {
            Name = "ExtensionProblemsText",
            Text = string.Join(Environment.NewLine, problems),
            Foreground = Brushes.Crimson,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(text, Dock.Top);
        return new DockPanel { Children = { text, view } };
    }

    partial void OnSelectedPageChanged(NavigationPage? value) => Chat.SetTranscriptVisible(windowVisible && value == chatPage);

    public void SetWindowVisible(bool visible)
    {
        windowVisible = visible;
        Chat.SetTranscriptVisible(visible && SelectedPage == chatPage);
    }

    public Task SendToAgentAsync(string prompt, bool newSession = false) => Dispatcher.UIThread.InvokeAsync(async () =>
    {
        if (newSession && !string.IsNullOrWhiteSpace(prompt)) Chat.SelectNewSession();
        SelectedPage = chatPage;
        await Chat.PostAsync(prompt, deferUntilSetup: newSession);
    });

    public string? OverlayError => overlay.LastError;

    public async ValueTask DisposeAsync()
    {
        Settings.OverlaySettingsChanged -= ApplyOverlayFromSettings;
        overlay.Dispose();
        await Chat.DisposeAsync();
        await agents.DisposeAsync();
    }

    private void ApplyOverlayFromSettings()
    {
        if (Settings.Current is not { } settings)
        {
            Settings.OverlayError = overlay.LastError;
            return;
        }

        overlay.Apply(Host, this, settings);
        Settings.OverlayError = overlay.LastError;
        Diagnostics.SetOverlayStatus(overlay.LastError, overlay.IsRunning);
    }
}
