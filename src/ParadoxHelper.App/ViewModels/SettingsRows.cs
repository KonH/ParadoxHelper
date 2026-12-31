using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.Core;

namespace ParadoxHelper.App.ViewModels;

public sealed partial class HotkeySettingRow : ObservableObject
{
    public HotkeySettingRow(string id, string label, string combination)
    {
        Id = id;
        Label = label;
        this.combination = combination;
        Stored = combination;
    }

    public string Id { get; }
    public string Label { get; }
    /// <summary>The combination as the settings file has it, or the default it stands for.</summary>
    public string Stored { get; set; }
    [ObservableProperty] private string combination;
    [ObservableProperty] private string? error;
    public bool HasError => Error is not null;
    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));

    /// <summary>Pressing the shown combination again counts as a change, so it is checked and saved again.</summary>
    public void ApplyCapture(string captured)
    {
        if (Combination == captured) OnPropertyChanged(nameof(Combination));
        else Combination = captured;
    }

    public string? Validate(string? value)
    {
        var parsed = HotkeyParser.TryParse(value);
        return parsed.Success ? null : parsed.Error;
    }
}

public enum PluginSettingKind { String, Bool, Number, Path, Unsupported }

public sealed partial class PluginSettingRow : ObservableObject
{
    public PluginSettingRow(string pluginId, string key, JsonElement original)
    {
        PluginId = pluginId;
        Key = key;
        Original = original.Clone();
        Kind = Classify(key, original);
        textValue = Kind is PluginSettingKind.String or PluginSettingKind.Path or PluginSettingKind.Number
            ? original.ToString()
            : original.GetRawText();
        boolValue = original.ValueKind == JsonValueKind.True;
        Label = key;
    }

    /// <summary>A setting the plugin declares: optional, so a blank value removes it.</summary>
    public PluginSettingRow(string pluginId, PluginSettingDefinition definition, JsonElement? stored)
        : this(pluginId, definition.Key, stored ?? JsonSerializer.SerializeToElement(""))
    {
        Label = definition.Label;
        Description = definition.Description;
        optional = IsText;
    }

    private readonly bool optional;

    public string Label { get; }
    public string? Description { get; }
    public bool HasDescription => Description is not null;
    public bool IsUnset => optional && string.IsNullOrWhiteSpace(TextValue);
    public string PluginId { get; }
    public string Key { get; }
    public PluginSettingKind Kind { get; }
    public JsonElement Original { get; }
    public bool IsBool => Kind == PluginSettingKind.Bool;
    public bool IsText => Kind is PluginSettingKind.String or PluginSettingKind.Path or PluginSettingKind.Number;
    public bool IsUnsupported => Kind == PluginSettingKind.Unsupported;
    public string KindLabel => Kind switch
    {
        PluginSettingKind.Bool => "Boolean",
        PluginSettingKind.Number => "Number",
        PluginSettingKind.Path => "Path",
        PluginSettingKind.Unsupported => "Stored value",
        _ => "Text"
    };

    [ObservableProperty] private string textValue;
    [ObservableProperty] private bool boolValue;
    [ObservableProperty] private string? error;
    public bool HasError => Error is not null;
    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));

    public string? Validate()
    {
        if (IsUnset) return null;
        if (Kind == PluginSettingKind.Number)
        {
            if (string.IsNullOrWhiteSpace(TextValue) ||
                !double.TryParse(TextValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
                !double.IsFinite(number))
                return $"'{Key}' must be a number.";
        }
        if (Kind == PluginSettingKind.Path && string.IsNullOrWhiteSpace(TextValue))
            return $"'{Key}' must be a path.";
        return null;
    }

    public JsonElement ToJson()
    {
        Error = Validate();
        if (Error is not null) throw new InvalidDataException(Error);
        return Kind switch
        {
            PluginSettingKind.Bool => JsonSerializer.SerializeToElement(BoolValue),
            PluginSettingKind.Number when TextValue == Original.ToString() => Original.Clone(),
            PluginSettingKind.Number => JsonSerializer.SerializeToElement(
                double.Parse(TextValue, NumberStyles.Float, CultureInfo.InvariantCulture)),
            PluginSettingKind.String or PluginSettingKind.Path when TextValue == Original.GetString() => Original.Clone(),
            PluginSettingKind.String or PluginSettingKind.Path => JsonSerializer.SerializeToElement(TextValue),
            _ => Original.Clone()
        };
    }

    private static PluginSettingKind Classify(string key, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => PluginSettingKind.Bool,
        JsonValueKind.Number => PluginSettingKind.Number,
        JsonValueKind.String when LooksLikePath(key) => PluginSettingKind.Path,
        JsonValueKind.String => PluginSettingKind.String,
        _ => PluginSettingKind.Unsupported
    };

    private static bool LooksLikePath(string key) =>
        key.Contains("path", StringComparison.OrdinalIgnoreCase)
        || key.Contains("directory", StringComparison.OrdinalIgnoreCase)
        || key.Contains("folder", StringComparison.OrdinalIgnoreCase);
}

public sealed class PluginSettingsGroup
{
    public PluginSettingsGroup(string pluginId, string displayName, IEnumerable<PluginSettingRow> settings)
    {
        PluginId = pluginId;
        DisplayName = displayName;
        Settings = [..settings];
    }

    public string PluginId { get; }
    public string DisplayName { get; }
    public IReadOnlyList<PluginSettingRow> Settings { get; }
    public bool HasSettings => Settings.Count > 0;
    public bool HasNoSettings => Settings.Count == 0;
}
