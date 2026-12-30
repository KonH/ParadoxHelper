using System.Text.RegularExpressions;

namespace ParadoxHelper.Eu5.Install;

/// <summary>English names of the installed game by localization key. Countries that appear during a game are named after provinces and areas.</summary>
public static partial class Eu5CountryNames
{
    /// <exception cref="Eu5InstallException">A localization file is missing.</exception>
    public static IReadOnlyDictionary<string, string> Read(Eu5Install install)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var match in install.CountryNamePaths.SelectMany(File.ReadLines).Select(line => Entry().Match(line)).Where(match => match.Success))
                names.TryAdd(match.Groups[1].Value, match.Groups[2].Value);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new Eu5InstallException($"Cannot read the names of EU5 countries: {exception.Message}", exception);
        }

        return names;
    }

    // A text that refers to other texts, such as "[country|e]", is not a name yet.
    [GeneratedRegex("^\\s*(\\w+):\\d*\\s*\"([^\"$\\[]+)\"")]
    private static partial Regex Entry();
}
