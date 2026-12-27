using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Runtime;

public sealed record Eu5SaveSnapshot(Eu5SaveInfo Save, Eu5Snapshot Snapshot);

public sealed class Eu5SnapshotService
{
    private readonly Eu5SaveLocator locator;
    private readonly Eu5SnapshotCache cache;
    private readonly Func<string, TextReader> melt;
    private readonly object gate = new();

    public Eu5SnapshotService(Eu5SaveLocator? locator = null, Eu5SnapshotCache? cache = null,
        Func<string, TextReader>? melt = null)
    {
        this.locator = locator ?? new Eu5SaveLocator();
        this.cache = cache ?? new Eu5SnapshotCache();
        this.melt = melt ?? new RakalyRunner().Melt;
    }

    public IReadOnlyList<Eu5SaveInfo> ListRecentSaves() => locator.ListSaves()
        .OrderByDescending(save => save.LastWriteTimeUtc).ThenBy(save => save.FileName, StringComparer.Ordinal).ToArray();

    public Eu5SaveSnapshot LoadLatest() => Load(ListRecentSaves().FirstOrDefault()
        ?? throw new InvalidOperationException("No EU5 saves found. Create a manual save or enable autosaves in EU5."));

    public Eu5SaveSnapshot LoadSave(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName)
            || fileName.IndexOfAny(['/', '\\', ':']) >= 0 || fileName is "." or "..")
            throw new ArgumentException("Provide a save file name only, without a path.", nameof(fileName));
        var save = ListRecentSaves().FirstOrDefault(save => string.Equals(save.FileName, fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException($"EU5 save '{fileName}' was not found in the save folder.");
        return Load(save);
    }

    private Eu5SaveSnapshot Load(Eu5SaveInfo save)
    {
        lock (gate)
        {
            if ((File.GetAttributes(save.FilePath) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Save '{save.FileName}' is a link; use a regular file inside the save folder.");
            var cachePath = cache.GetCacheFilePath(save.FilePath);
            var existed = File.Exists(cachePath);
            Eu5Snapshot snapshot;
            try
            {
                snapshot = cache.GetOrCreate(save.FilePath, () =>
                {
                    try
                    {
                        return melt(save.FilePath);
                    }
                    catch (Exception exception) when (exception is not RakalyMeltException)
                    {
                        throw MeltFailed(save, exception);
                    }
                });
            }
            catch (Exception exception) when (exception is IOException or Eu5SnapshotCacheException)
            {
                throw;
            }
            catch (Exception exception) when (exception is not RakalyMeltException)
            {
                throw new InvalidDataException($"Could not extract EU5 save '{save.FileName}': {exception.Message}", exception);
            }
            catch (Exception exception)
            {
                throw MeltFailed(save, exception);
            }

            try
            {
                EnsureUnchanged(save, cachePath);
            }
            catch
            {
                if (!existed)
                    DropFreshCache(cachePath);
                throw;
            }

            return new(save, snapshot);
        }
    }

    private static IOException MeltFailed(Eu5SaveInfo save, Exception exception) =>
        new($"Could not melt EU5 save '{save.FileName}'. Check bundled rakaly and game version: {exception.Message}", exception);

    private void DropFreshCache(string cachePath)
    {
        if (File.Exists(cachePath))
            File.Delete(cachePath);
        if (Directory.Exists(cache.CacheDirectory) && Directory.GetFiles(cache.CacheDirectory).Length == 0)
            Directory.Delete(cache.CacheDirectory);
    }

    private void EnsureUnchanged(Eu5SaveInfo save, string cachePath)
    {
        var current = Eu5SaveLocator.ToSaveInfo(save.FilePath);
        if (current.LastWriteTimeUtc != save.LastWriteTimeUtc || cache.GetCacheFilePath(save.FilePath) != cachePath)
            throw new IOException($"Save '{save.FileName}' changed while being read. Retry after saving finishes.");
    }
}
