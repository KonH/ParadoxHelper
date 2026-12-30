using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Install;

/// <summary>Who joins a war, from the rules of the installed game.</summary>
/// <param name="Subjects">By subject type.</param>
/// <param name="Organizations">By type of international organization.</param>
/// <param name="DefensiveCalls">Scripted relations whose parties are called when one of them is attacked.</param>
/// <param name="OffensiveCalls">The same when one of them attacks.</param>
public sealed record Eu5WarRules(
    IReadOnlyDictionary<string, Eu5JoinRules> Subjects,
    IReadOnlyDictionary<string, Eu5JoinRules> Organizations,
    IReadOnlyDictionary<string, Eu5CallDirection> DefensiveCalls,
    IReadOnlyDictionary<string, Eu5CallDirection> OffensiveCalls,
    int MinimumTruceYears,
    int MaximumTruceYears)
{
    private static readonly string[] Folders = ["subject_types", "international_organizations", "scripted_relations"];

    internal static IEnumerable<FileInfo> Files(Eu5Install install) => Folders.SelectMany(folder => Files(install, folder));

    /// <exception cref="Eu5InstallException">A game file is missing or has an unexpected structure.</exception>
    public static Eu5WarRules Read(Eu5Install install)
    {
        var relations = Definitions(install, "scripted_relations");
        var defines = Eu5ScriptFile.Read(install.DefinesPath).SelectMany(section => section.Value.Pairs).ToLookup(pair => pair.Key);
        int Years(string key) => defines[key].ToArray() is [{ Value.Kind: ClausewitzNodeKind.Scalar } pair] && int.TryParse(pair.Value.Scalar, out var years)
            ? years : throw new Eu5InstallException($"'{key}' is not a single whole number in '{install.DefinesPath}'.");
        var minimum = Years("TRUCE_YEARS");
        return new(Joins("subject_types"), Joins("international_organizations"), Calls("called_in_defensively"), Calls("called_in_offensively"),
            minimum, minimum + Years("SCALED_TRUCE_YEARS"));

        Dictionary<string, Eu5JoinRules> Joins(string folder) => Definitions(install, folder).ToDictionary(pair => pair.Key,
            pair => new Eu5JoinRules(Trigger(pair.Value, "join_offensive_wars_always"), Trigger(pair.Value, "join_defensive_wars_always"),
                Trigger(pair.Value, "join_defensive_wars_can_call") is not null || Trigger(pair.Value, "join_defensive_wars_auto_call") is not null));

        Dictionary<string, Eu5CallDirection> Calls(string key) => relations
            .Select(pair => (pair.Key, Value: Trigger(pair.Value, key)?.Scalar)).Where(pair => pair.Value is not (null or "none"))
            .ToDictionary(pair => pair.Key, pair => Enum.TryParse<Eu5CallDirection>(pair.Value, true, out var direction)
                ? direction : throw new Eu5InstallException($"Unknown {key} '{pair.Value}' in the relation '{pair.Key}'."));
    }

    private static IEnumerable<FileInfo> Files(Eu5Install install, string folder) => install.ScriptFiles(Path.Combine("in_game", "common", folder));

    private static Dictionary<string, ClausewitzNode> Definitions(Eu5Install install, string folder)
    {
        var definitions = new Dictionary<string, ClausewitzNode>(StringComparer.Ordinal);
        foreach (var pair in Files(install, folder).SelectMany(file => Eu5ScriptFile.Read(file.FullName)))
            if (!definitions.TryAdd(pair.Key!, pair.Value))
                throw new Eu5InstallException($"'{pair.Key}' is defined more than once in the game folder '{folder}'.");
        return definitions;
    }

    private static ClausewitzNode? Trigger(ClausewitzNode definition, string key) => definition.Pairs.FirstOrDefault(pair => pair.Key == key).Value;
}

/// <param name="Offensive">Trigger; null when the type never joins by itself.</param>
/// <param name="Callable">There are further rules for a call to arms, which are not evaluated.</param>
public sealed record Eu5JoinRules(ClausewitzNode? Offensive, ClausewitzNode? Defensive, bool Callable);

public enum Eu5CallDirection { Mutual, Giving, Receiving }

/// <summary>
/// Evaluates the part of the trigger language that the join rules use. A condition that the save does not answer, such as an event modifier,
/// is unknown, and so is a result that depends on it.
/// </summary>
/// <param name="Actor">The country already in the war.</param>
/// <param name="Recipient">The country that may join.</param>
/// <param name="Target">The enemy.</param>
/// <param name="Overlords">Overlord and subject type by subject.</param>
public sealed record Eu5JoinCheck(int Actor, int Recipient, int Target, IReadOnlyDictionary<int, (int OverlordId, string Type)> Overlords)
{
    /// <summary>The result of a condition that cannot be evaluated.</summary>
    public bool? Unknown { get; init; }

    public bool? Evaluate(ClausewitzNode trigger) => All(trigger, null);

    private bool? All(ClausewitzNode block, int? country)
    {
        var results = new List<bool?>();
        bool? branch = false;
        foreach (var pair in block.Pairs)
        {
            var chosen = pair.Key is "trigger_if" or "trigger_else_if" or "trigger_else";
            if (pair.Key == "trigger_if")
                branch = false;
            if (!chosen)
            {
                results.Add(One(pair, country));
                continue;
            }

            var limit = pair.Key == "trigger_else" ? true : pair.Value.Pairs.Where(inner => inner.Key == "limit").Select(inner => All(inner.Value, country)).DefaultIfEmpty(null).First();
            var applies = And([Not(branch), limit]);
            // An if-block that does not apply does not count.
            results.Add(Or([Not(applies), All(ClausewitzNode.CreateObject(pair.Value.Pairs.Where(inner => inner.Key != "limit").ToArray()), country)]));
            branch = Or([branch, limit]);
        }

        return And(results);
    }

    private bool? One(ClausewitzPair pair, int? country)
    {
        switch (pair.Key?.ToLowerInvariant())
        {
            case "and" or "custom_tooltip":
                return All(ClausewitzNode.CreateObject(pair.Value.Pairs.Where(inner => inner.Key != "text").ToArray()), country);
            case "or":
                return Or(pair.Value.Pairs.Select(inner => One(inner, country)));
            case "nor":
                return Not(Or(pair.Value.Pairs.Select(inner => One(inner, country))));
            case "not":
                return Not(All(pair.Value, country));
            case "always":
                return pair.Value.Scalar == "yes";
            case "exists" when Scope(pair.Value.Scalar) is not null:
                return true;
            case "is_subject" when country is { } id:
                return Overlords.ContainsKey(id) == (pair.Value.Scalar == "yes");
            case "is_subject_type" when country is { } id:
                return Overlords.TryGetValue(id, out var own) && own.Type == pair.Value.Scalar;
            case "is_subject_of" when country is { } id && Scope(pair.Value.Scalar) is { } overlord:
                return Overlords.TryGetValue(id, out var link) && link.OverlordId == overlord;
            case { } key when Scope(key) is { } scope && pair.Value.Kind == ClausewitzNodeKind.Object:
                return All(pair.Value, scope);
            default:
                return Unknown;
        }
    }

    private int? Scope(string name) => name switch { "scope:actor" => Actor, "scope:recipient" => Recipient, "scope:target" => Target, _ => null };

    private static bool? Not(bool? value) => !value;

    private static bool? And(IEnumerable<bool?> values) => Not(Or(values.Select(Not)));

    private static bool? Or(IEnumerable<bool?> values)
    {
        bool? result = false;
        foreach (var value in values)
        {
            if (value == true)
                return true;
            result = value is null ? null : result;
        }

        return result;
    }
}
