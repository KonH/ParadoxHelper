namespace ParadoxHelper.Eu5.Saves;

public sealed class Eu5SaveLocator
{
    private readonly string _saveGamesDirectory;

    public Eu5SaveLocator(string? saveGamesDirectory = null)
    {
        _saveGamesDirectory = saveGamesDirectory ?? Eu5Paths.SaveGamesDirectory;
    }

    public IReadOnlyList<Eu5SaveInfo> ListSaves()
    {
        if (!Directory.Exists(_saveGamesDirectory))
        {
            throw new DirectoryNotFoundException($"EU5 save folder not found: {_saveGamesDirectory}");
        }

        return Directory.EnumerateFiles(_saveGamesDirectory, "*.eu5", SearchOption.TopDirectoryOnly)
            .Select(ToSaveInfo)
            .OrderByDescending(s => s.LastWriteTimeUtc)
            .ThenBy(s => s.FileName, StringComparer.Ordinal)
            .ToArray();
    }

    public Eu5SaveInfo? GetLatest() => ListSaves().FirstOrDefault();

    public string SaveGamesDirectory => _saveGamesDirectory;

    public static Eu5SaveInfo ToSaveInfo(string path)
    {
        var file = new FileInfo(path);
        var name = file.Name;
        return new Eu5SaveInfo(
            file.FullName,
            name,
            file.LastWriteTimeUtc,
            IsAutosaveFileName(name));
    }

    public static bool IsAutosaveFileName(string fileName) =>
        fileName.Contains("autosave", StringComparison.OrdinalIgnoreCase);
}
