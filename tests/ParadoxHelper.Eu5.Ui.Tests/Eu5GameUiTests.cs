using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Tests.Install;
using ParadoxHelper.Eu5.Ui;

namespace ParadoxHelper.Eu5.Ui.Tests;

public sealed class Eu5GameUiTests
{
    [AvaloniaFact]
    public async Task ViewsBindAgainstSnapshotAndShareOneWatcher()
    {
        using var fixture = new UiFixture();
        fixture.Save("previous.eu5", 1);
        fixture.Save();
        var context = new RecordingContext();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, context, new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });
        var main = Assert.IsType<Eu5MainView>(ui.CreateMainView(fixture.Plugin, context));
        var overlay = Assert.IsType<Eu5OverlayView>(ui.CreateOverlayView(fixture.Plugin, context));
        var overlayAgain = Assert.IsType<Eu5OverlayView>(ui.CreateOverlayView(fixture.Plugin, context));
        await session.RefreshTask;
        Assert.Same(session, main.DataContext);
        Assert.Same(session, overlay.DataContext);
        Assert.Same(session, overlayAgain.DataContext);
        Assert.Equal(1, session.WatcherStarts);
        Assert.True(session.HasData);
        Assert.Null(session.Error);
        Assert.Contains(session.KeyMetrics, row => row.Title == "Treasury" && row.Value.Contains("197,468.6"));
        Assert.NotEmpty(session.GoalChecks);
        Assert.NotEmpty(session.HealthAlerts);
        Assert.Contains("latest.eu5", session.DataAge);
        Assert.Contains("1530.4.1", session.DataAge);
        Assert.NotNull(main.FindControl<TextBlock>("DataAgeText"));
        Assert.NotNull(overlay.FindControl<TextBlock>("OverlayAgeText"));
        Assert.Equal("eu5", ui.GameId);

        var window = new Window { Content = main, Width = 650, Height = 500 };
        window.Show();
        window.UpdateLayout();
        var metricRows = main.FindControl<ItemsControl>("KeyMetricsList")!.GetVisualDescendants().OfType<Grid>()
            .Where(grid => grid.DataContext is MetricRow && grid.ColumnDefinitions.Count == 2).ToArray();
        Assert.NotEmpty(metricRows);
        var valueStart = Assert.Single(metricRows.Select(grid => grid.Children[1].Bounds.X).Distinct());
        var longestLabel = metricRows.Max(grid => grid.Children[0].DesiredSize.Width);
        Assert.Equal(longestLabel + 12, valueStart, 1);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ZeroManpowerMaximumReadsAsANormalState()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "monarchy_player.eu5"));
        fixture.MeltOverride = _ => new StringReader(text);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;

        Assert.Contains(session.KeyMetrics, row => row is { Title: "Manpower", Value: "0 (nothing in the country produces manpower now)" });
        Assert.Contains(session.KeyMetrics, row => row is { Title: "War exhaustion", Value: "0" });
    }

    [AvaloniaFact]
    public async Task DashboardShowsPopulationLeviesAndRegularArmy()
    {
        using var install = new GameInstallFixture();
        using var fixture = new UiFixture(installPath: () => install.Install.Root);
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "levies.eu5"));
        var previous = fixture.Save("previous.eu5", 1);
        fixture.Save();
        // Three levies fewer in the older save, which rounds to the same number.
        var older = text.Replace("culture=10 size=100 }", "culture=10 size=99.8 }");
        Assert.NotEqual(text, older);
        fixture.MeltOverride = path => new StringReader(path == previous ? older : text);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;

        string Value(string title) => session.KeyMetrics.Single(row => row.Title == title).Value;
        Assert.Equal("434,250", Value("Population"));
        Assert.Equal("≈ 2,080 (38% of maximum)", Value("Levies available to raise"));
        Assert.Equal("1,250 troops", Value("Regular army"));
        Assert.Equal("1,396 of 20,429 maximum", Value("Manpower"));
        Assert.Contains(session.ComparisonMetrics, row => row is { Title: "Levies available to raise", Value: "≈ 2,080 → ≈ 2,080 (+0)" });
    }

    [AvaloniaFact]
    public async Task DashboardGoalsAndHealthSayWhichDataIsMissing()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "monarchy_player.eu5"))
            .Replace("currency_data=", "unused=");
        fixture.MeltOverride = _ => new StringReader(text);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        session.SelectedGoal = session.Goals.Single(goal => goal.Id == "prepare-for-war");

        Assert.Contains(session.KeyMetrics, row => row is { Title: "Manpower", Value: "— (manpower is missing from the save)" });
        Assert.Contains(session.KeyMetrics, row => row is { Title: "Population", Value: "— (population is missing from the save)" });
        Assert.Contains(session.KeyMetrics, row => row is { Title: "Regular army", Value: "— (regular army is missing from the save)" });
        Assert.Contains(session.KeyMetrics, row => row.Title == "Levies available to raise" && row.Value.StartsWith("— ("));
        Assert.Contains(session.KeyMetrics, row => row is { Title: "War exhaustion", Value: "— (war exhaustion is missing from the save)" });
        Assert.DoesNotContain(session.KeyMetrics, row => row.Value == "—");
        Assert.Contains(session.KeyMetrics, row => row is { Title: "Loans", Value: "— (the save has no loan data)" });
        Assert.StartsWith("Not checked: the save has no loan data. ", session.HealthAlerts.Single(row => row.Id == "outstanding-loans").Tip);
        Assert.All(session.GoalChecks.Concat(session.HealthAlerts).Where(row => row.Outcome == "Unknown"),
            row => Assert.StartsWith("Not checked: ", row.Tip));
    }

    [AvaloniaFact]
    public async Task MissingSavesShowErrorWithoutPartialData()
    {
        using var fixture = new UiFixture();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        Assert.False(session.HasData);
        Assert.Contains("No EU5 saves", session.Error);
        Assert.Empty(session.KeyMetrics);
        Assert.Equal("No save loaded", session.DataAge);
    }

    [AvaloniaFact]
    public async Task MeltFailureShowsErrorWithoutPartialData()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        fixture.MeltOverride = _ => throw new InvalidOperationException("melt exploded");
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        Assert.False(session.HasData);
        Assert.Contains("melt exploded", session.Error);
        Assert.Empty(session.KeyMetrics);
    }

    [AvaloniaFact]
    public async Task CopyErrorPutsVisibleErrorOnClipboard()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        fixture.MeltOverride = _ => throw new InvalidOperationException("melt exploded");
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });
        var main = Assert.IsType<Eu5MainView>(ui.CreateMainView(fixture.Plugin, new RecordingContext()));
        await session.RefreshTask;
        Assert.True(session.HasError);
        var window = new Window { Width = 800, Height = 400, Content = main };
        window.Show();
        try
        {
            var button = main.FindControl<Button>("CopyErrorButton")
                ?? throw new InvalidOperationException("Copy error button is missing.");
            Assert.True(button.IsVisible);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PumpCopy(session);
            Assert.Equal(Eu5ErrorClipboard.CopiedMessage, session.CopyErrorStatus);
            var clipboard = TopLevel.GetTopLevel(window)?.Clipboard
                ?? throw new InvalidOperationException("Headless clipboard is unavailable.");
            Assert.Equal(session.Error, await clipboard.TryGetTextAsync());
            var status = main.FindControl<TextBlock>("CopyErrorStatusText")
                ?? throw new InvalidOperationException("Copy error status text is missing.");
            Assert.True(status.IsVisible);
            Assert.Equal(Eu5ErrorClipboard.CopiedMessage, status.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public async Task CopyErrorReportsUnavailableClipboard()
    {
        Assert.Equal(
            Eu5ErrorClipboard.UnavailableMessage,
            await Eu5ErrorClipboard.CopyAsync(null, "melt exploded"));
    }

    private static async Task PumpCopy(Eu5Session session)
    {
        for (var i = 0; i < 40 && session.CopyErrorStatus is null; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(25);
        }
    }

    [AvaloniaFact]
    public async Task GoalSelectionPersistsAndCorruptFileIsReported()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var path = Path.Combine(fixture.Root, "ui-state.json");
        var context = new RecordingContext();
        var ui = new Eu5GameUi();
        using (var session = ui.GetSession(fixture.Plugin, context, new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(path),
            SaveGamesDirectory = fixture.Root
        }))
        {
            ui.CreateMainView(fixture.Plugin, context);
            await session.RefreshTask;
            session.SelectedGoal = Eu5Rules.Goals.Single(goal => goal.Id == "expand");
            Assert.Equal("expand", new Eu5UiStateStore(path).LoadSelectedGoalId());
        }

        var uiAgain = new Eu5GameUi();
        using var restored = uiAgain.GetSession(fixture.Plugin, context, new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(path),
            SaveGamesDirectory = fixture.Root
        });
        Assert.Equal("expand", restored.SelectedGoal?.Id);

        File.WriteAllText(path, "{not json");
        var uiCorrupt = new Eu5GameUi();
        using var corrupt = uiCorrupt.GetSession(fixture.Plugin, context, new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(path),
            SaveGamesDirectory = fixture.Root
        });
        Assert.Contains(path, corrupt.StateError);
        Assert.Null(corrupt.SelectedGoal);
        var overlay = uiCorrupt.CreateOverlayView(fixture.Plugin, context)!;
        await corrupt.RefreshTask;
        Assert.Empty(corrupt.GoalChecks);
        var error = overlay.FindControl<TextBlock>("OverlayStateError")!;
        Assert.True(error.IsVisible);
        Assert.Contains(path, error.Text);
        Assert.Equal("{not json", File.ReadAllText(path));
    }

    [AvaloniaFact]
    public async Task GoalThatCannotBeSavedIsReported()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var path = Path.Combine(fixture.Root, "ui-state.json");
        var context = new RecordingContext();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, context, new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(path),
            SaveGamesDirectory = fixture.Root
        });
        var window = new Window { Width = 800, Height = 700, Content = ui.CreateMainView(fixture.Plugin, context) };
        window.Show();
        await session.RefreshTask;
        window.UpdateLayout();
        var sections = window.GetVisualDescendants().OfType<TabControl>().Single();
        sections.SelectedIndex = 1;
        window.UpdateLayout();
        var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(control => control.Name == "GoalPicker");

        Directory.CreateDirectory(path);
        picker.SelectedItem = Eu5Rules.Goals.Single(goal => goal.Id == "expand");
        Assert.Contains($"Cannot save {path}", session.StateError);

        Directory.Delete(path);
        picker.SelectedItem = Eu5Rules.Goals.Single(goal => goal.Id == "get-out-of-debt");
        Assert.Null(session.StateError);
        Assert.Equal("get-out-of-debt", new Eu5UiStateStore(path).LoadSelectedGoalId());
        window.Close();

        File.Delete(path);
        Directory.CreateDirectory(path);
        using var unreadable = new Eu5GameUi().GetSession(fixture.Plugin, context, new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(path),
            SaveGamesDirectory = fixture.Root
        });
        Assert.Contains(path, unreadable.StateError);
        Assert.Null(unreadable.SelectedGoal);
    }

    [AvaloniaFact]
    public void RetiredGoalSelectsNothingAndIsReported()
    {
        using var fixture = new UiFixture();
        new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")).SaveSelectedGoalId("retired-goal");
        using var session = new Eu5GameUi().GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        Assert.Null(session.SelectedGoal);
        Assert.Contains("retired-goal", session.StateError);
    }

    [AvaloniaFact]
    public async Task QuickPromptSendsTheChecksOfItsOwnGoal()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var context = new RecordingContext();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, context, Options(fixture));
        ui.CreateMainView(fixture.Plugin, context);
        await session.RefreshTask;

        session.SelectedGoal = session.Goals.Single(goal => goal.Id == "expand");
        await session.SendQuickPromptCommand.ExecuteAsync("economy-debt");
        session.SelectedGoal = session.Goals.Single(goal => goal.Id == "get-out-of-debt");
        await session.AskAdvisorCommand.ExecuteAsync(null);

        Assert.Equal(context.Prompts[1], context.Prompts[0]);
        var own = session.GoalChecks.Where(row => row.Outcome != "Passed").ToArray();
        Assert.NotEmpty(own);
        Assert.All(own, row => Assert.Contains($"{row.Title}. {row.Tip}", context.Prompts[0]));
    }

    [AvaloniaFact]
    public async Task QuickPromptReachesContextAndBusyErrorIsShown()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var context = new RecordingContext();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, context, new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = fixture.Root
        });
        ui.CreateMainView(fixture.Plugin, context);
        await session.RefreshTask;
        await session.SendQuickPromptCommand.ExecuteAsync("economy-debt");
        var prompt = Assert.Single(context.Prompts);
        Assert.Contains("playbook: economy-debt", prompt);
        Assert.Contains("Data age:", prompt);
        context.Busy = true;
        await session.AskAdvisorCommand.ExecuteAsync(null);
        Assert.Equal(2, context.Prompts.Count);
        Assert.Equal([true, false], context.StartNewSession);
        Assert.Contains("already running", session.AgentError);
        Assert.True(session.HasAgentError);
    }

    [AvaloniaFact]
    public async Task EveryCatalogPromptHasAButtonThatSendsAnExistingPlaybook()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var context = new RecordingContext();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, context, Options(fixture));
        var view = ui.CreateMainView(fixture.Plugin, context);
        await session.RefreshTask;
        var window = new Window { Content = view, Width = 650, Height = 250 };
        window.Show();
        view.GetVisualDescendants().OfType<TabControl>().First().SelectedIndex = 5;
        window.UpdateLayout();
        var buttons = view.FindControl<ItemsControl>("PromptsList")!.GetVisualDescendants().OfType<Button>().ToArray();

        Assert.Equal(Eu5Session.PromptCatalog.Select(prompt => prompt.Title), buttons.Select(button => button.Content));
        var scroll = view.FindControl<ScrollViewer>("QuickPromptsScroll")!;
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        scroll.ScrollToEnd();
        window.UpdateLayout();
        Assert.True(scroll.Offset.Y > 0);
        var button = buttons.Single(button => (string?)button.Content == "Become a great power");
        button.Command!.Execute(button.CommandParameter);
        Assert.Contains("playbook: great-power", Assert.Single(context.Prompts));
        Assert.True(Assert.Single(context.StartNewSession));
        window.Close();

        var guide = Path.Combine(FindRepository(), "skills", "shared", "eu5-advisor");
        Assert.All(Eu5Session.PromptCatalog, prompt =>
        {
            Assert.True(File.Exists(Path.Combine(guide, "references", prompt.Playbook + ".md")), prompt.Playbook);
            Assert.Contains($"references/{prompt.Playbook}.md", File.ReadAllText(Path.Combine(guide, "GUIDE.md")));
        });
    }

    private static string FindRepository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ParadoxHelper.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("ParadoxHelper.slnx was not found above the test folder.");
    }

    [AvaloniaFact]
    public async Task DataAgeUsesCompactUnits()
    {
        using var fixture = new UiFixture();
        fixture.Save("latest.eu5", 2);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        Assert.Contains("2 d ago", session.DataAge);
        Assert.DoesNotContain(" h ago", session.DataAge);
    }

    [AvaloniaFact]
    public async Task RunningGameRefreshesOncePerIntervalWithoutOverlap()
    {
        using var fixture = new UiFixture(gameRunning: true);
        fixture.Save();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(50)));
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        var starts = session.RefreshStarts;
        await WaitUntil(() => session.RefreshStarts > starts, TimeSpan.FromSeconds(3));
        Assert.True(session.HasData);
        Assert.Null(session.Error);

        var entered = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);
        fixture.MeltOverride = _ =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(5));
            return new StringReader(fixture.Text);
        };
        var path = fixture.Save();
        File.WriteAllText(path, "fixture save changed");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2));
        var refresh = session.RefreshCommand.ExecuteAsync(null);
        await WaitUntil(() => entered.IsSet && session.IsLoading, TimeSpan.FromSeconds(3));
        var loadingStarts = session.RefreshStarts;
        await PumpFor(TimeSpan.FromMilliseconds(600));
        Assert.Equal(loadingStarts, session.RefreshStarts);
        release.Set();
        await refresh;
        await session.RefreshTask;
        Assert.True(session.HasData);
        Assert.Null(session.Error);
    }

    [AvaloniaFact]
    public async Task StoppedGameDoesNotMinuteRefresh()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(50)));
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        var starts = session.RefreshStarts;
        await PumpFor(TimeSpan.FromMilliseconds(700));
        Assert.Equal(starts, session.RefreshStarts);
        await session.RefreshCommand.ExecuteAsync(null);
        Assert.True(session.RefreshStarts > starts);
    }

    [AvaloniaFact]
    public async Task NewSaveIsLoadedWithoutRefresh()
    {
        using var fixture = new UiFixture();
        fixture.Save("first.eu5", 1);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        Assert.Contains("first.eu5", session.DataAge);
        fixture.Save("second.eu5");
        await WaitUntil(() => session.DataAge.Contains("second.eu5"), TimeSpan.FromSeconds(10));
        await session.RefreshTask;
    }

    [AvaloniaFact]
    public async Task SaveFolderCreatedAfterStartIsWatched()
    {
        using var fixture = new UiFixture();
        fixture.Save("first.eu5", 1);
        var watched = Path.Combine(fixture.Root, "watched");
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            SaveGamesDirectory = watched
        });
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        Assert.Equal(0, session.WatcherStarts);
        Directory.CreateDirectory(watched);
        await session.RefreshCommand.ExecuteAsync(null);
        await session.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(1, session.WatcherStarts);
        var starts = session.RefreshStarts;
        File.WriteAllText(Path.Combine(watched, "new.eu5"), "fixture save");
        await WaitUntil(() => session.RefreshStarts > starts, TimeSpan.FromSeconds(10));
        await session.RefreshTask;
    }

    [AvaloniaFact]
    public async Task WatcherFailureIsShownNextToOtherErrors()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var watched = Path.Combine(fixture.Root, "watched");
        Directory.CreateDirectory(watched);
        var state = Path.Combine(fixture.Root, "ui-state.json");
        File.WriteAllText(state, "{not json");
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), new Eu5SessionOptions
        {
            Store = new Eu5UiStateStore(state),
            SaveGamesDirectory = watched
        });
        var main = (Eu5MainView)ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        Directory.Delete(watched);
        var error = main.FindControl<TextBlock>("WatcherErrorText")!;
        await WaitUntil(() => error.IsVisible, TimeSpan.FromSeconds(10));
        Assert.Contains("use Refresh", error.Text);
        Assert.Contains(state, session.VisibleErrorText);
        Assert.Contains(error.Text!, session.VisibleErrorText);
    }

    [AvaloniaFact]
    public async Task PassedChecksAreStruckThrough()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        var main = (Eu5MainView)ui.CreateMainView(fixture.Plugin, new RecordingContext());
        var overlay = (Eu5OverlayView)ui.CreateOverlayView(fixture.Plugin, new RecordingContext())!;
        await session.RefreshTask;
        session.SelectedGoal = Eu5Rules.Goals.Single(goal => goal.Id == "get-out-of-debt");
        var window = new Window { Width = 1000, Height = 1200, Content = main };
        var overlayWindow = new Window { Width = 480, Height = 600, Content = overlay };
        window.Show();
        overlayWindow.Show();
        try
        {
            var tabs = main.FindControl<TabControl>("Sections")!;
            foreach (var (header, list, rows) in new[]
            {
                ("Goals", "GoalChecksList", session.GoalChecks),
                ("Health", "HealthList", session.HealthAlerts)
            })
            {
                tabs.SelectedItem = tabs.Items.OfType<TabItem>().Single(tab => (string?)tab.Header == header);
                window.UpdateLayout();
                AssertStruckThrough(main.FindControl<ItemsControl>(list)!, rows);
            }
            overlayWindow.UpdateLayout();
            AssertStruckThrough(overlay.FindControl<ItemsControl>("OverlayChecks")!, session.GoalChecks);
        }
        finally
        {
            overlayWindow.Close();
            window.Close();
        }
    }

    private static void AssertStruckThrough(ItemsControl list, IReadOnlyCollection<RuleRow> rows)
    {
        Assert.Contains(rows, row => row.Outcome == "Passed");
        Assert.Contains(rows, row => row.Outcome == "Failed");
        foreach (var row in rows)
        {
            var title = Assert.Single(list.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == row.Title);
            Assert.Equal(row.Outcome == "Passed", title.TextDecorations?.Any(item => item.Location == TextDecorationLocation.Strikethrough) == true);
        }
    }

    [AvaloniaFact]
    public async Task SaveDiffFollowsNewSavesUntilAPairIsPicked()
    {
        using var fixture = new UiFixture();
        fixture.Save("a.eu5", 4);
        fixture.Save("b.eu5", 3);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        var window = new Window { Content = ui.CreateMainView(fixture.Plugin, new RecordingContext()) };
        window.Show();
        try
        {
            await session.RefreshTask;
            Assert.Equal(("a.eu5", "b.eu5"), (session.OlderSave, session.NewerSave));

            fixture.Save("c.eu5", 2);
            await session.RefreshCommand.ExecuteAsync(null);
            Assert.Equal(("b.eu5", "c.eu5"), (session.OlderSave, session.NewerSave));

            session.OlderSave = "a.eu5";
            fixture.Save("d.eu5", 1);
            await session.RefreshCommand.ExecuteAsync(null);
            Assert.Contains("d.eu5", session.DataAge);
            Assert.Equal(("a.eu5", "c.eu5"), (session.OlderSave, session.NewerSave));

            fixture.MeltOverride = _ => throw new IOException("save is being written");
            var unreadable = fixture.Save("e.eu5");
            await session.RefreshCommand.ExecuteAsync(null);
            Assert.NotNull(session.Error);
            File.Delete(unreadable);
            fixture.MeltOverride = null;
            await session.RefreshCommand.ExecuteAsync(null);
            Assert.Null(session.Error);
            Assert.Equal(("a.eu5", "c.eu5"), (session.OlderSave, session.NewerSave));

            File.Delete(Path.Combine(fixture.Root, "a.eu5"));
            await session.RefreshCommand.ExecuteAsync(null);
            Assert.Null(session.ComparisonError);
            Assert.Equal(("c.eu5", "d.eu5"), (session.OlderSave, session.NewerSave));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task PairPickedDuringRefreshIsKept()
    {
        using var fixture = new UiFixture();
        fixture.Save("oldest.eu5", 5);
        var older = fixture.Save("older.eu5", 3);
        fixture.Save("newer.eu5", 2);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;

        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        fixture.MeltOverride = path =>
        {
            if (path == older)
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            }
            return new StringReader(fixture.Text);
        };
        File.WriteAllText(older, "fixture save changed");
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-3));
        var refresh = session.RefreshCommand.ExecuteAsync(null);
        await WaitUntil(() => entered.IsSet, TimeSpan.FromSeconds(5));
        session.ComparisonMetrics.Clear();
        session.OlderSave = "oldest.eu5";
        release.Set();
        await refresh;
        Assert.Equal(("oldest.eu5", "newer.eu5"), (session.OlderSave, session.NewerSave));
        await WaitUntil(() => session.ComparisonMetrics.Count > 0, TimeSpan.FromSeconds(5));
        Assert.Null(session.ComparisonError);
    }

    [AvaloniaTheory]
    [InlineData(null, "oldest.eu5", "newer.eu5", "latest.eu5")]
    [InlineData("pinned.eu5", "oldest.eu5", "pinned.eu5", "newer.eu5")]
    [InlineData("pinned.eu5", "older.eu5", "pinned.eu5", "newer.eu5")]
    public async Task SavePickedDuringRefreshAndDeletedFallsBackToThePreviousChoice(string? pinned, string picked, string older, string newer)
    {
        using var fixture = new UiFixture();
        fixture.Save("oldest.eu5", 5);
        fixture.Save("pinned.eu5", 4);
        fixture.Save("older.eu5", 3);
        fixture.Save("newer.eu5", 2);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        if (pinned is not null)
        {
            session.OlderSave = pinned;
            await session.RefreshCommand.ExecuteAsync(null);
        }

        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        fixture.MeltOverride = _ =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return new StringReader(fixture.Text);
        };
        fixture.Save("latest.eu5", 1);
        var refresh = session.RefreshCommand.ExecuteAsync(null);
        await WaitUntil(() => entered.IsSet, TimeSpan.FromSeconds(5));
        session.OlderSave = picked;
        File.Delete(Path.Combine(fixture.Root, picked));
        release.Set();
        await refresh;
        Assert.Equal((older, newer), (session.OlderSave, session.NewerSave));
        Assert.Null(session.ComparisonError);
        Assert.NotEmpty(session.ComparisonMetrics);
        await session.RefreshCommand.ExecuteAsync(null);
        Assert.Equal((older, newer), (session.OlderSave, session.NewerSave));
    }

    [AvaloniaFact]
    public async Task ReturningToTheLatestPairDuringRefreshFollowsNewSaves()
    {
        using var fixture = new UiFixture();
        fixture.Save("oldest.eu5", 5);
        fixture.Save("older.eu5", 4);
        var newer = fixture.Save("newer.eu5", 3);
        var latest = fixture.Save("latest.eu5", 2);
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        ui.CreateMainView(fixture.Plugin, new RecordingContext());
        await session.RefreshTask;
        session.NewerSave = "newer.eu5";
        session.OlderSave = "older.eu5";
        File.Delete(latest);
        await session.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(("older.eu5", "newer.eu5"), (session.OlderSave, session.NewerSave));

        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        fixture.MeltOverride = _ =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return new StringReader(fixture.Text);
        };
        File.WriteAllText(newer, "fixture save changed");
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddDays(-3));
        var refresh = session.RefreshCommand.ExecuteAsync(null);
        await WaitUntil(() => entered.IsSet, TimeSpan.FromSeconds(5));
        session.OlderSave = "oldest.eu5";
        session.OlderSave = "older.eu5";
        release.Set();
        await refresh;
        Assert.Equal(("older.eu5", "newer.eu5"), (session.OlderSave, session.NewerSave));

        fixture.Save("next.eu5", 1);
        await session.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(("newer.eu5", "next.eu5"), (session.OlderSave, session.NewerSave));
    }

    private static Eu5SessionOptions Options(UiFixture fixture, TimeSpan? refresh = null, TimeSpan? poll = null) => new()
    {
        Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
        SaveGamesDirectory = fixture.Root,
        DataRefreshInterval = refresh ?? TimeSpan.FromMinutes(1),
        GameRunningPollInterval = poll ?? TimeSpan.FromSeconds(15)
    };

    private static async Task WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(16);
            if (condition()) return;
            await Task.Delay(20);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True(condition());
    }

    private static async Task PumpFor(TimeSpan duration)
    {
        var deadline = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(16);
            await Task.Delay(20);
        }
        Dispatcher.UIThread.RunJobs();
    }
}
