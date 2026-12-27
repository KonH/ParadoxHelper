using System.Diagnostics;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Snapshot;

[Collection(Eu5MeltedSampleCollection.Name)]
public sealed class Eu5SnapshotSampleTests
{
    private const string MeltedSamplePath = @"C:\Users\KonH\Git\ParadoxHelper\.tmp\sample_melted.eu5";

    [Fact]
    [Trait("Category", "Integration")]
    public void Extracts_melted_sample()
    {
        if (!File.Exists(MeltedSamplePath))
        {
            throw new FileNotFoundException(
                $"Melted EU5 sample is missing at '{MeltedSamplePath}'. Melt .tmp/sample.eu5 with rakaly first.",
                MeltedSamplePath);
        }

        using var memory = ExtractMemoryBudget.Start();
        var stopwatch = Stopwatch.StartNew();
        Eu5Snapshot snapshot;
        using (var reader = File.OpenText(MeltedSamplePath))
        {
            snapshot = new Eu5SnapshotExtractor().Extract(reader);
        }

        stopwatch.Stop();
        memory.Stop();
        Console.WriteLine(
            $"EU5 snapshot extract elapsed={stopwatch.Elapsed.TotalSeconds:F2}s " +
            $"baseline_managed_heap={memory.BaselineHeap} sampled_extract_peak_managed_heap={memory.PeakHeapOverBaseline} " +
            $"baseline_working_set={memory.BaselineWorkingSet} sampled_extract_peak_working_set={memory.PeakWorkingSetOverBaseline} " +
            $"testhost_peak_working_set={memory.TesthostPeakWorkingSet} config={IfDebug("Debug", "Release")}");

        Assert.Equal("1530.4.1", snapshot.Metadata.Date);
        Assert.Equal("1.4.7", snapshot.Metadata.GameVersion);
        Assert.Equal("Velikiy Novgorod", snapshot.Metadata.PlayerName);
        Assert.Equal("NOV", snapshot.Player.Tag);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.Player.Government.Type));
        Assert.NotNull(snapshot.Player.Finances.Treasury);
        Assert.InRange(snapshot.Player.Stability ?? 0, 28.9, 29.0);
        Assert.Equal(3, snapshot.Diplomacy.Allies.Count);
        Assert.Equal(2, snapshot.Diplomacy.Subjects.Count);
        Assert.Equal(3, snapshot.Diplomacy.Rivals.Count);
        Assert.Contains(snapshot.Diplomacy.Relations, r => r.Tag == "SWE" && r.TimedOpinion is not null);
        Assert.NotNull(snapshot.Market);
        Assert.Equal(3, snapshot.Market.MarketId);
        Assert.NotEmpty(snapshot.OtherCountries);
        Assert.All(snapshot.OtherCountries, c => Assert.True(c.LocationCount > 0));
        Assert.Empty(snapshot.Wars);
        Assert.All(snapshot.OtherCountries, c => Assert.False(c.AtWar));
        memory.AssertWithinLimit();
    }

    private static string IfDebug(string debug, string release)
    {
#if DEBUG
        return debug;
#else
        return release;
#endif
    }
}
