using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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
}
