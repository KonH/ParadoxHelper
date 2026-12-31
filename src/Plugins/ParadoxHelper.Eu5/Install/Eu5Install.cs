using System.Text;

namespace ParadoxHelper.Eu5.Install;

/// <summary>Paths of an installed game. The app only reads these files.</summary>
public sealed record Eu5Install(string Root)
{
    private const int ChunkSize = 1 << 20;

    public string ExecutablePath => Path.Combine(Root, "binaries", "eu5.exe");
    public string DefinitionsPath => Path.Combine(MapData, "definitions.txt");
    public string DefaultMapPath => Path.Combine(MapData, "default.map");
    public string AdjacenciesPath => Path.Combine(MapData, "adjacencies.csv");
    public string LocationImagePath => Path.Combine(MapData, "locations.png");
    public string LocationColorsPath => Path.Combine(MapData, "named_locations", "00_default.txt");
    public string DefinesPath => Path.Combine(Root, "game", "loading_screen", "common", "defines", "00_defines.txt");

    public IReadOnlyList<string> CountryNamePaths => [.. new[] { "country_names", "province_names", "area", Path.Combine("location_names", "location_names") }
        .Select(name => Path.Combine(Root, "game", "main_menu", "localization", "english", $"{name}_l_english.yml"))];
    public string GoodsNamesPath => Path.Combine(Root, "game", "main_menu", "localization", "english", "goods_l_english.yml");
    public string ScriptValuesPath => Path.Combine(Root, "game", "main_menu", "common", "script_values", "default_values.txt");
    public string LocationTemplatesPath => Path.Combine(MapData, "location_templates.txt");

    /// <summary>Script files of one database folder, such as <c>in_game/common/levies</c>, in the base game and in every DLC.</summary>
    /// <exception cref="Eu5InstallException">The base game has no such folder, or a folder cannot be read.</exception>
    public IReadOnlyList<FileInfo> ScriptFiles(string folder)
    {
        var game = Path.Combine(Root, "game");
        var main = new DirectoryInfo(Path.Combine(game, folder));
        if (!main.Exists)
            throw new Eu5InstallException($"The EU5 game folder '{main.FullName}' was not found.");
        var dlc = new DirectoryInfo(Path.Combine(game, "dlc"));
        try
        {
            return (dlc.Exists ? dlc.GetDirectories() : []).Select(directory => new DirectoryInfo(Path.Combine(directory.FullName, folder)))
                .Where(directory => directory.Exists).Prepend(main)
                .SelectMany(directory => directory.GetFiles("*.txt")).Where(file => file.Name != "readme.txt")
                .OrderBy(file => file.FullName, StringComparer.Ordinal).ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new Eu5InstallException($"Cannot list the EU5 game files in '{folder}': {exception.Message}", exception);
        }
    }

    private string MapData => Path.Combine(Root, "game", "in_game", "map_data");

    /// <summary>
    /// Whether this install is the build that wrote a save. The version number is not in any readable game file,
    /// but the executable contains the commit hash that saves record in <c>code_version_info</c>.
    /// </summary>
    public bool IsBuild(string codeHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        if (!File.Exists(ExecutablePath))
            throw new Eu5InstallException($"The EU5 executable was not found: '{ExecutablePath}'.");
        var needle = Encoding.ASCII.GetBytes(codeHash);
        var buffer = new byte[ChunkSize + needle.Length];
        using var stream = new FileStream(ExecutablePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
        var kept = 0;
        while (stream.Read(buffer, kept, ChunkSize) is > 0 and var read)
        {
            var window = buffer.AsSpan(0, kept + read);
            if (window.IndexOf(needle) >= 0)
                return true;
            kept = Math.Min(needle.Length - 1, window.Length);
            window[^kept..].CopyTo(buffer);
        }

        return false;
    }
}
