using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Install;

/// <summary>Who joins a war and who may declare one, from the rules of the installed game.</summary>
/// <param name="Subjects">By subject type.</param>
/// <param name="Organizations">By type of international organization.</param>
/// <param name="Policies">By policy of an organization law. A rule here replaces the same rule of the organization.</param>
/// <param name="Relations">By type of scripted relation.</param>
/// <param name="ScriptedTriggers">Named conditions that the rules use.</param>
/// <param name="Modifiers">Yes/no modifiers that the rules ask about, by source such as <c>static_modifiers/name</c>.</param>
/// <param name="CasusBelli">By organization type: the trigger that must hold to declare war with the casus belli of that organization.</param>
public sealed record Eu5WarRules(
    IReadOnlyDictionary<string, Eu5WarType> Subjects,
    IReadOnlyDictionary<string, Eu5WarType> Organizations,
    IReadOnlyDictionary<string, Eu5WarType> Policies,
    IReadOnlyDictionary<string, Eu5RelationRules> Relations,
    IReadOnlyDictionary<string, ClausewitzNode> ScriptedTriggers,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, bool?>> Modifiers,
    IReadOnlyDictionary<string, ClausewitzNode> CasusBelli,
    int MinimumTruceYears,
    int MaximumTruceYears)
{
    /// <summary>Engine modifier of a subject that stays out of the wars that its overlord starts.</summary>
    public const string ExemptSubject = "subject_not_obligated_to_join_war";

    /// <summary>Engine modifier of a country that cannot declare war.</summary>
    public const string CannotDeclareWar = "blocked_from_declaring_war";

    private const string ModifierPrefix = "modifier:";
    private const string Statuses = "international_organization_special_statuses";
    private static readonly string[] Folders = ["subject_types", "international_organizations", "laws", "scripted_relations", "scripted_triggers", "government_reforms", "casus_belli", Statuses];
    private static readonly string[] TriggerKeys =
    [
        .. from side in new[] { "offensive", "defensive" } from kind in new[] { "always", "auto_call", "can_call" } select $"join_{side}_wars_{kind}",
        "can_declare_war", "allow_declaring_wars"
    ];
    private static readonly string[] FlagKeys =
    [
        "only_leader_country_joins_offensive_wars", "only_leader_country_joins_defensive_wars",
        "joins_offensive_wars_as_co_belligerent", "joins_defensive_wars_as_co_belligerent", "take_over_wars_when_called"
    ];

    /// <summary>Modifier blocks of organizations and their policies, with those they apply to.</summary>
    private static readonly (string Block, string Audience)[] OrganizationModifiers =
    [
        ("modifier", "members"), ("country_modifier", "members"), ("leader_modifier", "leader"),
        ("non_leader_modifier", "others"), ("international_organization_modifier", "self")
    ];

    internal static IEnumerable<FileInfo> Files(Eu5Install install) => Folders.SelectMany(folder => Files(install, folder)).Concat(StaticModifiers(install));

    /// <exception cref="Eu5InstallException">A game file is missing or has an unexpected structure.</exception>
    public static Eu5WarRules Read(Eu5Install install)
    {
        var subjects = Definitions(install, "subject_types");
        var organizations = Definitions(install, "international_organizations");
        var policies = new Dictionary<string, ClausewitzNode>(StringComparer.Ordinal);
        foreach (var law in Definitions(install, "laws").Values.Where(law => Scalar(law, "type") == "international_organization"))
        foreach (var policy in law.Pairs.Where(pair => pair.Key is not null && pair.Value.Kind == ClausewitzNodeKind.Object))
            policies[policy.Key!] = policy.Value;
        var relations = Definitions(install, "scripted_relations");
        var allTriggers = Definitions(install, "scripted_triggers");
        var reasons = Definitions(install, "casus_belli");
        var casusBelli = new Dictionary<string, ClausewitzNode>(StringComparer.Ordinal);
        foreach (var (name, organization) in organizations)
        {
            if (Scalar(organization, "declare_war_on_target_casus_belli") is not { } reason)
                continue;
            if (!reasons.TryGetValue(reason, out var definition))
                throw new Eu5InstallException($"The casus belli '{reason}' of '{name}' is not defined.");
            if (Find(definition, "declare_enabled") is { } enabled)
                casusBelli[name] = enabled;
        }

        var triggers = new Dictionary<string, ClausewitzNode>(StringComparer.Ordinal);
        var wanted = new HashSet<string>(StringComparer.Ordinal) { ExemptSubject, CannotDeclareWar };
        var pending = new Stack<ClausewitzNode>(subjects.Values.Concat(organizations.Values).Concat(policies.Values)
            .SelectMany(definition => definition.Pairs).Where(pair => TriggerKeys.Contains(pair.Key)).Select(pair => pair.Value).Concat(casusBelli.Values));
        while (pending.TryPop(out var node))
        foreach (var pair in node.Pairs)
        {
            pending.Push(pair.Value);
            if (pair.Key?.StartsWith(ModifierPrefix, StringComparison.Ordinal) == true)
                wanted.Add(pair.Key[ModifierPrefix.Length..]);
            else if (pair.Key is not null && allTriggers.TryGetValue(pair.Key, out var body) && triggers.TryAdd(pair.Key, body))
                pending.Push(body);
        }

        var modifiers = new Dictionary<string, IReadOnlyDictionary<string, bool?>>(StringComparer.Ordinal);
        foreach (var pair in StaticModifiers(install).SelectMany(file => Eu5ScriptFile.Read(file.FullName)))
            AddModifiers($"static_modifiers/{pair.Key}", [pair.Value]);
        foreach (var (name, reform) in Definitions(install, "government_reforms"))
            AddModifiers($"government_reforms/{name}", reform.Pairs.Where(pair => pair.Key == "country_modifier").Select(pair => pair.Value));
        foreach (var (name, status) in Definitions(install, Statuses))
            AddModifiers($"{Statuses}/{name}", status.Pairs.Where(pair => pair.Key == "modifier").Select(pair => pair.Value));
        foreach (var (name, definition) in organizations.Concat(policies))
        foreach (var audience in OrganizationModifiers.GroupBy(block => block.Audience))
            AddModifiers($"{name}/{audience.Key}", definition.Pairs.Where(pair => audience.Any(block => block.Block == pair.Key)).Select(pair => pair.Value));

        var defines = Eu5ScriptFile.Read(install.DefinesPath).SelectMany(section => section.Value.Pairs).ToLookup(pair => pair.Key);
        int Years(string key) => defines[key].ToArray() is [{ Value.Kind: ClausewitzNodeKind.Scalar } pair] && int.TryParse(pair.Value.Scalar, out var years)
            ? years : throw new Eu5InstallException($"'{key}' is not a single whole number in '{install.DefinesPath}'.");
        var minimum = Years("TRUCE_YEARS");
        return new(Types(subjects), Types(organizations), Types(policies),
            relations.ToDictionary(pair => pair.Key, pair => new Eu5RelationRules(Call(pair, "called_in_defensively"), Call(pair, "called_in_offensively"),
                Scalar(pair.Value, "disallow_war") == "yes", Scalar(pair.Value, "relation_type") == "mutual"), StringComparer.Ordinal),
            triggers, modifiers, casusBelli, minimum, minimum + Years("SCALED_TRUCE_YEARS"));

        void AddModifiers(string source, IEnumerable<ClausewitzNode> blocks)
        {
            var found = new Dictionary<string, bool?>(StringComparer.Ordinal);
            foreach (var block in blocks)
            {
                var conditional = block.Pairs.Any(pair => pair.Key is "potential_trigger" or "scale");
                foreach (var pair in block.Pairs.Where(pair => pair.Key is not null && wanted.Contains(pair.Key) && pair.Value is { Kind: ClausewitzNodeKind.Scalar, Scalar: "yes" }))
                    found[pair.Key!] = conditional && found.GetValueOrDefault(pair.Key!) != true ? null : true;
            }

            if (found.Count > 0)
                modifiers[source] = found;
        }
    }

    private static Dictionary<string, Eu5WarType> Types(Dictionary<string, ClausewitzNode> definitions) => definitions.ToDictionary(pair => pair.Key,
        pair => new Eu5WarType(
            TriggerKeys.Select(key => (key, Trigger: Find(pair.Value, key))).Where(rule => rule.Trigger is not null).ToDictionary(rule => rule.key, rule => rule.Trigger!),
            FlagKeys.Where(key => Scalar(pair.Value, key) == "yes").ToHashSet()), StringComparer.Ordinal);

    private static Eu5CallDirection? Call(KeyValuePair<string, ClausewitzNode> relation, string key) => Scalar(relation.Value, key) switch
    {
        null or "none" => null,
        var value => Enum.TryParse<Eu5CallDirection>(value, true, out var direction)
            ? direction : throw new Eu5InstallException($"Unknown {key} '{value}' in the relation '{relation.Key}'.")
    };

    private static IEnumerable<FileInfo> Files(Eu5Install install, string folder) => install.ScriptFiles(Path.Combine("in_game", "common", folder));

    private static IEnumerable<FileInfo> StaticModifiers(Eu5Install install) => install.ScriptFiles(Path.Combine("main_menu", "common", "static_modifiers"));

    private static Dictionary<string, ClausewitzNode> Definitions(Eu5Install install, string folder)
    {
        var definitions = new Dictionary<string, ClausewitzNode>(StringComparer.Ordinal);
        foreach (var pair in Files(install, folder).SelectMany(file => Eu5ScriptFile.Read(file.FullName)))
            if (!definitions.TryAdd(pair.Key!, pair.Value))
                throw new Eu5InstallException($"'{pair.Key}' is defined more than once in the game folder '{folder}'.");
        return definitions;
    }

    private static ClausewitzNode? Find(ClausewitzNode definition, string key) => definition.Pairs.FirstOrDefault(pair => pair.Key == key).Value;

    private static string? Scalar(ClausewitzNode definition, string key) => Find(definition, key) is { Kind: ClausewitzNodeKind.Scalar } value ? value.Scalar : null;
}

/// <summary>War rules of a subject type, an organization type or a policy, by their keys in the game files.</summary>
public sealed record Eu5WarType(IReadOnlyDictionary<string, ClausewitzNode> Triggers, IReadOnlySet<string> Flags)
{
    /// <summary>Rules of an organization with its active policies, the oldest first.</summary>
    public Eu5WarType With(IEnumerable<Eu5WarType> policies)
    {
        var triggers = new Dictionary<string, ClausewitzNode>(Triggers);
        foreach (var (key, trigger) in policies.SelectMany(policy => policy.Triggers))
            triggers[key] = trigger;
        return this with { Triggers = triggers };
    }

    public Eu5JoinRules Joins(bool defensive)
    {
        var side = defensive ? "defensive" : "offensive";
        return new(Triggers.GetValueOrDefault($"join_{side}_wars_always"),
            new[] { "auto_call", "can_call" }.Select(kind => Triggers.GetValueOrDefault($"join_{side}_wars_{kind}")).OfType<ClausewitzNode>().ToArray(),
            Flags.Contains($"only_leader_country_joins_{side}_wars"),
            Flags.Contains($"joins_{side}_wars_as_co_belligerent") || Flags.Contains("take_over_wars_when_called"));
    }
}

/// <param name="Always">Trigger; null when the type never joins by itself.</param>
/// <param name="Calls">Triggers for a call to arms, which may be refused.</param>
/// <param name="LeaderOnly">Only the leader of the organization joins.</param>
/// <param name="CoBelligerent">Whoever joins brings its own allies.</param>
public sealed record Eu5JoinRules(ClausewitzNode? Always, IReadOnlyList<ClausewitzNode> Calls, bool LeaderOnly, bool CoBelligerent)
{
    public bool Any => Always is not null || Calls.Count > 0;
}

/// <param name="DisallowsWar">The two countries cannot declare war on each other.</param>
public sealed record Eu5RelationRules(Eu5CallDirection? Defensive, Eu5CallDirection? Offensive, bool DisallowsWar, bool Mutual);

public enum Eu5CallDirection { Mutual, Giving, Receiving }
