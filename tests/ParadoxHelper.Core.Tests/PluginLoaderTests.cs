using System.Runtime.Loader;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    [InlineData("{", "Expected depth to be zero")]
    [InlineData("null", "Manifest must be a JSON object")]
    [InlineData("{}", "Plugin id is required")]
    [InlineData("{\"id\":\"x\",\"coreAssemblies\":[],\"uiAssemblies\":[]}", "coreAssemblies must be non-empty")]
    [InlineData("{\"id\":\"x\",\"coreAssemblies\":[\"../outside.dll\"],\"uiAssemblies\":[]}", "must be a DLL file name")]
    [InlineData("{\"id\":\"x\",\"coreAssemblies\":[\"GamePlugin.dll\"]}", "uiAssemblies must be an array")]
    public void InvalidManifestProducesExplicitFailure(string json, string reason)
    {
        var directory = CreatePlugin("built-in", "bad", "bad");
        File.WriteAllText(Path.Combine(directory, PluginManifest.FileName), json);

        var failed = Assert.IsType<FailedPlugin>(Assert.Single(PluginLoader.Load([Path.Combine(root, "built-in")], false)));
        Assert.Equal(directory, failed.Directory);
        Assert.Contains("Invalid manifest", failed.ErrorMessage);
        Assert.Contains(reason, failed.ErrorMessage);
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

    [Theory]
    [InlineData("duplicate")]
    [InlineData("DUPLICATE")]
    public void DuplicateIdsAcrossRootsFailEveryConflictingFolder(string secondId)
    {
        var first = CreatePlugin("built-in", "first", "duplicate");
        var second = CreatePlugin("user", "second", secondId);

        var results = PluginLoader.Load([Path.Combine(root, "built-in"), Path.Combine(root, "user")], false);
        Assert.Equal(2, results.Count);
        Assert.All(results, result =>
        {
            var failed = Assert.IsType<FailedPlugin>(result);
            Assert.Contains("Duplicate plugin id", failed.ErrorMessage);
            Assert.Contains(first, failed.ErrorMessage);
            Assert.Contains(second, failed.ErrorMessage);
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
    public void PluginContextsAreCollectibleForWindowsFolderCleanup()
    {
        CreatePlugin("built-in", "game", "game");
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.Combine(root, "built-in")], false)));
        Assert.True(AssemblyLoadContext.GetLoadContext(loaded.Assemblies[0])!.IsCollectible);
    }

    [Fact]
    public void ContractTypeWithoutPublicParameterlessConstructorIsAnError()
    {
        var directory = CreatePlugin("built-in", "game", "game");
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.Combine(root, "built-in")], false)));
        var error = Assert.Throws<InvalidOperationException>(() => loaded.CreateInstances<IAgentPlugin>());
        Assert.Contains("MissingConstructorAgent", error.Message);
        Assert.Contains("public parameterless constructor", error.Message);
        Assert.Contains("Plugin 'game'", error.Message);
        Assert.Contains(directory, error.Message);
    }

    [Fact]
    public void ThrowingConstructorReportsPluginFolderTypeAndOriginalError()
    {
        var directory = CreatePlugin("built-in", "faulty", "faulty");
        File.WriteAllText(Path.Combine(directory, PluginManifest.FileName),
            """{"id":"faulty","coreAssemblies":["FaultyPlugin.dll"],"uiAssemblies":[]}""");
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.GetDirectoryName(directory)!], false)));

        var error = Assert.Throws<InvalidOperationException>(() => loaded.CreateInstances<IGamePlugin>());
        Assert.Contains("Plugin 'faulty'", error.Message);
        Assert.Contains(directory, error.Message);
        Assert.Contains("FaultyPlugin.ThrowingGamePlugin", error.Message);
        Assert.Contains("Constructor failed deliberately", error.Message);
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal("Constructor failed deliberately.", error.InnerException.Message);
    }

    [Fact]
    public void TypeLoadFailureReportsPluginFolderTypeAndMissingDependency()
    {
        var directory = CreatePlugin("built-in", "game", "game");
        File.Delete(Path.Combine(directory, "PrivateDependency.dll"));
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.GetDirectoryName(directory)!], false)));

        var error = Assert.Throws<InvalidOperationException>(() => loaded.CreateInstances<IGamePlugin>());
        Assert.Contains("Plugin 'game'", error.Message);
        Assert.Contains(directory, error.Message);
        Assert.Contains("GamePlugin.TestGamePlugin", error.Message);
        Assert.Contains("PrivateDependency", error.Message);
        Assert.IsType<System.Reflection.ReflectionTypeLoadException>(error.InnerException);
    }

    [Fact]
    public void PrivateDependencyResolvesWithoutDepsFile()
    {
        var directory = CreatePlugin("built-in", "game", "game");
        File.Delete(Path.Combine(directory, "GamePlugin.deps.json"));
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.GetDirectoryName(directory)!], false)));
        Assert.Equal("Private dependency loaded", Assert.Single(loaded.CreateInstances<IGamePlugin>()).DisplayName);
    }

    [Fact]
    public void DependencyOmittedFromDepsFileIsAnErrorEvenWhenDllIsPresent()
    {
        var directory = CreatePlugin("built-in", "game", "game");
        var path = Path.Combine(directory, "GamePlugin.deps.json");
        var deps = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        foreach (var target in deps["targets"]!.AsObject().Select(pair => pair.Value!.AsObject()))
        {
            foreach (var key in target.Select(pair => pair.Key).Where(key => key.StartsWith("PrivateDependency/", StringComparison.Ordinal)).ToArray())
                target.Remove(key);
            foreach (var library in target.Select(pair => pair.Value!.AsObject()))
                library["dependencies"]?.AsObject().Remove("PrivateDependency");
        }
        var libraries = deps["libraries"]!.AsObject();
        foreach (var key in libraries.Select(pair => pair.Key).Where(key => key.StartsWith("PrivateDependency/", StringComparison.Ordinal)).ToArray())
            libraries.Remove(key);
        File.WriteAllText(path, deps.ToJsonString());
        var loaded = Assert.IsType<LoadedPlugin>(Assert.Single(PluginLoader.Load([Path.GetDirectoryName(directory)!], false)));

        var error = Assert.ThrowsAny<Exception>(() => loaded.CreateInstances<IGamePlugin>());
        Assert.Contains("PrivateDependency", error.ToString());
    }

    [Theory]
    [InlineData("ParadoxHelper.Core.dll", false, false)]
    [InlineData("ParadoxHelper.Ui.dll", true, true)]
    [InlineData("Avalonia.Controls.dll", true, true)]
    [InlineData("ParadoxHelper.Ui.dll", true, false)]
    public void ManifestCannotListSharedHostAssembly(string assembly, bool uiEntry, bool loadUi)
    {
        var directory = CreatePlugin("built-in", "game", "game");
        File.WriteAllText(Path.Combine(directory, PluginManifest.FileName), JsonSerializer.Serialize(new
        {
            id = "game",
            coreAssemblies = uiEntry ? new[] { "GamePlugin.dll" } : [assembly],
            uiAssemblies = uiEntry ? new[] { assembly } : []
        }));

        var failed = Assert.IsType<FailedPlugin>(Assert.Single(PluginLoader.Load([Path.GetDirectoryName(directory)!], loadUi)));
        Assert.Contains("shared host assembly", failed.ErrorMessage);
        Assert.Contains(assembly, failed.ErrorMessage);
        Assert.Contains("game", failed.ErrorMessage);
    }

    [Fact]
    public void RenamingSharedHostAssemblyDoesNotBypassManifestRejection()
    {
        var directory = CreatePlugin("built-in", "game", "game");
        File.Copy(Path.Combine(directory, "ParadoxHelper.Core.dll"), Path.Combine(directory, "Renamed.dll"));
        File.WriteAllText(Path.Combine(directory, PluginManifest.FileName),
            """{"id":"game","coreAssemblies":["Renamed.dll"],"uiAssemblies":[]}""");

        var failed = Assert.IsType<FailedPlugin>(Assert.Single(PluginLoader.Load([Path.GetDirectoryName(directory)!], false)));
        Assert.Contains("shared host assembly identity 'ParadoxHelper.Core'", failed.ErrorMessage);
        Assert.Contains("Renamed.dll", failed.ErrorMessage);
        Assert.Contains("game", failed.ErrorMessage);
    }

    private string CreatePlugin(string rootName, string folder, string id)
    {
        var directory = Path.Combine(root, rootName, folder);
        Directory.CreateDirectory(directory);
        foreach (var kind in new[] { "Game", "Ui", "Faulty" })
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
