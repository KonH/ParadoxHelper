using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Saves;

public sealed class Eu5SaveLocatorTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public Eu5SaveLocatorTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Lists_saves_newest_first_and_detects_autosaves()
    {
        var manual = Path.Combine(_directory, "Campaign.eu5");
        var autosave = Path.Combine(_directory, "autosave.eu5");
        File.WriteAllText(manual, "m");
        Thread.Sleep(50);
        File.WriteAllText(autosave, "a");

        var locator = new Eu5SaveLocator(_directory);
        var saves = locator.ListSaves();

        Assert.Equal(2, saves.Count);
        Assert.Equal(autosave, saves[0].FilePath);
        Assert.False(saves[1].IsAutosave);
        Assert.True(saves[0].IsAutosave);
        Assert.Equal("autosave.eu5", saves[0].FileName);
    }

    [Fact]
    public void GetLatest_returns_newest_save()
    {
        var older = Path.Combine(_directory, "older.eu5");
        var newer = Path.Combine(_directory, "newer.eu5");
        File.WriteAllText(older, "o");
        Thread.Sleep(50);
        File.WriteAllText(newer, "n");

        var latest = new Eu5SaveLocator(_directory).GetLatest();

        Assert.NotNull(latest);
        Assert.Equal(newer, latest.FilePath);
    }

    [Theory]
    [InlineData("autosave.eu5", true)]
    [InlineData("Autosave.eu5", true)]
    [InlineData("Ironman_Autosave_1729_01_02.eu5", true)]
    [InlineData("Velikiy Novgorod.eu5", false)]
    public void Autosave_detection_uses_file_name(string fileName, bool expected) =>
        Assert.Equal(expected, Eu5SaveLocator.IsAutosaveFileName(fileName));
}