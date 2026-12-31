namespace ParadoxHelper.Core.Plugins;

/// <summary>Contents of <c>plugin.json</c> in a plugin folder. Hosts without UI load only <see cref="CoreAssemblies"/>.</summary>
/// <param name="Extends">Id of the plugin this one extends; its assemblies are shared with that plugin.</param>
public sealed record PluginManifest(
    string Id,
    IReadOnlyList<string> CoreAssemblies,
    IReadOnlyList<string> UiAssemblies,
    string? Extends = null)
{
    public const string FileName = "plugin.json";
}
