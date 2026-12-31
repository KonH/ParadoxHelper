using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Eu5WarChest;
using ParadoxHelper.Core.Plugins;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Ui;

namespace ParadoxHelper.Eu5.Ui.Tests;

public sealed class GoalExtensionUiTests
{
    [AvaloniaFact]
    public async Task ExtensionGoalIsEvaluatedAndSendsItsAdvice()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        Add(fixture, "eu5-war-chest", typeof(WarChestGoals));
        var context = new RecordingContext();
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, context, Options(fixture));
        var window = new Window { Width = 800, Height = 700, Content = ui.CreateMainView(fixture.Plugin, context) };
        window.Show();
        await session.RefreshTask;
        window.UpdateLayout();
        window.GetVisualDescendants().OfType<TabControl>().Single().SelectedIndex = 1;
        window.UpdateLayout();
        var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(control => control.Name == "GoalPicker");

        picker.SelectedItem = picker.Items.OfType<Eu5Goal>().Single(goal => goal.Id == "war-chest");

        Assert.Equal(["Passed", "Failed"], session.GoalChecks.Select(row => row.Outcome));
        Assert.Contains(session.KeyMetrics, row => row is { Title: "Months of reserves", Value: "210.21" });
        Assert.Null(session.ExtensionError);

        await session.AskAdvisorCommand.ExecuteAsync(null);
        await session.SendQuickPromptCommand.ExecuteAsync("war-readiness");

        var own = context.Prompts[0].Split('\n');
        var advice = new WarChestGoals().Goals[0].Advice;
        Assert.Contains("Selected goal: Build a war chest (war-chest).", own);
        Assert.Contains($"Advice for this goal: {advice}", own);
        Assert.Contains(own, line => line.StartsWith("Failed: Monthly balance is not negative.", StringComparison.Ordinal));
        // The quick prompt names the built-in goal of the playbook, with its checks and without foreign advice.
        Assert.Contains("(prepare-for-war).", context.Prompts[1]);
        Assert.DoesNotContain("Advice for this goal", context.Prompts[1]);
        Assert.DoesNotContain("Gold for six months", context.Prompts[1]);
        window.Close();
    }

    [AvaloniaFact]
    public async Task FailingExtensionMetricIsShownAndTheRestStays()
    {
        using var fixture = new UiFixture();
        fixture.Save();
        Add(fixture, "broken", typeof(BrokenMetricExtension));
        var ui = new Eu5GameUi();
        using var session = ui.GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));
        var view = ui.CreateMainView(fixture.Plugin, new RecordingContext());
        var window = new Window { Content = view };
        window.Show();
        await session.RefreshTask;
        session.SelectedGoal = session.Goals.Single(goal => goal.Id == "broken-goal");
        window.UpdateLayout();

        Assert.Equal("Extension 'broken', metric 'broken': Broken on purpose.", session.ExtensionError);
        Assert.Contains(session.ExtensionError!, session.VisibleErrorText);
        Assert.True(view.FindControl<TextBlock>("ExtensionErrorText")!.IsVisible);
        var check = Assert.Single(session.GoalChecks);
        Assert.Equal("Unknown", check.Outcome);
        Assert.StartsWith("Not checked: extension 'broken' failed.", check.Tip);
        Assert.Contains(session.KeyMetrics, row => row.Title == "Treasury" && row.Value.Contains("197,468.6"));
        Assert.NotEmpty(session.HealthAlerts);
        window.Close();
    }

    [AvaloniaFact]
    public void GoalOfARemovedExtensionIsReportedAndStaysStored()
    {
        using var fixture = new UiFixture();
        var store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json"));
        store.SaveSelectedGoalId("war-chest");
        var state = File.ReadAllText(store.FilePath);

        using var session = new Eu5GameUi().GetSession(fixture.Plugin, new RecordingContext(), Options(fixture));

        Assert.Null(session.SelectedGoal);
        Assert.Contains("'war-chest' is not in the EU5 goal list", session.StateError);
        Assert.Equal(state, File.ReadAllText(store.FilePath));
    }

    private static void Add(UiFixture fixture, string id, Type extension) => fixture.Plugin.AddExtension(
        new LoadedPlugin(fixture.Root, new PluginManifest(id, ["extension.dll"], [], "eu5"), [extension.Assembly]));

    private static Eu5SessionOptions Options(UiFixture fixture) => new()
    {
        Store = new Eu5UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
        SaveGamesDirectory = fixture.Root
    };
}

public sealed class BrokenMetricExtension : IEu5GoalExtension
{
    public IReadOnlyList<Eu5MetricDefinition> Metrics { get; } =
        [new("broken", "Broken", _ => throw new InvalidOperationException("Broken on purpose."))];

    public IReadOnlyList<Eu5Goal> Goals { get; } =
    [
        new("broken-goal", "Broken goal", "A goal of a broken metric.", "war-readiness",
            [new("broken-check", "Broken check", "broken", Eu5Comparison.Ge, 0, "Tip.")])
    ];
}
