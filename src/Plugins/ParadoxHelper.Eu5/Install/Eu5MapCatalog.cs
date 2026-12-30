using System.Globalization;
using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Install;

/// <param name="LocationIds">Save ids of the locations a country can own.</param>
public sealed record Eu5MapArea(string Name, string Region, IReadOnlyList<int> LocationIds);

public sealed record Eu5GreatPowerRules(int GreatPowerPoints, int RegionalPowerPoints, double AreaWealthDivisor);

/// <param name="LocationNames">Every location in id order: the first one has id 1, as in saves.</param>
public sealed record Eu5MapCatalog(IReadOnlyList<string> LocationNames, IReadOnlyList<Eu5MapArea> Areas, Eu5GreatPowerRules GreatPower)
{
    private static readonly string[] NotOwnable = ["sea_zones", "lakes", "impassable_mountains", "non_ownable"];

    /// <exception cref="Eu5InstallException">A game file is missing or has an unexpected structure.</exception>
    public static Eu5MapCatalog Read(Eu5Install install)
    {
        var notOwnable = Read(install.DefaultMapPath).Where(pair => NotOwnable.Contains(pair.Key))
            .SelectMany(pair => Entries(pair.Value)).ToHashSet(StringComparer.Ordinal);
        var names = new List<string>();
        var areas = new List<Eu5MapArea>();
        foreach (var region in Read(install.DefinitionsPath).SelectMany(continent => Blocks(continent.Value)).SelectMany(part => Blocks(part.Value)))
        foreach (var area in Blocks(region.Value))
        {
            var ids = new List<int>();
            foreach (var location in Blocks(area.Value).SelectMany(province => Entries(province.Value)))
            {
                names.Add(location);
                if (!notOwnable.Contains(location))
                    ids.Add(names.Count);
            }

            if (ids.Count > 0)
                areas.Add(new(area.Key!, region.Key!, ids));
        }

        if (areas.Count == 0)
            throw new Eu5InstallException($"No areas found in '{install.DefinitionsPath}'.");
        var defines = Read(install.DefinesPath).SelectMany(section => section.Value.Pairs).ToLookup(pair => pair.Key);
        double Define(string key) => defines[key].ToArray() is [{ Value.Kind: ClausewitzNodeKind.Scalar } pair]
            && double.TryParse(pair.Value.Scalar, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0
                ? value : throw new Eu5InstallException($"'{key}' is not a single positive number in '{install.DefinesPath}'.");
        return new(names, areas, new((int)Define("GREAT_POWER_POINTS_THRESHOLD"), (int)Define("REGIONAL_POWER_POINTS_THRESHOLD"),
            Define("GREAT_POWER_AREA_WEALTH_DIVISOR")));
    }

    /// <summary>Location ids of a save are positions in the location list, so they mean nothing on another map.</summary>
    /// <exception cref="Eu5InstallException">The save was not made on this map.</exception>
    public void RequireSameMap(Eu5World world)
    {
        if (world.HasPlayset)
            throw new Eu5InstallException("The save was played with a mod playset. Only the unmodified game is supported.");
        if (world.LocationNames.Count == 0)
            throw new Eu5InstallException("The save has no location list, so it cannot be matched to the installed game map.");
        var same = world.LocationNames.Zip(LocationNames).TakeWhile(pair => pair.First == pair.Second).Count();
        if (same != world.LocationNames.Count || same != LocationNames.Count)
            throw new Eu5InstallException($"The map of the installed game differs from the map of this save from location {same + 1} on "
                + $"({LocationNames.Count} and {world.LocationNames.Count} locations). Update EU5 or make a new save in the installed version.");
    }

    private static IEnumerable<ClausewitzPair> Blocks(ClausewitzNode node) => node.Pairs.Where(pair => pair.Key is not null);

    /// <summary>Plain list entries; a province can mix them with flags such as <c>not_eligible_for_dynamic_country_name = yes</c>.</summary>
    private static IEnumerable<string> Entries(ClausewitzNode node) => node.Kind == ClausewitzNodeKind.Array
        ? node.Items.Select(item => item.Scalar)
        : node.Pairs.Where(pair => pair.Key is null).Select(pair => pair.Value.Scalar);

    private static List<ClausewitzPair> Read(string path)
    {
        try
        {
            using var reader = new ClausewitzReader(File.OpenText(path));
            var pairs = new List<ClausewitzPair>();
            while (reader.PeekToken().Kind != ClausewitzTokenKind.End)
            {
                var key = reader.ReadToken();
                if (!key.IsScalar || !reader.ReadToken().IsOperator)
                    throw new ClausewitzParseException("Expected 'key ='", key.Line, key.Column);
                pairs.Add(new(key.Text, reader.ReadValue()));
            }

            return pairs;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ClausewitzParseException)
        {
            throw new Eu5InstallException($"Cannot read the EU5 game file '{path}': {exception.Message}", exception);
        }
    }
}
