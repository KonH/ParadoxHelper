namespace ParadoxHelper.Eu5.Snapshot;

public sealed class Eu5SnapshotCacheException : Exception
{
    public Eu5SnapshotCacheException(string cacheFilePath, Exception innerException)
        : base($"EU5 snapshot cache file '{cacheFilePath}' is corrupt and cannot be read.", innerException)
    {
        CacheFilePath = cacheFilePath;
    }

    public string CacheFilePath { get; }
}
