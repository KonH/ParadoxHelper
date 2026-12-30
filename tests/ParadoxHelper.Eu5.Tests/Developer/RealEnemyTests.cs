using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using Xunit.Abstractions;

namespace ParadoxHelper.Eu5.Tests.Developer;

/// <summary>Compares neighbors in the real saves, with the installed game (both read-only).</summary>
[Trait("Category", "Developer")]
public sealed class RealEnemyTests(ITestOutputHelper output) : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache))
            Directory.Delete(_cache, true);
    }

    [Fact]
    public void Neighbors_of_the_latest_save_of_each_playthrough_are_compared()
    {
        var files = new Eu5GameFiles();
        var cache = new Eu5SnapshotCache(_cache);
        var runner = new RakalyRunner();
        var saves = new Eu5SaveLocator(Eu5Paths.SaveGamesDirectory).ListSaves()
            .GroupBy(save => Regex.Match(save.FileName, "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value).Select(group => group.MaxBy(save => save.LastWriteTimeUtc)!).ToArray();
        Assert.NotEmpty(saves);
        foreach (var save in saves)
        {
            var (snapshot, world) = cache.GetOrCreateWithWorld(save.FilePath, () => runner.Melt(save.FilePath));
            var timer = Stopwatch.StartNew();

            var report = Eu5Enemies.Compute(new(new(save, Eu5Levies.AddTo(snapshot, world, files)), world), files);

            output.WriteLine($"{save.FileName} ({timer.ElapsedMilliseconds} ms): {JsonSerializer.Serialize(report, Json)}");
            Assert.True(report.You.Total > 0);
            Assert.NotEmpty(report.Targets);
            Assert.DoesNotContain(report.Warnings, warning => warning.Contains("has no rules for"));
            Assert.All(report.Targets, target => Assert.True(target.WorstCase.Total >= target.Expected.Total && target.Expected.Parties[0].Role == "self"));
        }
    }
}
