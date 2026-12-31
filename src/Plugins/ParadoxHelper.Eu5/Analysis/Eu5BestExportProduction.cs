using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Export production from goods produced in the building's own market, ranked by the monthly gain for the whole country.</summary>
public sealed record Eu5ProductionReport(
    string? NoProduction,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<Eu5ProductionOption> Options,
    IReadOnlyList<Eu5ProductionOption> UnverifiedOptions,
    Eu5ProductionModel? Model);

/// <param name="Action"><c>build</c>, <c>upgrade</c> or <c>changeMethod</c>.</param>
/// <param name="Gain">Estimated monthly gain for the whole country after the export. Production efficiency modifiers are not included.</param>
/// <param name="OwnAvailable">Own-market production left after current demand and export commitments.</param>
/// <param name="PlayerShare">Share of the reconstructed local production that comes from the player's locations; omitted when it cannot be reconstructed.</param>
public sealed record Eu5ProductionOption(
    string Good,
    string Building,
    string Location,
    string Market,
    string Action,
    int Levels,
    string Method,
    IReadOnlyList<Eu5ProductionInput> Inputs,
    double Output,
    Eu5RouteQuote Export,
    double Gain,
    double ProductionProfit,
    IReadOnlyList<string> Unverified,
    IReadOnlyList<string> Risks);

public sealed record Eu5ProductionInput(string Good, double Amount, double OwnAvailable, double? PlayerShare, double Price);

public sealed record Eu5ProductionModel(IReadOnlyList<string> Limits);

/// <summary>Finds export production on own resources. Formulas and evidence: docs/eu5-save-format.md, "Export production".</summary>
public static class Eu5BestExportProduction
{
    private static readonly string[] Limits =
    [
        "Gain is for the whole country. The split between treasury and estates is not predicted.",
        "Own resources are goods produced in the market where the building stands, after current demand and export commitments. Goods that reach the market only through imports do not count.",
        "The profit formula uses employment, market access, market prices and 1% production efficiency per building level. Other production-efficiency modifiers are left out, so the gain is an estimate.",
        "The player share of a shared market is reconstructed from owned locations and is an estimate.",
        "Construction gold cost and payback are not shown: the gold spent in saves is not a fixed multiple of the base price.",
        "Each option is an alternative: options that share inputs, workers or trade capacity lower each other's gain.",
        "A local sale does not qualify. The new output needs an export route under the same rules as a new trade."
    ];

    /// <exception cref="Eu5InstallException">The installed game is missing or does not match the save.</exception>
    public static Eu5ProductionReport Compute(Eu5SaveWorld loaded, Eu5GameFiles files)
    {
        if (Eu5ProductionPlanner.Open(loaded, files, out var missing) is not { } planner)
            return new(missing, [], [], [], null);
        var options = planner.Candidates().Select(candidate => Evaluate(planner, candidate)).OfType<Eu5ProductionOption>().ToArray();
        var (open, doubtful) = Eu5ProductionPlanner.Rank(options, option => option.Good, option => option.Gain,
            option => option.Unverified.Count == 0 && option.Export.Access == "open");
        var none = open.Length + doubtful.Length > 0 ? null
            : !planner.OwnsLocations ? "The country owns no location in a market."
            : "No legal building can turn own-market resources into a good that has a profitable export route.";
        return new(none, planner.Warnings(), open, doubtful, new(Limits));
    }

    private static Eu5ProductionOption? Evaluate(Eu5ProductionPlanner planner, Eu5ProductionCandidate candidate)
    {
        var market = candidate.Location.MarketId;
        var inputs = new List<Eu5ProductionInput>();
        foreach (var (good, amount) in candidate.Extra.Where(pair => pair.Value > 1e-6))
        {
            var own = planner.OwnAvailable(market, good);
            if (own + 1e-9 < amount)
                return null;
            inputs.Add(new(planner.Name(good), Eu5ProductionPlanner.Round(amount), Eu5ProductionPlanner.Round(own), planner.PlayerShare(market, good), Eu5ProductionPlanner.Round(planner.Price(market, good))));
        }

        planner.Routes.ReplaceMarket(planner.Adjust(candidate));
        var export = planner.Routes.Export(market, candidate.Output, candidate.NewOutput, out _);
        planner.Routes.ReplaceMarket(planner.Market(market));
        if (export is null)
            return null;

        var cost = candidate.Inputs.Sum(pair => pair.Value * (candidate.Extra.GetValueOrDefault(pair.Key) > 1e-6
            ? planner.PriceAfterDemand(market, pair.Key, candidate.Extra[pair.Key])
            : planner.Price(market, pair.Key)));
        var profit = candidate.TotalOutput * export.BuyPriceAfter - cost - planner.ProfitNow(candidate);
        var gain = profit + export.Gain;
        if (gain <= 0)
            return null;
        return new(planner.Name(candidate.Output), candidate.Building.Key, candidate.Site, planner.MarketName(market), candidate.Action, candidate.Levels, candidate.Method, inputs,
            Eu5ProductionPlanner.Round(candidate.NewOutput), export, Eu5ProductionPlanner.Round(gain), Eu5ProductionPlanner.Round(profit), candidate.Unverified,
            [.. export.Risks, .. export.Replaces is null ? [] : new[] { "The export replaces current trades of that market." }]);
    }
}
