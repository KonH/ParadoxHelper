using System.Collections;
using System.Text.Json;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.Ui;

namespace ParadoxHelper.App.Tests;

/// <summary>The App host with the shipped EU5 plugin and the sample goal extension.</summary>
public sealed class GoalExtensionHostTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.App.Tests.Extensions", Guid.NewGuid().ToString("N"));

    [AvaloniaFact]
    public async Task RejectedExtensionIsReportedByNameAndTheRestWorks()
    {
        InstallEu5();
        InstallWarChest("eu5-war-chest");
        InstallWarChest("eu5-war-chest-copy");

        var host = new PluginHost(Roots());

        var game = Assert.Single(host.Games);
        var problem = Assert.Single(host.Problems).Message;
        Assert.StartsWith("Extension 'eu5-war-chest-copy' of 'eu5': Duplicate", problem);
        Assert.Equal([problem], game.ExtensionProblems);
        Assert.Equal(["Extension 'eu5-war-chest' attached to 'eu5'."], host.AttachedExtensions);
        var catalog = Get(game.Plugin, "Catalog")!;
        var goals = Items(catalog, "Goals").Select(goal => (string)Get(goal, "Id")!).ToArray();
        Assert.Contains("get-out-of-debt", goals);
        Assert.Equal("war-chest", goals[^1]);

        await using var shell = new ShellViewModel(host, new SettingsStore(root), root, new("paradox-helper", "missing.exe", []), "missing-skills");
        var page = Assert.IsType<DockPanel>(shell.Pages[0].Content);
        Assert.Equal(problem, page.Children.OfType<TextBlock>().Single(text => text.Name == "ExtensionProblemsText").Text);
        using var session = (IDisposable)page.Children[1].DataContext!;
        await shell.Diagnostics.RefreshCommand.ExecuteAsync(null);
        Assert.Contains(shell.Diagnostics.Checks, row => row.Message == problem);
    }

    [AvaloniaFact, Trait("Category", "Integration")]
    public async Task ExtensionGoalIsEvaluatedOnTheReferenceSave()
    {
        InstallEu5();
        InstallWarChest("eu5-war-chest");
        var save = Path.Combine(TestHost.GameDirectory, "save games", "reference.eu5");
        var reference = Path.Combine(Repository(), "tests", "ParadoxHelper.Eu5.Tests", "Saves", "Fixtures", "reference.eu5");
        Assert.True(new FileInfo(reference).Length > 1024, "Reference save is a Git LFS pointer. Run 'git lfs pull'.");
        File.Copy(reference, save, true);
        try
        {
            var host = new PluginHost(Roots());
            Assert.Empty(host.Problems);
            var game = Assert.Single(host.Games);
            var context = new Prompts();
            var view = game.Ui!.CreateMainView(game.Plugin, context);
            var window = new Window { Width = 900, Height = 700, Content = view };
            window.Show();
            var session = view.DataContext!;
            using var cleanup = (IDisposable)session;
            await (Task)Get(session, "RefreshTask")!;
            window.UpdateLayout();
            Assert.Null(Get(session, "Error"));
            Assert.Contains(Items(view.FindControl<ItemsControl>("KeyMetricsList")!, "ItemsSource"),
                row => (string)Get(row, "Title")! == "Months of reserves");

            view.FindControl<TabControl>("Sections")!.SelectedIndex = 1;
            window.UpdateLayout();
            var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(control => control.Name == "GoalPicker");
            picker.SelectedItem = picker.Items.OfType<object>().Single(goal => (string)Get(goal, "Id")! == "war-chest");
            window.UpdateLayout();
            var checks = Items(view.FindControl<ItemsControl>("GoalChecksList")!, "ItemsSource").ToArray();
            Assert.Equal(2, checks.Length);
            Assert.All(checks, row => Assert.NotEqual("Unknown", (string)Get(row, "Outcome")!));
            window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "AskAdvisorButton").Command!.Execute(null);

            var prompt = Assert.Single(context.Sent);
            Assert.Contains("Selected goal: Build a war chest (war-chest).", prompt);
            Assert.Contains("Advice for this goal: Say how many months", prompt);
            window.Close();
        }
        finally
        {
            File.Delete(save);
            File.Delete(Path.Combine(TestHost.DataDirectory, "eu5", "ui-state.json"));
        }
    }

    public void Dispose()
    {
        // The plugin assemblies stay loaded: hosts never unload plugins.
        try { Directory.Delete(root, true); }
        catch (UnauthorizedAccessException) { }
    }

    private string[] Roots() => [Path.Combine(root, "built-in"), Path.Combine(root, "user")];

    private void InstallEu5()
    {
        var target = Path.Combine(root, "built-in", "eu5");
        CopyTree(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Eu5"), target);
    }

    private void InstallWarChest(string id)
    {
        var target = Path.Combine(root, "user", id);
        CopyTree(Path.Combine(AppContext.BaseDirectory, "Fixtures", "WarChest"), target);
        File.WriteAllText(Path.Combine(target, "plugin.json"), JsonSerializer.Serialize(
            new { id, extends = "eu5", coreAssemblies = new[] { "Eu5WarChest.dll" }, uiAssemblies = Array.Empty<string>() }));
    }

    private static void CopyTree(string source, string target)
    {
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
    }

    private static string Repository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "ParadoxHelper.slnx"))) directory = directory.Parent!;
        return directory.FullName;
    }

    // EU5 types belong to the plugin's load context, so the test cannot name them.
    private static object? Get(object target, string property) => target.GetType().GetProperty(property)!.GetValue(target);

    private static IEnumerable<object> Items(object target, string property) => ((IEnumerable)Get(target, property)!).Cast<object>();

    private sealed class Prompts : IGameUiContext
    {
        public List<string> Sent { get; } = [];

        public Task SendToAgentAsync(string prompt, bool newSession = false)
        {
            Sent.Add(prompt);
            return Task.CompletedTask;
        }
    }
}
