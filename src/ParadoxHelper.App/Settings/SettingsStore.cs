using System.Text.Json;
using System.Text.Json.Serialization;
using ParadoxHelper.Core;

namespace ParadoxHelper.App.Settings;

public sealed record AppSettings
{
    public string? SelectedAgentPluginId { get; init; }
    public bool OverlayEnabled { get; init; }
    public string? AgentLanguage { get; init; }
    public Dictionary<string, string> OverlayHotkeys { get; init; } = new()
    {
        ["ToggleVisibility"] = "Ctrl+Shift+O",
        ["ToggleInteraction"] = "Ctrl+Shift+I"
    };
    public Dictionary<string, Dictionary<string, JsonElement>> PluginSettings { get; init; } = new();
}

public sealed class SettingsStore(string dataDirectory)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    public string FilePath { get; } = Path.Combine(dataDirectory, "settings.json");

    public AppSettings Load()
    {
        string json;
        try { json = File.ReadAllText(FilePath); }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        var settings = JsonSerializer.Deserialize<AppSettings>(json, Options)
            ?? throw new InvalidDataException("Settings must be a JSON object.");
        if (settings.OverlayHotkeys is null || settings.PluginSettings is null || settings.PluginSettings.Any(pair => pair.Value is null))
            throw new InvalidDataException("Settings bags must be JSON objects.");
        if (settings.OverlayHotkeys.Any(pair => string.IsNullOrWhiteSpace(pair.Value)))
            throw new InvalidDataException("Hotkey values must not be null or empty.");
        _ = Settings.AgentLanguage.FromCode(settings.AgentLanguage);
        return settings;
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(dataDirectory);
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
            File.Move(temporary, FilePath, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static SettingsStore Default() => new(AppPaths.DataDirectory);
}
