using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Saves;

namespace ParadoxHelper.Eu5.Tests.Saves;

[Trait("Category", "Integration")]
public sealed class RakalyIntegrationTests
{
    private const string SampleSavePath = @"C:\Users\KonH\Git\ParadoxHelper\.tmp\sample.eu5";

    [Fact]
    public async Task Reports_pinned_version() =>
        Assert.Equal("0.8.29", await new RakalyRunner().GetVersionAsync());

    [Fact]
    public void Melts_sample_save_and_reads_metadata_version()
    {
        if (!File.Exists(SampleSavePath))
        {
            throw new FileNotFoundException(
                $"EU5 sample save is missing at '{SampleSavePath}'.",
                SampleSavePath);
        }

        if (!File.Exists(RakalyRunner.ResolveDefaultRakalyPath()))
        {
            throw new FileNotFoundException(
                "Bundled rakaly is missing. Run tools/fetch-rakaly.ps1 first.",
                RakalyRunner.ResolveDefaultRakalyPath());
        }

        var runner = new RakalyRunner();
        using var textReader = runner.Melt(SampleSavePath);
        using var reader = new ClausewitzReader(textReader);

        var header = reader.ReadToken();
        Assert.Equal(ClausewitzTokenKind.Unquoted, header.Kind);
        Assert.StartsWith("SAV", header.Text, StringComparison.Ordinal);

        ClausewitzNode? metadata = null;
        while (true)
        {
            var peek = reader.PeekToken();
            if (peek.Kind == ClausewitzTokenKind.End)
            {
                break;
            }

            var key = reader.ReadToken();
            var op = reader.ReadToken();
            Assert.Equal("=", op.Text);
            if (key.Text == "metadata")
            {
                metadata = reader.ReadValue();
                break;
            }

            reader.SkipValue();
        }

        Assert.NotNull(metadata);
        Assert.Equal("1.4.7", metadata.Get("version").Scalar);
    }

    [Fact]
    public void Locates_latest_save_in_user_folder()
    {
        if (!Directory.Exists(Eu5Paths.SaveGamesDirectory))
        {
            throw new DirectoryNotFoundException(
                $"EU5 save folder was not found: {Eu5Paths.SaveGamesDirectory}");
        }

        var locator = new Eu5SaveLocator();
        var latest = locator.GetLatest();
        Assert.NotNull(latest);
        Assert.EndsWith(".eu5", latest.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(latest.FilePath));
    }
}
