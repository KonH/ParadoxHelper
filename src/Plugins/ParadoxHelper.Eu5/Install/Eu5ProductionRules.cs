using System.Globalization;
using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Install;

/// <param name="Potential">Location trigger text; empty when the building has none.</param>
/// <param name="Unlocks">Advances that unlock the building; empty when it needs none.</param>
public sealed record Eu5BuildingType(
    string Key,
    string PopType,
    double Employment,
    string? MaxLevels,
    IReadOnlySet<string> Ranks,
    IReadOnlyList<IReadOnlyList<string>> Slots,
    ClausewitzNode? Potential,
    ClausewitzNode? Allow,
    IReadOnlyList<string> Unlocks,
    string? ObsoleteBy,
    bool Foreign);

/// <param name="Condition">Method trigger text; empty when the method has none.</param>
public sealed record Eu5ProductionMethod(
    string Key,
    string? Output,
    double Quantity,
    IReadOnlyDictionary<string, double> Inputs,
    ClausewitzNode? Potential,
    ClausewitzNode? Allow,
    IReadOnlyList<string> Unlocks);

/// <param name="Topography">From the map templates; null when the location is unknown.</param>
public sealed record Eu5LocationSite(string? Topography, string? Climate, string? RawMaterial);

/// <summary>Buildings, recipes, unlocks and caps from the installed game.</summary>
public sealed class Eu5ProductionRules
{
    public const double EfficiencyPerLevel = 0.01;

    private readonly Dictionary<string, ClausewitzNode> values;
    private readonly Dictionary<string, double> numbers;

    private Eu5ProductionRules(
        IReadOnlyDictionary<string, Eu5BuildingType> buildings,
        IReadOnlyDictionary<string, Eu5ProductionMethod> methods,
        Dictionary<string, ClausewitzNode> values,
        Dictionary<string, double> numbers,
        IReadOnlyDictionary<string, Eu5LocationSite> sites,
        double efficiencyPerLevel)
    {
        Buildings = buildings;
        Methods = methods;
        this.values = values;
        this.numbers = numbers;
        Sites = sites;
        LevelBonus = efficiencyPerLevel;
    }

    public IReadOnlyDictionary<string, Eu5BuildingType> Buildings { get; }
    public IReadOnlyDictionary<string, Eu5ProductionMethod> Methods { get; }
    public IReadOnlyDictionary<string, Eu5LocationSite> Sites { get; }
    public double LevelBonus { get; }

    internal static IEnumerable<FileInfo> Files(Eu5Install install) =>
        new[] { "in_game/common/building_types", "in_game/common/production_methods", "in_game/common/advances", "in_game/common/goods", "in_game/common/script_values" }
            .SelectMany(install.ScriptFiles)
            .Append(new FileInfo(install.ScriptValuesPath))
            .Append(new FileInfo(install.DefinesPath))
            .Append(new FileInfo(install.LocationTemplatesPath));

    /// <exception cref="Eu5InstallException">A game file is missing or has an unexpected structure.</exception>
    public static Eu5ProductionRules Read(Eu5Install install)
    {
        var goods = ReadFolder(install, "in_game/common/goods").Select(pair => pair.Key!).ToHashSet(StringComparer.Ordinal);
        var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
        var values = new Dictionary<string, ClausewitzNode>(StringComparer.Ordinal);
        foreach (var pair in ScriptValues(install))
        {
            values[pair.Key!] = pair.Value;
            if (pair.Value.Kind == ClausewitzNodeKind.Scalar && TryNumber(pair.Value.Scalar, numbers, out var number))
                numbers[pair.Key!] = number;
        }

        var methods = new Dictionary<string, Eu5ProductionMethod>(StringComparer.Ordinal);
        foreach (var pair in ReadFolder(install, "in_game/common/production_methods"))
            if (pair.Value.Kind == ClausewitzNodeKind.Object)
                methods[pair.Key!] = Method(pair.Key!, pair.Value, goods, numbers);

        var unlockBuilding = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var unlockMethod = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var pair in ReadFolder(install, "in_game/common/advances"))
        {
            if (pair.Value.Kind != ClausewitzNodeKind.Object)
                continue;
            foreach (var inner in pair.Value.Pairs)
            {
                if (inner is { Key: "unlock_building", Value.Kind: ClausewitzNodeKind.Scalar })
                    (unlockBuilding.TryGetValue(inner.Value.Scalar, out var list) ? list : unlockBuilding[inner.Value.Scalar] = []).Add(pair.Key!);
                if (inner is { Key: "unlock_production_method", Value.Kind: ClausewitzNodeKind.Scalar })
                    (unlockMethod.TryGetValue(inner.Value.Scalar, out var list) ? list : unlockMethod[inner.Value.Scalar] = []).Add(pair.Key!);
            }
        }

        var obsolete = new Dictionary<string, string>(StringComparer.Ordinal);
        var buildings = new Dictionary<string, Eu5BuildingType>(StringComparer.Ordinal);
        foreach (var pair in ReadFolder(install, "in_game/common/building_types"))
        {
            if (pair.Value.Kind != ClausewitzNodeKind.Object)
                continue;
            var slots = new List<IReadOnlyList<string>>();
            foreach (var inner in pair.Value.Pairs)
            {
                if (inner.Key == "unique_production_methods" && inner.Value.Kind == ClausewitzNodeKind.Object)
                {
                    var names = new List<string>();
                    foreach (var method in inner.Value.Pairs.Where(method => method.Value.Kind == ClausewitzNodeKind.Object))
                    {
                        methods[method.Key!] = Method(method.Key!, method.Value, goods, numbers) with { Unlocks = unlockMethod.GetValueOrDefault(method.Key!) ?? [] };
                        names.Add(method.Key!);
                    }

                    slots.Add(names);
                }
                else if (inner.Key == "possible_production_methods")
                    slots.Add(Names(inner.Value));
            }

            if (Scalar(pair.Value, "obsolete") is { } old)
                obsolete[old] = pair.Key!;
            var ranks = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rank in new[] { "rural_settlement", "town", "city", "megalopolis" })
                if (Scalar(pair.Value, rank) == "yes")
                    ranks.Add(rank);
            buildings[pair.Key!] = new(
                pair.Key!,
                Scalar(pair.Value, "pop_type") ?? "",
                Required(Scalar(pair.Value, "employment_size"), numbers, pair.Key + " employment_size"),
                Scalar(pair.Value, "max_levels"),
                ranks,
                slots,
                Node(pair.Value, "location_potential"),
                Node(pair.Value, "allow"),
                unlockBuilding.GetValueOrDefault(pair.Key!) ?? [],
                null,
                Scalar(pair.Value, "is_foreign") == "yes");
        }

        foreach (var (old, newer) in obsolete)
            if (buildings.TryGetValue(old, out var building))
                buildings[old] = building with { ObsoleteBy = newer };

        foreach (var key in methods.Keys.ToArray())
            methods[key] = methods[key] with { Unlocks = unlockMethod.GetValueOrDefault(key) ?? methods[key].Unlocks };

        var sites = new Dictionary<string, Eu5LocationSite>(StringComparer.Ordinal);
        if (File.Exists(install.LocationTemplatesPath))
        {
            foreach (var pair in Eu5ScriptFile.Read(install.LocationTemplatesPath))
            {
                if (pair.Value.Kind != ClausewitzNodeKind.Object)
                    continue;
                sites[pair.Key!] = new(Scalar(pair.Value, "topography"), Scalar(pair.Value, "climate"), Scalar(pair.Value, "raw_material")?.Replace("goods:", "", StringComparison.Ordinal));
            }
        }

        var bonus = Define(install, "PRODUCTION_EFFIENCY_BONUS_PER_LEVEL") ?? EfficiencyPerLevel;
        if (buildings.Count == 0 || methods.Count == 0)
            throw new Eu5InstallException("The installed game has no building types or production methods.");
        return new(buildings, methods, values, numbers, sites, bonus);
    }

    /// <summary>Cap of this building in the location. Unknown parts of the formula are left out and reported.</summary>
    public (int Cap, bool Unverified) Cap(Eu5BuildingType building, Eu5ProductionLocation location)
    {
        if (building.MaxLevels is null)
            return (1, false);
        if (int.TryParse(building.MaxLevels, NumberStyles.Integer, CultureInfo.InvariantCulture, out var fixedCap))
            return (Math.Max(1, fixedCap), false);
        if (!values.TryGetValue(building.MaxLevels, out var node))
            return (1, true);
        var unverified = false;
        var value = Eval(node, location, ref unverified);
        return (Math.Max(1, (int)Math.Floor(value + 1e-9)), unverified);
    }

    public bool Unlocked(IReadOnlyList<string> unlocks, IReadOnlySet<string> advances) =>
        unlocks.Count == 0 || unlocks.Any(advances.Contains);

    /// <summary>True when the trigger holds, false when it fails, null when it cannot be evaluated.</summary>
    public bool? LocationAllows(ClausewitzNode? trigger, Eu5ProductionLocation location, string locationName, Func<string, bool> producedInMarket)
    {
        if (trigger is null)
            return true;
        var site = Sites.GetValueOrDefault(locationName);
        return EvalTrigger(trigger, location, site, producedInMarket);
    }

    public bool? MethodAllows(Eu5ProductionMethod method, IReadOnlySet<string> advances)
    {
        if (!Unlocked(method.Unlocks, advances))
            return false;
        if (method.Potential is null && method.Allow is null)
            return true;
        return null;
    }

    private static bool? EvalTrigger(ClausewitzNode node, Eu5ProductionLocation location, Eu5LocationSite? site, Func<string, bool> producedInMarket)
    {
        if (node.Kind == ClausewitzNodeKind.Scalar)
            return node.Scalar is "yes" or "always" ? true : node.Scalar is "no" ? false : null;
        if (node.Kind != ClausewitzNodeKind.Object)
            return null;
        bool? result = true;
        foreach (var pair in node.Pairs)
        {
            var next = pair.Key switch
            {
                "always" => pair.Value.Kind == ClausewitzNodeKind.Scalar && pair.Value.Scalar == "yes",
                "NOT" => Negate(EvalTrigger(pair.Value, location, site, producedInMarket)),
                "OR" => Any(pair.Value, location, site, producedInMarket),
                "AND" => EvalTrigger(pair.Value, location, site, producedInMarket),
                "topography" when pair.Value.Kind == ClausewitzNodeKind.Scalar => site?.Topography is { } topography ? topography == pair.Value.Scalar : null,
                "climate" when pair.Value.Kind == ClausewitzNodeKind.Scalar => site?.Climate is { } climate ? climate == pair.Value.Scalar : null,
                "raw_material" when pair.Value.Kind == ClausewitzNodeKind.Scalar => (location.RawMaterial ?? site?.RawMaterial) is { } raw
                    ? raw == pair.Value.Scalar.Replace("goods:", "", StringComparison.Ordinal) : false,
                "is_produced_in_location_market" when pair.Value.Kind == ClausewitzNodeKind.Scalar =>
                    producedInMarket(pair.Value.Scalar.Replace("goods:", "", StringComparison.Ordinal)),
                _ => null
            };
            if (next is null)
                return null;
            if (next == false)
                result = false;
        }

        return result;
    }

    private static bool? Any(ClausewitzNode node, Eu5ProductionLocation location, Eu5LocationSite? site, Func<string, bool> producedInMarket)
    {
        var unknown = false;
        foreach (var pair in node.Pairs)
        {
            var next = EvalTrigger(ClausewitzNode.CreateObject([pair]), location, site, producedInMarket);
            if (next == true)
                return true;
            unknown |= next is null;
        }

        return unknown ? null : false;
    }

    private static bool? Negate(bool? value) => value is null ? null : !value;

    private double Eval(ClausewitzNode node, Eu5ProductionLocation location, ref bool unverified)
    {
        if (node.Kind == ClausewitzNodeKind.Scalar)
        {
            if (TryNumber(node.Scalar, numbers, out var number))
                return number;
            if (values.TryGetValue(node.Scalar, out var nested))
                return Eval(nested, location, ref unverified);
            return Scope(node.Scalar, location, ref unverified);
        }

        var value = 0d;
        foreach (var pair in node.Pairs)
        {
            switch (pair.Key)
            {
                case "add":
                    value += pair.Value.Kind == ClausewitzNodeKind.Object && pair.Value.Pairs.Any(inner => inner.Key == "value")
                        ? Term(pair.Value, location, ref unverified) : Eval(pair.Value, location, ref unverified);
                    break;
                case "multiply":
                    value *= pair.Value.Kind == ClausewitzNodeKind.Object && pair.Value.Pairs.Any(inner => inner.Key is "value" or "add")
                        ? Term(pair.Value, location, ref unverified) : Eval(pair.Value, location, ref unverified);
                    break;
                case "min":
                    value = Math.Max(value, Eval(pair.Value, location, ref unverified));
                    break;
                case "max":
                    value = Math.Min(value, Eval(pair.Value, location, ref unverified));
                    break;
                case "if":
                    if (Holds(pair.Value, location, ref unverified))
                        value = Apply(pair.Value, value, location, ref unverified);
                    break;
                case "value" or "desc" or "limit":
                    break;
                default:
                    unverified = true;
                    break;
            }
        }

        return value;
    }

    private double Apply(ClausewitzNode block, double value, Eu5ProductionLocation location, ref bool unverified)
    {
        foreach (var pair in block.Pairs.Where(pair => pair.Key is not "limit" and not "desc"))
        {
            if (pair.Key == "add")
                value += pair.Value.Kind == ClausewitzNodeKind.Object && pair.Value.Pairs.Any(inner => inner.Key == "value")
                    ? Term(pair.Value, location, ref unverified) : Eval(pair.Value, location, ref unverified);
            else if (pair.Key == "multiply")
                value *= pair.Value.Kind == ClausewitzNodeKind.Object ? Term(pair.Value, location, ref unverified) : Eval(pair.Value, location, ref unverified);
            else if (pair.Key == "min")
                value = Math.Max(value, Eval(pair.Value, location, ref unverified));
        }

        return value;
    }

    private double Term(ClausewitzNode node, Eu5ProductionLocation location, ref bool unverified)
    {
        var value = 0d;
        var started = false;
        foreach (var pair in node.Pairs)
        {
            if (pair.Key == "desc")
                continue;
            if (pair.Key == "value")
            {
                value = Eval(pair.Value, location, ref unverified);
                started = true;
            }
            else if (pair.Key == "multiply")
                value *= Eval(pair.Value, location, ref unverified);
            else if (pair.Key == "add")
                value += Eval(pair.Value, location, ref unverified);
            else
                unverified = true;
        }

        return started || node.Pairs.Any(pair => pair.Key is "add" or "multiply") ? value : Eval(node, location, ref unverified);
    }

    private bool Holds(ClausewitzNode block, Eu5ProductionLocation location, ref bool unverified)
    {
        var limit = block.Pairs.FirstOrDefault(pair => pair.Key == "limit").Value;
        if (limit is null)
            return true;
        return Check(limit, location, ref unverified);
    }

    private bool Check(ClausewitzNode node, Eu5ProductionLocation location, ref bool unverified)
    {
        if (node.Kind != ClausewitzNodeKind.Object)
            return false;
        foreach (var pair in node.Pairs)
        {
            if (pair.Key is "location_rank" && pair.Value.Kind == ClausewitzNodeKind.Scalar)
            {
                var rank = pair.Value.Scalar.Replace("location_rank:", "", StringComparison.Ordinal);
                if (location.Rank != rank)
                    return false;
            }
            else if (pair.Key is "market_access" && pair.Operator is ClausewitzTokenKind.Less && pair.Value.Kind == ClausewitzNodeKind.Scalar
                && double.TryParse(pair.Value.Scalar, NumberStyles.Float, CultureInfo.InvariantCulture, out var access))
            {
                if (!(location.MarketAccess < access))
                    return false;
            }
            else
            {
                unverified = true;
                return false;
            }
        }

        return true;
    }

    private static double Scope(string name, Eu5ProductionLocation location, ref bool unverified) => name switch
    {
        "development" => location.Development,
        "population" => location.Population,
        "market_access" => location.MarketAccess,
        "max_rgo_workers" or "max_raw_material_workers" => location.MaxRawMaterialWorkers,
        _ => Unknown(ref unverified)
    };

    private static double Unknown(ref bool unverified)
    {
        unverified = true;
        return 0;
    }

    private static Eu5ProductionMethod Method(string key, ClausewitzNode node, HashSet<string> goods, Dictionary<string, double> numbers)
    {
        var inputs = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var pair in node.Pairs)
            if (pair.Key is { } name && goods.Contains(name))
                inputs[name] = Number(pair.Value.Kind == ClausewitzNodeKind.Scalar ? pair.Value.Scalar : null, numbers, key + " " + name);
        var produced = Scalar(node, "produced");
        var output = produced is null ? Number(Scalar(node, "output"), numbers, key + " output") : Required(Scalar(node, "output"), numbers, key + " output");
        return new(key, produced, output, inputs, Node(node, "potential"), Node(node, "allow"), []);
    }

    private static List<ClausewitzPair> ReadFolder(Eu5Install install, string folder) =>
        install.ScriptFiles(folder).SelectMany(file => Eu5ScriptFile.Read(file.FullName)).Where(pair => pair.Key is not null).ToList();

    private static IEnumerable<ClausewitzPair> ScriptValues(Eu5Install install)
    {
        foreach (var pair in Eu5ScriptFile.Read(install.ScriptValuesPath))
            if (pair.Key is not null)
                yield return pair;
        foreach (var pair in ReadFolder(install, "in_game/common/script_values"))
            yield return pair;
    }

    private static double? Define(Eu5Install install, string key)
    {
        foreach (var pair in Eu5ScriptFile.Read(install.DefinesPath))
        {
            if (pair.Value.Kind != ClausewitzNodeKind.Object)
                continue;
            if (Scalar(pair.Value, key) is { } text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return value;
        }

        return null;
    }

    private static string[] Names(ClausewitzNode node) => node.Kind switch
    {
        ClausewitzNodeKind.Array => node.Items.Where(item => item.Kind == ClausewitzNodeKind.Scalar).Select(item => item.Scalar).ToArray(),
        ClausewitzNodeKind.Object => node.Pairs.Select(pair => pair.Key ?? (pair.Value.Kind == ClausewitzNodeKind.Scalar ? pair.Value.Scalar : "")).Where(name => name.Length > 0).ToArray(),
        ClausewitzNodeKind.Scalar => [node.Scalar],
        _ => []
    };

    private static ClausewitzNode? Node(ClausewitzNode node, string key) =>
        node.Pairs.FirstOrDefault(pair => pair.Key == key).Value;

    private static string? Scalar(ClausewitzNode node, string key) =>
        node.Pairs.FirstOrDefault(pair => pair.Key == key).Value is { Kind: ClausewitzNodeKind.Scalar } value ? value.Scalar : null;

    private static double Number(string? text, Dictionary<string, double> numbers, string what) =>
        text is null ? 0 : TryNumber(text, numbers, out var value) ? value
            : throw new Eu5InstallException($"The installed game has an unknown number '{text}' for {what}.");

    private static double Required(string? text, Dictionary<string, double> numbers, string what) =>
        text is null ? throw new Eu5InstallException($"The installed game is missing {what}.") : Number(text, numbers, what);

    private static bool TryNumber(string text, Dictionary<string, double> numbers, out double value)
    {
        if (numbers.TryGetValue(text, out value))
            return true;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
