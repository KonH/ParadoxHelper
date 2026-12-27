using System.Runtime.Loader;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ParadoxHelper.Core.Agents;
using ParadoxHelper.Core.Plugins;
using ParadoxHelper.Ui;

namespace ParadoxHelper.Core.Tests;

public sealed class PluginLoaderTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.PluginLoaderTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void LoadsRealPluginAndPrivateDependencyWithSharedHostContracts()
    {
        var directory = CreatePlugin("built-in", "game", "game");
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.GetDirectoryName(directory)!], false)));

        Assert.Equal(directory, loaded.Directory);
        Assert.Equal("game", loaded.Manifest.Id);
        Assert.Single(loaded.Assemblies);
        var instance = Assert.Single(loaded.CreateInstances<IGamePlugin>());
        Assert.Equal("test-game", instance.Id);
        Assert.Equal("Private dependency loaded", instance.DisplayName);
        Assert.Same(typeof(IGamePlugin).Assembly, instance.GetType().GetInterfaces().Single(type => type == typeof(IGamePlugin)).Assembly);
        var context = AssemblyLoadContext.GetLoadContext(instance.GetType().Assembly)!;
        Assert.NotSame(AssemblyLoadContext.Default, context);
        var dependency = Assert.Single(context.Assemblies, assembly => assembly.GetName().Name == "PrivateDependency");
        Assert.Equal(Path.Combine(directory, "PrivateDependency.dll"), dependency.Location);
        Assert.DoesNotContain(AssemblyLoadContext.Default.Assemblies, assembly => assembly.GetName().Name == "PrivateDependency");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoadsUiOnlyWhenRequested(bool loadUi)
    {
        CreatePlugin("built-in", "game", "game");
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.Combine(root, "built-in")], loadUi)));

        Assert.Equal(loadUi ? 2 : 1, loaded.Assemblies.Count);
        var views = loaded.CreateInstances<IGameUi>();
        if (loadUi)
        {
            var view = Assert.Single(views);
            Assert.Equal("test-game", view.GameId);
            Assert.Equal(typeof(Avalonia.Controls.Control), view.GetType().GetMethod("CreateMainView")!.ReturnType);
        }
        else
        {
            Assert.Empty(views);
            Assert.DoesNotContain(AssemblyLoadContext.GetLoadContext(loaded.Assemblies[0])!.Assemblies,
                assembly => assembly.GetName().Name == "UiPlugin");
        }
    }

    [Fact]
    public void MissingUiAssemblyIsIgnoredOnlyWhenUiIsDisabled()
    {
        var directory = CreatePlugin("built-in", "game", "game");
        File.Delete(Path.Combine(directory, "UiPlugin.dll"));
        Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.Combine(root, "built-in")], false)));
        var failed = Assert.IsType<FailedPlugin>(Assert.Single(PluginLoader.Load([Path.Combine(root, "built-in")], true)));
        Assert.Contains("UiPlugin.dll", failed.ErrorMessage);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"id\":\"x\",\"coreAssemblies\":[],\"uiAssemblies\":[]}")]
    [InlineData("{\"id\":\"x\",\"coreAssemblies\":[\"../outside.dll\"],\"uiAssemblies\":[]}")]
    [InlineData("{\"id\":\"x\",\"coreAssemblies\":[\"GamePlugin.dll\"]}")]
    public void InvalidManifestProducesExplicitFailure(string json)
    {
        var directory = CreatePlugin("built-in", "bad", "bad");
        File.WriteAllText(Path.Combine(directory, PluginManifest.FileName), json);

        var failed = Assert.IsType<FailedPlugin>(Assert.Single(PluginLoader.Load([Path.Combine(root, "built-in")], false)));
        Assert.Equal(directory, failed.Directory);
        Assert.Contains("Invalid manifest", failed.ErrorMessage);
        Assert.IsType<InvalidDataException>(failed.Exception);
    }

    [Fact]
    public void MissingAssemblyProducesExplicitFailureAndOtherPluginsStillLoad()
    {
        var directory = CreatePlugin("built-in", "bad", "bad");
        File.Delete(Path.Combine(directory, "GamePlugin.dll"));
        CreatePlugin("built-in", "good", "good");

        var results = PluginLoader.Load([Path.Combine(root, "built-in")], false);
        var failed = Assert.Single(results.OfType<FailedPlugin>());
        Assert.Contains("GamePlugin.dll", failed.ErrorMessage);
        Assert.Contains("missing", failed.ErrorMessage);
        Assert.IsType<FileNotFoundException>(failed.Exception);
        Assert.Single(results.OfType<LoadedPlugin>());
    }

    [Fact]
    public void DuplicateIdsAcrossRootsFailEveryConflictingFolder()
    {
        CreatePlugin("built-in", "first", "duplicate");
        CreatePlugin("user", "second", "duplicate");

        var results = PluginLoader.Load([Path.Combine(root, "built-in"), Path.Combine(root, "user")], false);
        Assert.Equal(2, results.Count);
        Assert.All(results, result =>
        {
            var failed = Assert.IsType<FailedPlugin>(result);
            Assert.Contains("Duplicate plugin id 'duplicate'", failed.ErrorMessage);
            Assert.IsType<InvalidDataException>(failed.Exception);
        });
    }

    [Fact]
    public void MissingRootAndFoldersWithoutManifestsAreIgnored()
    {
        Directory.CreateDirectory(Path.Combine(root, "empty"));
        Assert.Empty(PluginLoader.Load([root, Path.Combine(root, "missing")], false));
    }

    [Fact]
    public void PluginsHaveSeparateLoadContexts()
    {
        CreatePlugin("built-in", "first", "first");
        CreatePlugin("built-in", "second", "second");
        var loaded = PluginLoader.Load([Path.Combine(root, "built-in")], false).Cast<LoadedPlugin>().ToArray();
        Assert.Equal(2, loaded.Length);
        Assert.NotSame(AssemblyLoadContext.GetLoadContext(loaded[0].Assemblies[0]),
            AssemblyLoadContext.GetLoadContext(loaded[1].Assemblies[0]));
    }

    [Fact]
    public void ContractTypeWithoutPublicParameterlessConstructorIsAnError()
    {
        CreatePlugin("built-in", "game", "game");
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.Combine(root, "built-in")], false)));
        var error = Assert.Throws<InvalidOperationException>(() => loaded.CreateInstances<IAgentPlugin>());
        Assert.Contains("MissingConstructorAgent", error.Message);
        Assert.Contains("public parameterless constructor", error.Message);
    }

    private string CreatePlugin(string rootName, string folder, string id)
    {
        var directory = Path.Combine(root, rootName, folder);
        Directory.CreateDirectory(directory);
        foreach (var kind in new[] { "Game", "Ui" })
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "TestPlugins", kind)))
            File.Copy(file, Path.Combine(directory, Path.GetFileName(file)), true);
        File.WriteAllText(Path.Combine(directory, PluginManifest.FileName), JsonSerializer.Serialize(
            new PluginManifest(id, ["GamePlugin.dll"], ["UiPlugin.dll"]),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        return directory;
    }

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
