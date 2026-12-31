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
    /// <summary>Changes that are not in the file yet, one per setting.</summary>
    private readonly OrderedDictionary<string, Func<AppSettings, AppSettings>> pending = new(StringComparer.Ordinal);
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
        // The chat keeps showing an unsaved agent pick, so it is written; every other control is read from the file again.
        var agent = pending.GetValueOrDefault("agent");
        pending.Clear();
        if (agent is not null) pending["agent"] = agent;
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
            if (pending.Count > 0) Write();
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

    partial void OnSelectedLanguageChanged(AgentLanguage value)
    {
        if (!binding && CanEdit) Change("language", settings => settings with { AgentLanguage = value.Code });
    }

    partial void OnOverlayEnabledChanged(bool value)
    {
        if (!binding && CanEdit) Change("overlay", settings => settings with { OverlayEnabled = value });
    }

    public void SelectAgent(string? id) => Change("agent", settings => settings with { SelectedAgentPluginId = id });

    /// <param name="keepsEffort">Whether the new model offers the saved effort.</param>
    public void SelectModel(string agentId, string? model, Func<string, bool> keepsEffort) => ChangeChoice($"model:{agentId}", agentId,
        choice => new() { Model = model, Effort = choice.Effort is { } effort && keepsEffort(effort) ? effort : null });

    public void SelectEffort(string agentId, string? effort) =>
        ChangeChoice($"effort:{agentId}", agentId, choice => choice with { Effort = effort });

    private void ChangeChoice(string setting, string agentId, Func<AgentChoice, AgentChoice> apply) => Change(setting, settings =>
        settings with
        {
            Agents = new Dictionary<string, AgentChoice>(settings.Agents)
            {
                [agentId] = apply(settings.Agents.GetValueOrDefault(agentId) ?? new())
            }
        });

    /// <summary>
    /// Applies the change to the file as it is now, so another running app keeps its own changes.
    /// A change that cannot be written stays pending and goes with the next one.
    /// </summary>
    private void Change(string setting, Func<AppSettings, AppSettings> apply)
    {
        pending.Remove(setting);
        pending.Add(setting, apply);
        if (Current is not null) Write();
    }

    private void Write()
    {
        var previous = Current!;
        try
        {
            var settings = store.Update(file => pending.Values.Aggregate(file, (result, change) => change(result)));
            pending.Clear();
            Current = settings;
            ShowSaved(settings);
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

    private void ShowSaved(AppSettings settings)
    {
        binding = true;
        try
        {
            OverlayEnabled = settings.OverlayEnabled;
            SelectedLanguage = AgentLanguage.FromCode(settings.AgentLanguage);
            foreach (var row in Hotkeys.Where(row => !row.HasError)) row.Stored = row.Combination;
        }
        finally { binding = false; }
    }

    private void BindEditors(AppSettings settings)
    {
        Hotkeys.Clear();
        foreach (var row in BuildHotkeys(settings.OverlayHotkeys))
        {
            row.PropertyChanged += (_, args) =>
            {
                if (!binding && args.PropertyName == nameof(HotkeySettingRow.Combination)) SaveHotkeys();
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
                    if (args.PropertyName is nameof(PluginSettingRow.TextValue) or nameof(PluginSettingRow.BoolValue))
                        SavePluginSetting(row);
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

    /// <summary>Saves the edited hotkeys, but none while any hotkey is invalid or used twice.</summary>
    private void SaveHotkeys()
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

        var edited = Hotkeys.Where(row => row.Combination != row.Stored).ToList();
        if (Hotkeys.Any(row => row.HasError))
        {
            pending.Remove("hotkeys");
            foreach (var row in edited.Where(row => !row.HasError)) row.Error = "Not saved until the other hotkeys are fixed.";
            return;
        }

        var changes = edited.ToDictionary(row => row, row => canonical[row]!);
        Change("hotkeys", settings =>
        {
            var hotkeys = new Dictionary<string, string>(settings.OverlayHotkeys, StringComparer.Ordinal);
            foreach (var (row, combination) in changes) hotkeys[row.Id] = combination;
            // Another running app may have taken a combination since this page was read.
            var merged = BuildHotkeys(hotkeys).ToList();
            var taken = changes.ToDictionary(pair => pair.Key, pair => merged.FirstOrDefault(item => item.Id != pair.Key.Id
                && string.Equals(item.Combination, pair.Value, StringComparison.OrdinalIgnoreCase)));
            if (taken.Values.All(other => other is null)) return settings with { OverlayHotkeys = hotkeys };
            foreach (var (row, other) in taken)
                row.Error = other is null
                    ? "Not saved until the other hotkeys are fixed."
                    : $"Hotkey {changes[row]} is already used by {other.Label}.";
            return settings;
        });
    }

    /// <summary>Saves one plugin setting; an invalid value keeps the stored one.</summary>
    private void SavePluginSetting(PluginSettingRow row)
    {
        var setting = $"plugin:{row.PluginId}:{row.Key}";
        row.Error = row.Validate();
        if (row.Error is not null)
        {
            pending.Remove(setting);
            return;
        }

        JsonElement? value = row.IsUnset ? null : row.ToJson();
        Change(setting, settings =>
        {
            var plugins = new Dictionary<string, Dictionary<string, JsonElement>>(settings.PluginSettings, StringComparer.Ordinal);
            var bag = new Dictionary<string, JsonElement>(plugins.GetValueOrDefault(row.PluginId) ?? [], StringComparer.Ordinal);
            if (value is { } element) bag[row.Key] = element;
            else bag.Remove(row.Key);
            plugins[row.PluginId] = bag;
            return settings with { PluginSettings = plugins };
        });
    }
}
