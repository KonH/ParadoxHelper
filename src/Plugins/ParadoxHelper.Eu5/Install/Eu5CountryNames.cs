using System.Text.RegularExpressions;

namespace ParadoxHelper.Eu5.Install;

/// <summary>English names of the installed game by localization key. Countries that appear during a game are named after locations, provinces and areas.</summary>
public static partial class Eu5CountryNames
{
    /// <exception cref="Eu5InstallException">A localization file is missing.</exception>
    public static IReadOnlyDictionary<string, string> Read(Eu5Install install) => Read(install.CountryNamePaths);

    internal static IReadOnlyDictionary<string, string> Read(IEnumerable<string> paths)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var match in paths.SelectMany(File.ReadLines).Select(line => Entry().Match(line)).Where(match => match.Success))
            {
                var (key, text) = (match.Groups[1].Value, match.Groups[2].Value);
                if (Alias().Match(text) is { Success: true } alias)
                    aliases.TryAdd(key, alias.Groups[1].Value);
                else if (!text.Contains('$'))
                    names.TryAdd(key, text);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new Eu5InstallException($"Cannot read the names of EU5: {exception.Message}", exception);
        }

        foreach (var (key, other) in aliases)
            if (names.TryGetValue(other, out var name))
                names.TryAdd(key, name);
        return names;
    }

    // A text that refers to other texts, such as "[country|e]", is not a name yet.
    [GeneratedRegex("^\\s*(\\w+):\\d*\\s*\"([^\"\\[]+)\"")]
    private static partial Regex Entry();

    [GeneratedRegex("^\\$(\\w+)\\$$")]
    private static partial Regex Alias();
}
