using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.Core;

namespace ParadoxHelper.App.Tests;

public sealed partial class ShellTests
{
    private async Task<(ShellViewModel Shell, MainWindow Window)> OpenSettingsPage()
    {
        var shell = await Ready(CreateShell());
        var window = new MainWindow(shell);
        window.Show();
        await shell.Diagnostics.RefreshCommand.ExecutionTask!;
        shell.SelectedPage = shell.Pages.Single(page => page.Content == shell.Settings);
        window.UpdateLayout();
        return (shell, window);
    }

    /// <summary>Closes the window as the user does and waits until the shell behind it is disposed.</summary>
    private static async Task Exit(Window window)
    {
        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static ComboBox LanguageBox(Window window) => Named<ComboBox>(window, "AgentLanguageBox");

    private static CheckBox OverlayBox(Window window) => window.GetVisualDescendants().OfType<CheckBox>()
        .Single(box => box.Content as string == "Enable in-game overlay");

    private static TextBox HotkeyBox(Window window, string id) => window.GetVisualDescendants().OfType<TextBox>()
        .Single(box => box.Name == "HotkeyInput" && box.DataContext is HotkeySettingRow row && row.Id == id);

    private static TextBox PluginBox(Window window, string key) => window.GetVisualDescendants().OfType<TextBox>()
        .Single(box => box.Name == "PluginSettingInput" && box.DataContext is PluginSettingRow row && row.Key == key);

    private static void Press(TextBox box, Key key, KeyModifiers modifiers) =>
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = box, Key = key, KeyModifiers = modifiers });

    private static void PickLanguage(ShellViewModel shell, Window window, string name) =>
        LanguageBox(window).SelectedItem = shell.Settings.Languages.Single(language => language.DisplayName == name);

    [AvaloniaFact]
    public async Task EveryChoiceOnTheSettingsPageSurvivesARestartAndReachesTheAgent()
    {
        var (first, firstWindow) = await OpenSettingsPage();
        first.Chat.SelectedAgent = Assert.Single(first.Host.Agents);
        PickLanguage(first, firstWindow, "Русский");
        OverlayBox(firstWindow).IsChecked = true;
        Press(HotkeyBox(firstWindow, "ToggleVisibility"), Key.F8, KeyModifiers.Alt);
        Press(HotkeyBox(firstWindow, "ToggleInteraction"), Key.F9, KeyModifiers.Control);
        PluginBox(firstWindow, "testPath").Text = @"D:\Games\EU5";
        await first.Chat.StartCommand.ExecuteAsync(null);
        foreach (var page in first.Pages.Append(first.Pages.Single(page => page.Content == first.Settings)))
        {
            first.SelectedPage = page;
            firstWindow.UpdateLayout();
        }
        await Exit(firstWindow);

        var (second, secondWindow) = await OpenSettingsPage();
        Assert.Equal("Русский", Assert.IsType<AgentLanguage>(LanguageBox(secondWindow).SelectedItem).DisplayName);
        Assert.True(OverlayBox(secondWindow).IsChecked);
        Assert.Equal("Alt+F8", HotkeyBox(secondWindow, "ToggleVisibility").Text);
        Assert.Equal("Ctrl+F9", HotkeyBox(secondWindow, "ToggleInteraction").Text);
        Assert.Equal(@"D:\Games\EU5", PluginBox(secondWindow, "testPath").Text);
        Assert.Equal(@"D:\Games\EU5", PluginSettingsFile.ReadText("shell-game", "testPath", root));
        await second.Chat.PostAsync("hello");
        Assert.Equal("Russian", StartedOptions(second.Chat).ResponseLanguage);

        PickLanguage(second, secondWindow, "Auto");
        OverlayBox(secondWindow).IsChecked = false;
        PluginBox(secondWindow, "testPath").Text = "";
        await Exit(secondWindow);

        var (third, thirdWindow) = await OpenSettingsPage();
        Assert.Equal("Auto", Assert.IsType<AgentLanguage>(LanguageBox(thirdWindow).SelectedItem).DisplayName);
        Assert.False(OverlayBox(thirdWindow).IsChecked);
        Assert.Equal("", PluginBox(thirdWindow, "testPath").Text);
        Assert.Null(PluginSettingsFile.ReadText("shell-game", "testPath", root));
        await third.Chat.PostAsync("hello");
        Assert.Null(StartedOptions(third.Chat).ResponseLanguage);
        await Exit(thirdWindow);
    }

    [AvaloniaFact]
    public async Task AgentModelAndEffortPickedInTheChatSurviveARestart()
    {
        var first = await Ready(CreateShell());
        first.Chat.SelectedAgent = Assert.Single(first.Host.Agents);
        await first.Settings.Agents!.Entries[0].Loaded;
        first.Chat.PickedModel = first.Chat.ModelOptions.Single(option => option.Value == "big");
        first.Chat.PickedEffort = first.Chat.EffortOptions.Single(option => option.Value == "max");
        await first.Chat.StartCommand.ExecuteAsync(null);
        await first.DisposeAsync();

        var second = await Ready(CreateShell());
        await second.Settings.Agents!.Entries[0].Loaded;
        var window = new MainWindow(second);
        window.Show();
        // The test plugin reads the UI dispatcher from a check thread, so no check may outlive the test.
        await second.Diagnostics.RefreshCommand.ExecutionTask!;
        second.SelectedPage = second.Pages.Single(page => page.Content == second.Chat);
        window.UpdateLayout();
        Assert.Equal("shell-agent", Assert.IsType<AgentEntry>(Named<ComboBox>(window, "AgentBox").SelectedItem).Plugin.Id);
        Assert.Equal("big", Assert.IsType<AgentOption>(Named<ComboBox>(window, "ModelBox").SelectedItem).Value);
        Assert.Equal("max", Assert.IsType<AgentOption>(Named<ComboBox>(window, "EffortBox").SelectedItem).Value);
        await second.Chat.PostAsync("hello");
        Assert.Equal(("big", "max"), (StartedOptions(second.Chat).Model, StartedOptions(second.Chat).Effort));
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task AValueThatCannotBeSavedDoesNotBlockTheOtherSettings()
    {
        Store.Save(new AppSettings { PluginSettings = new() { ["shell-game"] = new() { ["limit"] = System.Text.Json.JsonSerializer.SerializeToElement(3) } } });
        var (shell, window) = await OpenSettingsPage();
        PluginBox(window, "limit").Text = "NaN";
        Assert.Contains("must be a number", shell.Settings.PluginGroups.SelectMany(group => group.Settings).Single(row => row.Key == "limit").Error);
        PickLanguage(shell, window, "Polski");
        Assert.Equal("pl", Store.Load().AgentLanguage);
        PluginBox(window, "limit").Text = "nope";
        Press(HotkeyBox(window, "ToggleVisibility"), Key.I, KeyModifiers.Control | KeyModifiers.Shift);
        PickLanguage(shell, window, "Deutsch");

        var saved = Store.Load();
        Assert.Equal("de", saved.AgentLanguage);
        Assert.Equal(3, saved.PluginSettings["shell-game"]["limit"].GetInt32());
        Assert.Equal("Ctrl+Shift+O", saved.OverlayHotkeys["ToggleVisibility"]);
        var rows = shell.Settings.PluginGroups.SelectMany(group => group.Settings);
        Assert.Contains("must be a number", rows.Single(row => row.Key == "limit").Error);
        Assert.Contains("already used", shell.Settings.Hotkeys.Single(row => row.Id == "ToggleVisibility").Error);

        Press(HotkeyBox(window, "ToggleInteraction"), Key.O, KeyModifiers.Control | KeyModifiers.Alt);
        saved = Store.Load();
        Assert.Equal("Ctrl+Shift+I", saved.OverlayHotkeys["ToggleVisibility"]);
        Assert.Equal("Ctrl+Alt+O", saved.OverlayHotkeys["ToggleInteraction"]);
        Assert.All(shell.Settings.Hotkeys, row => Assert.Null(row.Error));
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task HotkeysWaitForAnUnreadableStoredOneAndAnotherPressClearsACaptureError()
    {
        Store.Save(new AppSettings { OverlayHotkeys = new() { ["ToggleVisibility"] = "NotAHotkey" } });
        var (shell, window) = await OpenSettingsPage();
        var interaction = shell.Settings.Hotkeys.Single(row => row.Id == "ToggleInteraction");
        Press(HotkeyBox(window, "ToggleInteraction"), Key.F9, KeyModifiers.Control);
        Assert.Equal("Not saved until the other hotkeys are fixed.", interaction.Error);
        Assert.False(Store.Load().OverlayHotkeys.ContainsKey("ToggleInteraction"));

        Press(HotkeyBox(window, "ToggleVisibility"), Key.F8, KeyModifiers.Alt);
        Assert.Equal("Ctrl+F9", Store.Load().OverlayHotkeys["ToggleInteraction"]);
        Assert.All(shell.Settings.Hotkeys, row => Assert.Null(row.Error));

        Press(HotkeyBox(window, "ToggleInteraction"), Key.F9, KeyModifiers.None);
        Assert.Contains("must include", interaction.Error);
        Press(HotkeyBox(window, "ToggleInteraction"), Key.F9, KeyModifiers.Control);
        Assert.Null(interaction.Error);
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task OnlyOverlayChangesAndReloadRestartTheOverlay()
    {
        var (shell, window) = await OpenSettingsPage();
        var applied = 0;
        shell.Settings.OverlaySettingsChanged += () => applied++;
        PickLanguage(shell, window, "Deutsch");
        PluginBox(window, "testPath").Text = @"D:\Games";
        shell.Chat.SelectedAgent = Assert.Single(shell.Host.Agents);
        Assert.Equal(0, applied);
        OverlayBox(window).IsChecked = true;
        Press(HotkeyBox(window, "ToggleVisibility"), Key.F8, KeyModifiers.Alt);
        shell.Settings.ReloadCommand.Execute(null);
        Assert.Equal(3, applied);
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task FailedSaveIsShownAndTheNextChangeSavesEverything()
    {
        var (shell, window) = await OpenSettingsPage();
        Directory.CreateDirectory(Store.FilePath);
        PickLanguage(shell, window, "Polski");
        Assert.Contains($"Cannot save {Store.FilePath}", shell.Settings.Error);
        Directory.Delete(Store.FilePath);
        OverlayBox(window).IsChecked = true;
        Assert.Null(shell.Settings.Error);
        Assert.Equal(("pl", true), (Store.Load().AgentLanguage, Store.Load().OverlayEnabled));
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task UnreadableSettingsDisableEditingAndReloadDoesNotWrite()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, "{");
        var (shell, window) = await OpenSettingsPage();
        Assert.Contains("Cannot read", shell.Settings.Error);
        Assert.False(LanguageBox(window).IsEffectivelyEnabled);
        Assert.False(OverlayBox(window).IsEffectivelyEnabled);

        const string repaired = "{\"agentLanguage\":\"fr\",\"overlayEnabled\":true}";
        File.WriteAllText(Store.FilePath, repaired);
        shell.Settings.ReloadCommand.Execute(null);
        window.UpdateLayout();
        Assert.Null(shell.Settings.Error);
        Assert.True(LanguageBox(window).IsEffectivelyEnabled);
        Assert.Equal(repaired, File.ReadAllText(Store.FilePath));
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task TwoRunningAppsKeepEachOthersChanges()
    {
        var (first, firstWindow) = await OpenSettingsPage();
        var (second, secondWindow) = await OpenSettingsPage();
        PickLanguage(first, firstWindow, "Русский");
        Press(HotkeyBox(firstWindow, "ToggleVisibility"), Key.F8, KeyModifiers.Alt);
        PluginBox(firstWindow, "testPath").Text = @"D:\First";

        OverlayBox(secondWindow).IsChecked = true;
        Press(HotkeyBox(secondWindow, "ToggleInteraction"), Key.F9, KeyModifiers.Control);
        second.Chat.SelectedAgent = Assert.Single(second.Host.Agents);
        await second.Chat.StartCommand.ExecuteAsync(null);

        var saved = Store.Load();
        Assert.Equal(("ru", true, "shell-agent"), (saved.AgentLanguage, saved.OverlayEnabled, saved.SelectedAgentPluginId));
        Assert.Equal("Alt+F8", saved.OverlayHotkeys["ToggleVisibility"]);
        Assert.Equal("Ctrl+F9", saved.OverlayHotkeys["ToggleInteraction"]);
        Assert.Equal(@"D:\First", PluginSettingsFile.ReadText("shell-game", "testPath", root));
        Assert.Equal("Русский", Assert.IsType<AgentLanguage>(LanguageBox(secondWindow).SelectedItem).DisplayName);
        await Exit(secondWindow);
        await Exit(firstWindow);
    }

    [Fact]
    public void ChangesMadeAtTheSameTimeByTwoAppsAreBothKept()
    {
        var first = new SettingsViewModel(Store);
        var second = new SettingsViewModel(Store);
        using var together = new Barrier(2);
        var cancellation = TestContext.Current.CancellationToken;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var language = first.Languages[1 + attempt % 2];
            var overlay = attempt % 2 == 0;
            var other = new Thread(() => { together.SignalAndWait(cancellation); second.OverlayEnabled = overlay; });
            other.Start();
            together.SignalAndWait(cancellation);
            first.SelectedLanguage = language;
            other.Join();
            var saved = Store.Load();
            Assert.Equal((language.Code, overlay), (saved.AgentLanguage, saved.OverlayEnabled));
        }
    }

    [AvaloniaFact]
    public async Task AnEffortPickKeepsTheModelAnotherAppPicked()
    {
        Store.Save(new AppSettings { SelectedAgentPluginId = "shell-agent" });
        var (first, firstWindow) = await OpenSettingsPage();
        var (second, secondWindow) = await OpenSettingsPage();
        await first.Settings.Agents!.Entries[0].Loaded;
        await second.Settings.Agents!.Entries[0].Loaded;

        first.Chat.PickedModel = first.Chat.ModelOptions.Single(option => option.Value == "big");
        second.Chat.PickedEffort = second.Chat.EffortOptions.Single(option => option.Value == "high");

        Assert.Equal(new AgentChoice { Model = "big", Effort = "high" }, Store.Load().Agents["shell-agent"]);
        Assert.Equal("big", second.Chat.PickedModel!.Value);
        await Exit(secondWindow);
        await Exit(firstWindow);
    }

    [AvaloniaFact]
    public async Task AHotkeyAnotherAppAlreadyTookIsNotSaved()
    {
        Store.Save(new AppSettings { OverlayHotkeys = new() { ["Extra"] = "Ctrl+F2" } });
        var (first, firstWindow) = await OpenSettingsPage();
        var (second, secondWindow) = await OpenSettingsPage();
        string? Error(string id) => second.Settings.Hotkeys.Single(row => row.Id == id).Error;
        Press(HotkeyBox(firstWindow, "ToggleVisibility"), Key.F9, KeyModifiers.Control);
        Press(HotkeyBox(secondWindow, "ToggleInteraction"), Key.F9, KeyModifiers.Control);
        Assert.Contains("already used", Error("ToggleInteraction"));

        Press(HotkeyBox(secondWindow, "Extra"), Key.F2, KeyModifiers.Alt);
        Assert.Equal("Not saved until the other hotkeys are fixed.", Error("Extra"));
        var saved = Store.Load().OverlayHotkeys;
        Assert.Equal("Ctrl+F9", saved["ToggleVisibility"]);
        Assert.Equal("Ctrl+F2", saved["Extra"]);
        Assert.False(saved.ContainsKey("ToggleInteraction"));

        Press(HotkeyBox(secondWindow, "ToggleInteraction"), Key.F3, KeyModifiers.Alt);
        saved = Store.Load().OverlayHotkeys;
        Assert.Equal(("Ctrl+F9", "Alt+F3", "Alt+F2"), (saved["ToggleVisibility"], saved["ToggleInteraction"], saved["Extra"]));
        await Exit(secondWindow);
        await Exit(firstWindow);
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task AnAgentPickThatCouldNotBeSavedIsWrittenLater(bool unreadable, bool reload)
    {
        Store.Save(new AppSettings { SelectedAgentPluginId = "removed-agent" });
        var (shell, window) = await OpenSettingsPage();
        File.Delete(Store.FilePath);
        Directory.CreateDirectory(Store.FilePath);
        if (unreadable) shell.Settings.ReloadCommand.Execute(null);
        shell.Chat.SelectedAgent = Assert.Single(shell.Host.Agents);
        Assert.NotNull(shell.Settings.Error);
        Directory.Delete(Store.FilePath);
        if (reload)
        {
            shell.Settings.ReloadCommand.Execute(null);
            Assert.Equal("shell-agent", Store.Load().SelectedAgentPluginId);
        }
        window.UpdateLayout();

        PickLanguage(shell, window, "Deutsch");
        Assert.Equal(("shell-agent", "de"), (Store.Load().SelectedAgentPluginId, Store.Load().AgentLanguage));
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task AFailedWriteIsShownOnTheChatPage()
    {
        var (shell, window) = await OpenSettingsPage();
        shell.SelectedPage = shell.Pages.Single(page => page.Content == shell.Chat);
        window.UpdateLayout();
        Directory.CreateDirectory(Store.FilePath);
        Named<ComboBox>(window, "AgentBox").SelectedItem = Assert.Single(shell.Chat.OfferedAgents);
        await shell.Chat.StartCommand.ExecuteAsync(null);
        window.UpdateLayout();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), block =>
            block.IsEffectivelyVisible && block.Text?.StartsWith($"Cannot save {Store.FilePath}", StringComparison.Ordinal) == true);
        await Exit(window);
    }

    [AvaloniaFact]
    public async Task NoSessionStartsWhileTheSettingsCannotBeRead()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, "{");
        var (shell, window) = await OpenSettingsPage();
        shell.Chat.SelectedAgent = Assert.Single(shell.Host.Agents);
        Assert.False(shell.Chat.StartCommand.CanExecute(null));
        Assert.Throws<InvalidOperationException>(() => { _ = shell.Chat.PostAsync("hello"); });
        Assert.Contains($"Cannot read {Store.FilePath}", shell.Settings.Error);
        Assert.False(File.Exists(WorkspaceFile("starts.txt")));
        await Exit(window);
    }

    /// <summary>The first text is what the app wrote before the language and model settings existed.</summary>
    [AvaloniaTheory]
    [InlineData("""
        {
          "selectedAgentPluginId": null,
          "overlayEnabled": true,
          "overlayHotkeys": { "ToggleVisibility": "Ctrl\u002BShift\u002BO", "ToggleInteraction": "Ctrl\u002BShift\u002BI" },
          "pluginSettings": { "claude": {}, "eu5": {} }
        }
        """, "Auto")]
    [InlineData("""
        {
          "selectedAgentPluginId": "shell-agent",
          "overlayEnabled": true,
          "agentLanguage": "ru",
          "agents": { "shell-agent": { "model": "big", "effort": null } },
          "overlayHotkeys": { "ToggleVisibility": "Alt\u002BF8", "ToggleInteraction": "Ctrl\u002BShift\u002BI" },
          "pluginSettings": { "claude": {}, "eu5": { "installPath": "D:\\Games\\EU5" }, "codex": {} }
        }
        """, "Русский")]
    public async Task SettingsFilesWrittenByTheAppStillLoad(string content, string language)
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Store.FilePath, content);
        var (shell, window) = await OpenSettingsPage();
        Assert.Null(shell.Settings.Error);
        Assert.Equal(language, Assert.IsType<AgentLanguage>(LanguageBox(window).SelectedItem).DisplayName);
        Assert.True(OverlayBox(window).IsChecked);
        Assert.Equal(content, File.ReadAllText(Store.FilePath));
        await Exit(window);
    }
}
