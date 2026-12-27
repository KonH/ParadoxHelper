namespace ParadoxHelper.Core;

/// <summary>App, MCP server, plugins and skills ship in one folder, so paths resolve from the base directory.</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } = Environment.GetEnvironmentVariable("PARADOX_HELPER_DATA_DIR") is { Length: > 0 } directory
        ? Path.GetFullPath(directory) : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ParadoxHelper");

    public static string UserPluginsDirectory => Path.Combine(DataDirectory, "plugins");

    public static string BuiltInPluginsDirectory => Path.Combine(AppContext.BaseDirectory, "plugins");

    public static string SkillsDirectory => Path.Combine(AppContext.BaseDirectory, "skills");
}
