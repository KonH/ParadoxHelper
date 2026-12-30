using System.Globalization;
using System.Text.RegularExpressions;
using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Install;

/// <param name="Name">English name, or the key when the game has no plain text for it.</param>
/// <param name="Food">Food that one unit provides; 0 for other goods.</param>
public sealed record Eu5Good(string Key, string Name, double BasePrice, double TransportCost, double Food, bool Slaves);

/// <summary>Limits of market prices in an age, as factors of the base price.</summary>
public sealed record Eu5AgePrices(double Stability, double Maximum);

public sealed record Eu5TradeDefines(
    double DistanceDivisor,
    double RouteCostMultiplier,
    double Maintenance,
    double TollFactor,
    double TradeSupplyWeight,
    double TradeDemandWeight,
    double BurgherSupplyWeight,
    double BurgherDemandWeight,
    double PriceOffset,
    double MinimumCapacity);

/// <summary>A change to a trade modifier; yes/no modifiers are 1 or 0.</summary>
/// <param name="LeaderOf">Applies only to the leader of this international organization.</param>
/// <param name="Variable">Applies only to a country that has this variable.</param>
/// <param name="Unknown">Has a condition or scale that is not evaluated.</param>
public sealed record Eu5TradeModifier(string Key, double Value, string? LeaderOf = null, string? Variable = null, bool Unknown = false);

/// <summary>Goods, price limits, trade costs and access rules from the installed game.</summary>
/// <param name="Modifiers">By source, named as in <c>Eu5TradeData.SourceNames</c>.</param>
/// <param name="RuleModifiers">Static modifiers that a game rule setting applies, with their audience: <c>player</c>, <c>ai</c> or <c>all</c>.</param>
/// <param name="Flags">Yes/no rules of scripted relations, organizations and subject types, such as <c>embargo</c>, by type.</param>
/// <param name="Demands">Amounts by good of each <c>goods_demand</c> entry, such as the demand that an event adds to a market.</param>
/// <param name="RemovableDemands">Entries of <paramref name="Demands"/> that a situation or a scripted effect removes.</param>
public sealed partial record Eu5TradeRules(
    Eu5TradeDefines Defines,
    IReadOnlyDictionary<string, Eu5Good> Goods,
    IReadOnlyDictionary<string, Eu5AgePrices> Ages,
    IReadOnlyDictionary<string, IReadOnlyList<Eu5TradeModifier>> Modifiers,
    IReadOnlyDictionary<string, IReadOnlyList<(string Audience, string Modifier)>> RuleModifiers,
    IReadOnlyDictionary<string, IReadOnlySet<string>> Flags,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Demands,
    IReadOnlySet<string> RemovableDemands)
{
    public const string Embargo = "embargo";
    public const string TariffExemption = "is_exempt_from_import_tariff";
    public const string TollExemption = "is_exempt_from_sound_toll";
    public const string IsolationExemption = "is_exempt_from_isolation";
    public const string SubjectTariffExemption = "subject_exempt_from_overlord_import_tariffs";
    public const string OverlordTariffExemption = "overlord_exempt_from_subject_import_tariffs";
    public const string ExportBan = "ban_exports_of_";
    public const string ImportBan = "ban_imports_of_";

    private const string GoodsFolder = "in_game/common/goods";
    private const string DemandsFolder = "in_game/common/goods_demand";
    private const string AgeFolder = "in_game/common/age";
    private const string LawsFolder = "in_game/common/laws";
    private const string RulesFolder = "main_menu/common/game_rules";
    private const string RelationsFolder = "in_game/common/scripted_relations";
    private const string OrganizationsFolder = "in_game/common/international_organizations";
    private const string SubjectsFolder = "in_game/common/subject_types";
    private const string ValuesFolder = "in_game/common/societal_values";

    private static readonly string[] FlagKeys = [Embargo, TariffExemption, TollExemption, IsolationExemption, SubjectTariffExemption, OverlordTariffExemption];

    private static readonly HashSet<string> ModifierKeys =
    [
        "selling_efficiency", "export_efficiency", "import_efficiency", "merchant_maintenance_efficiency", "trade_range", "trade_range_modifier",
        "trade_sea_efficiency", "trade_land_efficiency", "trade_isolation", "foreign_export_from_market_efficiency", "export_impact_on_demand"
    ];

    /// <summary>Folders whose entries can modify trade, with the block that holds the modifiers; null when the entry itself does.</summary>
    private static readonly (string Folder, string? Block)[] Sources =
    [
        ("in_game/common/advances", null),
        ("in_game/common/auto_modifiers", null),
        ("main_menu/common/static_modifiers", null),
        ("in_game/common/estate_privileges", "country_modifier"),
        ("in_game/common/government_reforms", "country_modifier"),
        ("in_game/common/religions", "definition_modifier"),
        ("in_game/common/religious_aspects", "modifier"),
        (AgeFolder, "unique"),
        (SubjectsFolder, "subject_modifier"),
        (ValuesFolder, "left_modifier"),
        (ValuesFolder, "right_modifier")
    ];

    private static IEnumerable<string> Folders => Sources.Select(source => source.Folder)
        .Concat([GoodsFolder, DemandsFolder, LawsFolder, RulesFolder, RelationsFolder, OrganizationsFolder]).Distinct();

    private static readonly string[] RemovalFolders = ["in_game/common/situations", "in_game/common/scripted_effects"];

    internal static IEnumerable<FileInfo> Files(Eu5Install install) => Folders.Concat(RemovalFolders).SelectMany(install.ScriptFiles);

    public bool Has(string type, string flag) => Flags.TryGetValue(type, out var flags) && flags.Contains(flag);

    /// <exception cref="Eu5InstallException">A game file is missing or has an unexpected structure.</exception>
    public static Eu5TradeRules Read(Eu5Install install)
    {
        var folders = Folders.ToDictionary(folder => folder, folder => install.ScriptFiles(folder).SelectMany(file => Eu5ScriptFile.Read(file.FullName))
            .Where(pair => pair.Value.Kind == ClausewitzNodeKind.Object).ToArray());
        var values = Eu5ScriptFile.Read(install.ScriptValuesPath).Where(pair => pair.Value.Kind == ClausewitzNodeKind.Scalar)
            .GroupBy(pair => pair.Key!).ToDictionary(group => group.Key, group => group.Last().Value.Scalar);
        var names = Eu5CountryNames.Read([install.GoodsNamesPath]);

        var goods = new Dictionary<string, Eu5Good>(StringComparer.Ordinal);
        foreach (var (key, good) in folders[GoodsFolder].Select(pair => (pair.Key!, pair.Value)))
            goods[key] = new(key, names.GetValueOrDefault(key, key), Value(good, "default_market_price") ?? 1, Value(good, "transport_cost") ?? 1,
                Value(good, "food") ?? 0, Scalar(good, "is_slaves") == "yes");
        if (goods.Count == 0)
            throw new Eu5InstallException($"No goods found in '{Path.Combine(install.Root, "game", GoodsFolder)}'.");
        var ages = new Dictionary<string, Eu5AgePrices>(StringComparer.Ordinal);
        foreach (var age in folders[AgeFolder])
            ages[age.Key!] = new(Value(age.Value, "price_stability") ?? throw Missing(age.Key!, "price_stability"),
                Value(age.Value, "max_price") ?? throw Missing(age.Key!, "max_price"));

        var modifiers = new Dictionary<string, List<Eu5TradeModifier>>(StringComparer.Ordinal);
        foreach (var (folder, block) in Sources)
        foreach (var entry in folders[folder])
        {
            var name = $"{Path.GetFileName(folder)}/{entry.Key}";
            if (block is null)
                Add(name, entry.Value);
            else
                AddBlocks(folder == ValuesFolder ? $"{name}/{block}" : name, entry.Value, block);
        }

        foreach (var policy in folders[LawsFolder].SelectMany(law => law.Value.Pairs))
            AddBlocks($"laws/{policy.Key}", policy.Value, "country_modifier");
        if (!modifiers.ContainsKey("auto_modifiers/country_base_values"))
            throw Missing("country_base_values", "trade_range");

        var ruleModifiers = new Dictionary<string, IReadOnlyList<(string, string)>>(StringComparer.Ordinal);
        foreach (var setting in folders[RulesFolder].SelectMany(rule => rule.Value.Pairs))
        {
            var applied = setting.Value.Pairs.Where(pair => pair.Key == "apply_modifier").Select(pair => Text(pair.Value, "apply_modifier").Split(':') is [var audience and ("player" or "ai" or "all"), var modifier]
                ? (audience, modifier) : throw new Eu5InstallException($"Unknown apply_modifier '{pair.Value.Scalar}' in the game rule '{setting.Key}'.")).ToArray();
            if (applied.Length > 0)
                ruleModifiers[setting.Key!] = applied;
        }

        var flags = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var entry in folders[RelationsFolder].Concat(folders[OrganizationsFolder]).Concat(folders[SubjectsFolder]))
            if (FlagKeys.Where(flag => Scalar(entry.Value, flag) == "yes").ToHashSet() is { Count: > 0 } set)
                flags[entry.Key!] = set;

        var demands = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal);
        foreach (var (key, demand) in folders[DemandsFolder].Select(pair => (pair.Key!, pair.Value)))
            demands[key] = demand.Pairs.Where(pair => pair.Key is { } good && goods.ContainsKey(good))
                .ToDictionary(pair => pair.Key!, pair => Number(Text(pair.Value, pair.Key!), $"{key} {pair.Key}"));

        var defines = Eu5ScriptFile.Read(install.DefinesPath).SelectMany(section => section.Value.Pairs).ToLookup(pair => pair.Key);
        double Define(string key) => defines[key].ToArray() is [{ Value.Kind: ClausewitzNodeKind.Scalar } pair]
            && double.TryParse(pair.Value.Scalar, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0
                ? value : throw new Eu5InstallException($"'{key}' is not a single positive number in '{install.DefinesPath}'.");
        return new(new(Define("MERCHANT_DISTANCE_COST_DIVISOR"), Define("MERCHANT_ROUTE_COST_MULTIPLIER"), Define("MERCHANT_MAINTENANCE_COST"),
                Define("SOUND_TOLL_FACTOR"), Define("TRADE_IMPACT_ON_SUPPLY_SCALE"), Define("TRADE_IMPACT_ON_DEMAND_SCALE"),
                Define("BURGHER_TRADE_IMPACT_ON_SUPPLY_SCALE"), Define("BURGHER_TRADE_IMPACT_ON_DEMAND_SCALE"),
                Define("SUPPLY_AND_DEMAND_STABILITY_OFFSET_CONSTANT"), Define("TRADE_ORDER_MIN_TRADE_CAPACITY")),
            goods, ages, modifiers.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<Eu5TradeModifier>)pair.Value, StringComparer.Ordinal), ruleModifiers, flags, demands, ReadRemovable(install));

        double? Value(ClausewitzNode node, string key) => Scalar(node, key) is { } text ? Number(text, key) : null;

        double Number(string text, string what) => text switch
        {
            "yes" => 1,
            "no" => 0,
            _ => double.TryParse(values.GetValueOrDefault(text, text), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value : throw new Eu5InstallException($"'{text}' is not a number: {what} in the EU5 game files.")
        };

        void AddBlocks(string name, ClausewitzNode entry, string block)
        {
            foreach (var pair in entry.Pairs.Where(pair => pair.Key == block))
                Add(name, pair.Value);
        }

        void Add(string name, ClausewitzNode node)
        {
            var changes = node.Pairs.Where(pair => pair.Key is { } key && (ModifierKeys.Contains(key)
                || key.StartsWith(ExportBan, StringComparison.Ordinal) || key.StartsWith(ImportBan, StringComparison.Ordinal))).ToArray();
            if (changes.Length == 0)
                return;
            var condition = Condition(node);
            if (!modifiers.TryGetValue(name, out var list))
                modifiers[name] = list = [];
            list.AddRange(changes.Select(pair => condition with { Key = pair.Key!, Value = Number(Text(pair.Value, pair.Key!), $"{name} {pair.Key}") }));
        }
    }

    private static HashSet<string> ReadRemovable(Eu5Install install)
    {
        try
        {
            return RemovalFolders.SelectMany(install.ScriptFiles).SelectMany(file => Removal().Matches(File.ReadAllText(file.FullName)))
                .Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new Eu5InstallException($"Cannot read the EU5 situations: {exception.Message}", exception);
        }
    }

    [GeneratedRegex(@"^[^#\r\n]*\bremove_temporary_demand\s*=\s*demand:(\w+)", RegexOptions.Multiline)]
    private static partial Regex Removal();

    private static Eu5TradeModifier Condition(ClausewitzNode block)
    {
        const string organization = "international_organization:";
        var always = new Eu5TradeModifier("", 0);
        if (block.Pairs.Any(pair => pair.Key is "scale" or "scales_with"))
            return always with { Unknown = true };
        if (block.Pairs.FirstOrDefault(pair => pair.Key == "potential_trigger").Value is not { } trigger)
            return always;
        var conditions = trigger.Pairs.SelectMany(pair => pair.Key == "custom_tooltip" ? pair.Value.Pairs.Where(inner => inner.Key != "text") : [pair]).ToArray();
        return conditions is [{ Key: { } key, Operator: ClausewitzTokenKind.Equals, Value: { Kind: ClausewitzNodeKind.Scalar } value }]
            ? key switch
            {
                "has_variable" => always with { Variable = value.Scalar },
                "is_leader_of_international_organization" when value.Scalar.StartsWith(organization, StringComparison.Ordinal) =>
                    always with { LeaderOf = value.Scalar[organization.Length..] },
                _ => always with { Unknown = true }
            }
            : always with { Unknown = true };
    }

    private static Eu5InstallException Missing(string entry, string key) => new($"'{entry}' has no {key} in the EU5 game files.");

    private static string? Scalar(ClausewitzNode node, string key) =>
        node.Pairs.FirstOrDefault(pair => pair.Key == key).Value is { Kind: ClausewitzNodeKind.Scalar } value ? value.Scalar : null;

    private static string Text(ClausewitzNode node, string what) => node.Kind == ClausewitzNodeKind.Scalar
        ? node.Scalar : throw new Eu5InstallException($"Expected a single value for {what} in the EU5 game files.");
}
