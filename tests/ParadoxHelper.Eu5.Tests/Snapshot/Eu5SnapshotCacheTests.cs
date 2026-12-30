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

    [Theory]
    [InlineData("missing")]
    [InlineData("corrupt")]
    [InlineData("old schema")]
    public void World_data_is_cached_with_the_snapshot_and_extracted_again_when_damaged(string damage)
    {
        using var dir = new TempDir();
        var save = WriteSave(dir.Path, "a");
        var cache = new Eu5SnapshotCache(dir.Cache);
        var opened = 0;
        TextReader Open()
        {
            opened++;
            return File.OpenText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "great_power.eu5"));
        }
        cache.GetOrCreate(save, Open);
        var (_, world) = cache.GetOrCreateWithWorld(save, Open);
        Assert.Equal(1, opened);
        Assert.Equal(("0123456789abcdef0123456789abcdef01234567", false), (world.GameCodeHash, world.HasPlayset));
        Assert.Equal((36, "home_1"), (world.LocationNames.Count, world.LocationNames[0]));
        Assert.Equal([new(1, 2, 1), new(4, 0), new(5, 2, 2)], world.Locations.Where(location => location.Id is 1 or 4 or 5));
        Assert.Equal(new Eu5WorldCountry(4, "ALY", true, false, 20, 2), world.Countries.Single(country => country.Tag == "ALY"));
        Assert.Equal([new Eu5Dependency(1, 2, "vassal")], world.Dependencies);

        var path = Assert.Single(Directory.GetFiles(dir.Cache, "*.world"));
        if (damage == "missing") File.Delete(path);
        else File.WriteAllText(path, damage == "corrupt" ? "{" : File.ReadAllText(path).Replace($"\"schemaVersion\":{Eu5SnapshotExtractor.SchemaVersion}", "\"schemaVersion\":1"));
        cache.GetOrCreate(save, Open);
        Assert.Equal(1, opened);
        Assert.Equal(36, cache.GetOrCreateWithWorld(save, Open).World.LocationNames.Count);
        Assert.Equal(2, opened);
        cache.GetOrCreateWithWorld(save, Open);
        Assert.Equal(2, opened);
    }

    [Fact]
    public void Prune_removes_old_world_data_without_a_snapshot()
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(dir.Cache);
        foreach (var name in new[] { "kept.json", "kept.world", "orphan.world", "fresh.world" })
            File.WriteAllText(Path.Combine(dir.Cache, name), "{}");
        foreach (var name in new[] { "kept.world", "orphan.world" })
            File.SetLastWriteTimeUtc(Path.Combine(dir.Cache, name), DateTime.UtcNow.AddHours(-2));

        new Eu5SnapshotCache(dir.Cache).Prune();

        Assert.Equal(["fresh.world", "kept.json", "kept.world"], Directory.GetFiles(dir.Cache).Select(Path.GetFileName).Order());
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
