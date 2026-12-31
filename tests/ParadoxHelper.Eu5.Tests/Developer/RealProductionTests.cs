using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ParadoxHelper.Eu5.Analysis;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using Xunit.Abstractions;

namespace ParadoxHelper.Eu5.Tests.Developer;

/// <summary>Ranks export production in the real saves, with the installed game (both read-only).</summary>
[Trait("Category", "Developer")]
public sealed class RealProductionTests(ITestOutputHelper output) : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache))
            Directory.Delete(_cache, true);
    }

    [Fact]
    public void Export_production_of_the_latest_save_of_each_playthrough_is_ranked()
    {
        var files = new Eu5GameFiles();
        var cache = new Eu5SnapshotCache(_cache);
        var runner = new RakalyRunner();
        var saves = new Eu5SaveLocator(Eu5Paths.SaveGamesDirectory).ListSaves()
            .GroupBy(save => Regex.Match(save.FileName, "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value).Select(group => group.MaxBy(save => save.LastWriteTimeUtc)!).ToArray();
        Assert.NotEmpty(saves);
        foreach (var save in saves)
        {
            long CacheSize() => Directory.Exists(_cache) ? Directory.GetFiles(_cache, "*.world", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length) : 0;
            var before = CacheSize();
            var timer = Stopwatch.StartNew();
            var (snapshot, world) = cache.GetOrCreateWithWorld(save.FilePath, () => runner.Melt(save.FilePath));
            var size = CacheSize() - before;
            var productionSize = JsonSerializer.SerializeToUtf8Bytes(world.Production, Eu5SnapshotJson.Options).Length;
            output.WriteLine($"{save.FileName}: extracted in {timer.ElapsedMilliseconds} ms, production data {productionSize / 1024} KB, world cache {size / 1024} KB");
            timer.Restart();

            var report = Eu5BestExportProduction.Compute(new(new(save, snapshot), world), files);

            output.WriteLine($"({timer.ElapsedMilliseconds} ms): {JsonSerializer.Serialize(report, Json)}");
            Assert.NotNull(world.Production);
            Assert.Equal(report.Options.Count + report.UnverifiedOptions.Count == 0, report.NoProduction is not null);
            Assert.All(report.Options, option => Assert.True(option is { Gain: > 0, Output: > 0 } && option.Export.Volume + 1e-6 >= option.Output
                && option.Export.Access == "open" && option.Unverified.Count == 0 && option.Inputs.All(input => input.OwnAvailable + 1e-6 >= input.Amount)));
            Assert.All(report.UnverifiedOptions, option => Assert.True(option.Unverified.Count > 0 || option.Export.Access != "open"));

            timer.Restart();
            var imported = Eu5BestImportProduction.Compute(new(new(save, snapshot), world), files);

            output.WriteLine($"imports ({timer.ElapsedMilliseconds} ms): {JsonSerializer.Serialize(imported, Json)}");
            Assert.Equal(imported.Options.Count + imported.UnverifiedOptions.Count == 0, imported.NoProduction is not null);
            Assert.All(imported.Options.Concat(imported.UnverifiedOptions), option =>
            {
                Assert.True(option is { Gain: > 0, Output: > 0 } && option.Export.Volume + 0.01 >= option.Output);
                Assert.Contains(option.Inputs, input => input.Source != "local");
                Assert.All(option.Inputs, input => Assert.True(input.Source == "local"
                    ? input.Import is null && input.OwnAvailable + 0.01 >= input.Amount
                    : input.Import is { } import && import.Volume + 0.01 >= input.Amount - input.OwnAvailable));
                Assert.Equal(option.Gain, option.ProductionProfit + option.Inputs.Sum(input => input.Import?.Gain ?? 0) + option.Export.Gain, 0.05);
                Assert.True(option.ImportAloneGain >= 0);
                Assert.Equal(option.Gain, option.ImportAloneGain + option.BuildingGain, 0.001);
            });
            Assert.Equal(imported.Options.OrderByDescending(option => option.BuildingGain), imported.Options);
            Assert.All(imported.Options, option => Assert.True(option.Unverified.Count == 0 && option.Export.Access == "open"
                && option.Inputs.All(input => input.Import is null || input.Import.Access == "open")));
        }
    }
}
