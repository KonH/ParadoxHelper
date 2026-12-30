using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Runtime;

public sealed class Eu5SnapshotServiceTests
{
    [Fact]
    public void CacheMissExtractsAndDiskHitNeverMelts()
    {
        using var fixture = new RuntimeFixture();
        var path = fixture.Save();
        var first = fixture.Service.LoadLatest();
        Assert.Equal("NOV", first.Snapshot.Player.Tag);
        Assert.Equal("latest.eu5", first.Save.FileName);
        Assert.Equal(File.GetLastWriteTimeUtc(path), first.Save.LastWriteTimeUtc.UtcDateTime);
        Assert.Equal("1530.4.1", first.Snapshot.Metadata.Date);
        var secondService = new Eu5SnapshotService(new Eu5SaveLocator(fixture.Root), fixture.Cache,
            _ => throw new InvalidOperationException("Cache hit must not melt"));
        Assert.Equal(first.Snapshot.Player.Tag, secondService.LoadLatest().Snapshot.Player.Tag);
        Assert.Equal(1, fixture.Melts);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        fixture.Service.LoadLatest();
        Assert.Equal(2, fixture.Melts);
    }

    [Fact]
    public void NoSavesAndMissingNameFailClearly()
    {
        using var fixture = new RuntimeFixture();
        Assert.Contains("No EU5 saves", Assert.Throws<InvalidOperationException>(() => fixture.Service.LoadLatest()).Message);
        Assert.Contains("save folder", Assert.Throws<FileNotFoundException>(() => fixture.Service.LoadSave("missing.eu5")).Message);
    }

    [Theory]
    [InlineData("../outside.eu5")]
    [InlineData("..\\outside.eu5")]
    [InlineData("C:\\outside.eu5")]
    [InlineData("/outside.eu5")]
    [InlineData("latest.eu5:stream")]
    [InlineData("")]
    public void RejectsPaths(string name)
    {
        using var fixture = new RuntimeFixture();
        Assert.Throws<ArgumentException>(() => fixture.Service.LoadSave(name));
        Assert.Equal(0, fixture.Melts);
    }

    [Fact]
    public void MeltAndExtractionFailuresDoNotPopulateCache()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        fixture.MeltOverride = _ => throw new IOException("test melt failure");
        Assert.Contains("Could not melt", Assert.Throws<IOException>(() => fixture.Service.LoadLatest()).Message);
        fixture.MeltOverride = _ => new StringReader("metadata={");
        Assert.Contains("Could not extract", Assert.Throws<InvalidDataException>(() => fixture.Service.LoadLatest()).Message);
        Assert.False(Directory.Exists(fixture.Cache.CacheDirectory));
    }

    [Fact]
    public void RejectsSaveChangedDuringMelt()
    {
        using var fixture = new RuntimeFixture();
        var path = fixture.Save();
        fixture.MeltOverride = _ =>
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(1));
            return new StringReader(fixture.Text);
        };
        Assert.Contains("changed while", Assert.Throws<IOException>(() => fixture.Service.LoadLatest()).Message);
        Assert.False(Directory.Exists(fixture.Cache.CacheDirectory));
    }

    [Fact]
    public void MeltReaderThrowingRakalyMeltExceptionDoesNotPopulateCache()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save();
        fixture.MeltOverride = _ => new ThrowingMeltReader();
        Assert.Contains("Could not melt", Assert.Throws<IOException>(() => fixture.Service.LoadLatest()).Message);
        Assert.False(Directory.Exists(fixture.Cache.CacheDirectory));
    }

    [Fact]
    public void RejectsSaveChangedAfterCacheRead()
    {
        using var fixture = new RuntimeFixture();
        var path = fixture.Save();
        fixture.Service.LoadLatest();
        Assert.Equal(1, fixture.Melts);
        var cacheFile = fixture.Cache.GetCacheFilePath(path);
        fixture.Cache.TestHookAfterRead = () => File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(1));
        Assert.Contains("changed while", Assert.Throws<IOException>(() => fixture.Service.LoadLatest()).Message);
        Assert.Equal(1, fixture.Melts);
        Assert.True(File.Exists(cacheFile));
    }

    [Fact]
    public void RejectsSymlinkedSave()
    {
        using var fixture = new RuntimeFixture();
        var outside = Path.Combine(Path.GetTempPath(), "ph-eu5-link-target-" + Guid.NewGuid().ToString("N") + ".eu5");
        File.WriteAllText(outside, "fixture save");
        try
        {
            var link = Path.Combine(fixture.Root, "latest.eu5");
            try
            {
                File.CreateSymbolicLink(link, outside);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                return;
            }

            if (!File.Exists(link) || (File.GetAttributes(link) & FileAttributes.ReparsePoint) == 0)
            {
                return;
            }

            Assert.Contains("link", Assert.Throws<IOException>(() => fixture.Service.LoadLatest()).Message);
            Assert.Equal(0, fixture.Melts);
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void ListsAndLoadsNamedSave()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save("previous.eu5", 1);
        fixture.Save();
        Assert.Equal(new[] { "latest.eu5", "previous.eu5" }, fixture.Service.ListRecentSaves().Select(save => save.FileName));
        Assert.Equal("previous.eu5", fixture.Service.LoadSave("previous.eu5").Save.FileName);
    }

    [Fact]
    public async Task LatestSaveIsChosenAfterWaitingForAnotherLoad()
    {
        using var fixture = new RuntimeFixture();
        fixture.Save("first.eu5", 2);
        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        fixture.MeltOverride = _ =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return new StringReader(fixture.Text);
        };
        var running = Task.Run(() => fixture.Service.LoadLatest());
        Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
        var waiting = Task.Run(() => fixture.Service.LoadLatest());
        await Task.Delay(300);
        fixture.Save("second.eu5", 1);
        release.Set();
        Assert.Equal("first.eu5", (await running).Save.FileName);
        Assert.Equal("second.eu5", (await waiting).Save.FileName);
    }

    private sealed class ThrowingMeltReader : TextReader
    {
        public override int Read() => throw new RakalyMeltException("melt died", "stderr");

        public override int Read(char[] buffer, int index, int count) =>
            throw new RakalyMeltException("melt died", "stderr");

        public override int Read(Span<char> buffer) => throw new RakalyMeltException("melt died", "stderr");
    }
}
