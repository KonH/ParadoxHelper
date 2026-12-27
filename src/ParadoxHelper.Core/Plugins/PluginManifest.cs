namespace ParadoxHelper.Core.Plugins;

/// <summary>Contents of <c>plugin.json</c> in a plugin folder. Hosts without UI load only <see cref="CoreAssemblies"/>.</summary>
public sealed record PluginManifest(
    string Id,
    IReadOnlyList<string> CoreAssemblies,
    IReadOnlyList<string> UiAssemblies)
{
    public const string FileName = "plugin.json";
}
