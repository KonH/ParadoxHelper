using System.Text.Json;

namespace ParadoxHelper.Core;

/// <summary>Read-only access to plugin settings for code that runs in both the App and the MCP server.</summary>
public static class PluginSettingsFile
{
    /// <returns>The stored text, or null when the file, the plugin or the key is absent.</returns>
    /// <exception cref="InvalidDataException">The file is not valid JSON or the value is not text.</exception>
    public static string? ReadText(string pluginId, string key, string? dataDirectory = null)
    {
        var path = Path.Combine(dataDirectory ?? AppPaths.DataDirectory, "settings.json");
        byte[] json;
        try { json = File.ReadAllBytes(path); }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException) { return null; }
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("pluginSettings", out var plugins)
                || !plugins.TryGetProperty(pluginId, out var plugin) || !plugin.TryGetProperty(key, out var value))
                return null;
            return value.GetString();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException($"Cannot read '{pluginId}.{key}' from {path}: {exception.Message}", exception);
        }
    }
}
