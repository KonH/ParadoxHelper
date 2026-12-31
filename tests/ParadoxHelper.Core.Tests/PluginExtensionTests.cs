using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using ParadoxHelper.Core.Plugins;

namespace ParadoxHelper.Core.Tests;

/// <summary>Extensions through the real loader, with the real EU5 plugin and the sample extension.</summary>
public sealed class PluginExtensionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.PluginExtensionTests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExtensionUsesTheAssemblyOfItsParent(bool unlistedCopy)
    {
        var parentFolder = Eu5("eu5");
        // The folder sorts before the parent, so the loader has to order them.
        var folder = WarChest("a-war-chest");
        if (unlistedCopy)
            File.Copy(Path.Combine(parentFolder, "ParadoxHelper.Eu5.dll"), Path.Combine(folder, "ParadoxHelper.Eu5.dll"));

        var results = Load();

        Assert.Equal(["eu5", "eu5-war-chest"], results.Cast<LoadedPlugin>().Select(plugin => plugin.Manifest.Id));
        var parent = (LoadedPlugin)results[0];
        var extension = (LoadedPlugin)results[1];
        var contract = Assert.Single(extension.Assemblies[0].GetType("Eu5WarChest.WarChestGoals", true)!.GetInterfaces());
        Assert.Same(parent.Assemblies[0].GetType("ParadoxHelper.Eu5.Analysis.IEu5GoalExtension", true), contract);

        var game = Assert.Single(parent.CreateInstances<IGamePlugin>());
        extension.AttachTo([game]);
        Assert.Contains("war-chest", GoalIds(game));
        Assert.Contains("get-out-of-debt", GoalIds(game));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExtensionUsesAParentAssemblyListedUnderAnotherFileName(bool loadUi)
    {
        var parentFolder = Eu5("eu5");
        File.Move(Path.Combine(parentFolder, "ParadoxHelper.Eu5.dll"), Path.Combine(parentFolder, "Eu5Core.dll"));
        Manifest(parentFolder, "eu5", null, ["Eu5Core.dll"], ["ParadoxHelper.Eu5.Ui.dll"]);
        WarChest("war-chest");

        var results = PluginLoader.Load([root], loadUi).Cast<LoadedPlugin>().ToArray();

        var contract = Assert.Single(results[1].Assemblies[0].GetType("Eu5WarChest.WarChestGoals", true)!.GetInterfaces());
        Assert.Same(results[0].Assemblies[0].GetType("ParadoxHelper.Eu5.Analysis.IEu5GoalExtension", true), contract);
    }

    [Fact]
    public void ListedCopyOfAParentAssemblyIsRejected()
    {
        var parentFolder = Eu5("eu5");
        var folder = WarChest("war-chest", core: ["Eu5WarChest.dll", "ParadoxHelper.Eu5.dll"]);
        File.Copy(Path.Combine(parentFolder, "ParadoxHelper.Eu5.dll"), Path.Combine(folder, "ParadoxHelper.Eu5.dll"));

        AssertRejected("eu5-war-chest", "eu5", "Assembly 'ParadoxHelper.Eu5.dll' is provided by parent 'eu5'");
    }

    [Fact]
    public void ExtensionWithoutParentIsRejected()
    {
        WarChest("war-chest");
        AssertRejected("eu5-war-chest", "eu5", "No plugin with id 'eu5' is installed.");
    }

    [Fact]
    public void ExtensionOfAFailedPluginIsRejected()
    {
        File.Delete(Path.Combine(Eu5("eu5"), "ParadoxHelper.Eu5.dll"));
        WarChest("war-chest");
        AssertRejected("eu5-war-chest", "eu5", "Plugin 'eu5' failed to load.");
    }

    [Fact]
    public void ExtensionsCannotBeExtended()
    {
        Eu5("eu5");
        WarChest("war-chest");
        WarChest("chained", id: "chained", extends: "eu5-war-chest");
        AssertRejected("chained", "eu5-war-chest", "Plugin 'eu5-war-chest' is an extension itself");
    }

    [Fact]
    public void ExtensionWithUiAssembliesIsRejected()
    {
        Eu5("eu5");
        WarChest("war-chest", ui: ["Eu5WarChest.dll"]);
        AssertRejected("eu5-war-chest", "eu5", "An extension must have an empty uiAssemblies array.");
    }

    [Fact]
    public void PluginCannotExtendItself()
    {
        WarChest("war-chest", extends: "EU5-War-Chest");
        AssertRejected("eu5-war-chest", "EU5-War-Chest", "extends must name another plugin.");
    }

    [Fact]
    public void ExtensionThatDoesNotLoadIsReportedById()
    {
        Eu5("eu5");
        File.WriteAllText(Path.Combine(WarChest("some-folder"), "Eu5WarChest.dll"), "not an assembly");
        AssertRejected("eu5-war-chest", "eu5", "");
    }

    [Fact]
    public void ExtensionCannotTakeDownAPluginByClaimingItsId()
    {
        Eu5("eu5");
        var other = Eu5("other", id: "claude");
        var folder = WarChest("war-chest", id: "CLAUDE");

        var results = Load();

        Assert.Equal(["eu5", "claude"], results.OfType<LoadedPlugin>().Select(plugin => plugin.Manifest.Id));
        var failed = Assert.Single(results.OfType<FailedPlugin>());
        Assert.StartsWith("Extension 'CLAUDE' of 'eu5': Duplicate plugin id", failed.ErrorMessage);
        Assert.Contains(other, failed.ErrorMessage);
        Assert.Contains(folder, failed.ErrorMessage);
    }

    [Fact]
    public void ExtensionsSharingAnIdAllFail()
    {
        Eu5("eu5");
        WarChest("first");
        WarChest("second");

        var results = Load();

        Assert.Equal("eu5", Assert.Single(results.OfType<LoadedPlugin>()).Manifest.Id);
        Assert.Equal(2, results.OfType<FailedPlugin>().Count(failed => failed.ErrorMessage.Contains("Duplicate plugin id")));
    }

    [Fact]
    public void ParentThatAcceptsNoExtensionsRejectsThem()
    {
        var game = Path.Combine(root, "game");
        Copy("Game", game);
        Manifest(game, "eu5", null, ["GamePlugin.dll"], []);
        WarChest("war-chest");
        var results = Load().Cast<LoadedPlugin>().ToArray();

        var error = Assert.Throws<InvalidOperationException>(() =>
            results[1].AttachTo(results[0].CreateInstances<IGamePlugin>()));
        Assert.Equal("Extension 'eu5-war-chest' of 'eu5': Plugin 'eu5' has no game plugin that accepts extensions.", error.Message);
    }

    [Theory]
    [InlineData("\"coreAssemblies\":42,\"uiAssemblies\":[]")]
    [InlineData("\"coreAssemblies\":[\"Eu5WarChest.dll\"],\"uiAssemblies\":\"none\"")]
    public void ExtensionWithAnUnreadableFieldIsStillNamed(string fields)
    {
        Eu5("eu5");
        File.WriteAllText(Path.Combine(WarChest("some-folder"), PluginManifest.FileName),
            $"{{\"id\":\"war-chest\",\"extends\":\"eu5\",{fields}}}");

        AssertRejected("war-chest", "eu5", "Invalid manifest");
    }

    [Theory]
    [InlineData("\" \"", " ")]
    [InlineData("42", "42")]
    public void ExtensionWithAnUnusableParentIsStillNamed(string json, string parent)
    {
        File.WriteAllText(Path.Combine(WarChest("some-folder"), PluginManifest.FileName),
            $"{{\"id\":\"war-chest\",\"extends\":{json},\"coreAssemblies\":[\"Eu5WarChest.dll\"],\"uiAssemblies\":[]}}");

        AssertRejected("war-chest", parent, "Invalid manifest");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExtensionSharesOnlyWhatTheCoreOfItsParentUses(bool loadUi)
    {
        var parentFolder = Path.Combine(root, "game");
        Copy("Game", parentFolder);
        Copy("Ui", parentFolder);
        Copy("Faulty", parentFolder);
        Manifest(parentFolder, "game", null, ["GamePlugin.dll"], ["UiPlugin.dll"]);
        WarChest("war-chest", extends: "game");
        var results = PluginLoader.Load([root], loadUi).Cast<LoadedPlugin>().ToArray();
        var parent = AssemblyLoadContext.GetLoadContext(results[0].Assemblies[0])!;
        var extension = AssemblyLoadContext.GetLoadContext(results[1].Assemblies[0])!;
        // Stands for a library that only the UI of the parent uses, loaded when a view needed it.
        if (loadUi) parent.LoadFromAssemblyPath(Path.Combine(parentFolder, "FaultyPlugin.dll"));

        var shared = extension.LoadFromAssemblyName(new AssemblyName("PrivateDependency"));

        Assert.Same(parent, AssemblyLoadContext.GetLoadContext(shared));
        Assert.Throws<FileNotFoundException>(() => extension.LoadFromAssemblyName(new AssemblyName("FaultyPlugin")));
        Assert.Throws<FileNotFoundException>(() => extension.LoadFromAssemblyName(new AssemblyName("UiPlugin")));
    }

    private void AssertRejected(string id, string parent, string cause)
    {
        var failed = Assert.Single(Load().OfType<FailedPlugin>(), item => item.PluginId == id);
        Assert.Equal(parent, failed.Extends);
        Assert.StartsWith($"Extension '{id}' of '{parent}': ", failed.ErrorMessage);
        Assert.Contains(cause, failed.ErrorMessage);
    }

    private IReadOnlyList<PluginLoadResult> Load() => PluginLoader.Load([root], loadUiAssemblies: false);

    private static string[] GoalIds(IGamePlugin game)
    {
        var catalog = game.GetType().GetProperty("Catalog")!.GetValue(game)!;
        return ((IEnumerable)catalog.GetType().GetProperty("Goals")!.GetValue(catalog)!).Cast<object>()
            .Select(goal => (string)goal.GetType().GetProperty("Id")!.GetValue(goal)!).ToArray();
    }

    private string Eu5(string folder, string id = "eu5")
    {
        var directory = Path.Combine(root, folder);
        Copy("Eu5", directory);
        Manifest(directory, id, null, ["ParadoxHelper.Eu5.dll"], ["ParadoxHelper.Eu5.Ui.dll"]);
        return directory;
    }

    private string WarChest(string folder, string id = "eu5-war-chest", string extends = "eu5",
        string[]? core = null, string[]? ui = null)
    {
        var directory = Path.Combine(root, folder);
        Copy("WarChest", directory);
        Manifest(directory, id, extends, core ?? ["Eu5WarChest.dll"], ui ?? []);
        return directory;
    }

    private static void Copy(string kind, string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "TestPlugins", kind)))
            File.Copy(file, Path.Combine(directory, Path.GetFileName(file)), true);
    }

    private static void Manifest(string directory, string id, string? extends, string[] core, string[] ui) =>
        File.WriteAllText(Path.Combine(directory, PluginManifest.FileName), JsonSerializer.Serialize(
            new PluginManifest(id, core, ui, extends), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

    public void Dispose() => PluginFolders.Delete(root);
}
