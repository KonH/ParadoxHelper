using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Snapshot;

public sealed class Eu5SnapshotCacheTests
{
    [Fact]
    public void Cache_hit_does_not_open_melted_text()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        var opened = 0;
        var first = cache.GetOrCreate(save, () =>
        {
            opened++;
            return OpenFixture();
        });
        Assert.Equal(1, opened);
        Assert.Equal("NOV", first.Player.Tag);

        var second = cache.GetOrCreate(save, () => throw new InvalidOperationException("factory must not run on a cache hit"));
        Assert.Equal(first.Metadata.PlaythroughId, second.Metadata.PlaythroughId);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void Cache_disposes_reader_after_extract()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        var tracking = new TrackingReader(OpenFixture());
        cache.GetOrCreate(save, () => tracking);
        Assert.True(tracking.Disposed);
    }

    [Fact]
    public void Cache_misses_when_save_write_time_changes()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        cache.GetOrCreate(save, OpenFixture);
        var pathBefore = cache.GetCacheFilePath(save);
        File.SetLastWriteTimeUtc(save, File.GetLastWriteTimeUtc(save).AddMinutes(1));
        var pathAfter = cache.GetCacheFilePath(save);
        Assert.NotEqual(pathBefore, pathAfter);
        var snapshot = cache.GetOrCreate(save, OpenFixture);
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
        Assert.Contains(Eu5SnapshotExtractor.SchemaVersion.ToString(), KeyHint(save));
        Assert.EndsWith(".json", path, StringComparison.Ordinal);
        Assert.StartsWith(dir.Cache, path);
    }

    [Fact]
    public void Corrupt_cache_entry_names_the_file()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        cache.GetOrCreate(save, OpenFixture);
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
        cache.GetOrCreate(save, OpenFixture);
        var cacheFile = cache.GetCacheFilePath(save);
        var json = File.ReadAllText(cacheFile);
        json = json.Replace("\"schemaVersion\":" + Eu5SnapshotExtractor.SchemaVersion, "\"schemaVersion\":0");
        File.WriteAllText(cacheFile, json);
        var ex = Assert.Throws<Eu5SnapshotCacheException>(() => cache.Read(cacheFile));
        Assert.Equal(cacheFile, ex.CacheFilePath);
    }

    [Fact]
    public void Incomplete_json_does_not_materialize_null_metadata()
    {
        using var dir = new TempDir();
        var cache = new Eu5SnapshotCache(dir.Cache);
        Directory.CreateDirectory(dir.Cache);
        var path = Path.Combine(dir.Cache, "partial.json");
        File.WriteAllText(path, """{"schemaVersion":2}""");
        Assert.Throws<Eu5SnapshotCacheException>(() => cache.Read(path));
    }

    [Fact]
    public void Missing_required_list_and_int_fail_to_load()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        cache.GetOrCreate(save, OpenFixture);
        var cacheFile = cache.GetCacheFilePath(save);
        var json = File.ReadAllText(cacheFile);
        json = json.Replace("\"otherCountries\":", "\"_otherCountries\":");
        json = json.Replace("\"incomeBreakdown\":", "\"_incomeBreakdown\":");
        json = json.Replace("\"locationCount\":", "\"_locationCount\":");
        File.WriteAllText(cacheFile, json);
        var ex = Assert.Throws<Eu5SnapshotCacheException>(() => cache.Read(cacheFile));
        Assert.Equal(cacheFile, ex.CacheFilePath);
        Assert.Contains("required", ex.InnerException!.Message, StringComparison.OrdinalIgnoreCase);

        var opened = 0;
        var restored = cache.GetOrCreate(save, () =>
        {
            opened++;
            return OpenFixture();
        });
        Assert.Equal(1, opened);
        Assert.NotEmpty(restored.OtherCountries);
        Assert.NotNull(restored.Player.Finances.IncomeBreakdown);
        Assert.Equal(2, restored.Player.LocationCount);
    }

    [Fact]
    public void GetOrCreate_throws_without_writing_when_save_changes_during_melt()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        Assert.Throws<IOException>(() => cache.GetOrCreate(save, () =>
        {
            File.SetLastWriteTimeUtc(save, DateTime.UtcNow.AddDays(1));
            return OpenFixture();
        }));
        Assert.False(Directory.Exists(dir.Cache));
    }

    [Fact]
    public void Save_without_a_loan_database_is_read_from_the_cache()
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        using var fixture = OpenFixture();
        var text = fixture.ReadToEnd();
        Assert.Contains("loan_manager=", text);
        cache.GetOrCreate(save, () => new StringReader(text.Replace("loan_manager=", "unused=")));

        Assert.Null(cache.Read(cache.GetCacheFilePath(save)).Player.Finances.LoanCount);
    }

    [Fact]
    public void Prune_keeps_newest_max_entries()
    {
        using var dir = new TempDir();
        var cache = new Eu5SnapshotCache(dir.Cache);
        Directory.CreateDirectory(dir.Cache);
        for (var i = 0; i < Eu5SnapshotCache.MaxEntries + 5; i++)
        {
            var path = Path.Combine(dir.Cache, $"old{i:D2}.json");
            File.WriteAllText(path, "{}");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-i));
        }

        cache.Prune();
        Assert.Equal(Eu5SnapshotCache.MaxEntries, Directory.GetFiles(dir.Cache, "*.json").Length);
        Assert.True(File.Exists(Path.Combine(dir.Cache, "old00.json")));
        Assert.False(File.Exists(Path.Combine(dir.Cache, "old24.json")));
    }

    private static string KeyHint(string savePath)
    {
        var info = new FileInfo(savePath);
        return $"{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Eu5SnapshotExtractor.SchemaVersion}";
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

    private sealed class TrackingReader : TextReader
    {
        private readonly TextReader _inner;

        public TrackingReader(TextReader inner) => _inner = inner;

        public bool Disposed { get; private set; }

        public override int Read() => _inner.Read();

        public override int Read(char[] buffer, int index, int count) => _inner.Read(buffer, index, count);

        public override int Read(Span<char> buffer) => _inner.Read(buffer);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
                Disposed = true;
            }

            base.Dispose(disposing);
        }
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
