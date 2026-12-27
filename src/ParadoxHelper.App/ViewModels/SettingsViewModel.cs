using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParadoxHelper.App.Settings;

namespace ParadoxHelper.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsStore store;
    public AppSettings? Current { get; private set; }
    public string FilePath => store.FilePath;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string hotkeysJson = "";
    [ObservableProperty] private string pluginSettingsJson = "";
    [ObservableProperty] private string status = "";
    [ObservableProperty] private bool overlayEnabled;
    [ObservableProperty] private string? overlayError;
    public event Action? Saved;

    public SettingsViewModel(SettingsStore store)
    {
        this.store = store;
        Reload();
    }

    [RelayCommand]
    private void Reload()
    {
        try
        {
            Current = store.Load();
            OverlayEnabled = Current.OverlayEnabled;
            HotkeysJson = JsonSerializer.Serialize(Current.OverlayHotkeys, new JsonSerializerOptions { WriteIndented = true });
            PluginSettingsJson = JsonSerializer.Serialize(Current.PluginSettings, new JsonSerializerOptions { WriteIndented = true });
            Error = null;
            Status = "Settings loaded.";
            Saved?.Invoke();
        }
        catch (Exception exception)
        {
            Current = null;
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

    private bool CanSave() => Current is not null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (Current is null) return;
        try
        {
            var hotkeys = JsonSerializer.Deserialize<Dictionary<string, string>>(HotkeysJson)
                ?? throw new InvalidDataException("Hotkeys must be a JSON object.");
            var plugins = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(PluginSettingsJson)
                ?? throw new InvalidDataException("Plugin settings must be a JSON object.");
            if (plugins.Any(pair => pair.Value is null) || hotkeys.Any(pair => string.IsNullOrWhiteSpace(pair.Value)))
                throw new InvalidDataException("Settings bags and hotkeys must not be null or empty.");
            Persist(Current with { OverlayEnabled = OverlayEnabled, OverlayHotkeys = hotkeys, PluginSettings = plugins });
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
}
