using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.Views;
using ParadoxHelper.Core;
using ParadoxHelper.Ui;

namespace ParadoxHelper.App.ViewModels;

public sealed record NavigationPage(string Title, Control View);

public partial class ShellViewModel : ObservableObject, IGameUiContext, IAsyncDisposable
{
    public PluginHost Host { get; }
    public SettingsViewModel Settings { get; }
    public ChatViewModel Chat { get; }
    public DiagnosticsViewModel Diagnostics { get; }
    public IReadOnlyList<NavigationPage> Pages { get; }
    [ObservableProperty] private NavigationPage? selectedPage;
    private readonly NavigationPage chatPage;

    public ShellViewModel(PluginHost host, SettingsStore settingsStore, string dataDirectory, string mcpPath, string skillsDirectory)
    {
        Host = host;
        Settings = new(settingsStore);
        Chat = new(host.Agents, Settings, dataDirectory, mcpPath, skillsDirectory);
        Diagnostics = new(host, mcpPath, skillsDirectory);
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
            pages.Add(new(game.Plugin.DisplayName, view));
        }
        chatPage = new("Agent chat", new ChatView { DataContext = Chat });
        pages.Add(chatPage);
        pages.Add(new("Diagnostics", new DiagnosticsView { DataContext = Diagnostics }));
        pages.Add(new("Settings", new SettingsView { DataContext = Settings }));
        Pages = pages;
        SelectedPage = pages[0];
    }

    public static ShellViewModel CreateDefault() => new(
        new PluginHost([AppPaths.BuiltInPluginsDirectory, AppPaths.UserPluginsDirectory]),
        SettingsStore.Default(), AppPaths.DataDirectory,
        Path.Combine(AppContext.BaseDirectory, "ParadoxHelper.Mcp.exe"), AppPaths.SkillsDirectory);

    public async Task SendToAgentAsync(string prompt)
    {
        SelectedPage = chatPage;
        await Chat.PostAsync(prompt);
    }

    // Overlay controller integration: use Host.Games and this IGameUiContext after window creation.
    public ValueTask DisposeAsync() => Chat.DisposeAsync();
}
