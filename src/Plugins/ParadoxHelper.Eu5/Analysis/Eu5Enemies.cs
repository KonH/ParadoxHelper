using System.Globalization;
using System.Text.Json.Serialization;
using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Neighbors of the player ordered by how weak they are in a war that the player starts.</summary>
/// <param name="You">Who joins an attack on an outsider without treaties of its own. A target has its own <see cref="Eu5EnemyTarget.YourSide"/> when that differs.</param>
/// <param name="YourAllies">May join, but may also refuse or depend on an unknown condition, so they are not in <paramref name="You"/>. Each entry includes the subjects that follow it.</param>
/// <param name="CoalitionAgainstYou">Members of coalitions and other organizations against the player. An attack on one of them is a war with all.</param>
/// <param name="Targets">Weakest first: by the troops that may defend the target, compared with the player's side. Targets whose defenders have unknown levies come last.</param>
/// <param name="Blocked">Neighbors that cannot be attacked now or only by breaking a treaty.</param>
public sealed record Eu5EnemyReport(
    Eu5WarSide You,
    IReadOnlyList<Eu5WarParty> YourAllies,
    IReadOnlyList<Eu5CountryName> CoalitionAgainstYou,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<Eu5EnemyTarget> Targets,
    int TargetsOmitted,
    IReadOnlyList<Eu5BlockedNeighbor> Blocked);

/// <param name="Name">English name, or the key of the game when it has no plain text for it.</param>
public sealed record Eu5CountryName(string Tag, string? Name);

/// <summary>Troops of the countries on one side.</summary>
/// <param name="Regulars">Regulars and mercenaries, current strength.</param>
/// <param name="RaisedLevies">In the field or being raised.</param>
/// <param name="AvailableLevies">Estimate of the levies that can be raised now.</param>
/// <param name="MaximumLevies">Estimate of the levies that can be raised with every province recovered; not part of <paramref name="Total"/>.</param>
/// <param name="Total">Regulars, raised levies and available levies.</param>
/// <param name="LeviesUnknown">Parties without a levy estimate, so the sums are too low; null when every party has one.</param>
public sealed record Eu5WarSide(double Regulars, double RaisedLevies, double AvailableLevies, double MaximumLevies, double Total, IReadOnlyList<Eu5WarParty> Parties,
    IReadOnlyList<string>? LeviesUnknown = null);

/// <param name="Role">Why the country is on this side: <c>self</c>, <c>subject</c>, <c>overlord</c>, or the type of a treaty or international organization.</param>
/// <param name="Certain">The rules of the game make it join. False: it depends on a condition or decision that the save does not show.</param>
/// <param name="AvailableLevies">Null, like <paramref name="MaximumLevies"/>, when the levies cannot be estimated.</param>
/// <param name="YourAlly">Also an ally of the player.</param>
/// <param name="UnknownCondition">Listed among the player's allies although it joins by rule: the rule has a condition that the save does not answer.</param>
public sealed record Eu5WarParty(string Tag, string? Name, string Role, bool Certain, double Regulars, double RaisedLevies, double? AvailableLevies, double? MaximumLevies, bool YourAlly = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool UnknownCondition = false);

/// <param name="Manpower">Null when the save has no such data.</param>
/// <param name="Expected">The target and the countries that join it without being asked.</param>
/// <param name="WorstCase">The same plus everyone who can be called.</param>
/// <param name="StrengthRatio">Your troops divided by <paramref name="Expected"/>; null when it has none or some of its levies are unknown.</param>
/// <param name="WorstCaseRatio">Your troops divided by <paramref name="WorstCase"/>; null when it has none or some of its levies are unknown.</param>
/// <param name="Unresolved">International organizations that may also defend the target by rules that are not evaluated.</param>
/// <param name="PossiblyBlocked">International organizations that may forbid this war: by an unknown condition, or by a rule of an organization of the target's overlord.</param>
/// <param name="SameWar">Other neighbors that fight on this side anyway, such as subjects of one overlord, so an attack on them is the same war.</param>
/// <param name="AtWarWith">Countries that already fight the target.</param>
/// <param name="CasusBelli">Stored casus belli of the player. The game can offer others that the save does not list.</param>
/// <param name="YourSide">The player's side against this target, which the ratios use; null when it is the same as in the report.</param>
/// <param name="YourAllies">Helpers that may join against this target and are neither in <see cref="Eu5EnemyReport.YourAllies"/> nor in <paramref name="WorstCase"/>; null when there are none.</param>
public sealed record Eu5EnemyTarget(
    string Tag,
    string? Name,
    int Locations,
    Eu5Contact Contact,
    double? Manpower,
    Eu5WarSide Expected,
    Eu5WarSide WorstCase,
    double? StrengthRatio,
    double? WorstCaseRatio,
    IReadOnlyList<string> Unresolved,
    IReadOnlyList<string> PossiblyBlocked,
    IReadOnlyList<Eu5CountryName> AtWarWith,
    IReadOnlyList<Eu5StoredCasusBelli> CasusBelli,
    bool Rival,
    string? OverlordTag,
    Eu5Truce? PossibleTruce,
    IReadOnlyList<Eu5SameWar> SameWar,
    Eu5WarSide? YourSide = null,
    IReadOnlyList<Eu5WarParty>? YourAllies = null);

/// <summary>Another neighbor through which the same war can start, with what differs from the main target.</summary>
public sealed record Eu5SameWar(string Tag, string? Name, Eu5Contact Contact, IReadOnlyList<Eu5StoredCasusBelli> CasusBelli,
    IReadOnlyList<string> Unresolved, IReadOnlyList<string> PossiblyBlocked, Eu5Truce? PossibleTruce);

/// <param name="LandBorders">Pairs of touching locations.</param>
/// <param name="Straits">Pairs of locations across a strait.</param>
/// <param name="ThroughSubjects">No own location of the player touches the target, only those of subjects.</param>
public sealed record Eu5Contact(int LandBorders, int Straits, bool ThroughSubjects);

public sealed record Eu5StoredCasusBelli(string Type, string? Expires);

/// <summary>Estimated from the last war: the save has no end date of a truce.</summary>
/// <param name="WithTag">The overlord whose truce protects the target; null for the target's own truce.</param>
public sealed record Eu5Truce(string LastWarEnded, string EndsNotBefore, string EndsNotAfter, string? WithTag = null);

/// <param name="Reason"><c>atWar</c>, <c>fightingTogether</c>, <c>revolter</c>, <c>overlord</c>, <c>sameOverlord</c>, <c>overlordAtWar</c>, <c>truce</c>,
/// or the type of a treaty or international organization that forbids the war.</param>
public sealed record Eu5BlockedNeighbor(string Tag, string? Name, string Reason, Eu5Truce? Truce);

public static class Eu5Enemies
{
    private const int MaxTargets = 12;

    /// <summary>Stands for an enemy that has no treaties and belongs to no organization.</summary>
    private const int Outsider = -1;

    /// <exception cref="Eu5InstallException">The installed game is missing or does not match the save.</exception>
    public static Eu5EnemyReport Compute(Eu5SaveWorld loaded, Eu5GameFiles files)
    {
        var world = loaded.World;
        var install = files.Locate();
        files.GetMap(install).RequireSameMap(world);
        var sameBuild = world.GameCodeHash is { } hash && files.IsBuild(install, hash);
        try
        {
            Eu5Levies.Require(world, files);
        }
        catch (Eu5InstallException exception)
        {
            throw new Eu5InstallException($"Levies cannot be estimated: {exception.Message}", exception);
        }
        return new Calculation(loaded.Save.Snapshot, world, files.GetWarRules(install), files.GetCountryNames(install)).Report(files.GetBorders(install), sameBuild);
    }

    private readonly record struct Troops(double Regulars, double Raised, double? Available, double? Maximum, string? Unavailable);

    private enum Join { No, Always, Probably, Called, Maybe, MaybeCalled }

    private sealed class Calculation
    {
        private readonly Eu5Snapshot snapshot;
        private readonly Eu5World world;
        private readonly Eu5WarRules rules;
        private readonly Eu5WarWorld facts;
        private readonly IReadOnlyDictionary<string, string> names;
        private readonly int player;
        private readonly Eu5Date today;
        private readonly Dictionary<int, Eu5WorldCountry> countries;
        private readonly ILookup<int, int> subjects;
        private readonly Dictionary<int, int> locationCounts;
        private readonly Dictionary<int, Troops> troops;
        private readonly Dictionary<Eu5WorldOrganization, Eu5WarType> organizationRules = new(ReferenceEqualityComparer.Instance);
        private readonly ILookup<int, (int Helper, string Type, bool Defensive)> calls;
        private readonly Dictionary<int, string> lastWars;
        private readonly SortedSet<string> unknownTypes = new(StringComparer.Ordinal);
        private readonly SortedSet<string> landless = new(StringComparer.Ordinal);
        private readonly SortedDictionary<string, SortedSet<string>> unknownLevies = new(StringComparer.Ordinal);

        public Calculation(Eu5Snapshot snapshot, Eu5World world, Eu5WarRules rules, IReadOnlyDictionary<string, string> names)
        {
            (this.snapshot, this.world, this.rules, this.names) = (snapshot, world, rules, names);
            player = snapshot.Player.CountryId;
            today = Eu5Date.Parse(snapshot.Metadata.Date);
            facts = new(world, rules, player);
            countries = world.Countries.ToDictionary(country => country.Id);
            subjects = world.Dependencies.ToLookup(link => link.OverlordId, link => link.SubjectId);
            locationCounts = world.Locations.Where(location => location.OwnerId is not null).CountBy(location => location.OwnerId!.Value).ToDictionary();
            lastWars = world.Diplomacy.PlayerLastWars.ToDictionary(war => war.CountryId, war => war.Date);
            troops = snapshot.OtherCountries.ToDictionary(country => country.CountryId, country => Count(country.Army, country.Levies));
            troops[player] = Count(snapshot.Player.Military.Army, snapshot.Player.Military.Levies);

            foreach (var organization in facts.Organizations)
                if (Known(rules.Organizations, organization.Type) is { } type)
                    organizationRules[organization] = type.With(organization.Policies.Select(policy => Known(rules.Policies, policy)).OfType<Eu5WarType>());

            var found = new List<(int Caller, (int, string, bool) Call)>();
            foreach (var relation in world.Diplomacy.Relations)
            {
                if (Known(rules.Relations, relation.Type) is not { } type)
                    continue;
                foreach (var (direction, defensive) in new[] { (type.Defensive, true), (type.Offensive, false) })
                {
                    if (direction is Eu5CallDirection.Mutual or Eu5CallDirection.Giving)
                        found.Add((relation.SecondId, (relation.FirstId, relation.Type, defensive)));
                    if (direction is Eu5CallDirection.Mutual or Eu5CallDirection.Receiving)
                        found.Add((relation.FirstId, (relation.SecondId, relation.Type, defensive)));
                }
            }

            calls = found.ToLookup(call => call.Caller, call => call.Call);
        }

        public Eu5EnemyReport Report(Eu5MapBorders borders, bool sameBuild)
        {
            var attackers = Attackers(Outsider);
            var you = attackers.Expected;
            var targets = new List<Eu5EnemyTarget>();
            var blocked = new List<Eu5BlockedNeighbor>();
            foreach (var (id, contact) in Neighbors(borders, attackers.ExpectedMembers))
            {
                var truce = Truce(id);
                var possiblyBlocked = new SortedSet<string>(StringComparer.Ordinal);
                if (Obstacle(id, truce, possiblyBlocked) is { } reason)
                    blocked.Add(new(countries[id].Tag, Name(id), reason, reason == "truce" ? truce : null));
                else
                    targets.Add(Target(id, contact, truce, possiblyBlocked, attackers));
            }

            var ranked = targets.GroupBy(target => $"{Tags(target.WorstCase.Parties)}|{Tags(target.Expected.Parties)}|{Tags((target.YourSide ?? you).Parties)}|{Tags(target.YourAllies ?? [])}")
                .Select(war => (Main: war.OrderBy(target => target.OverlordTag is not null).ThenByDescending(target => target.Locations).First(), War: war))
                .Select(group => group.Main with
                {
                    SameWar = group.War.Where(target => target != group.Main)
                        .Select(target => new Eu5SameWar(target.Tag, target.Name, target.Contact, target.CasusBelli, target.Unresolved, target.PossiblyBlocked, target.PossibleTruce)).ToArray()
                })
                .OrderBy(target => target.WorstCase.LeviesUnknown is not null).ThenBy(target => Share(target.WorstCase, target.YourSide ?? you)).ThenBy(target => Share(target.Expected, target.YourSide ?? you))
                .ThenBy(target => target.Tag, StringComparer.Ordinal).ToArray();
            var shown = ranked.Take(MaxTargets).ToList();
            // An incomplete target must not disappear behind the limit.
            shown.AddRange(ranked.Skip(MaxTargets).Where(target => target.WorstCase.LeviesUnknown is not null));
            return new(you, attackers.Helpers,
                facts.Organizations.Where(organization => organization.TargetId == player).SelectMany(organization => organization.MemberIds).Distinct().Select(Named).ToArray(),
                Warnings(sameBuild), shown, ranked.Length - shown.Count,
                blocked.OrderBy(neighbor => neighbor.Reason, StringComparer.Ordinal).ToArray());

            static string Tags(IEnumerable<Eu5WarParty> parties) => string.Join(' ', parties.Select(party => party.Tag).Order(StringComparer.Ordinal));
            static double Share(Eu5WarSide theirs, Eu5WarSide yours) => theirs.Total / Math.Max(1, yours.Total);
        }

        private Side Attackers(int enemy) => new(this, player, enemy, defensive: false, enemy == Outsider ? [] : [enemy, .. AllSubjects(enemy)]);

        private Eu5EnemyTarget Target(int id, Eu5Contact contact, Eu5Truce? truce, IEnumerable<string> possiblyBlocked, Side usual)
        {
            var attackers = Attackers(id);
            var yours = attackers.Expected;
            var defenders = new Side(this, id, player, defensive: true, [.. attackers.ExpectedMembers, .. AllSubjects(player)]);
            var (expected, worst) = (defenders.Expected, defenders.WorstCase);
            var helpers = attackers.Helpers.Where(helper => usual.Helpers.Concat(worst.Parties).All(other => other.Tag != helper.Tag)).ToArray();
            return new(countries[id].Tag, Name(id), locationCounts.GetValueOrDefault(id), contact,
                countries[id].Manpower is { } manpower ? Math.Round(manpower) : null,
                expected, worst, Ratio(yours.Total, expected), Ratio(yours.Total, worst), defenders.Unresolved, possiblyBlocked.ToArray(),
                facts.WarsOf(id).SelectMany(war => war.AttackerIds.Contains(id) ? war.DefenderIds : war.AttackerIds).Distinct().Select(Named).ToArray(),
                world.Diplomacy.CasusBelli.Where(reason => reason.HolderId == player && reason.TargetId == id).Select(reason => new Eu5StoredCasusBelli(reason.Type, reason.Expires)).ToArray(),
                snapshot.Diplomacy.Rivals.Any(rival => rival.CountryId == id),
                facts.Overlords.TryGetValue(id, out var link) ? countries[link.OverlordId].Tag : null, truce, [],
                yours.Parties.SequenceEqual(usual.Expected.Parties) ? null : yours, helpers.Length > 0 ? helpers : null);
        }

        private Dictionary<int, Eu5Contact> Neighbors(Eu5MapBorders borders, IReadOnlySet<int> yourSide)
        {
            var yours = AllSubjects(player).Prepend(player).ToHashSet();
            var owners = world.Locations.Where(location => location.OwnerId is not null).ToDictionary(location => location.Id, location => location.OwnerId!.Value);
            var contacts = new Dictionary<int, Eu5Contact>();
            Count(borders.Land, (contact, own) => contact with { LandBorders = contact.LandBorders + 1, ThroughSubjects = contact.ThroughSubjects && !own });
            Count(borders.Straits, (contact, own) => contact with { Straits = contact.Straits + 1, ThroughSubjects = contact.ThroughSubjects && !own });
            return contacts;

            void Count(IEnumerable<(int First, int Second)> pairs, Func<Eu5Contact, bool, Eu5Contact> add)
            {
                foreach (var (first, second) in pairs)
                {
                    if (!owners.TryGetValue(first, out var a) || !owners.TryGetValue(second, out var b) || yours.Contains(a) == yours.Contains(b))
                        continue;
                    var (own, other) = yours.Contains(a) ? (a, b) : (b, a);
                    if (yourSide.Contains(own))
                        contacts[other] = add(contacts.GetValueOrDefault(other) ?? new(0, 0, true), own == player);
                }
            }
        }

        private string? Obstacle(int id, Eu5Truce? truce, SortedSet<string> possiblyBlocked)
        {
            if (facts.AtWar(player, id))
                return "atWar";
            if (facts.Together(player, id))
                return "fightingTogether";
            if (facts.WarsOf(id).Any(war => war.RevolterId == id))
                return "revolter";
            var treaty = world.Diplomacy.Relations.FirstOrDefault(relation =>
                ((relation.FirstId == player && relation.SecondId == id) || (relation.FirstId == id && relation.SecondId == player))
                && rules.Relations.GetValueOrDefault(relation.Type)?.DisallowsWar == true);
            if (treaty is not null)
                return treaty.Type;
            if (OverlordsOf(player).Contains(id))
                return "overlord";
            if (facts.Overlords.TryGetValue(player, out var own) && facts.Overlords.TryGetValue(id, out var other) && other.OverlordId == own.OverlordId)
                return "sameOverlord";

            var overlords = OverlordsOf(id).ToArray();
            if (overlords.Any(overlord => facts.AtWar(player, overlord)))
                return "overlordAtWar";
            var direct = facts.Memberships[player].Concat(facts.Memberships[id]).ToHashSet<Eu5WorldOrganization>(ReferenceEqualityComparer.Instance);
            foreach (var organization in direct)
                switch (MayDeclare(organization, id))
                {
                    case false:
                        return organization.Type;
                    case null:
                        possiblyBlocked.Add(organization.Type);
                        break;
                }

            // The rules of a union forbid wars on subjects of its members, yet the saves have such wars.
            foreach (var organization in overlords.SelectMany(overlord => facts.Memberships[overlord]).Where(organization => !direct.Contains(organization)))
                if (MayDeclare(organization, id) != true)
                    possiblyBlocked.Add(organization.Type);

            return truce is not null && today.CompareTo(Eu5Date.Parse(truce.EndsNotBefore)) < 0 ? "truce" : null;
        }

        private bool? MayDeclare(Eu5WorldOrganization organization, int id) =>
            organizationRules.GetValueOrDefault(organization)?.Triggers.GetValueOrDefault("can_declare_war") is { } trigger
                ? Eu5JoinCheck.Declaration(facts, player, id, organization).Evaluate(trigger) : true;

        /// <summary>The latest truce with the target or one of its overlords.</summary>
        private Eu5Truce? Truce(int id)
        {
            var last = OverlordsOf(id).Prepend(id).Where(lastWars.ContainsKey)
                .Select(holder => (Holder: holder, Date: lastWars[holder], Ended: Eu5Date.Parse(lastWars[holder]))).OrderByDescending(war => war.Ended).Take(1).ToArray();
            if (last is not [var (holder, date, ended)] || ended.AddYears(rules.MaximumTruceYears).CompareTo(today) <= 0)
                return null;
            return new(date, ended.AddYears(rules.MinimumTruceYears).ToString(), ended.AddYears(rules.MaximumTruceYears).ToString(), holder == id ? null : countries[holder].Tag);
        }

        private List<string> Warnings(bool sameBuild)
        {
            var warnings = new List<string> { "Levies that are not raised yet are an estimate." };
            warnings.AddRange(unknownLevies.Select(entry =>
                $"The totals leave out the levies that {string.Join(", ", entry.Value)} can still raise: {entry.Key}. Targets they defend come last and have no ratio."));
            if (!sameBuild)
                warnings.Add($"The installed game is not known to be the build that wrote this save ({snapshot.Metadata.GameVersion}). The map is compatible, but the war rules come from the installed build.");
            if (facts.Overlords.TryGetValue(player, out var own))
            {
                bool? allowed = Known(rules.Subjects, own.Type) is not { } type ? null
                    : type.Triggers.TryGetValue("allow_declaring_wars", out var trigger) ? Eu5JoinCheck.Declaration(facts, player, null, null).Evaluate(trigger) : false;
                warnings.Add($"The country is a subject of {countries[own.OverlordId].Tag} ({own.Type}); " + allowed switch
                {
                    true => "it may declare wars of its own, possibly only against some targets.",
                    false => "by the rules of the game it is not allowed to declare wars.",
                    null => "it may not be allowed to declare wars."
                });
            }

            if (facts.Modifier(player, Eu5WarRules.CannotDeclareWar) == true)
                warnings.Add("A modifier blocks the country from declaring war.");
            if (unknownTypes.Count > 0)
                warnings.Add($"The installed game has no rules for {string.Join(", ", unknownTypes)}, so they are ignored here.");
            if (landless.Count > 0)
                warnings.Add($"Left out because they own no locations and their armies are not known: {string.Join(", ", landless)}.");
            return warnings;
        }

        private IEnumerable<int> AllSubjects(int id) => subjects[id].SelectMany(subject => AllSubjects(subject).Prepend(subject));

        private IEnumerable<int> OverlordsOf(int id)
        {
            while (facts.Overlords.TryGetValue(id, out var link))
                yield return id = link.OverlordId;
        }

        private T? Known<T>(IReadOnlyDictionary<string, T> types, string type) where T : class
        {
            if (!types.TryGetValue(type, out var known))
                unknownTypes.Add(type);
            return known;
        }

        /// <summary>Conditions that the save does not answer are mostly exceptions, so they are assumed absent first.</summary>
        private Join Check(Eu5JoinRules joins, int actor, int recipient, int enemy, Eu5WorldOrganization? organization = null)
        {
            var result = Join.No;
            if (joins.Always is { } always)
            {
                result = Evaluate(always) switch { true => Join.Always, false => Join.No, null => Assume(always) ? Join.Probably : Join.Maybe };
                if (result is Join.Always or Join.Probably)
                    return result;
            }

            foreach (var call in joins.Calls)
                switch (Evaluate(call))
                {
                    case true:
                        return Join.Called;
                    case null when Assume(call):
                        return Join.Called;
                    case null:
                        if (result == Join.No)
                            result = Join.MaybeCalled;
                        break;
                }

            return result;

            bool? Evaluate(ClausewitzNode trigger) => Eu5JoinCheck.Join(facts, actor, recipient, enemy, organization).Evaluate(trigger);
            bool Assume(ClausewitzNode trigger) => Eu5JoinCheck.Join(facts, actor, recipient, enemy, organization, unknown: false).Evaluate(trigger) == true;
        }

        private static Troops Count(Eu5Army? army, Eu5LevyEstimate? levies)
        {
            if (army is null)
                throw new InvalidDataException("The save has no regiments, so armies cannot be compared.");
            var (regulars, raised) = (Math.Round(army.Regulars + army.Mercenaries), Math.Round(army.RaisedLevies + army.LeviesBeingRaised));
            return levies switch
            {
                { Available: { } available, Maximum: { } maximum } => new(regulars, raised, Math.Round(available), Math.Round(maximum), null),
                { Unavailable: { } reason } => new(regulars, raised, null, null, reason),
                _ => throw new InvalidDataException("The snapshot has no levy estimate.")
            };
        }

        private static double? Ratio(double yours, Eu5WarSide theirs) =>
            theirs is { Total: > 0, LeviesUnknown: null } ? Math.Round(yours / theirs.Total, 2) : null;

        private Eu5WarParty Party(int id, string role, bool certain, bool defensive)
        {
            var (regulars, raised, available, maximum, unavailable) = troops[id];
            if (unavailable is not null)
                (unknownLevies.TryGetValue(unavailable, out var tags) ? tags : unknownLevies[unavailable] = new(StringComparer.Ordinal)).Add(countries[id].Tag);
            return new(countries[id].Tag, Name(id), role, certain, regulars, raised, available, maximum, defensive && facts.Allied(player, id));
        }

        private string? Name(int id) => countries[id].NameKey is { } key ? names.GetValueOrDefault(key, key) : null;

        private Eu5CountryName Named(int id) => new(countries[id].Tag, Name(id));

        /// <summary>Countries that fight together. Everyone who joins by rule is found before anyone who has to be called.</summary>
        private sealed class Side
        {
            private readonly Calculation world;
            private readonly int enemy;
            private readonly bool defensive;
            private readonly HashSet<int> excluded;
            private readonly HashSet<int> members = [];
            private readonly List<Eu5WarParty> parties = [];
            private readonly Queue<(int Id, bool Certain, bool Caller)> pending = [];
            private readonly List<(int Id, string Role, bool Caller, bool Unknown)> later = [];
            private readonly List<(int Id, string Type)> open = [];

            public Side(Calculation world, int leader, int enemy, bool defensive, HashSet<int> excluded)
            {
                (this.world, this.enemy, this.defensive, this.excluded) = (world, enemy, defensive, excluded);
                Add(leader, "self", true, true);
                Expand();
                ExpectedMembers = members.ToHashSet();
                Expected = Total();
                var helpers = new List<Eu5WarParty>();
                for (var next = 0; next < later.Count; next++)
                {
                    var first = parties.Count;
                    Add(later[next].Id, later[next].Role, false, later[next].Caller);
                    Expand();
                    if (parties.Count > first)
                        helpers.Add(parties.Skip(first).Aggregate((sum, party) => sum with
                        {
                            Regulars = sum.Regulars + party.Regulars, RaisedLevies = sum.RaisedLevies + party.RaisedLevies,
                            AvailableLevies = sum.AvailableLevies + party.AvailableLevies, MaximumLevies = sum.MaximumLevies + party.MaximumLevies
                        }) with { UnknownCondition = later[next].Unknown });
                }

                Helpers = helpers;
                WorstCase = Total();
                Unresolved = open.Where(entry => !members.Contains(entry.Id)).Select(entry => entry.Type).Distinct().Order(StringComparer.Ordinal).ToArray();
            }

            public IReadOnlySet<int> ExpectedMembers { get; }
            public Eu5WarSide Expected { get; }
            public Eu5WarSide WorstCase { get; }
            public IReadOnlyList<Eu5WarParty> Helpers { get; }
            public IReadOnlyList<string> Unresolved { get; }

            private bool Free(int id) => !members.Contains(id) && !excluded.Contains(id);

            private void Add(int id, string role, bool certain, bool caller)
            {
                if (!Free(id))
                    return;
                members.Add(id);
                pending.Enqueue((id, certain, caller));
                if (world.troops.ContainsKey(id))
                    parties.Add(world.Party(id, role, certain, defensive));
                else
                    world.landless.Add(world.countries[id].Tag);
            }

            private void Expand()
            {
                while (pending.TryDequeue(out var member))
                {
                    var (id, certain, caller) = member;
                    foreach (var subject in world.subjects[id])
                        if (defensive || world.facts.Modifier(subject, Eu5WarRules.ExemptSubject) != true)
                            Follow(id, subject, "subject", world.facts.Overlords[subject].Type, certain, false);
                    if (world.facts.Overlords.TryGetValue(id, out var link))
                        Follow(id, link.OverlordId, "overlord", link.Type, certain, caller);
                    if (!caller)
                        continue;
                    foreach (var organization in world.facts.Memberships[id])
                        Call(organization, id, certain);
                    foreach (var call in world.calls[id].Where(call => call.Defensive == defensive))
                        later.Add((call.Helper, call.Type, false, false));
                }
            }

            private void Follow(int id, int other, string role, string type, bool certain, bool caller)
            {
                if (!Free(other) || world.Known(world.rules.Subjects, type) is not { } known)
                    return;
                switch (world.Check(known.Joins(defensive), id, other, enemy))
                {
                    case Join.Always:
                        Add(other, role, certain, caller);
                        break;
                    case Join.Probably:
                        Add(other, role, false, caller);
                        break;
                    case Join.Called or Join.MaybeCalled:
                        later.Add((other, role, caller, false));
                        break;
                    case Join.Maybe:
                        later.Add((other, role, caller, true));
                        break;
                }
            }

            private void Call(Eu5WorldOrganization organization, int id, bool certain)
            {
                if (!world.organizationRules.TryGetValue(organization, out var type) || type.Joins(defensive) is not { Any: true } joins)
                    return;
                // Members of such an organization attack only with its own casus belli.
                if (!defensive && world.rules.CasusBelli.TryGetValue(organization.Type, out var allowed)
                    && Eu5JoinCheck.CasusBelli(world.facts, id, enemy).Evaluate(allowed) == false)
                    return;
                IEnumerable<int> candidates = !joins.LeaderOnly ? organization.MemberIds : organization.LeaderId is { } leader ? [leader] : [];
                foreach (var member in candidates.Where(Free))
                    switch (world.Check(joins, id, member, enemy, organization))
                    {
                        case Join.Always:
                            Add(member, organization.Type, certain, joins.CoBelligerent);
                            break;
                        case Join.Probably:
                            Add(member, organization.Type, false, joins.CoBelligerent);
                            break;
                        case Join.Maybe or Join.MaybeCalled when defensive:
                            open.Add((member, organization.Type));
                            break;
                        case Join.Maybe:
                            later.Add((member, organization.Type, joins.CoBelligerent, true));
                            break;
                        case Join.Called or Join.MaybeCalled:
                            later.Add((member, organization.Type, joins.CoBelligerent, false));
                            break;
                    }
            }

            private Eu5WarSide Total()
            {
                var (regulars, raised, available) = (parties.Sum(party => party.Regulars), parties.Sum(party => party.RaisedLevies), parties.Sum(party => party.AvailableLevies ?? 0));
                var unknown = parties.Where(party => party.AvailableLevies is null).Select(party => party.Tag).ToArray();
                return new(regulars, raised, available, parties.Sum(party => party.MaximumLevies ?? 0), regulars + raised + available, parties.ToArray(),
                    unknown.Length > 0 ? unknown : null);
            }
        }
    }

    private readonly record struct Eu5Date(int Year, int Month, int Day) : IComparable<Eu5Date>
    {
        public static Eu5Date Parse(string text) => text.Split('.') is [var year, var month, var day, ..]
            ? new(int.Parse(year, CultureInfo.InvariantCulture), int.Parse(month, CultureInfo.InvariantCulture), int.Parse(day, CultureInfo.InvariantCulture))
            : throw new InvalidDataException($"Expected a date, got '{text}'.");

        public Eu5Date AddYears(int years) => this with { Year = Year + years };

        public int CompareTo(Eu5Date other) => (Year, Month, Day).CompareTo((other.Year, other.Month, other.Day));

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Year}.{Month}.{Day}");
    }
}
