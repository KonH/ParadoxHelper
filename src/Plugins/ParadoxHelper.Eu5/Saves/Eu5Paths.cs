namespace ParadoxHelper.Eu5.Saves;

public static class Eu5Paths
{
    public const string GameDirectoryVariable = "PARADOX_HELPER_EU5_DIR";

    public static string GameDirectory { get; } = ResolveGameDirectory(Environment.GetEnvironmentVariable(GameDirectoryVariable));

    /// <summary>Resolves the EU5 user folder from the override value; the default is &lt;Documents&gt;/Paradox Interactive/Europa Universalis V.</summary>
    /// <exception cref="InvalidOperationException">The override is not an absolute path, or Documents is unavailable.</exception>
    public static string ResolveGameDirectory(string? overrideValue)
    {
        if (!string.IsNullOrEmpty(overrideValue))
        {
            // The App and the MCP server start from different working directories, so a relative value would split the folder.
            if (!Path.IsPathFullyQualified(overrideValue))
            {
                throw new InvalidOperationException($"{GameDirectoryVariable} must be an absolute path, got '{overrideValue}'.");
            }

            return Path.GetFullPath(overrideValue);
        }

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
