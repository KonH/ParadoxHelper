using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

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
        var types = Assemblies.SelectMany(GetTypes)
            .Where(type => type.IsVisible && type.IsClass && !type.IsAbstract && typeof(T).IsAssignableFrom(type))
            .ToArray();

        foreach (var type in types)
        {
            if (type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) is null)
                throw new InvalidOperationException(
                    $"Plugin '{Manifest.Id}' in '{Directory}' type '{type.FullName}' must have a public parameterless constructor and be a closed type.");
        }

        return types.Select(type =>
        {
            try
            {
                return (T)Activator.CreateInstance(type)!;
            }
            catch (Exception exception)
            {
                var cause = exception is TargetInvocationException { InnerException: not null } invocation
                    ? invocation.InnerException! : exception;
                throw new InvalidOperationException(
                    $"Plugin '{Manifest.Id}' in '{Directory}' could not create type '{type.FullName}': {cause.Message}", cause);
            }
        }).ToArray();
    }

    private Type[] GetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            var typeName = FindFailedTypeName(assembly);
            throw new InvalidOperationException(
                $"Plugin '{Manifest.Id}' in '{Directory}' could not load type '{typeName}' from '{assembly.GetName().Name}': " +
                exception.LoaderExceptions.FirstOrDefault()?.Message, exception);
        }
    }

    private static string FindFailedTypeName(Assembly assembly)
    {
        // Missing base assemblies hide the failing type name, so inspect metadata only when reflection fails.
        using var stream = File.OpenRead(assembly.Location);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        string FullName(TypeDefinitionHandle handle)
        {
            var definition = metadata.GetTypeDefinition(handle);
            var name = metadata.GetString(definition.Name);
            var parent = definition.GetDeclaringType();
            if (!parent.IsNil)
                return FullName(parent) + "+" + name;
            var ns = metadata.GetString(definition.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        foreach (var handle in metadata.TypeDefinitions)
        {
            var name = FullName(handle);
            if (name == "<Module>")
                continue;
            try
            {
                assembly.GetType(name, throwOnError: true);
            }
            catch (Exception exception) when (exception is TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                return name;
            }
        }

        return "<unidentified>";
    }
}
