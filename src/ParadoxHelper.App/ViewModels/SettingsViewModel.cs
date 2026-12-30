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
    public AppSettings? Current { get; private set; }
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
        try
        {
            Current = store.Load();
            OverlayEnabled = Current.OverlayEnabled;
            SelectedLanguage = AgentLanguage.FromCode(Current.AgentLanguage);
            BindEditors(Current);
            Error = null;
            Status = "Settings loaded.";
            Saved?.Invoke();
        }
        catch (Exception exception)
        {
            Current = null;
            Hotkeys.Clear();
            PluginGroups.Clear();
            Error = $"Cannot read {FilePath}: {exception.Message}";
            Status = "Saving is disabled until the file is repaired and reloaded.";
        }
        SaveCommand.NotifyCanExecuteChanged();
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

    private bool CanSave() => Current is not null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (Current is null) return;
        try
        {
            Persist(Current with
            {
                OverlayEnabled = OverlayEnabled,
                AgentLanguage = SelectedLanguage.Code,
                OverlayHotkeys = ReadHotkeys(),
                PluginSettings = ReadPluginSettings()
            });
            BindEditors(Current);
        }
        catch (Exception exception) { Error = exception.Message; }
    }

    private void Persist(AppSettings settings)
    {
        try
        {
            store.Save(settings);
            Current = settings;
            Error = null;
            Status = "Settings saved.";
            Saved?.Invoke();
        }
        catch (Exception exception) { Error = $"Cannot save {FilePath}: {exception.Message}"; }
    }

    private void BindEditors(AppSettings settings)
    {
        Hotkeys.Clear();
        foreach (var row in BuildHotkeys(settings.OverlayHotkeys))
            Hotkeys.Add(row);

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
                    .Select(pair => new PluginSettingRow(id, pair.Key, pair.Value)));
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

    private Dictionary<string, string> ReadHotkeys()
    {
        var hotkeys = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Hotkeys)
        {
            row.Error = row.Validate(row.Combination);
            if (row.Error is not null)
                throw new InvalidDataException($"{row.Label}: {row.Error}");
            var canonical = HotkeyParser.Normalize(row.Combination);
            if (seen.TryGetValue(canonical, out var other))
                throw new InvalidDataException($"Hotkey {canonical} is already used by {other}.");
            seen[canonical] = row.Label;
            row.Combination = canonical;
            hotkeys[row.Id] = canonical;
        }

        if (Current is not null)
        {
            foreach (var pair in Current.OverlayHotkeys)
            {
                if (!hotkeys.ContainsKey(pair.Key))
                    hotkeys[pair.Key] = pair.Value;
            }
        }

        return hotkeys;
    }

    private Dictionary<string, Dictionary<string, JsonElement>> ReadPluginSettings()
    {
        var plugins = new Dictionary<string, Dictionary<string, JsonElement>>(StringComparer.Ordinal);
        if (Current is not null)
        {
            foreach (var pair in Current.PluginSettings)
                plugins[pair.Key] = pair.Value.ToDictionary(item => item.Key, item => item.Value.Clone(), StringComparer.Ordinal);
        }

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
                if (row.Error is not null)
                    throw new InvalidDataException($"{group.DisplayName}: {row.Error}");
                if (row.IsUnset) bag.Remove(row.Key);
                else bag[row.Key] = row.ToJson();
            }
        }

        return plugins;
    }
}
