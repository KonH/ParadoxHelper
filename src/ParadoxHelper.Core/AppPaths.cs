namespace ParadoxHelper.Core;

/// <summary>Plugins and skills resolve from the base directory: the build folder, or where the single-file exe extracts itself.</summary>
public static class AppPaths
{
    public const string DataDirectoryVariable = "PARADOX_HELPER_DATA_DIR";

    private static string? dataDirectory;

    public static string DataDirectory => dataDirectory ??= ResolveDataDirectory(Environment.GetEnvironmentVariable(DataDirectoryVariable));

    /// <summary>Resolves the data directory from the override value; the default is %LOCALAPPDATA%/ParadoxHelper.</summary>
    /// <exception cref="InvalidOperationException">The override is not an absolute path.</exception>
    public static string ResolveDataDirectory(string? overrideValue)
    {
        if (string.IsNullOrEmpty(overrideValue))
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ParadoxHelper");
        // The App and the MCP server start from different working directories, so a relative value would split the data folder.
        if (!Path.IsPathFullyQualified(overrideValue))
            throw new InvalidOperationException($"{DataDirectoryVariable} must be an absolute path, got '{overrideValue}'.");
        return Path.GetFullPath(overrideValue);
    }

    public static string UserPluginsDirectory => Path.Combine(DataDirectory, "plugins");

    public static string LogsDirectory => Path.Combine(DataDirectory, "logs");

    public static string BuiltInPluginsDirectory => Path.Combine(AppContext.BaseDirectory, "plugins");

    public static string SkillsDirectory => Path.Combine(AppContext.BaseDirectory, "skills");
}
