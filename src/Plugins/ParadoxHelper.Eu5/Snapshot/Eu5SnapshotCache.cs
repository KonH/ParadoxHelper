using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ParadoxHelper.Core;

namespace ParadoxHelper.Eu5.Snapshot;

public sealed class Eu5SnapshotCache
{
    public const int MaxEntries = 20;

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

        var key = $"{full}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Eu5SnapshotExtractor.SchemaVersion}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        return Path.Combine(CacheDirectory, hash + ".json");
    }

    public Eu5Snapshot GetOrCreate(string savePath, Func<TextReader> openMeltedText)
    {
        ArgumentNullException.ThrowIfNull(openMeltedText);
        var cachePath = GetCacheFilePath(savePath);
        if (File.Exists(cachePath))
        {
            try
            {
                var cached = Read(cachePath);
                TestHookAfterRead?.Invoke();
                EnsureUnchanged(savePath, cachePath);
                return cached;
            }
            catch (Eu5SnapshotCacheException)
            {
                // Incomplete or corrupt entry: treat as a miss and extract again.
            }
        }

        Eu5Snapshot snapshot;
        using (var melted = openMeltedText())
        {
            snapshot = new Eu5SnapshotExtractor().Extract(melted);
        }

        EnsureUnchanged(savePath, cachePath);
        WriteAtomic(cachePath, snapshot);
        Prune();
        return snapshot;
    }

    public Eu5Snapshot Read(string cachePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cachePath);
        try
        {
            using var stream = new FileStream(
                cachePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            var snapshot = JsonSerializer.Deserialize<Eu5Snapshot>(stream, Eu5SnapshotJson.Options);
            if (snapshot is null)
            {
                throw new Eu5SnapshotCacheException(cachePath, new JsonException("Cache JSON deserialized to null."));
            }

            if (snapshot.SchemaVersion != Eu5SnapshotExtractor.SchemaVersion)
            {
                throw new Eu5SnapshotCacheException(
                    cachePath,
                    new InvalidDataException($"Cache schema {snapshot.SchemaVersion} does not match {Eu5SnapshotExtractor.SchemaVersion}."));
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

    public void WriteAtomic(string cachePath, Eu5Snapshot snapshot)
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
    }

    private void EnsureUnchanged(string savePath, string cachePath)
    {
        if (GetCacheFilePath(savePath) != cachePath)
        {
            throw new IOException("Save changed while being read. Retry after saving finishes.");
        }
    }
}
