using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ParadoxHelper.App.Overlay;
using ParadoxHelper.App.Settings;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.App.Views;
using ParadoxHelper.Core;

namespace ParadoxHelper.App.Tests;

public sealed class SettingsValidationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ParadoxHelper.App.Tests", Guid.NewGuid().ToString("N"));
    private SettingsStore Store => new(root);

    [Fact]
    public void Invalid_hotkeys_and_plugin_values_do_not_write_settings()
    {
        Directory.CreateDirectory(root);
        Store.Save(new AppSettings
        {
            OverlayHotkeys = new()
            {
                ["ToggleVisibility"] = "Ctrl+Shift+O",
                ["ToggleInteraction"] = "Ctrl+Shift+I"
            },
            PluginSettings = new()
            {
                ["eu5"] = new()
                {
                    ["country"] = JsonSerializer.SerializeToElement("BYZ"),
                    ["limit"] = JsonSerializer.SerializeToElement(3),
                    ["enabled"] = JsonSerializer.SerializeToElement(true),
                    ["savePath"] = JsonSerializer.SerializeToElement(@"C:\saves"),
                    ["extra"] = JsonSerializer.SerializeToElement(new { nested = true })
                }
            }
        });
        var original = File.ReadAllText(Store.FilePath);
        var model = new SettingsViewModel(Store, [new("eu5", "Europa Universalis V")]);

        model.Hotkeys[0].Combination = "";
        model.SaveCommand.Execute(null);
        Assert.NotNull(model.Error);
        Assert.Equal(original, File.ReadAllText(Store.FilePath));

        model.ReloadCommand.Execute(null);
        model.Hotkeys[0].Combination = "Ctrl+Shift+I";
        model.SaveCommand.Execute(null);
        Assert.Contains("already used", model.Error);
        Assert.Equal(original, File.ReadAllText(Store.FilePath));

        model.ReloadCommand.Execute(null);
        model.Hotkeys[0].Combination = "Shift+O";
        model.SaveCommand.Execute(null);
        Assert.NotNull(model.Error);
        Assert.Equal(original, File.ReadAllText(Store.FilePath));

        model.ReloadCommand.Execute(null);
        var number = model.PluginGroups.Single().Settings.Single(row => row.Key == "limit");
        number.TextValue = "nope";
        model.SaveCommand.Execute(null);
        Assert.Contains("must be a number", model.Error);
        Assert.Equal(original, File.ReadAllText(Store.FilePath));

        model.ReloadCommand.Execute(null);
        var path = model.PluginGroups.Single().Settings.Single(row => row.Key == "savePath");
        path.TextValue = " ";
        model.SaveCommand.Execute(null);
        Assert.Contains("must be a path", model.Error);
        Assert.Equal(original, File.ReadAllText(Store.FilePath));
    }

    [Fact]
    public void Valid_save_keeps_unknown_plugin_fields_and_hotkey_defaults()
    {
        var model = new SettingsViewModel(Store, [new("eu5", "Europa Universalis V")]);
        Assert.Equal("Ctrl+Shift+O", model.Hotkeys.Single(row => row.Id == "ToggleVisibility").Combination);
        Assert.Equal("Ctrl+Shift+I", model.Hotkeys.Single(row => row.Id == "ToggleInteraction").Combination);

        Store.Save(new AppSettings
        {
            OverlayHotkeys = new() { ["ToggleVisibility"] = "Alt+F8", ["ToggleInteraction"] = "Ctrl+Shift+I", ["Extra"] = "Ctrl+F2" },
            PluginSettings = new()
            {
                ["eu5"] = new()
                {
                    ["country"] = JsonSerializer.SerializeToElement("BYZ"),
                    ["extra"] = JsonSerializer.SerializeToElement(new { nested = true })
                }
            }
        });
        model.ReloadCommand.Execute(null);
        model.PluginGroups.Single().Settings.Single(row => row.Key == "country").TextValue = "FRA";
        model.SaveCommand.Execute(null);
        Assert.Null(model.Error);

        var loaded = Store.Load();
        Assert.Equal("Alt+F8", loaded.OverlayHotkeys["ToggleVisibility"]);
        Assert.Equal("Ctrl+F2", loaded.OverlayHotkeys["Extra"]);
        Assert.Equal("FRA", loaded.PluginSettings["eu5"]["country"].GetString());
        Assert.True(loaded.PluginSettings["eu5"]["extra"].GetProperty("nested").GetBoolean());
    }

    [AvaloniaFact]
    public void Declared_plugin_setting_is_shown_empty_saved_when_set_and_removed_when_cleared()
    {
        var model = new SettingsViewModel(Store, [new("eu5", "Europa Universalis V", [new PluginSettingDefinition("installPath", "EU5 install folder", "Leave empty to find it.")])]);
        var view = new SettingsView { DataContext = model };
        var window = new Window { Width = 800, Height = 700, Content = view };
        window.Show();
        window.UpdateLayout();
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == "EU5 install folder");
        window.Close();

        void Save(string value)
        {
            model.PluginGroups.Single().Settings.Single().TextValue = value;
            model.SaveCommand.Execute(null);
            Assert.Null(model.Error);
        }
        Save("");
        Assert.Empty(Store.Load().PluginSettings["eu5"]);
        Save(@"D:\Games\EU5");
        Assert.Equal(@"D:\Games\EU5", PluginSettingsFile.ReadText("eu5", "installPath", root));
        Save(" ");
        Assert.Empty(Store.Load().PluginSettings["eu5"]);
    }

    [AvaloniaFact]
    public void Settings_page_shows_hotkey_and_plugin_inputs_instead_of_json()
    {
        Directory.CreateDirectory(root);
        Store.Save(new AppSettings
        {
            PluginSettings = new() { ["eu5"] = new() { ["country"] = JsonSerializer.SerializeToElement("BYZ") } }
        });
        var model = new SettingsViewModel(Store, [new("eu5", "Europa Universalis V")]);
        var view = new SettingsView { DataContext = model };
        var window = new Window { Width = 800, Height = 700, Content = view };
        window.Show();
        window.UpdateLayout();

        Assert.NotNull(view.FindControl<ItemsControl>("HotkeyList"));
        Assert.NotNull(view.FindControl<ItemsControl>("PluginSettingsList"));
        var boxes = view.GetVisualDescendants().OfType<TextBox>().ToArray();
        Assert.Contains(boxes, box => box.Name == "HotkeyInput" && box.Text == "Ctrl+Shift+O");
        Assert.Contains(boxes, box => box.Name == "PluginSettingInput" && box.Text == "BYZ");
        Assert.DoesNotContain(boxes, box => box.AcceptsReturn);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), block => block.Text?.Contains("JSON") == true);
        window.Close();
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}
