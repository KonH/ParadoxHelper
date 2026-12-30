using ParadoxHelper.Eu5.Install;

namespace ParadoxHelper.Eu5.Tests.Install;

/// <summary>A tiny game install and a matching save (Snapshot/Fixtures/great_power.eu5) in a temp folder.</summary>
public sealed class GameInstallFixture : IDisposable
{
    /// <summary>The build hash in great_power.eu5.</summary>
    public const string CodeHash = "0123456789abcdef0123456789abcdef01234567";

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "ParadoxHelper.InstallTests", Guid.NewGuid().ToString("N"));
    public string SaveText { get; } = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "Fixtures", "great_power.eu5")).ReplaceLineEndings("\n");
    public Eu5Install Install => new(Path.Combine(Root, "game folder"));
    public Eu5GameFiles Files => new(new Eu5InstallLocator(() => Install.Root, () => null));

    public GameInstallFixture()
    {
        Copy("definitions.txt", Install.DefinitionsPath);
        Copy("default.map", Install.DefaultMapPath);
        Copy("00_defines.txt", Install.DefinesPath);
        var scripts = Path.Combine(AppContext.BaseDirectory, "Install", "Fixtures", "game");
        foreach (var file in Directory.EnumerateFiles(scripts, "*", SearchOption.AllDirectories))
            Copy(Path.GetRelativePath(Path.GetDirectoryName(scripts)!, file), Path.Combine(Install.Root, "game", Path.GetRelativePath(scripts, file)));
        WriteExecutable(CodeHash);
    }

    public void WriteExecutable(string codeHash, int hashOffset = 100)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Install.ExecutablePath)!);
        File.WriteAllText(Install.ExecutablePath, new string('.', hashOffset) + codeHash + "...");
    }

    /// <summary>Draws the location map: one location name per pixel.</summary>
    public void DrawMap(string[] rows, string straits = "")
    {
        var names = Files.GetMap(Install).LocationNames;
        Directory.CreateDirectory(Path.GetDirectoryName(Install.LocationColorsPath)!);
        File.WriteAllLines(Install.LocationColorsPath, names.Select((name, index) => $"{name} = {Color(index):x} # comment").Prepend("#Test"));
        File.WriteAllText(Install.AdjacenciesPath, "From;To;Type;Through\n" + straits);
        MapImage.Write(Install.LocationImagePath, rows.Select(row => row.Split(' ').Select(name => Color(names.ToList().IndexOf(name))).ToArray()).ToArray());

        static int Color(int index) => (index + 1) * 0x0F1B07 & 0xFFFFFF;
    }

    private static void Copy(string name, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Install", "Fixtures", name), target);
    }

    public void Dispose() => Directory.Delete(Root, true);
}
