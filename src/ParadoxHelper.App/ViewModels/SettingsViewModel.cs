using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.Settings;
using ParadoxHelper.Core;

namespace ParadoxHelper.App.ViewModels;

public sealed record PluginSettingsCatalogEntry(string Id, string DisplayName, IReadOnlyList<PluginSettingDefinition>? Settings = null);

public partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsStore store;
    private readonly IReadOnlyList<PluginSettingsCatalogEntry> plugins;
    private bool binding;
    public AppSettings? Current { get; private set; }
    public bool CanEdit => Current is not null;
    public string FilePath => store.FilePath;
    public ObservableCollection<HotkeySettingRow> Hotkeys { get; } = [];
    public IReadOnlyList<ExternalAgentViewModel> ExternalAgents { get; }
    public ObservableCollection<PluginSettingsGroup> PluginGroups { get; } = [];
    [ObservableProperty] private string? error;
    [ObservableProperty] private string status = "";
    [ObservableProperty] private bool overlayEnabled;
    [ObservableProperty] private string? overlayError;
    [ObservableProperty] private AgentLanguage selectedLanguage = AgentLanguage.All[0];
    public IReadOnlyList<AgentLanguage> Languages => AgentLanguage.All;
    public event Action? Saved;
    /// <summary>Raised after a reload and after a change of the overlay settings, not for other saves.</summary>
    public event Action? OverlaySettingsChanged;
    public AgentDirectory? Agents { get; }

    public SettingsViewModel(SettingsStore store, IReadOnlyList<PluginSettingsCatalogEntry>? plugins = null,
        IReadOnlyList<ExternalAgentViewModel>? externalAgents = null, AgentDirectory? agents = null)
    {
        Agents = agents;
        this.store = store;
        this.plugins = plugins ?? [];
        ExternalAgents = externalAgents ?? [];
        Reload();
    }

    [RelayCommand]
    private void Reload()
    {
        binding = true;
        try
        {
            Current = store.Load();
            OverlayEnabled = Current.OverlayEnabled;
            SelectedLanguage = AgentLanguage.FromCode(Current.AgentLanguage);
            BindEditors(Current);
            Error = null;
            Status = "Settings loaded.";
            OnPropertyChanged(nameof(CanEdit));
            Saved?.Invoke();
            OverlaySettingsChanged?.Invoke();
        }
        catch (Exception exception)
        {
            Current = null;
            Hotkeys.Clear();
            PluginGroups.Clear();
            Error = $"Cannot read {FilePath}: {exception.Message}";
            Status = "Settings cannot be changed until the file is repaired and reloaded.";
            OnPropertyChanged(nameof(CanEdit));
        }
        finally { binding = false; }
    }

    partial void OnSelectedLanguageChanged(AgentLanguage value) => SaveEdits();
    partial void OnOverlayEnabledChanged(bool value) => SaveEdits();

    private void SaveEdits()
    {
        if (!binding && Current is not null) Persist(Current);
    }

    public void SelectAgent(string? id)
    {
        if (Current is null) return;
        Persist(Current with { SelectedAgentPluginId = id });
    }

    public void SelectModel(string agentId, AgentChoice choice)
    {
        if (Current is null) return;
        var agents = new Dictionary<string, AgentChoice>(Current.Agents) { [agentId] = choice };
        Persist(Current with { Agents = agents });
    }

    /// <summary>Writes <paramref name="basis"/> with every valid editor value, so a change that failed to save goes with the next one.</summary>
    private void Persist(AppSettings basis)
    {
        var previous = Current!;
        try
        {
            var settings = basis with
            {
                OverlayEnabled = OverlayEnabled,
                AgentLanguage = SelectedLanguage.Code,
                OverlayHotkeys = ReadHotkeys(basis.OverlayHotkeys),
                PluginSettings = ReadPluginSettings(basis.PluginSettings)
            };
            store.Save(settings);
            Current = settings;
            Error = null;
            Status = "Settings saved.";
            Saved?.Invoke();
            if (settings.OverlayEnabled != previous.OverlayEnabled
                || settings.OverlayHotkeys.Count != previous.OverlayHotkeys.Count
                || settings.OverlayHotkeys.Except(previous.OverlayHotkeys).Any())
                OverlaySettingsChanged?.Invoke();
        }
        catch (Exception exception)
        {
            Error = $"Cannot save {FilePath}: {exception.Message}";
            Status = "The last change is not saved.";
        }
    }

    private void BindEditors(AppSettings settings)
    {
        Hotkeys.Clear();
        foreach (var row in BuildHotkeys(settings.OverlayHotkeys))
        {
            row.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(HotkeySettingRow.Combination)) SaveEdits();
            };
            Hotkeys.Add(row);
        }

        PluginGroups.Clear();
        var names = plugins.ToDictionary(plugin => plugin.Id, plugin => plugin.DisplayName, StringComparer.Ordinal);
        var ids = new SortedSet<string>(names.Keys, StringComparer.Ordinal);
        foreach (var id in settings.PluginSettings.Keys) ids.Add(id);
        foreach (var id in ids)
        {
            settings.PluginSettings.TryGetValue(id, out var bag);
            bag ??= new Dictionary<string, JsonElement>();
            var declared = plugins.FirstOrDefault(plugin => plugin.Id == id)?.Settings ?? [];
            var rows = declared.Select(setting => new PluginSettingRow(id, setting,
                    bag.TryGetValue(setting.Key, out var value) ? value : null))
                .Concat(bag.Where(pair => declared.All(setting => setting.Key != pair.Key))
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => new PluginSettingRow(id, pair.Key, pair.Value)))
                .ToList();
            foreach (var row in rows)
                row.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(PluginSettingRow.TextValue) or nameof(PluginSettingRow.BoolValue)) SaveEdits();
                };
            PluginGroups.Add(new(id, names.GetValueOrDefault(id) ?? id, rows));
        }
    }

    private static IEnumerable<HotkeySettingRow> BuildHotkeys(Dictionary<string, string> stored)
    {
        yield return new("ToggleVisibility", "Toggle overlay visibility",
            CanonicalOrStored(stored, "ToggleVisibility", OverlayController.DefaultVisibilityHotkey));
        yield return new("ToggleInteraction", "Toggle overlay interactive mode",
            CanonicalOrStored(stored, "ToggleInteraction", OverlayController.DefaultInteractiveHotkey));
        foreach (var pair in stored.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            if (pair.Key is "ToggleVisibility" or "ToggleInteraction") continue;
            yield return new(pair.Key, pair.Key, CanonicalOrStored(stored, pair.Key, pair.Value));
        }
    }

    private static string CanonicalOrStored(Dictionary<string, string> stored, string key, string fallback)
    {
        var value = stored.GetValueOrDefault(key);
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var parsed = HotkeyParser.TryParse(value);
        return parsed.Success ? HotkeyParser.Format(parsed.Modifiers, parsed.VirtualKey) : value;
    }

    /// <returns>The edited hotkeys, or the stored ones while any hotkey is invalid or used twice.</returns>
    private Dictionary<string, string> ReadHotkeys(Dictionary<string, string> stored)
    {
        var canonical = Hotkeys.ToDictionary(row => row,
            row => row.Validate(row.Combination) is null ? HotkeyParser.Normalize(row.Combination) : null);
        foreach (var (row, combination) in canonical)
        {
            var other = canonical.FirstOrDefault(pair => pair.Key != row && combination is not null
                && string.Equals(pair.Value, combination, StringComparison.OrdinalIgnoreCase)).Key;
            row.Error = row.Validate(row.Combination)
                ?? (other is null ? null : $"Hotkey {combination} is already used by {other.Label}.");
        }

        var hotkeys = new Dictionary<string, string>(stored, StringComparer.Ordinal);
        if (Hotkeys.Any(row => row.HasError))
        {
            foreach (var row in Hotkeys.Where(row => !row.HasError && stored.ContainsKey(row.Id)
                         && canonical[row] != HotkeyParser.Normalize(stored[row.Id])))
                row.Error = "Not saved until the other hotkeys are fixed.";
            return hotkeys;
        }

        foreach (var row in Hotkeys) hotkeys[row.Id] = canonical[row]!;
        return hotkeys;
    }

    private Dictionary<string, Dictionary<string, JsonElement>> ReadPluginSettings(
        Dictionary<string, Dictionary<string, JsonElement>> stored)
    {
        var plugins = stored.ToDictionary(pair => pair.Key,
            pair => pair.Value.ToDictionary(item => item.Key, item => item.Value.Clone(), StringComparer.Ordinal),
            StringComparer.Ordinal);
        foreach (var group in PluginGroups)
        {
            if (!plugins.TryGetValue(group.PluginId, out var bag))
            {
                bag = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                plugins[group.PluginId] = bag;
            }

            foreach (var row in group.Settings)
            {
                row.Error = row.Validate();
                if (row.Error is not null) continue;
                if (row.IsUnset) bag.Remove(row.Key);
                else bag[row.Key] = row.ToJson();
            }
        }

        return plugins;
    }
}
