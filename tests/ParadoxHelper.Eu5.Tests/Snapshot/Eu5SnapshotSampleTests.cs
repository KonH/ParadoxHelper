using System.Diagnostics;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Tests.Snapshot;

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

        var process = Process.GetCurrentProcess();
        var startMemory = process.WorkingSet64;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        var stopwatch = Stopwatch.StartNew();

        Eu5Snapshot snapshot;
        using (var reader = File.OpenText(MeltedSamplePath))
        {
            snapshot = new Eu5SnapshotExtractor().Extract(reader);
        }

        stopwatch.Stop();
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;
        process.Refresh();
        Console.WriteLine(
            $"EU5 snapshot extract elapsed={stopwatch.Elapsed.TotalSeconds:F2}s " +
            $"allocated_bytes={allocated} working_set={process.WorkingSet64} " +
            $"peak_working_set={process.PeakWorkingSet64} start_working_set={startMemory}");

        Assert.Equal("1530.4.1", snapshot.Metadata.Date);
        Assert.Equal("1.4.7", snapshot.Metadata.GameVersion);
        Assert.Equal("Velikiy Novgorod", snapshot.Metadata.PlayerName);
        Assert.Equal("NOV", snapshot.Metadata.PlayerTag);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.Player.GovernmentType));
        Assert.NotNull(snapshot.Player.Treasury);
        Assert.NotEmpty(snapshot.OtherCountries);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"Extract took {stopwatch.Elapsed.TotalSeconds:F2}s");
        Assert.True(process.PeakWorkingSet64 < 1_500_000_000, $"Peak working set {process.PeakWorkingSet64} exceeds 1.5 GB");
    }
}
