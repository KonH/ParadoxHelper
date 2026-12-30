using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Estimates army levies of every country. Formula, evidence and accuracy: docs/eu5-save-format.md, "Army and levies".</summary>
public static class Eu5Levies
{
    /// <summary>An estate below this satisfaction gives no levies (<c>ESTATE_LEVY_SATISFACTION_THRESHOLD</c>).</summary>
    private const double WillingEstate = 0.25;

    /// <summary>The game cuts the levies of each pop down to thousandths, which loses half of one on average.</summary>
    private const double AverageCut = 0.0005;

    /// <summary>Adds the estimate, or the reason why there is none, to the player and every other country.</summary>
    public static Eu5Snapshot AddTo(Eu5Snapshot snapshot, Eu5World world, Eu5GameFiles files)
    {
        Func<int, Eu5LevyEstimate> estimate;
        try
        {
            var levies = Compute(world, files);
            estimate = id => levies.GetValueOrDefault(id) ?? new(0, 0);
        }
        catch (Eu5InstallException exception)
        {
            var unavailable = new Eu5LevyEstimate(Unavailable: exception.Message);
            estimate = _ => unavailable;
        }

        var player = snapshot.Player;
        return snapshot with
        {
            Player = player with { Military = player.Military with { Levies = estimate(player.CountryId) } },
            OtherCountries = snapshot.OtherCountries.Select(country => country with { Levies = estimate(country.CountryId) }).ToArray()
        };
    }

    /// <summary>Estimates by country id. A country without populated locations is left out.</summary>
    private static Dictionary<int, Eu5LevyEstimate> Compute(Eu5World world, Eu5GameFiles files)
    {
        if (world.Levies is not { } data)
            throw new Eu5InstallException("the save has no population data");
        if (world.HasPlayset)
            throw new Eu5InstallException("the save was played with mods, and levy rules are read from the unmodified game only");
        var rules = files.GetLevyRules(files.Locate());
        return data.Countries.ToDictionary(country => country.CountryId, country => Compute(country, data, rules));
    }

    private static Eu5LevyEstimate Compute(Eu5LevyCountry country, Eu5LevyData data, Eu5LevyRules rules)
    {
        var satisfaction = country.EstateSatisfaction.ToDictionary(estate => estate.Name, estate => estate.Amount);
        var totals = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (source, scale) in country.Sources.Select(index => (data.SourceNames[index], 1d))
                     .Concat(country.ScaledSources.Select(source => (source.Name, source.Amount))).Append(("auto_modifiers/country_base_values", 1)))
        foreach (var modifier in rules.Modifiers.GetValueOrDefault(source) ?? [])
        {
            var share = modifier.ScaledByEstate is { } estate ? satisfaction.GetValueOrDefault(estate) : 1;
            totals[modifier.Key] = totals.GetValueOrDefault(modifier.Key) + modifier.Value * scale * share;
        }

        var advances = country.Sources.Select(index => data.SourceNames[index]).ToHashSet(StringComparer.Ordinal);
        var levies = rules.Levies.Where(levy => (levy.UnlockedBy.Count == 0 || levy.UnlockedBy.Any(name => advances.Contains("advances/" + name)))
            && levy.RequiredDlcs.All(data.EnabledDlcs.Contains)
            && (levy.RequiredGovernment is null || levy.RequiredGovernment == country.GovernmentType)).ToArray();
        var everyPop = 1 + totals.GetValueOrDefault("global_levy_size_modifier") + totals.GetValueOrDefault("global_army_levy_size_modifier");
        var otherCulture = Math.Max(0, 1 + totals.GetValueOrDefault("wrong_culture_levy_size"));

        double available = 0, maximum = 0;
        foreach (var pops in country.Pops.Where(pops => pops.Size > 0))
        {
            // The game picks the strongest unit a pop can form; in the current files that is also the one that takes the most people.
            var share = levies.Where(levy => (levy.PopTypes.Count == 0 || levy.PopTypes.Contains(pops.Type))
                && (levy.Cultures.Count == 0 || levy.Cultures.Contains(pops.Culture))).Select(levy => levy.Size).DefaultIfEmpty().Max();
            var size = Math.Max(0, everyPop + totals.GetValueOrDefault($"{pops.Estate}_levy_size")) * (pops.Accepted ? 1 : otherCulture);
            var troops = Math.Max(0, pops.Size * share * size - pops.Count * AverageCut);
            maximum += troops;
            if (pops.Estate is null || satisfaction.GetValueOrDefault(pops.Estate, 1) >= WillingEstate)
                available += troops * pops.Ready / pops.Size;
        }

        return new(Math.Round(available * 1000), Math.Round(maximum * 1000));
    }
}
