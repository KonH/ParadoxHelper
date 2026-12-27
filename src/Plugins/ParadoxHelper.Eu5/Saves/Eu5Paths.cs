namespace ParadoxHelper.Eu5.Saves;

public static class Eu5Paths
{
    public static string GameDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "Paradox Interactive",
        "Europa Universalis V");

    public static string SaveGamesDirectory => Path.Combine(GameDirectory, "save games");

    public static string LogsDirectory => Path.Combine(GameDirectory, "logs");
}