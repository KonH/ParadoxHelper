using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using ParadoxHelper.Eu5.Tests.Saves;
using Xunit.Abstractions;

namespace ParadoxHelper.Eu5.Tests.Developer;

/// <summary>Reads the real saves on this machine (read-only) and checks them against the reference save format.</summary>
[Trait("Category", "Developer")]
public sealed class RealSaveFormatTests(ITestOutputHelper output) : IDisposable
{
    /// <summary>Databases that are empty in a world with no loans or no wars. Per-entry fields need no entry: shapes merge all entries.</summary>
    private static readonly IReadOnlySet<string> OptionalPaths = new HashSet<string>(StringComparer.Ordinal)
    {
        "loan_manager/database/#",
        "war_manager/database/#",
    };

    private readonly string _cache = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache))
            Directory.Delete(_cache, true);
    }

    [Fact]
    public void Every_real_save_matches_reference_format_and_extracts()
    {
        ReferenceSave.RequireRakaly();
        var folder = Eu5Paths.SaveGamesDirectory;
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException($"EU5 save folder was not found: {folder}");
        var saves = new Eu5SaveLocator(folder).ListSaves();
        if (saves.Count == 0)
            throw new InvalidOperationException($"No EU5 saves in '{folder}'.");

        SaveShape reference;
        using (var text = File.OpenText(ReferenceSave.RequirePath()))
            reference = SaveShape.Read(text);

        var runner = new RakalyRunner();
        var service = new Eu5SnapshotService(new Eu5SaveLocator(folder), new Eu5SnapshotCache(_cache));
        var failures = new List<string>();
        foreach (var save in saves)
        {
            SaveShape actual;
            using (var melted = runner.Melt(save.FilePath))
                actual = SaveShape.Read(melted, reference);
            var problems = SaveShape.Compare(reference, actual, OptionalPaths);
            failures.AddRange(problems.Select(p => $"{save.FileName}: {p}"));

            Eu5Snapshot snapshot;
            try { snapshot = service.LoadSave(save.FileName).Snapshot; }
            catch (InvalidDataException exception)
            {
                failures.Add(exception.Message);
                continue;
            }

            output.WriteLine($"{save.FileName}: {snapshot.Metadata.GameVersion} {snapshot.Metadata.Date} {snapshot.Player.Tag}, ironman {snapshot.Metadata.Ironman}, {problems.Count} format problems");
            if (string.IsNullOrWhiteSpace(snapshot.Metadata.GameVersion)) failures.Add($"{save.FileName}: no game version");
            if (string.IsNullOrWhiteSpace(snapshot.Player.Tag)) failures.Add($"{save.FileName}: no player tag");
            if (snapshot.Metadata.Ironman is null) failures.Add($"{save.FileName}: ironman unknown");
            if (snapshot.OtherCountries.Count == 0) failures.Add($"{save.FileName}: no other countries");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
