using System.Reflection;

namespace ParadoxHelper.Core.Plugins;

public abstract record PluginLoadResult(string Directory);

public sealed record FailedPlugin(string Directory, string ErrorMessage, Exception Exception)
    : PluginLoadResult(Directory);

public sealed record LoadedPlugin(
    string Directory,
    PluginManifest Manifest,
    IReadOnlyList<Assembly> Assemblies) : PluginLoadResult(Directory)
{
    public IReadOnlyList<T> CreateInstances<T>() where T : class
    {
        var types = Assemblies.SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsVisible && type.IsClass && !type.IsAbstract && typeof(T).IsAssignableFrom(type))
            .ToArray();

        foreach (var type in types)
        {
            if (type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) is null)
                throw new InvalidOperationException(
                    $"Plugin '{Manifest.Id}' type '{type.FullName}' must have a public parameterless constructor and be a closed type.");
        }

        return types.Select(type => (T)Activator.CreateInstance(type)!).ToArray();
    }
}
