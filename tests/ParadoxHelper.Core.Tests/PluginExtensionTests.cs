using System.Collections;
using System.Runtime.CompilerServices;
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

    public void Dispose()
    {
        var contexts = UnloadContexts();
        for (var attempt = 0; attempt < 10 && contexts.Any(context => context.IsAlive); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.All(contexts, context => Assert.False(context.IsAlive, "Test plugin context did not unload."));
        Directory.Delete(root, true);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private WeakReference[] UnloadContexts()
    {
        var contexts = AssemblyLoadContext.All.Where(context => context.IsCollectible &&
            context.Assemblies.Any(assembly => assembly.Location.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        var references = contexts.Select(context => new WeakReference(context)).ToArray();
        foreach (var context in contexts)
            context.Unload();
        return references;
    }
}
