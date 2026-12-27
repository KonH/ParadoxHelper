using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Logs;

public static class Eu5LogsPaths
{
    public static string LogsDirectory => Eu5Paths.LogsDirectory;

    public static string GameLogPath => Path.Combine(LogsDirectory, "game.log");

    public static string DebugLogPath => Path.Combine(LogsDirectory, "debug.log");
}
