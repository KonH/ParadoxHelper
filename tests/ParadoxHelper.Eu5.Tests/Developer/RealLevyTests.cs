using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Saves;
using ParadoxHelper.Eu5.Snapshot;
using Xunit.Abstractions;

namespace ParadoxHelper.Eu5.Tests.Developer;

/// <summary>
/// Compares levy estimates with the maximum that the game stored for each province when it last raised levies there.
/// Uses the real saves and the installed game (both read-only).
/// </summary>
[Trait("Category", "Developer")]
public sealed class RealLevyTests(ITestOutputHelper output) : IDisposable
{
    private const double SmallestCompared = 300;

    private readonly string _cache = Path.Combine(Path.GetTempPath(), "ParadoxHelper.Eu5.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache))
            Directory.Delete(_cache, true);
    }

    [Fact]
    public void Estimates_match_the_maximum_the_game_stored_when_whole_countries_raised_levies()
    {
        var runner = new RakalyRunner();
        // On the start date of a campaign every country at war has just raised all its levies.
        var save = new Eu5SaveLocator(Eu5Paths.SaveGamesDirectory).ListSaves()
            .First(save => save.FileName.StartsWith("SP_ironman", StringComparison.Ordinal));
        var service = new Eu5SnapshotService(new Eu5SaveLocator(Eu5Paths.SaveGamesDirectory), new Eu5SnapshotCache(_cache), runner.Melt);
        var snapshot = service.LoadSave(save.FileName).Snapshot;
        Dictionary<int, double> stored;
        using (var melted = runner.Melt(save.FilePath))
            stored = StoredMaximums(melted);

        var ratios = new List<double>();
        foreach (var country in snapshot.OtherCountries.Where(country => stored.GetValueOrDefault(country.CountryId) >= SmallestCompared))
        {
            Assert.Null(country.Levies!.Unavailable);
            var ratio = country.Levies.Maximum!.Value / stored[country.CountryId];
            ratios.Add(ratio);
            output.WriteLine($"{country.Tag}: stored {stored[country.CountryId]:F0}, estimated {country.Levies.Maximum}, ratio {ratio:F3}, raised {country.Army!.RaisedLevies}");
        }

        ratios.Sort();
        var close = ratios.Count(ratio => ratio is > 0.95 and < 1.05);
        output.WriteLine($"{snapshot.Metadata.Date} {snapshot.Metadata.GameVersion}: {close} of {ratios.Count} within 5%, median {ratios[ratios.Count / 2]:F3}");
        Assert.True(ratios.Count >= 30, $"Only {ratios.Count} countries can be compared.");
        Assert.True(close >= ratios.Count * 0.85, $"Only {close} of {ratios.Count} estimates are within 5%.");
    }

    /// <summary>Stored maximums in people, for countries with a record in every province where they have populated land.</summary>
    private static Dictionary<int, double> StoredMaximums(TextReader melted)
    {
        var records = new Dictionary<(string Province, string Country), double>();
        var held = new HashSet<(string Province, string Country)>();
        using var reader = new ClausewitzReader(melted);
        reader.ReadToken();
        while (reader.PeekToken().Kind != ClausewitzTokenKind.End)
        {
            var section = reader.ReadToken().Text;
            reader.ReadToken();
            if (section is not ("provinces" or "locations"))
            {
                reader.SkipValue();
                continue;
            }

            foreach (var entry in reader.ReadValue().Pairs.Where(pair => pair.Key is "database" or "locations").SelectMany(pair => pair.Value.Pairs))
            {
                if (section == "provinces")
                    foreach (var record in entry.Value.Pairs.Where(pair => pair.Key == "army_levies").SelectMany(pair => pair.Value.Pairs))
                        records[(entry.Key!, record.Key!)] = record.Value.Pairs.Where(pair => pair.Key == "max")
                            .Select(pair => double.Parse(pair.Value.Scalar, System.Globalization.CultureInfo.InvariantCulture)).SingleOrDefault();
                else if (Field(entry.Value, "owner") is { } owner && Field(entry.Value, "province") is { } province
                         && entry.Value.Pairs.Any(pair => pair.Key == "population"))
                    held.Add((province, owner));
            }
        }

        return held.GroupBy(land => land.Country).Where(country => country.All(records.ContainsKey))
            .ToDictionary(country => int.Parse(country.Key, System.Globalization.CultureInfo.InvariantCulture), country => country.Sum(land => records[land]) * 1000);
    }

    private static string? Field(ClausewitzNode node, string key) =>
        node.Pairs.Where(pair => pair.Key == key).Select(pair => pair.Value.Scalar).FirstOrDefault();
}
