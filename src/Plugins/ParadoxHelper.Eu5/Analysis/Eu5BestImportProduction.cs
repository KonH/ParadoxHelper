using System.Globalization;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Export production that needs a new import, ranked by what the building adds to the monthly gain of the whole country.</summary>
public sealed record Eu5ImportProductionReport(
    string? NoProduction,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<Eu5ImportProductionOption> Options,
    IReadOnlyList<Eu5ImportProductionOption> UnverifiedOptions,
    Eu5ProductionModel? Model);

/// <param name="Action"><c>build</c>, <c>upgrade</c> or <c>changeMethod</c>.</param>
/// <param name="Capacity">Trade capacity that the imports and the export take together.</param>
/// <param name="Gain">Total monthly gain: <paramref name="ProductionProfit"/> plus the gains of the import and export quotes.</param>
/// <param name="ImportAloneGain">What the best part of the same imports earns without the building and the export; 0 when none gains.</param>
/// <param name="BuildingGain"><paramref name="Gain"/> minus <paramref name="ImportAloneGain"/>: what the building adds. The options are ranked by it.</param>
public sealed record Eu5ImportProductionOption(
    string Good,
    string Building,
    string Location,
    string Market,
    string Action,
    int Levels,
    string Method,
    IReadOnlyList<Eu5SuppliedInput> Inputs,
    double Output,
    Eu5RouteQuote Export,
    double Capacity,
    double Gain,
    double ImportAloneGain,
    double BuildingGain,
    double ProductionProfit,
    IReadOnlyList<string> Unverified,
    IReadOnlyList<string> Risks);

/// <param name="Source"><c>local</c>, <c>imported</c>, or <c>partlyImported</c> when own production covers a part.</param>
/// <param name="Price">Price in the building's market now.</param>
/// <param name="Import">The new trade that brings the missing part; null for a local input.</param>
public sealed record Eu5SuppliedInput(string Good, double Amount, string Source, double OwnAvailable, double? PlayerShare, double Price, Eu5RouteQuote? Import);

/// <summary>Finds export production on imported inputs. Formulas and evidence: docs/eu5-save-format.md, "Export production from imports".</summary>
public static class Eu5BestImportProduction
{
    private const double Tiny = 1e-6;

    private static readonly string[] Limits =
    [
        "Gain is for the whole country. The split between treasury and estates is not predicted.",
        "Options are ranked by the building's contribution: the total gain minus what the best part of the same import trades earns without the building.",
        "Imported means that at least one added input is not covered by goods produced in the building's market after current demand. The missing part comes from a new import. Options with all inputs covered belong to production on own resources.",
        "An import brings the missing amount, or the smallest trade when that is more. The building buys from the market, so other demand may take imported goods first.",
        "Each route is the one with the largest trade gain, picked one after another from the same trade capacity, so a better combination may exist.",
        "The profit formula uses employment, market access, market prices and 1% production efficiency per building level. Other production-efficiency modifiers are left out, so the gain is an estimate.",
        "Prices after the change assume that nothing else in the markets changes. In real saves prices moved far less.",
        "The player share of a shared market is reconstructed from owned locations and is an estimate.",
        "Construction gold cost and payback are not shown: the gold spent in saves is not a fixed multiple of the base price.",
        "Each option is an alternative: options that share inputs, workers or trade capacity lower each other's gain.",
        "A local sale does not qualify. The new output needs an export route under the same rules as a new trade."
    ];

    private sealed record Routes(IReadOnlyList<Eu5RouteQuote> Imports, IReadOnlyList<Eu5CapacityUse> ImportUses, Eu5RouteQuote Export, double ImportAloneGain = 0);

    private sealed record Need(string Good, double Amount, double Own)
    {
        public double Missing => Amount - Own;
        public bool Imported => Missing > Tiny;
    }

    /// <exception cref="Eu5InstallException">The installed game is missing or does not match the save.</exception>
    public static Eu5ImportProductionReport Compute(Eu5SaveWorld loaded, Eu5GameFiles files)
    {
        if (Eu5ProductionPlanner.Open(loaded, files, out var missing) is not { } planner)
            return new(missing, [], [], [], null);
        var cache = new Dictionary<string, Routes[]>(StringComparer.Ordinal);
        var options = planner.Candidates().Select(candidate => Evaluate(planner, candidate, cache)).OfType<Eu5ImportProductionOption>().ToArray();
        var (open, doubtful) = Eu5ProductionPlanner.Rank(options, option => option.Good, option => option.BuildingGain, Verified);
        planner.Routes.Reset();
        var none = open.Length + doubtful.Length > 0 ? null
            : !planner.OwnsLocations ? "The country owns no location in a market."
            : !planner.Routes.HasCapacity ? "The country has no trade capacity that a new trade can use, so it cannot import inputs."
            : "No legal building gains from inputs that a new import can bring and has an export route for its output.";
        return new(none, planner.Warnings(), open, doubtful, new(Limits));
    }

    private static bool Verified(Eu5ImportProductionOption option) => option.Unverified.Count == 0 && option.Export.Access == "open"
        && option.Inputs.All(input => input.Import is null || input.Import.Access == "open");

    private static Eu5ImportProductionOption? Evaluate(Eu5ProductionPlanner planner, Eu5ProductionCandidate candidate, Dictionary<string, Routes[]> cache)
    {
        var market = candidate.Location.MarketId;
        var needs = candidate.Extra.Where(pair => pair.Value > Tiny).OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new Need(pair.Key, pair.Value, planner.OwnAvailable(market, pair.Key))).ToArray();
        if (!needs.Any(need => need.Imported))
            return null;

        // Locations of one market often need the same routes.
        var key = string.Create(CultureInfo.InvariantCulture,
            $"{market}|{candidate.Output}|{candidate.NewOutput:R}|{candidate.DroppedGood}|{candidate.DroppedOutput:R}|{string.Join(';', candidate.Extra.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}={pair.Value:R}")))}");
        if (!cache.TryGetValue(key, out var choices))
        {
            planner.Routes.ReplaceMarket(planner.Adjust(candidate));
            cache[key] = choices = new[] { Choose(planner, candidate, needs, exportFirst: false), Choose(planner, candidate, needs, exportFirst: true) }
                .OfType<Routes>().ToArray();
            planner.Routes.ReplaceMarket(planner.Market(market));
            cache[key] = choices = choices.Select(routes => routes with { ImportAloneGain = Alone(planner, routes.ImportUses) }).ToArray();
        }

        return choices.Select(routes => Account(planner, candidate, needs, routes)).OfType<Eu5ImportProductionOption>()
            .OrderByDescending(Verified).ThenByDescending(option => option.BuildingGain).ThenByDescending(option => option.Gain).FirstOrDefault();
    }

    /// <summary>What the imports of a plan earn as plain trades: in the market without the building, sharing the capacity only with each other.</summary>
    private static double Alone(Eu5ProductionPlanner planner, IReadOnlyList<Eu5CapacityUse> imports)
    {
        var best = 0d;
        // Without the building any part of the imports can be set up, and one of them can crowd out a better one.
        for (var part = 1; part < 1 << imports.Count; part++)
        {
            planner.Routes.Reset();
            var held = new List<(Eu5RouteQuote, Eu5CapacityUse)>();
            foreach (var import in imports.Where((_, index) => (part & 1 << index) != 0))
            {
                var quote = planner.Routes.Repeat(import, out var use)
                    ?? throw new InvalidOperationException($"The import of {import.Route.Good} from market {import.Route.FromId} fits the plan but not on its own.");
                planner.Routes.Hold(use!);
                held.Add((quote, use!));
            }

            best = Math.Max(best, Eu5BestTrades.Eu5RouteSearch.Settle(held).Sum(quote => quote.Gain));
        }

        return best;
    }

    /// <summary>One import per missing input and one export that fit the trade capacity together; null when they do not.</summary>
    private static Routes? Choose(Eu5ProductionPlanner planner, Eu5ProductionCandidate candidate, Need[] needs, bool exportFirst)
    {
        var market = candidate.Location.MarketId;
        var missing = needs.Where(need => need.Imported).ToArray();
        planner.Routes.Reset(market, missing.Select(need => need.Good).ToArray());

        var held = new List<(Eu5RouteQuote Quote, Eu5CapacityUse Use)>();
        bool Take(Eu5RouteQuote? quote, Eu5CapacityUse? use)
        {
            if (quote is null)
                return false;
            planner.Routes.Hold(use!);
            held.Add((quote, use!));
            return true;
        }

        bool Export() => Take(planner.Routes.Export(market, candidate.Output, candidate.NewOutput, out var use), use);

        if (exportFirst && !Export())
            return null;
        foreach (var need in missing)
        {
            if (!Take(planner.Routes.Import(market, need.Good, need.Missing, out var use), use))
                return null;
        }

        if (!exportFirst && !Export())
            return null;
        var quotes = Eu5BestTrades.Eu5RouteSearch.Settle(held);
        var (first, export) = exportFirst ? (1, 0) : (0, missing.Length);
        return new(quotes.Skip(first).Take(missing.Length).ToArray(), held.Skip(first).Take(missing.Length).Select(item => item.Use).ToArray(), quotes[export]);
    }

    private static Eu5ImportProductionOption? Account(Eu5ProductionPlanner planner, Eu5ProductionCandidate candidate, Need[] needs, Routes routes)
    {
        var market = candidate.Location.MarketId;
        var imports = needs.Where(need => need.Imported).Zip(routes.Imports).ToDictionary(pair => pair.First.Good, pair => pair.Second);
        var cost = candidate.Inputs.Sum(pair => pair.Value * (imports.TryGetValue(pair.Key, out var import) ? import.SellPriceAfter
            : candidate.Extra.GetValueOrDefault(pair.Key) > Tiny ? planner.PriceAfterDemand(market, pair.Key, candidate.Extra[pair.Key])
            : planner.Price(market, pair.Key)));
        var profit = candidate.TotalOutput * routes.Export.BuyPriceAfter - cost - planner.ProfitNow(candidate);
        var gain = profit + routes.Imports.Sum(import => import.Gain) + routes.Export.Gain;
        if (gain <= 0)
            return null;
        var (total, alone) = (Eu5ProductionPlanner.Round(gain), Eu5ProductionPlanner.Round(routes.ImportAloneGain));
        var building = Eu5ProductionPlanner.Round(total - alone);

        var inputs = needs.Select(need => new Eu5SuppliedInput(planner.Name(need.Good), Eu5ProductionPlanner.Round(need.Amount),
            !need.Imported ? "local" : need.Own > Tiny ? "partlyImported" : "imported", Eu5ProductionPlanner.Round(need.Own), planner.PlayerShare(market, need.Good),
            Eu5ProductionPlanner.Round(planner.Price(market, need.Good)), imports.GetValueOrDefault(need.Good))).ToArray();
        var quotes = routes.Imports.Append(routes.Export).ToArray();
        var risks = quotes.SelectMany(quote => quote.Risks).Distinct().ToList();
        if (quotes.Any(quote => quote.Replaces is not null))
            risks.Add("The new trades replace current trades.");
        if (building <= 0)
            risks.Add("The building adds nothing: the imports earn at least as much without it.");
        else if (alone > building)
            risks.Add("Most of the gain comes from the imports, which earn it without the building.");
        return new(planner.Name(candidate.Output), candidate.Building.Key, candidate.Site, planner.MarketName(market), candidate.Action, candidate.Levels, candidate.Method, inputs,
            Eu5ProductionPlanner.Round(candidate.NewOutput), routes.Export, Eu5ProductionPlanner.Round(quotes.Sum(quote => quote.Capacity)), total,
            alone, building, Eu5ProductionPlanner.Round(profit), candidate.Unverified, risks);
    }
}
