using System.Text.RegularExpressions;
using Microsoft.Win32;
using ParadoxHelper.Core;

namespace ParadoxHelper.Eu5.Install;

/// <summary>Finds the installed game: the folder from Settings, otherwise the Steam library that contains EU5.</summary>
public sealed partial class Eu5InstallLocator(Func<string?>? readOverride = null, Func<string?>? findSteam = null)
{
    public const string SettingKey = "installPath";
    private const string SteamAppId = "3450310";

    private readonly Func<string?> readOverride = readOverride ?? (() => PluginSettingsFile.ReadText("eu5", SettingKey));
    private readonly Func<string?> findSteam = findSteam ?? FindSteamFolder;

    /// <exception cref="Eu5InstallException">The game was not found or the configured folder is not an EU5 install.</exception>
    public Eu5Install Locate()
    {
        try { return Find(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new Eu5InstallException($"Cannot look for the installed EU5 game: {exception.Message}", exception);
        }
    }

    private Eu5Install Find()
    {
        var configured = readOverride();
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Path.IsPathFullyQualified(configured))
                throw new Eu5InstallException($"The EU5 install folder in Settings must be an absolute path, got '{configured}'.");
            return Open(configured, "The EU5 install folder in Settings");
        }

        var steam = findSteam() ?? throw NotFound("Steam was not found");
        var libraries = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(libraries))
            throw NotFound($"'{libraries}' does not exist");
        foreach (var library in Values(File.ReadAllText(libraries), "path"))
        {
            var manifest = Path.Combine(library, "steamapps", $"appmanifest_{SteamAppId}.acf");
            if (!File.Exists(manifest))
                continue;
            var folder = Values(File.ReadAllText(manifest), "installdir").FirstOrDefault()
                ?? throw NotFound($"'{manifest}' has no installdir");
            return Open(Path.Combine(library, "steamapps", "common", folder), "The Steam install folder of EU5");
        }

        throw NotFound("no Steam library contains it");
    }

    private static Eu5Install Open(string folder, string source)
    {
        var install = new Eu5Install(Path.GetFullPath(folder));
        if (!File.Exists(install.DefinitionsPath))
            throw new Eu5InstallException($"{source} is not an EU5 install: '{install.DefinitionsPath}' does not exist.");
        return install;
    }

    private static Eu5InstallException NotFound(string reason) =>
        new($"The installed EU5 game was not found: {reason}. Set the EU5 install folder in ParadoxHelper Settings.");

    private static IEnumerable<string> Values(string text, string key) => KeyValue().Matches(text)
        .Where(match => match.Groups[1].Value.Equals(key, StringComparison.OrdinalIgnoreCase))
        .Select(match => match.Groups[2].Value.Replace(@"\\", @"\"));

    [GeneratedRegex("\"([^\"]+)\"[ \\t]+\"([^\"]*)\"")]
    private static partial Regex KeyValue();

    private static string? FindSteamFolder() => OperatingSystem.IsWindows()
        ? Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
        : null;
}

public sealed class Eu5InstallException(string message, Exception? inner = null) : Exception(message, inner);
