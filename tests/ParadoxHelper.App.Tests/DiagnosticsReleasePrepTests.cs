using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ParadoxHelper.App.Diagnostics;
using ParadoxHelper.App.Hosting;
using ParadoxHelper.App.ViewModels;
using ParadoxHelper.Core;

namespace ParadoxHelper.App.Tests;

public sealed class DiagnosticsReleasePrepTests
{
    [AvaloniaFact]
    public async Task DiagnosticsShowsVersionAndOpenLogsFolderButton()
    {
        await using var shell = new ShellViewModel(
            new PluginHost([]),
            new ParadoxHelper.App.Settings.SettingsStore(Path.Combine(Path.GetTempPath(), "ParadoxHelper.App.Tests", Guid.NewGuid().ToString("N"))),
            Path.GetTempPath(),
            new("paradox-helper", "missing.exe", []),
            "missing-skills");
        var window = new MainWindow(shell);
        window.Show();
        shell.SelectedPage = shell.Pages.Single(page => page.Title == "Diagnostics");
        window.UpdateLayout();

        var expected = $"Version {ProjectVersion.Current}";
        Assert.Equal(expected, shell.VersionText);
        Assert.Equal(expected, shell.Diagnostics.VersionText);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == expected);
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Open logs folder"));
        window.Close();
    }

    [Fact]
    public void OpenLogsFolderUsesSeamAndShowsErrorWhenOpenFails()
    {
        var logs = Path.Combine(Path.GetTempPath(), "ParadoxHelper.App.Tests", Guid.NewGuid().ToString("N"), "logs");
        var opener = new RecordingLogsFolderOpener();
        var model = new DiagnosticsViewModel(new PluginHost([]), "missing.exe", "missing-skills", opener, logs);
        model.OpenLogsFolderCommand.Execute(null);
        Assert.Equal(logs, opener.Opened);
        Assert.True(Directory.Exists(logs));
        Assert.Null(model.OpenLogsError);

        opener.FailWith = new InvalidOperationException("Explorer refused the folder.");
        model.OpenLogsFolderCommand.Execute(null);
        Assert.Equal("Could not open the diagnostic logs folder: Explorer refused the folder.", model.OpenLogsError);
    }

    private sealed class RecordingLogsFolderOpener : ILogsFolderOpener
    {
        public string? Opened { get; private set; }
        public Exception? FailWith { get; set; }

        public void Open(string directory)
        {
            if (FailWith is not null)
                throw FailWith;
            Opened = directory;
        }
    }
}
