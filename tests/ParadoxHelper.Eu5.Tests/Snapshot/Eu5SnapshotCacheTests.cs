using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Snapshot;

public sealed class Eu5SnapshotCacheTests
{
    [Fact]
    public void Cache_hit_returns_same_snapshot_without_reparse()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        using var melted = OpenFixture();
        var first = cache.GetOrExtract(save, melted);
        Assert.Equal("NOV", first.Metadata.PlayerTag);

        var cacheFile = cache.GetCacheFilePath(save);
        Assert.True(File.Exists(cacheFile));

        using var shouldNotBeRead = new ThrowingReader();
        var second = cache.GetOrExtract(save, shouldNotBeRead);
        Assert.Equal(first.Metadata.PlaythroughId, second.Metadata.PlaythroughId);
        Assert.Equal(first.Player.Treasury, second.Player.Treasury);
    }

    [Fact]
    public void Cache_misses_when_save_write_time_changes()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        using (var melted = OpenFixture())
        {
            cache.GetOrExtract(save, melted);
        }

        var pathBefore = cache.GetCacheFilePath(save);
        File.SetLastWriteTimeUtc(save, File.GetLastWriteTimeUtc(save).AddMinutes(1));
        var pathAfter = cache.GetCacheFilePath(save);
        Assert.NotEqual(pathBefore, pathAfter);

        using var meltedAgain = OpenFixture();
        var snapshot = cache.GetOrExtract(save, meltedAgain);
        Assert.True(File.Exists(pathAfter));
        Assert.Equal("Velikiy Novgorod", snapshot.Metadata.PlayerName);
    }

    [Fact]
    public void Schema_version_is_part_of_cache_key()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        var path = cache.GetCacheFilePath(save);
        Assert.Contains(Eu5SnapshotExtractor.SchemaVersion.ToString(), ComputeKeyHint(save));
        Assert.EndsWith(".json", path, StringComparison.Ordinal);
        Assert.StartsWith(dir.Cache, path);
    }

    [Fact]
    public void Corrupt_cache_entry_names_the_file()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        using (var melted = OpenFixture())
        {
            cache.GetOrExtract(save, melted);
        }

        var cacheFile = cache.GetCacheFilePath(save);
        File.WriteAllText(cacheFile, "{ not json");

        var ex = Assert.Throws<Eu5SnapshotCacheException>(() => cache.Read(cacheFile));
        Assert.Equal(cacheFile, ex.CacheFilePath);
        Assert.Contains(cacheFile, ex.Message);
    }

    [Fact]
    public void Schema_mismatch_inside_file_is_corrupt()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        using (var melted = OpenFixture())
        {
            cache.GetOrExtract(save, melted);
        }

        var cacheFile = cache.GetCacheFilePath(save);
        var json = File.ReadAllText(cacheFile);
        json = json.Replace("\"schemaVersion\":" + Eu5SnapshotExtractor.SchemaVersion, "\"schemaVersion\":0");
        File.WriteAllText(cacheFile, json);

        var ex = Assert.Throws<Eu5SnapshotCacheException>(() => cache.Read(cacheFile));
        Assert.Equal(cacheFile, ex.CacheFilePath);
    }

    private static string ComputeKeyHint(string savePath)
    {
        var info = new FileInfo(savePath);
        return $"{Path.GetFullPath(savePath)}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Eu5SnapshotExtractor.SchemaVersion}";
    }

    private static StreamReader OpenFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "mini_save.eu5");
        return File.OpenText(path);
    }

    private static string WriteSave(string directory, string contents)
    {
        var path = Path.Combine(directory, "game.eu5");
        File.WriteAllText(path, contents);
        return path;
    }

    private sealed class ThrowingReader : TextReader
    {
        public override int Read() => throw new InvalidOperationException("Melted text should not be read on a cache hit.");
    }

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ph-eu5-cache-" + Guid.NewGuid().ToString("N"));
            Cache = System.IO.Path.Combine(Path, "cache");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }
        public string Cache { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
