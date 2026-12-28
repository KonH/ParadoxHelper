using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ParadoxHelper.Eu5.Analysis;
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
        Assert.Contains(session.KeyMetrics, row => row.Title == "Treasury" && row.Value.Contains("197468"));
        Assert.NotEmpty(session.GoalChecks);
        Assert.NotEmpty(session.HealthAlerts);
        Assert.Contains("latest.eu5", session.DataAge);
        Assert.Contains("1530.4.1", session.DataAge);
        Assert.NotNull(main.FindControl<TextBlock>("DataAgeText"));
        Assert.NotNull(overlay.FindControl<TextBlock>("OverlayAgeText"));
        Assert.Equal("eu5", ui.GameId);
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
        Assert.Equal("{not json", File.ReadAllText(path));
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
        Assert.Contains("already running", session.AgentError);
        Assert.True(session.HasAgentError);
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
