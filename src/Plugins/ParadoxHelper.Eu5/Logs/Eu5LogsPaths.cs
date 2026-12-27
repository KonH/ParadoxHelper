namespace ParadoxHelper.Eu5.Logs;

public static class Eu5LogsPaths
{
    public static string LogsDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "Paradox Interactive",
        "Europa Universalis V",
        "logs");

    public static string GameLogPath => Path.Combine(LogsDirectory, "game.log");

    public static string DebugLogPath => Path.Combine(LogsDirectory, "debug.log");
}