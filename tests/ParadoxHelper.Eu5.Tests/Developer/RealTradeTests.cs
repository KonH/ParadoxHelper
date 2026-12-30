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

/// <summary>Finds trades in the real saves, with the installed game (both read-only).</summary>
[Trait("Category", "Developer")]
public sealed class RealTradeTests(ITestOutputHelper output) : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache))
            Directory.Delete(_cache, true);
    }

    [Fact]
    public void Trades_of_the_latest_save_of_each_playthrough_are_ranked()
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
            var tradeSize = JsonSerializer.SerializeToUtf8Bytes(world.Trade, Eu5SnapshotJson.Options).Length;
            output.WriteLine($"{save.FileName}: extracted in {timer.ElapsedMilliseconds} ms, trade data {tradeSize / 1024} KB, world cache {size / 1024} KB");
            timer.Restart();

            var report = Eu5BestTrades.Compute(new(new(save, snapshot), world), files);

            output.WriteLine($"({timer.ElapsedMilliseconds} ms): {JsonSerializer.Serialize(report, Json)}");
            Assert.NotNull(world.Trade);
            Assert.NotEmpty(world.Trade.Markets);
            Assert.NotNull(report.Current);
            Assert.True(report.Current.CapacityCheck is null or >= 0.9);
            Assert.True(report.Routes.Count + report.UnverifiedRoutes.Count > 0 || report.NoTrade is not null);
            Assert.All(report.Routes, route => Assert.True(route is { Gain: > 0, Profit: > 0, Access: "open" } && route.Volume <= route.Available));
            Assert.All(report.UnverifiedRoutes, route => Assert.True(route is { Access: "unverified", Unverified.Count: > 0 }));
            if (report.Current.CrownIncome > 0)
                Assert.InRange(report.Current.EstimatedProfit, report.Current.CrownIncome.Value * 0.8, report.Current.CrownIncome.Value * 10);
        }
    }
}
