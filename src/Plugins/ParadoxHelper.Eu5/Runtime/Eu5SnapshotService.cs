using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Runtime;

public sealed record Eu5SaveSnapshot(Eu5SaveInfo Save, Eu5Snapshot Snapshot);

public sealed record Eu5SaveWorld(Eu5SaveSnapshot Save, Eu5World World);

public sealed class Eu5SnapshotService
{
    private readonly Eu5SaveLocator locator;
    private readonly Eu5SnapshotCache cache;
    private readonly Func<string, TextReader> melt;
    private readonly object gate = new();

    public Eu5SnapshotService(Eu5SaveLocator? locator = null, Eu5SnapshotCache? cache = null,
        Func<string, TextReader>? melt = null, Eu5GameFiles? gameFiles = null)
    {
        this.locator = locator ?? new Eu5SaveLocator();
        this.cache = cache ?? new Eu5SnapshotCache();
        this.melt = melt ?? new RakalyRunner().Melt;
        GameFiles = gameFiles ?? new Eu5GameFiles();
    }

    /// <summary>The installed game, which levy estimates need.</summary>
    public Eu5GameFiles GameFiles { get; }

    public IReadOnlyList<Eu5SaveInfo> ListRecentSaves() => locator.ListSaves()
        .OrderByDescending(save => save.LastWriteTimeUtc).ThenBy(save => save.FileName, StringComparer.Ordinal).ToArray();

    public Eu5SaveSnapshot LoadLatest() => LoadLatestWorld().Save;

    public Eu5SaveWorld LoadLatestWorld() => Load(Latest);

    private Eu5SaveInfo Latest() => ListRecentSaves().FirstOrDefault()
        ?? throw new InvalidOperationException("No EU5 saves found. Create a manual save or enable autosaves in EU5.");

    public Eu5SaveSnapshot LoadSave(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName)
            || fileName.IndexOfAny(['/', '\\', ':']) >= 0 || fileName is "." or "..")
            throw new ArgumentException("Provide a save file name only, without a path.", nameof(fileName));
        return Load(() => ListRecentSaves().FirstOrDefault(save => string.Equals(save.FileName, fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException($"EU5 save '{fileName}' was not found in the save folder.")).Save;
    }

    private Eu5SaveWorld Load(Func<Eu5SaveInfo> findSave)
    {
        lock (gate)
        {
            // Another load can hold the lock for a whole melt; the save list from before the wait would be stale.
            var save = findSave();
            if ((File.GetAttributes(save.FilePath) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Save '{save.FileName}' is a link; use a regular file inside the save folder.");
            (Eu5Snapshot Snapshot, Eu5World World) loaded;
            try
            {
                loaded = cache.GetOrCreateWithWorld(save.FilePath, () =>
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
            catch (RakalyMeltException exception)
            {
                throw MeltFailed(save, exception);
            }
            catch (Exception exception) when (exception is ClausewitzParseException or InvalidDataException or FormatException)
            {
                throw new InvalidDataException($"Could not extract EU5 save '{save.FileName}': {exception.Message}", exception);
            }

            return new(new(save, Eu5Levies.AddTo(loaded.Snapshot, loaded.World, GameFiles)), loaded.World);
        }
    }

    private static IOException MeltFailed(Eu5SaveInfo save, Exception exception) =>
        new($"Could not melt EU5 save '{save.FileName}'. Check bundled rakaly and game version: {exception.Message}", exception);
}
