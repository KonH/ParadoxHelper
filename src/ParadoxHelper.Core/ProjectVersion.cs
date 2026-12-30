using System.Reflection;

namespace ParadoxHelper.Core;

public static class ProjectVersion
{
    public static string Current { get; } = Read();

    private static string Read()
    {
        var informational = typeof(ProjectVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(informational))
            throw new InvalidOperationException("Project version is missing from the Core assembly.");
        var plus = informational.IndexOf('+');
        return plus < 0 ? informational : informational[..plus];
    }
}
