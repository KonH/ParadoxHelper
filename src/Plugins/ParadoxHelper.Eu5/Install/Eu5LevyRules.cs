using System.Globalization;
using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Install;

/// <summary>A change to a levy modifier such as <c>global_levy_size_modifier</c>.</summary>
/// <param name="ScaledByEstate">Estate whose satisfaction (0 to 1) multiplies the value.</param>
public sealed record Eu5LevyModifier(string Key, double Value, string? ScaledByEstate = null);

/// <summary>A kind of army levy.</summary>
/// <param name="Size">Share of a pop that is raised.</param>
/// <param name="PopTypes">Empty means every type.</param>
/// <param name="Cultures">Empty means every culture.</param>
/// <param name="UnlockedBy">Advances, any of which gives the levy; empty means no advance is needed.</param>
/// <param name="LocalCondition">Has a condition that is not evaluated, such as a building or a resource of the location.</param>
public sealed record Eu5Levy(
    string Name,
    double Size,
    IReadOnlyList<string> PopTypes,
    IReadOnlyList<string> Cultures,
    IReadOnlyList<string> UnlockedBy,
    IReadOnlyList<string> RequiredDlcs,
    string? RequiredGovernment,
    bool LocalCondition);

/// <summary>Levy kinds and the modifiers of their size, from the installed game.</summary>
/// <param name="Modifiers">By source, named as in <c>Eu5LevyData.SourceNames</c>.</param>
public sealed record Eu5LevyRules(IReadOnlyList<Eu5Levy> Levies, IReadOnlyDictionary<string, IReadOnlyList<Eu5LevyModifier>> Modifiers)
{
    private const string LeviesFolder = "in_game/common/levies";
    private const string AdvancesFolder = "in_game/common/advances";
    private const string LawsFolder = "in_game/common/laws";

    /// <summary>Folders whose entries can modify levies, with the block that holds the modifiers; null when the entry itself does.</summary>
    private static readonly (string Folder, string? Block)[] Sources =
    [
        (AdvancesFolder, null),
        ("in_game/common/auto_modifiers", null),
        ("main_menu/common/static_modifiers", null),
        ("in_game/common/estate_privileges", "country_modifier"),
        ("in_game/common/government_reforms", "country_modifier"),
        ("in_game/common/religions", "definition_modifier"),
        ("in_game/common/societal_values", "left_modifier"),
        ("in_game/common/societal_values", "right_modifier")
    ];

    public static IEnumerable<FileInfo> Files(Eu5Install install) =>
        Sources.Select(source => source.Folder).Append(LawsFolder).Append(LeviesFolder).Distinct().SelectMany(install.ScriptFiles);

    /// <exception cref="Eu5InstallException">A game file is missing or has an unexpected structure.</exception>
    public static Eu5LevyRules Read(Eu5Install install)
    {
        var folders = Sources.Select(source => source.Folder).Append(LawsFolder).Append(LeviesFolder).Distinct()
            .ToDictionary(folder => folder, folder => install.ScriptFiles(folder).SelectMany(file => Eu5ScriptFile.Read(file.FullName)).ToArray());
        var modifiers = new Dictionary<string, List<Eu5LevyModifier>>(StringComparer.Ordinal);
        foreach (var (folder, block) in Sources)
        foreach (var entry in folders[folder])
        {
            var name = $"{Path.GetFileName(folder)}/{entry.Key}";
            if (block is null)
                Add(name, entry.Value);
            else
                AddBlocks(folder.EndsWith("societal_values", StringComparison.Ordinal) ? $"{name}/{block}" : name, entry.Value, block);
        }

        foreach (var policy in folders[LawsFolder].SelectMany(law => law.Value.Pairs))
            AddBlocks($"laws/{policy.Key}", policy.Value, "country_modifier");

        var unlocks = folders[AdvancesFolder]
            .SelectMany(advance => Values(advance.Value, "unlock_levy").Select(levy => (Levy: levy, Advance: advance.Key!)))
            .ToLookup(pair => pair.Levy, pair => pair.Advance);
        var sizes = Eu5ScriptFile.Read(install.ScriptValuesPath).Where(pair => pair.Value.Kind == ClausewitzNodeKind.Scalar)
            .GroupBy(pair => pair.Key!).ToDictionary(group => group.Key, group => group.Last().Value.Scalar);
        var levies = folders[LeviesFolder].Select(entry => ReadLevy(entry, unlocks, sizes)).OfType<Eu5Levy>().ToArray();
        if (levies.All(levy => levy.LocalCondition))
            throw new Eu5InstallException($"No army levies found in '{Path.Combine(install.Root, "game", LeviesFolder)}'.");
        return new(levies, modifiers.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<Eu5LevyModifier>)pair.Value, StringComparer.Ordinal));

        void AddBlocks(string name, ClausewitzNode entry, string block)
        {
            foreach (var pair in entry.Pairs.Where(pair => pair.Key == block))
                Add(name, pair.Value);
        }

        void Add(string name, ClausewitzNode node)
        {
            var changes = node.Pairs.Where(pair => pair.Key?.EndsWith("levy_size", StringComparison.Ordinal) == true
                || pair.Key?.EndsWith("levy_size_modifier", StringComparison.Ordinal) == true).ToArray();
            if (changes.Length == 0 || !TryScale(node, out var estate))
                return;
            if (!modifiers.TryGetValue(name, out var list))
                modifiers[name] = list = [];
            list.AddRange(changes.Select(pair => new Eu5LevyModifier(pair.Key!, Number(Text(pair.Value, pair.Key!), $"{name} {pair.Key}"), estate)));
        }
    }

    /// <summary>
    /// False for a block with a condition or a scale that is not an estate satisfaction: it is left out of the estimate.
    /// The scale of <c>auto_modifiers</c> is known to the caller.
    /// </summary>
    private static bool TryScale(ClausewitzNode node, out string? estate)
    {
        const string satisfaction = "estate_satisfaction:";
        estate = null;
        if (node.Pairs.Any(pair => pair.Key == "scales_with"))
            return true;
        if (node.Pairs.Any(pair => pair.Key == "potential_trigger"))
            return false;
        if (node.Pairs.FirstOrDefault(pair => pair.Key == "scale").Value is not { } scale)
            return true;
        if (scale.Pairs is [{ Key: "value", Value: { Kind: ClausewitzNodeKind.Scalar } value }]
            && value.Scalar.StartsWith(satisfaction, StringComparison.Ordinal))
            estate = value.Scalar[satisfaction.Length..];
        return estate is not null;
    }

    /// <summary>Null for navy levies.</summary>
    private static Eu5Levy? ReadLevy(ClausewitzPair entry, ILookup<string, string> unlocks, Dictionary<string, string> sizes)
    {
        var levy = entry.Value;
        if (Single(entry, "unit")?.StartsWith("a_", StringComparison.Ordinal) != true)
            return null;
        var conditions = levy.Pairs.Where(pair => pair.Key is "allow" or "country_allow").SelectMany(pair => pair.Value.Pairs).ToArray();
        var governments = conditions.Select(Government).OfType<string>().Distinct().ToArray();
        var size = Single(entry, "size") ?? throw new Eu5InstallException($"Levy '{entry.Key}' has no size.");
        return new(entry.Key!, Number(sizes.GetValueOrDefault(size, size), $"levy {entry.Key} size"), Values(levy, "allowed_pop_type"),
            Values(levy, "allowed_culture"), unlocks[entry.Key!].ToArray(),
            conditions.Where(pair => IsScalar(pair, "has_dlc")).Select(pair => pair.Value.Scalar).Distinct().ToArray(),
            governments.FirstOrDefault(),
            governments.Length > 1 || conditions.Any(pair => !IsScalar(pair, "has_dlc") && Government(pair) is null));
    }

    /// <summary>The government type that a condition requires; null for any other condition.</summary>
    private static string? Government(ClausewitzPair condition)
    {
        const string prefix = "government_type:";
        if (IsScalar(condition, "government_type") && condition.Value.Scalar.StartsWith(prefix, StringComparison.Ordinal))
            return condition.Value.Scalar[prefix.Length..];
        // The other half of this trigger is about countries without locations, which get no estimate.
        return IsScalar(condition, "unit_is_tribal_pop_trigger") && condition.Value.Scalar == "yes" ? "tribe" : null;
    }

    private static bool IsScalar(ClausewitzPair pair, string key) =>
        pair.Key == key && pair.Operator == ClausewitzTokenKind.Equals && pair.Value.Kind == ClausewitzNodeKind.Scalar;

    private static string? Single(ClausewitzPair entry, string key) => Values(entry.Value, key) switch
    {
        [] => null,
        [var value] => value,
        _ => throw new Eu5InstallException($"Levy '{entry.Key}' has more than one {key}.")
    };

    private static string[] Values(ClausewitzNode node, string key) =>
        node.Pairs.Where(pair => pair.Key == key).Select(pair => Text(pair.Value, key)).ToArray();

    private static string Text(ClausewitzNode node, string what) => node.Kind == ClausewitzNodeKind.Scalar
        ? node.Scalar : throw new Eu5InstallException($"Expected a single value for {what} in the EU5 game files.");

    private static double Number(string text, string what) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value : throw new Eu5InstallException($"'{text}' is not a number: {what} in the EU5 game files.");
}
