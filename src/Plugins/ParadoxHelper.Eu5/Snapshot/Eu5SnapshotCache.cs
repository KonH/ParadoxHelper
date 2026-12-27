using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ParadoxHelper.Core;

namespace ParadoxHelper.Eu5.Snapshot;

public sealed class Eu5SnapshotCache
{
    public Eu5SnapshotCache(string? cacheDirectory = null)
    {
        CacheDirectory = cacheDirectory ?? Path.Combine(AppPaths.DataDirectory, "cache", "eu5");
    }

    public string CacheDirectory { get; }

    public string GetCacheFilePath(string savePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(savePath);
        var info = new FileInfo(savePath);
        if (!info.Exists)
        {
            throw new FileNotFoundException($"Save file '{savePath}' was not found.", savePath);
        }

        var key = $"{Path.GetFullPath(savePath)}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Eu5SnapshotExtractor.SchemaVersion}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        return Path.Combine(CacheDirectory, hash + ".json");
    }

    public Eu5Snapshot GetOrExtract(string savePath, TextReader meltedText)
    {
        ArgumentNullException.ThrowIfNull(meltedText);
        var cachePath = GetCacheFilePath(savePath);
        if (File.Exists(cachePath))
        {
            return Read(cachePath);
        }

        var snapshot = new Eu5SnapshotExtractor().Extract(meltedText);
        WriteAtomic(cachePath, snapshot);
        return snapshot;
    }

    public Eu5Snapshot Read(string cachePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cachePath);
        try
        {
            var json = File.ReadAllBytes(cachePath);
            var snapshot = JsonSerializer.Deserialize<Eu5Snapshot>(json, Eu5SnapshotJson.Options);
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
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}
