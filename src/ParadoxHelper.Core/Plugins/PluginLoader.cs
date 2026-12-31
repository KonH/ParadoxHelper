using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

namespace ParadoxHelper.Core.Plugins;

public static class PluginLoader
{
    private static readonly HashSet<string> HostAssemblies =
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")
            ?? throw new InvalidOperationException("Host trusted platform assemblies are unavailable."))
        .Split(Path.PathSeparator).Select(path => Path.GetFileNameWithoutExtension(path)!)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions ManifestOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static IReadOnlyList<PluginLoadResult> Load(IEnumerable<string> roots, bool loadUiAssemblies)
    {
        var candidates = new List<(string Directory, PluginManifest? Manifest, Exception? Error)>();
        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
                continue;

            foreach (var directory in Directory.GetDirectories(root).Order(StringComparer.Ordinal))
            {
                var manifestPath = Path.Combine(directory, PluginManifest.FileName);
                if (!File.Exists(manifestPath))
                    continue;

                PluginManifest? manifest = null;
                try
                {
                    manifest = JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(manifestPath), ManifestOptions)
                        ?? throw new InvalidDataException("Manifest must be a JSON object.");
                    ValidateManifest(manifest);
                    candidates.Add((Path.GetFullPath(directory), manifest, null));
                }
                catch (Exception exception)
                {
                    candidates.Add((Path.GetFullPath(directory), manifest,
                        new InvalidDataException($"Invalid manifest '{manifestPath}': {exception.Message}", exception)));
                }
            }
        }

        var duplicates = DuplicateIds(candidates.Where(candidate => candidate.Error is null));
        var results = new List<PluginLoadResult>();
        var contexts = new Dictionary<string, PluginLoadContext>(StringComparer.OrdinalIgnoreCase);
        // Extensions load last: each needs the load context of its parent.
        foreach (var candidate in candidates.OrderBy(candidate => IsExtension(candidate.Manifest)))
        {
            if (candidate.Error is not null)
            {
                results.Add(Failed(candidate.Directory, candidate.Manifest, candidate.Error));
                continue;
            }

            var manifest = candidate.Manifest!;
            try
            {
                if (duplicates.TryGetValue(candidate.Directory, out var directories))
                    throw new InvalidDataException($"Duplicate plugin id '{manifest.Id}' in folders: {directories}.");
                var parent = manifest.Extends is { } parentId
                    ? ParentContext(parentId, contexts, candidates.Select(other => other.Manifest))
                    : null;
                var core = AssemblyPaths(candidate.Directory, manifest.CoreAssemblies);
                var ui = loadUiAssemblies ? AssemblyPaths(candidate.Directory, manifest.UiAssemblies).Except(core).ToArray() : [];
                foreach (var path in core.Concat(ui))
                {
                    if (!File.Exists(path))
                        throw new FileNotFoundException($"Plugin '{manifest.Id}' assembly is missing: '{path}'.", path);
                    var assemblyName = AssemblyName.GetAssemblyName(path);
                    if (HostAssemblies.Contains(assemblyName.Name!))
                        throw new InvalidDataException($"Plugin '{manifest.Id}' assembly '{Path.GetFileName(path)}' has shared host assembly identity '{assemblyName.Name}'.");
                    // A second copy would have its own types, which the parent does not recognize.
                    if (parent is not null && parent.Provides(assemblyName))
                        throw new InvalidDataException($"Assembly '{Path.GetFileName(path)}' is provided by parent '{manifest.Extends}'; remove it from the manifest.");
                }

                var context = new PluginLoadContext(core, ui, parent);
                var assemblies = core.Concat(ui).Select(context.LoadFromAssemblyPath).ToArray();
                results.Add(new LoadedPlugin(candidate.Directory, manifest, assemblies));
                if (parent is null)
                    contexts.Add(manifest.Id, context);
            }
            catch (Exception exception)
            {
                results.Add(Failed(candidate.Directory, manifest, exception));
            }
        }

        return results;
    }

    private static bool IsExtension(PluginManifest? manifest) => !string.IsNullOrWhiteSpace(manifest?.Extends);

    private static string[] AssemblyPaths(string directory, IReadOnlyList<string> names) =>
        names.Distinct(StringComparer.Ordinal).Select(name => Path.Combine(directory, name)).ToArray();

    private static FailedPlugin Failed(string directory, PluginManifest? manifest, Exception exception)
    {
        var parent = IsExtension(manifest) ? manifest!.Extends : null;
        var message = parent is null ? exception.Message : FailedPlugin.ExtensionMessage(manifest!.Id, parent, exception.Message);
        return new FailedPlugin(directory, message, exception) { PluginId = manifest?.Id, Extends = parent };
    }

    /// <summary>Maps each folder that fails for a shared id to all folders with that id.</summary>
    private static Dictionary<string, string> DuplicateIds(
        IEnumerable<(string Directory, PluginManifest? Manifest, Exception? Error)> candidates)
    {
        var failing = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in candidates.GroupBy(candidate => candidate.Manifest!.Id, StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            var directories = string.Join(", ", group.Select(candidate => $"'{candidate.Directory}'"));
            var plugins = group.Count(candidate => !IsExtension(candidate.Manifest));
            // An extension never takes a plugin down by claiming its id.
            foreach (var candidate in group.Where(candidate => plugins != 1 || IsExtension(candidate.Manifest)))
                failing.Add(candidate.Directory, directories);
        }

        return failing;
    }

    private static PluginLoadContext ParentContext(string parentId, Dictionary<string, PluginLoadContext> contexts,
        IEnumerable<PluginManifest?> manifests)
    {
        if (contexts.TryGetValue(parentId, out var context))
            return context;
        var named = manifests.Where(manifest => string.Equals(manifest?.Id, parentId, StringComparison.OrdinalIgnoreCase)).ToArray();
        throw new InvalidOperationException(
            named.Length == 0 ? $"No plugin with id '{parentId}' is installed."
            : named.All(IsExtension) ? $"Plugin '{parentId}' is an extension itself and cannot be extended."
            : $"Plugin '{parentId}' failed to load.");
    }

    private static void ValidateManifest(PluginManifest manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest.Id))
            throw new InvalidDataException("Plugin id is required.");
        if (manifest.CoreAssemblies is null || manifest.CoreAssemblies.Count == 0)
            throw new InvalidDataException("coreAssemblies must be non-empty.");
        if (manifest.UiAssemblies is null)
            throw new InvalidDataException("uiAssemblies must be an array.");
        if (manifest.Extends is { } parent)
        {
            if (string.IsNullOrWhiteSpace(parent) || string.Equals(parent, manifest.Id, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("extends must name another plugin.");
            if (manifest.UiAssemblies.Count > 0)
                throw new InvalidDataException("An extension must have an empty uiAssemblies array.");
        }

        foreach (var name in manifest.CoreAssemblies.Concat(manifest.UiAssemblies))
        {
            if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) || name.Contains('\\') || name.Contains('/') ||
                name.Contains(':') || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Assembly '{name}' must be a DLL file name inside the plugin folder.");
            if (HostAssemblies.Contains(Path.GetFileNameWithoutExtension(name)))
                throw new InvalidDataException($"Plugin '{manifest.Id}' lists shared host assembly '{name}'; manifest entries must be plugin assemblies.");
        }
    }

    // Collectible contexts let tests unload DLLs before deleting temporary plugin folders on Windows.
    private sealed class PluginLoadContext(string[] corePaths, string[] uiPaths, PluginLoadContext? parent)
        : AssemblyLoadContext(isCollectible: true)
    {
        private readonly AssemblyDependencyResolver[] coreResolvers = Resolvers(corePaths);
        private readonly AssemblyDependencyResolver[] uiResolvers = Resolvers(uiPaths);
        private readonly HashSet<string> uiNames = uiPaths.Select(path => Path.GetFileNameWithoutExtension(path))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether extensions get this assembly from here: core assemblies and their dependencies,
        /// the same set in hosts with and without UI.</summary>
        public bool Provides(AssemblyName assemblyName) =>
            !uiNames.Contains(assemblyName.Name!) && (Loaded(assemblyName) is not null || Resolve(coreResolvers, assemblyName) is not null);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (HostAssemblies.Contains(assemblyName.Name!))
                return Default.LoadFromAssemblyName(assemblyName);

            if (parent is not null && parent.Provides(assemblyName))
                return parent.Loaded(assemblyName) ?? parent.LoadFromAssemblyPath(Resolve(parent.coreResolvers, assemblyName)!);

            var path = Resolve(coreResolvers.Concat(uiResolvers), assemblyName);

            return path is not null ? LoadFromAssemblyPath(path)
                : throw new FileNotFoundException($"Plugin dependency '{assemblyName}' was not found in the plugin folder.");
        }

        protected override nint LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = coreResolvers.Concat(uiResolvers).Select(resolver => resolver.ResolveUnmanagedDllToPath(unmanagedDllName))
                .FirstOrDefault(path => path is not null);
            return path is null ? 0 : LoadUnmanagedDllFromPath(path);
        }

        private Assembly? Loaded(AssemblyName assemblyName) => Assemblies.FirstOrDefault(assembly =>
            string.Equals(assembly.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase));

        private static AssemblyDependencyResolver[] Resolvers(string[] paths) =>
            paths.Select(path => new AssemblyDependencyResolver(path)).ToArray();

        private static string? Resolve(IEnumerable<AssemblyDependencyResolver> resolvers, AssemblyName assemblyName) =>
            resolvers.Select(resolver => resolver.ResolveAssemblyToPath(assemblyName)).FirstOrDefault(path => path is not null);
    }
}
