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

                try
                {
                    var manifest = JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(manifestPath), ManifestOptions)
                        ?? throw new InvalidDataException("Manifest must be a JSON object.");
                    ValidateManifest(manifest);
                    candidates.Add((Path.GetFullPath(directory), manifest, null));
                }
                catch (Exception exception)
                {
                    candidates.Add((Path.GetFullPath(directory), null,
                        new InvalidDataException($"Invalid manifest '{manifestPath}': {exception.Message}", exception)));
                }
            }
        }

        var duplicates = candidates.Where(candidate => candidate.Manifest is not null)
            .GroupBy(candidate => candidate.Manifest!.Id, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(candidate => $"'{candidate.Directory}'")),
                StringComparer.OrdinalIgnoreCase);
        var results = new List<PluginLoadResult>();
        foreach (var candidate in candidates)
        {
            if (candidate.Error is not null)
            {
                results.Add(new FailedPlugin(candidate.Directory, candidate.Error.Message, candidate.Error));
                continue;
            }

            var manifest = candidate.Manifest!;
            if (duplicates.TryGetValue(manifest.Id, out var directories))
            {
                var error = new InvalidDataException($"Duplicate plugin id '{manifest.Id}' in folders: {directories}.");
                results.Add(new FailedPlugin(candidate.Directory, error.Message, error));
                continue;
            }

            try
            {
                var names = loadUiAssemblies
                    ? manifest.CoreAssemblies.Concat(manifest.UiAssemblies)
                    : manifest.CoreAssemblies;
                var paths = names.Distinct(StringComparer.Ordinal).Select(name => Path.Combine(candidate.Directory, name)).ToArray();
                foreach (var path in paths)
                {
                    if (!File.Exists(path))
                        throw new FileNotFoundException($"Plugin '{manifest.Id}' assembly is missing: '{path}'.", path);
                    var assemblyName = AssemblyName.GetAssemblyName(path);
                    if (HostAssemblies.Contains(assemblyName.Name!))
                        throw new InvalidDataException($"Plugin '{manifest.Id}' assembly '{Path.GetFileName(path)}' has shared host assembly identity '{assemblyName.Name}'.");
                }

                var context = new PluginLoadContext(paths);
                var assemblies = paths.Select(context.LoadFromAssemblyPath).ToArray();
                results.Add(new LoadedPlugin(candidate.Directory, manifest, assemblies));
            }
            catch (Exception exception)
            {
                results.Add(new FailedPlugin(candidate.Directory, exception.Message, exception));
            }
        }

        return results;
    }

    private static void ValidateManifest(PluginManifest manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest.Id))
            throw new InvalidDataException("Plugin id is required.");
        if (manifest.CoreAssemblies is null || manifest.CoreAssemblies.Count == 0)
            throw new InvalidDataException("coreAssemblies must be non-empty.");
        if (manifest.UiAssemblies is null)
            throw new InvalidDataException("uiAssemblies must be an array.");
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
    private sealed class PluginLoadContext(string[] assemblyPaths) : AssemblyLoadContext(isCollectible: true)
    {
        private readonly AssemblyDependencyResolver[] resolvers = assemblyPaths.Select(path => new AssemblyDependencyResolver(path)).ToArray();

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (HostAssemblies.Contains(assemblyName.Name!))
                return Default.LoadFromAssemblyName(assemblyName);

            var path = resolvers.Select(resolver => resolver.ResolveAssemblyToPath(assemblyName)).FirstOrDefault(path => path is not null);

            return path is not null ? LoadFromAssemblyPath(path)
                : throw new FileNotFoundException($"Plugin dependency '{assemblyName}' was not found in the plugin folder.");
        }

        protected override nint LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = resolvers.Select(resolver => resolver.ResolveUnmanagedDllToPath(unmanagedDllName))
                .FirstOrDefault(path => path is not null);
            return path is null ? 0 : LoadUnmanagedDllFromPath(path);
        }
    }
}
