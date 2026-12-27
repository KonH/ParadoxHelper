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

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var process = Process.GetCurrentProcess();
        process.Refresh();
        var baselineWorkingSet = process.WorkingSet64;
        long sampledExtractPeak = 0;
        using var sampler = new Timer(
            _ =>
            {
                process.Refresh();
                var overBaseline = Math.Max(0, process.WorkingSet64 - baselineWorkingSet);
                sampledExtractPeak = Math.Max(sampledExtractPeak, overBaseline);
            },
            null,
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(20));

        var stopwatch = Stopwatch.StartNew();
        Eu5Snapshot snapshot;
        using (var reader = File.OpenText(MeltedSamplePath))
        {
            snapshot = new Eu5SnapshotExtractor().Extract(reader);
        }

        stopwatch.Stop();
        sampler.Dispose();
        process.Refresh();
        sampledExtractPeak = Math.Max(
            sampledExtractPeak,
            Math.Max(0, process.WorkingSet64 - baselineWorkingSet));
        Console.WriteLine(
            $"EU5 snapshot extract elapsed={stopwatch.Elapsed.TotalSeconds:F2}s " +
            $"baseline_working_set={baselineWorkingSet} sampled_extract_peak_working_set={sampledExtractPeak} " +
            $"testhost_peak_working_set={process.PeakWorkingSet64} config={IfDebug("Debug", "Release")}");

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
        Assert.True(
            sampledExtractPeak < 1_500_000_000,
            $"Sampled peak working set during extract {sampledExtractPeak} exceeds 1.5 GB " +
            $"(baseline {baselineWorkingSet}, testhost peak {process.PeakWorkingSet64})");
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
