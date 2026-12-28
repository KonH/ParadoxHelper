using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Saves;

[Trait("Category", "Integration")]
public sealed class Eu5LatestSaveIntegrationTests
{
    private const string LatestSaveFileName = "SP_ironman_88d2fe6e-ab81-485c-a253-f4c76bc14cf3.eu5";
    private const string NovemberSaveFileName = "autosave_9d15d402-3003-43f1-9786-3bad4edd3748.eu5";

    [Fact]
    public void Loads_real_latest_ironman_save_read_only()
    {
        var path = Path.Combine(Eu5Paths.SaveGamesDirectory, LatestSaveFileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"EU5 ironman save is missing at '{path}'.",
                path);
        }

        if (!File.Exists(RakalyRunner.ResolveDefaultRakalyPath()))
        {
            throw new FileNotFoundException(
                "Bundled rakaly is missing. Copy tools/rakaly/rakaly.exe into this worktree.",
                RakalyRunner.ResolveDefaultRakalyPath());
        }

        var cacheDir = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            var loaded = new Eu5SnapshotService(new Eu5SaveLocator(), new Eu5SnapshotCache(cacheDir))
                .LoadSave(LatestSaveFileName);
            Assert.Equal(LatestSaveFileName, loaded.Save.FileName);
            Assert.Equal("1337.4.1", loaded.Snapshot.Metadata.Date);
            Assert.Equal("1.4.10", loaded.Snapshot.Metadata.GameVersion);
            Assert.Equal("Pisa", loaded.Snapshot.Metadata.PlayerName);
            Assert.Equal("PIS", loaded.Snapshot.Player.Tag);
            Assert.Equal(1512, loaded.Snapshot.Player.CountryId);
            Assert.Empty(loaded.Snapshot.Wars);
            Assert.NotEmpty(loaded.Snapshot.OtherCountries);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Fact]
    public void Loads_november_sample_autosave_read_only()
    {
        var path = Path.Combine(Eu5Paths.SaveGamesDirectory, NovemberSaveFileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"EU5 November sample save is missing at '{path}'.",
                path);
        }

        if (!File.Exists(RakalyRunner.ResolveDefaultRakalyPath()))
        {
            throw new FileNotFoundException(
                "Bundled rakaly is missing. Copy tools/rakaly/rakaly.exe into this worktree.",
                RakalyRunner.ResolveDefaultRakalyPath());
        }

        var cacheDir = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            var loaded = new Eu5SnapshotService(new Eu5SaveLocator(), new Eu5SnapshotCache(cacheDir))
                .LoadSave(NovemberSaveFileName);
            Assert.Equal(NovemberSaveFileName, loaded.Save.FileName);
            Assert.Equal("1530.4.1", loaded.Snapshot.Metadata.Date);
            Assert.Equal("1.4.7", loaded.Snapshot.Metadata.GameVersion);
            Assert.Equal("NOV", loaded.Snapshot.Player.Tag);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }
}
