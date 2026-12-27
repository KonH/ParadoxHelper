namespace ParadoxHelper.Eu5.Saves;

public static class Eu5Paths
{
    public static string GameDirectory { get; } = ResolveGameDirectory();

    private static string ResolveGameDirectory()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(documents))
        {
            throw new InvalidOperationException("Cannot resolve EU5 folder: MyDocuments is unavailable.");
        }

        return Path.Combine(documents, "Paradox Interactive", "Europa Universalis V");
    }

    public static string SaveGamesDirectory => Path.Combine(GameDirectory, "save games");

    public static string LogsDirectory => Path.Combine(GameDirectory, "logs");
}
