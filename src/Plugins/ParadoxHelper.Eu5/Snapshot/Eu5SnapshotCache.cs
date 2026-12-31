using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ParadoxHelper.Core;

namespace ParadoxHelper.Eu5.Snapshot;

public sealed class Eu5SnapshotCache
{
    public const int MaxEntries = 20;
    private const string WorldExtension = ".world";

    // Another build, such as the server of a working tree, may extract differently under the same schema version.
    private static readonly Guid ExtractorBuild = typeof(Eu5SnapshotExtractor).Module.ModuleVersionId;

    public Eu5SnapshotCache(string? cacheDirectory = null)
    {
        CacheDirectory = cacheDirectory ?? Path.Combine(AppPaths.DataDirectory, "cache", "eu5");
    }

    public string CacheDirectory { get; }

    internal Action? TestHookAfterRead { get; set; }

    public string GetCacheFilePath(string savePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(savePath);
        var info = new FileInfo(savePath);
        if (!info.Exists)
        {
            throw new FileNotFoundException($"Save file '{savePath}' was not found.", savePath);
        }

        var full = Path.GetFullPath(savePath);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            full = full.ToUpperInvariant();
        }

        var key = $"{full}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Eu5SnapshotExtractor.SchemaVersion}|{ExtractorBuild}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        return Path.Combine(CacheDirectory, hash + ".json");
    }

    public Eu5Snapshot GetOrCreate(string savePath, Func<TextReader> openMeltedText)
    {
        ArgumentNullException.ThrowIfNull(openMeltedText);
        return Load(savePath, openMeltedText, Read, extracted => extracted.Snapshot);
    }

    /// <summary>The snapshot together with the world data of the same save.</summary>
    public (Eu5Snapshot Snapshot, Eu5World World) GetOrCreateWithWorld(string savePath, Func<TextReader> openMeltedText)
    {
        ArgumentNullException.ThrowIfNull(openMeltedText);
        return Load(savePath, openMeltedText, path => (Read(path), ReadWorld(path)), extracted => extracted);
    }

    private T Load<T>(string savePath, Func<TextReader> openMeltedText, Func<string, T> read, Func<(Eu5Snapshot Snapshot, Eu5World World), T> select)
    {
        var cachePath = GetCacheFilePath(savePath);
        if (File.Exists(cachePath))
        {
            try
            {
                var cached = read(cachePath);
                TestHookAfterRead?.Invoke();
                EnsureUnchanged(savePath, cachePath);
                return cached;
            }
            catch (Eu5SnapshotCacheException)
            {
                // Incomplete or corrupt entry: treat as a miss and extract again.
            }
        }

        (Eu5Snapshot Snapshot, Eu5World World) extracted;
        using (var melted = openMeltedText())
        {
            extracted = new Eu5SnapshotExtractor().ExtractAll(melted);
        }

        EnsureUnchanged(savePath, cachePath);
        // The snapshot goes last: an entry without its world data is only a miss for callers that need it.
        WriteAtomic<Eu5World>(WorldPath(cachePath), extracted.World);
        WriteAtomic(cachePath, extracted.Snapshot);
        Prune();
        return select(extracted);
    }

    private static string WorldPath(string cachePath) => Path.ChangeExtension(cachePath, WorldExtension);

    public Eu5Snapshot Read(string cachePath) => Read<Eu5Snapshot>(cachePath, snapshot => snapshot.SchemaVersion);

    private static Eu5World ReadWorld(string cachePath)
    {
        var path = WorldPath(cachePath);
        try
        {
            return Read<Eu5World>(path, world => world.SchemaVersion);
        }
        catch (FileNotFoundException exception)
        {
            throw new Eu5SnapshotCacheException(path, exception);
        }
    }

    private static T Read<T>(string cachePath, Func<T, int> schemaVersion) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cachePath);
        try
        {
            using var stream = new FileStream(
                cachePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            var snapshot = JsonSerializer.Deserialize<T>(stream, Eu5SnapshotJson.Options);
            if (snapshot is null)
            {
                throw new Eu5SnapshotCacheException(cachePath, new JsonException("Cache JSON deserialized to null."));
            }

            if (schemaVersion(snapshot) != Eu5SnapshotExtractor.SchemaVersion)
            {
                throw new Eu5SnapshotCacheException(
                    cachePath,
                    new InvalidDataException($"Cache schema {schemaVersion(snapshot)} does not match {Eu5SnapshotExtractor.SchemaVersion}."));
            }

            return snapshot;
        }
        catch (Eu5SnapshotCacheException)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException or DecoderFallbackException)
        {
            throw new Eu5SnapshotCacheException(cachePath, ex);
        }
    }

    public void WriteAtomic(string cachePath, Eu5Snapshot snapshot) => WriteAtomic<Eu5Snapshot>(cachePath, snapshot);

    private void WriteAtomic<T>(string cachePath, T snapshot) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cachePath);
        ArgumentNullException.ThrowIfNull(snapshot);
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath) ?? CacheDirectory);
        var tempPath = cachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(snapshot, Eu5SnapshotJson.Options);
            File.WriteAllBytes(tempPath, json);
            File.Move(tempPath, cachePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            if (File.Exists(cachePath))
            {
                return;
            }

            throw;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    public void Prune()
    {
        if (!Directory.Exists(CacheDirectory))
        {
            return;
        }

        var extras = Directory.GetFiles(CacheDirectory, "*.json")
            .Select(path => new FileInfo(path))
            .OrderByDescending(info => info.LastWriteTimeUtc)
            .Skip(MaxEntries);
        foreach (var info in extras)
        {
            info.Delete();
        }

        // A fresh one can belong to an entry that another process is still writing.
        foreach (var world in Directory.GetFiles(CacheDirectory, "*" + WorldExtension)
                     .Where(path => !File.Exists(Path.ChangeExtension(path, ".json")) && File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddHours(-1)))
        {
            File.Delete(world);
        }
    }

    private void EnsureUnchanged(string savePath, string cachePath)
    {
        if (GetCacheFilePath(savePath) != cachePath)
        {
            throw new IOException("Save changed while being read. Retry after saving finishes.");
        }
    }
}
