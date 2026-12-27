using System.Diagnostics;
using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Tests.Clausewitz;

public sealed class ClausewitzSampleReaderTests
{
    private const string MeltedSamplePath = @"C:\Users\KonH\Git\ParadoxHelper\.tmp\sample_melted.eu5";

    [Fact]
    [Trait("Category", "Integration")]
    public void Streams_melted_sample_and_reads_metadata()
    {
        if (!File.Exists(MeltedSamplePath))
        {
            throw new FileNotFoundException(
                $"Melted EU5 sample is missing at '{MeltedSamplePath}'. Melt .tmp/sample.eu5 with rakaly first.",
                MeltedSamplePath);
        }

        var process = Process.GetCurrentProcess();
        var stopwatch = Stopwatch.StartNew();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        ClausewitzNode? metadata = null;

        using (var stream = File.OpenRead(MeltedSamplePath))
        using (var reader = new ClausewitzReader(stream))
        {
            var header = reader.ReadToken();
            Assert.Equal(ClausewitzTokenKind.Unquoted, header.Kind);
            Assert.StartsWith("SAV", header.Text, StringComparison.Ordinal);

            while (true)
            {
                var peek = reader.PeekToken();
                if (peek.Kind == ClausewitzTokenKind.End)
                {
                    break;
                }

                var key = reader.ReadToken();
                if (!key.IsScalar)
                {
                    throw new ClausewitzParseException($"Expected top-level key, got {key.Kind}", key.Line, key.Column);
                }

                var op = reader.ReadToken();
                if (!op.IsOperator)
                {
                    throw new ClausewitzParseException($"Expected operator after '{key.Text}', got {op.Kind}", op.Line, op.Column);
                }

                if (key.Text == "metadata")
                {
                    metadata = reader.ReadValue();
                }
                else
                {
                    reader.SkipValue();
                }

                keys.Add(key.Text);
            }
        }

        stopwatch.Stop();
        Console.WriteLine(
            $"Full-file pass elapsed={stopwatch.Elapsed.TotalSeconds:F2}s peak_working_set_bytes={process.PeakWorkingSet64}");

        Assert.NotNull(metadata);
        foreach (var required in new[]
                 {
                     "metadata", "countries", "population", "locations", "character_db",
                     "diplomacy_manager", "market_manager", "war_manager"
                 })
        {
            Assert.True(keys.Contains(required), $"Missing top-level key '{required}'. Found {keys.Count} keys.");
        }

        Assert.Equal("1.4.7", metadata.Get("version").Scalar);
        Assert.Equal("Velikiy Novgorod", metadata.Get("player_country_name").Scalar);
    }
}
