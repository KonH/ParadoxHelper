using System.Diagnostics;
using System.Text.Json;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using Xunit.Abstractions;

namespace ParadoxHelper.Eu5.Tests.Developer;

/// <summary>Checks the area rule against the points that the game stored in the real saves, with the installed game (both read-only).</summary>
[Trait("Category", "Developer")]
public sealed class RealGreatPowerTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache))
            Directory.Delete(_cache, true);
    }

    [Fact]
    public void Area_rule_reproduces_the_points_of_the_latest_save_of_each_playthrough()
    {
        var files = new Eu5GameFiles();
        var cache = new Eu5SnapshotCache(_cache);
        var runner = new RakalyRunner();
        var saves = new Eu5SaveLocator(Eu5Paths.SaveGamesDirectory).ListSaves()
            .GroupBy(save => save.FileName.Split('_')[^1]).Select(group => group.MaxBy(save => save.LastWriteTimeUtc)!).ToArray();
        Assert.NotEmpty(saves);
        foreach (var save in saves)
        {
            var (snapshot, world) = cache.GetOrCreateWithWorld(save.FilePath, () => runner.Melt(save.FilePath));
            var timer = Stopwatch.StartNew();
            var report = Eu5GreatPower.Compute(new(new(save, snapshot), world), files);
            output.WriteLine($"{save.FileName} ({snapshot.Metadata.GameVersion}, {timer.ElapsedMilliseconds} ms): {JsonSerializer.Serialize(report)}");

            Assert.Null(report.AreasUnavailable);
            Assert.All(world.Countries, country => Assert.Equal(country.GreatPower, country.GreatPowerPoints >= report.Areas!.GreatPowerThreshold));
            Assert.True(report.Areas!.Check.LargestDifference <= 3, $"{save.FileName}: {report.Areas.Check}");
            if (report.Areas.Check.SameGameBuild)
                Assert.Equal(report.Areas.Check.CountriesCompared, report.Areas.Check.CountriesExact);
        }
    }
}
