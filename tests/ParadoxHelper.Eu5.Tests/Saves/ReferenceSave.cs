using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Saves;

/// <summary>Committed plaintext EU5 1.4.10 save (Git LFS) trimmed to the sections the snapshot extractor reads.</summary>
internal static class ReferenceSave
{
    public const string FileName = "reference.eu5";

    public static string SourcePath => Path.Combine(AppContext.BaseDirectory, "Saves", "Fixtures", FileName);

    public static string RequirePath()
    {
        if (!File.Exists(SourcePath))
            throw new FileNotFoundException($"Reference save is missing at '{SourcePath}'. Rebuild the test project.", SourcePath);
        using (var reader = File.OpenText(SourcePath))
        {
            if (reader.ReadLine()?.StartsWith("version https://git-lfs", StringComparison.Ordinal) == true)
                throw new InvalidOperationException($"Reference save '{SourcePath}' is a Git LFS pointer. Run 'git lfs pull', then rebuild.");
        }

        return SourcePath;
    }

    public static void RequireRakaly()
    {
        var rakaly = RakalyRunner.ResolveDefaultRakalyPath();
        if (!File.Exists(rakaly))
            throw new FileNotFoundException("Bundled rakaly is missing. Run tools/fetch-rakaly.ps1, then rebuild.", rakaly);
    }

    /// <summary>Creates an EU5 user folder layout under <paramref name="root"/> with the reference save in "save games".</summary>
    public static string CreateGameFolder(string root)
    {
        var saves = Path.Combine(root, "save games");
        Directory.CreateDirectory(saves);
        File.Copy(RequirePath(), Path.Combine(saves, FileName));
        return saves;
    }
}
