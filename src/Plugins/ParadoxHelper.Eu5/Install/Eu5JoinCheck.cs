using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Install;

/// <summary>Indexed facts of a save that war rules ask about.</summary>
internal sealed class Eu5WarWorld
{
    private readonly Eu5WarRules rules;
    private readonly ILookup<int, Eu5WorldWar> wars;
    private readonly Dictionary<int, Eu5CountryFacts> facts;
    private readonly Dictionary<int, Dictionary<string, bool?>> countryModifiers = [];
    private readonly Dictionary<Eu5WorldOrganization, Dictionary<string, bool?>> organizationModifiers = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<string> knownModifiers;
    private readonly HashSet<(int, int)> allies = [];

    public Eu5WarWorld(Eu5World world, Eu5WarRules rules, int player)
    {
        (this.rules, Player) = (rules, player);
        Overlords = world.Dependencies.ToDictionary(link => link.SubjectId, link => (link.OverlordId, link.Type));
        Organizations = world.Diplomacy.Organizations;
        Memberships = Organizations.SelectMany(organization => organization.MemberIds.Select(member => (member, organization)))
            .ToLookup(pair => pair.member, pair => pair.organization);
        ByType = Organizations.ToLookup(organization => organization.Type);
        wars = world.Diplomacy.Wars.SelectMany(war => war.AttackerIds.Concat(war.DefenderIds).Select(id => (id, war))).ToLookup(pair => pair.id, pair => pair.war);
        facts = world.Diplomacy.Countries.ToDictionary(country => country.CountryId);
        knownModifiers = rules.Modifiers.Values.SelectMany(source => source.Keys).ToHashSet(StringComparer.Ordinal);

        foreach (var country in facts.Values)
        foreach (var source in country.Modifiers.Select(name => "static_modifiers/" + name).Concat(country.Reforms.Select(name => "government_reforms/" + name)))
            Grant(country.CountryId, source);
        foreach (var relation in world.Diplomacy.Relations)
        {
            if (!rules.Relations.TryGetValue(relation.Type, out var type))
                continue;
            Grant(relation.FirstId, type.Mutual ? $"static_modifiers/{relation.Type}" : $"static_modifiers/giving_{relation.Type}");
            Grant(relation.SecondId, type.Mutual ? $"static_modifiers/{relation.Type}" : $"static_modifiers/receiving_{relation.Type}");
            if (type is { Defensive: Eu5CallDirection.Mutual, Offensive: Eu5CallDirection.Mutual })
                allies.UnionWith([(relation.FirstId, relation.SecondId), (relation.SecondId, relation.FirstId)]);
        }

        foreach (var organization in Organizations)
        foreach (var source in organization.Policies.Prepend(organization.Type))
        foreach (var (audience, holders) in new (string, IEnumerable<int>)[]
                 {
                     ("members", organization.MemberIds), ("leader", organization.LeaderId is { } leader ? [leader] : []),
                     ("others", organization.MemberIds.Where(member => member != organization.LeaderId))
                 })
            if (rules.Modifiers.ContainsKey($"{source}/{audience}"))
                foreach (var holder in holders)
                    Grant(holder, $"{source}/{audience}");
        foreach (var (status, holders) in Organizations.SelectMany(organization => organization.Statuses))
        foreach (var holder in holders)
            Grant(holder, $"international_organization_special_statuses/{status}");
        foreach (var organization in Organizations)
        {
            var own = new Dictionary<string, bool?>();
            foreach (var source in organization.Policies.Prepend(organization.Type).Select(name => name + "/self")
                         .Concat(organization.Modifiers.Select(name => "static_modifiers/" + name)))
                Merge(own, source);
            organizationModifiers[organization] = own;
        }
    }

    public int Player { get; }
    public Eu5WarRules Rules => rules;
    public Dictionary<int, (int OverlordId, string Type)> Overlords { get; }
    public IReadOnlyList<Eu5WorldOrganization> Organizations { get; }
    public ILookup<int, Eu5WorldOrganization> Memberships { get; }
    public ILookup<string, Eu5WorldOrganization> ByType { get; }

    public IEnumerable<Eu5WorldWar> WarsOf(int id) => wars[id];

    public bool AtWar(int first, int second) => wars[first].Any(war => war.AttackerIds.Contains(first) != war.AttackerIds.Contains(second)
        && (war.AttackerIds.Contains(second) || war.DefenderIds.Contains(second)));

    public bool Together(int first, int second) => wars[first].Any(war =>
        (war.AttackerIds.Contains(first) && war.AttackerIds.Contains(second)) || (war.DefenderIds.Contains(first) && war.DefenderIds.Contains(second)));

    public bool Allied(int first, int second) => allies.Contains((first, second));

    public bool HasVariable(int id, string name) => facts.TryGetValue(id, out var country) && country.Variables.Contains(name);

    public bool HasTimedModifier(int id, string name) => facts.TryGetValue(id, out var country) && country.Modifiers.Contains(name);

    public bool HasReform(int id, string name) => facts.TryGetValue(id, out var country) && country.Reforms.Contains(name);

    /// <summary>Null when no known source gives the modifier or a source gives it only under a condition.</summary>
    public bool? Modifier(int id, string name) => Modifier(countryModifiers.GetValueOrDefault(id), name);

    public bool? Modifier(Eu5WorldOrganization organization, string name) => Modifier(organizationModifiers[organization], name);

    private bool? Modifier(Dictionary<string, bool?>? held, string name) =>
        held is not null && held.TryGetValue(name, out var value) ? value : knownModifiers.Contains(name) ? false : null;

    private void Grant(int id, string source)
    {
        if (!rules.Modifiers.ContainsKey(source))
            return;
        if (!countryModifiers.TryGetValue(id, out var held))
            countryModifiers[id] = held = [];
        Merge(held, source);
    }

    private void Merge(Dictionary<string, bool?> held, string source)
    {
        foreach (var (name, value) in rules.Modifiers.GetValueOrDefault(source) ?? new Dictionary<string, bool?>())
            held[name] = held.GetValueOrDefault(name) == true ? true : value;
    }
}

/// <summary>
/// Evaluates the part of the trigger language that the war rules use. A condition that the save does not answer, such as the state of a situation,
/// is unknown, and so is a result that depends on it.
/// </summary>
internal sealed class Eu5JoinCheck(Eu5WarWorld world, Eu5Scope root, IReadOnlyDictionary<string, Eu5Scope> scopes)
{
    private const int MaxDepth = 8;
    private int depth;

    /// <summary>The result of a condition that cannot be evaluated.</summary>
    public bool? Unknown { get; init; }

    public static Eu5JoinCheck Join(Eu5WarWorld world, int actor, int recipient, int target, Eu5WorldOrganization? organization = null, bool? unknown = null) =>
        new(world, new(0, organization), new Dictionary<string, Eu5Scope> { ["actor"] = new(actor), ["recipient"] = new(recipient), ["target"] = new(target) }) { Unknown = unknown };

    public static Eu5JoinCheck Declaration(Eu5WarWorld world, int attacker, int? defender, Eu5WorldOrganization? organization)
    {
        var scopes = new Dictionary<string, Eu5Scope> { ["attacker"] = new(attacker), ["defender"] = new(defender ?? 0) };
        if (organization is not null)
            scopes["recipient"] = new(0, organization);
        return new(world, new(0, organization), scopes);
    }

    /// <summary>Whether <paramref name="holder"/> can use a casus belli against <paramref name="target"/>.</summary>
    public static Eu5JoinCheck CasusBelli(Eu5WarWorld world, int holder, int target) =>
        new(world, new(holder), new Dictionary<string, Eu5Scope> { ["target"] = new(target) });

    public bool? Evaluate(ClausewitzNode trigger) => All(trigger.Pairs, root);

    private bool? All(IReadOnlyList<ClausewitzPair> pairs, Eu5Scope scope)
    {
        var results = new List<bool?>();
        bool? branch = false;
        foreach (var pair in pairs)
        {
            if (pair.Key is not ("trigger_if" or "trigger_else_if" or "trigger_else"))
            {
                results.Add(One(pair, scope));
                continue;
            }

            if (pair.Key == "trigger_if")
                branch = false;
            var limit = pair.Key == "trigger_else" ? true : pair.Value.Pairs.Where(inner => inner.Key == "limit").Select(inner => All(inner.Value.Pairs, scope)).DefaultIfEmpty(null).First();
            var applies = And([!branch, limit]);
            // An if-block that does not apply does not count.
            if (applies != false)
                results.Add(Or([!applies, All(pair.Value.Pairs.Where(inner => inner.Key != "limit").ToArray(), scope)]));
            branch = Or([branch, limit]);
        }

        return And(results);
    }

    private bool? One(ClausewitzPair pair, Eu5Scope scope)
    {
        if (pair.Key is not { } key)
            return Unknown;
        var value = pair.Value.Kind == ClausewitzNodeKind.Scalar ? pair.Value.Scalar : null;
        var inner = pair.Value.Pairs;
        switch (key.ToLowerInvariant())
        {
            case "and" or "hidden_trigger":
                return All(inner, scope);
            case "custom_tooltip":
                return value is null ? All(inner.Where(child => child.Key != "text").ToArray(), scope) : Unknown;
            case "or":
                return Or(inner.Select(child => One(child, scope)));
            case "nor":
                return !Or(inner.Select(child => One(child, scope)));
            case "not" or "nand":
                return !All(inner, scope);
            case "always":
                return value == "yes";
            case "save_temporary_scope_as":
                return true;
            case "exists" when value is not null:
                return Resolve(value, scope) is { } found ? found.Exists : Unknown;
        }

        var result = value is null ? Block(key, inner, scope) : Leaf(key, value, scope);
        return pair.Operator switch
        {
            ClausewitzTokenKind.Equals or ClausewitzTokenKind.QuestionEquals => result ?? Unknown,
            ClausewitzTokenKind.NotEqual => !result ?? Unknown,
            _ => Unknown
        };
    }

    private bool? Leaf(string key, string value, Eu5Scope scope)
    {
        if (world.Rules.ScriptedTriggers.TryGetValue(key, out var body))
        {
            if (depth == MaxDepth)
                return null;
            depth++;
            var result = All(body.Pairs, scope);
            depth--;
            return value == "no" ? !result : result;
        }

        if (key.StartsWith("modifier:", StringComparison.Ordinal))
        {
            var name = key["modifier:".Length..];
            var held = scope.Organization is { } holder ? world.Modifier(holder, name) : scope.IsCountry ? world.Modifier(scope.Country, name) : null;
            return held == (value == "yes") ? true : held is null ? null : false;
        }

        if (scope.Organization is { } organization)
            switch (key)
            {
                case "has_variable":
                    return organization.Variables.Contains(value);
                case "international_organization_has_policy":
                    return organization.Policies.Contains(Name(value));
                case "international_organization_type":
                    return organization.Type == Name(value);
            }
        else if (scope.IsCountry)
        {
            var id = scope.Country;
            var link = world.Overlords.TryGetValue(id, out var own) ? own : ((int OverlordId, string Type)?)null;
            switch (key)
            {
                case "is_subject":
                    return link is not null == (value == "yes");
                case "is_subject_type":
                    return link?.Type == value;
                case "is_subject_of":
                    return With(value, scope, other => link?.OverlordId == other.Country);
                case "at_war":
                    return world.WarsOf(id).Any() == (value == "yes");
                case "is_at_war_with":
                    return With(value, scope, other => world.AtWar(id, other.Country));
                case "is_ai":
                    return id != world.Player == (value == "yes");
                case "has_variable":
                    return world.HasVariable(id, value);
                case "has_reform":
                    return world.HasReform(id, Name(value));
                case "has_country_modifier":
                    return world.HasTimedModifier(id, value);
                case "is_member_of_international_organization":
                    return With(value, scope, other => other.Organization?.MemberIds.Contains(id) == true);
                case "is_leader_of_international_organization":
                    return With(value, scope, other => other.Organization?.LeaderId == id);
            }
        }

        return Resolve(key, scope) is { } left ? With(value, scope, right => left.Exists && left == right) : null;
    }

    private bool? Block(string key, IReadOnlyList<ClausewitzPair> inner, Eu5Scope scope)
    {
        string? Argument(string name) => inner.FirstOrDefault(pair => pair.Key == name).Value is { Kind: ClausewitzNodeKind.Scalar } node ? node.Scalar : null;
        bool HasStatus(Eu5WorldOrganization? organization, int id, string type) =>
            organization?.Statuses.TryGetValue(Name(type), out var holders) == true && holders.Contains(id);

        switch (key)
        {
            case "any_international_organization_member" when scope.Organization is { } organization:
                return Or(organization.MemberIds.Select(member => All(inner, new(member))));
            case "any_international_organizations_member_of" when scope.IsCountry:
                return Or(world.Memberships[scope.Country].Select(organization => All(inner, new(0, organization))));
            case "country_has_special_status" when scope.Organization is { } organization && Argument("type") is { } type && Argument("country") is { } country:
                return With(country, scope, holder => HasStatus(organization, holder.Country, type));
            case "has_special_status_in_international_organization" when scope.IsCountry && Argument("type") is { } type && Argument("international_organization") is { } organization:
                return With(organization, scope, other => HasStatus(other.Organization, scope.Country, type));
            case "is_allied_with" when scope.IsCountry && inner.Count == 1 && Argument("target") is { } target:
                return With(target, scope, other => world.Allied(scope.Country, other.Country));
        }

        if (Resolve(key, scope) is not { } next)
            return null;
        return next.Exists ? All(inner, next) : false;
    }

    private bool? With(string path, Eu5Scope scope, Func<Eu5Scope, bool> test) =>
        Resolve(path, scope) is { } other ? other.Exists && test(other) : null;

    /// <summary>Null when the path is not understood; a scope that does not exist when it names nothing in this save.</summary>
    private Eu5Scope? Resolve(string path, Eu5Scope scope)
    {
        var parts = path.Split('.');
        Eu5Scope current;
        switch (parts[0])
        {
            case "root":
                current = root;
                break;
            case "this":
                current = scope;
                break;
            case "overlord" or "leader_country" or "international_organization_target":
                current = scope;
                parts = ["this", .. parts];
                break;
            case var name when name.StartsWith("scope:", StringComparison.Ordinal):
                // Other scopes, such as the casus belli, stay open.
                if (!scopes.TryGetValue(name["scope:".Length..], out current))
                    return null;
                break;
            case var name when name.StartsWith("international_organization:", StringComparison.Ordinal):
                var named = world.ByType[Name(name)].ToArray();
                if (named.Length > 1)
                    return null;
                current = new(0, named.FirstOrDefault());
                break;
            default:
                return null;
        }

        foreach (var part in parts.Skip(1))
            switch (part)
            {
                case "overlord":
                    current = world.Overlords.TryGetValue(current.Country, out var link) ? new(link.OverlordId) : default;
                    break;
                case "leader_country":
                    current = new(current.Organization?.LeaderId ?? 0);
                    break;
                case "international_organization_target":
                    current = new(current.Organization?.TargetId ?? 0);
                    break;
                default:
                    return null;
            }

        return current;
    }

    private static string Name(string value) => value[(value.IndexOf(':') + 1)..];

    private static bool? And(IEnumerable<bool?> values) => !Or(values.Select(value => !value));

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

/// <summary>A country or an organization; neither when the scope does not exist.</summary>
internal readonly record struct Eu5Scope(int Country, Eu5WorldOrganization? Organization = null)
{
    public bool IsCountry => Country != 0;
    public bool Exists => Country != 0 || Organization is not null;
}
