namespace ParadoxHelper.Core;

/// <summary>An optional text value that the user can set in Settings; it is stored in <c>pluginSettings.&lt;pluginId&gt;.&lt;key&gt;</c>.</summary>
public sealed record PluginSettingDefinition(string Key, string Label, string Description);

/// <summary>A plugin with settings that Settings shows even before they have a value.</summary>
public interface IConfigurablePlugin : IPlugin
{
    IReadOnlyList<PluginSettingDefinition> Settings { get; }
}
