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
        File.WriteAllText(autosave, "a");
        File.SetLastWriteTimeUtc(manual, DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(autosave, DateTime.UtcNow.AddDays(-1));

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
        File.WriteAllText(newer, "n");
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddDays(-1));

        var latest = new Eu5SaveLocator(_directory).GetLatest();

        Assert.NotNull(latest);
        Assert.Equal(newer, latest.FilePath);
    }

    [Fact]
    public void Equal_timestamps_sort_by_file_name()
    {
        var timestamp = DateTime.UtcNow.AddDays(-1);
        foreach (var name in new[] { "z.eu5", "a.eu5" })
        {
            var path = Path.Combine(_directory, name);
            File.WriteAllText(path, "save");
            File.SetLastWriteTimeUtc(path, timestamp);
        }
        Assert.Equal(new[] { "a.eu5", "z.eu5" }, new Eu5SaveLocator(_directory).ListSaves().Select(s => s.FileName));
    }

    [Fact]
    public void Missing_folder_throws_but_existing_empty_folder_returns_null()
    {
        Assert.Null(new Eu5SaveLocator(_directory).GetLatest());
        var missing = Path.Combine(_directory, "missing");
        Assert.Contains(missing, Assert.Throws<DirectoryNotFoundException>(() => new Eu5SaveLocator(missing).ListSaves()).Message);
    }

    [Fact]
    public void Save_file_name_follows_file_path()
    {
        var info = Eu5SaveLocator.ToSaveInfo(Path.Combine(_directory, "old.eu5"));
        Assert.Equal("new.eu5", (info with { FilePath = Path.Combine(_directory, "new.eu5") }).FileName);
    }

    [Theory]
    [InlineData("autosave.eu5", true)]
    [InlineData("Autosave.eu5", true)]
    [InlineData("Ironman_Autosave_1729_01_02.eu5", true)]
    [InlineData("Velikiy Novgorod.eu5", false)]
    public void Autosave_detection_uses_file_name(string fileName, bool expected) =>
        Assert.Equal(expected, Eu5SaveLocator.IsAutosaveFileName(fileName));
}
