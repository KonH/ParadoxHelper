using System.Globalization;
using ParadoxHelper.Eu5.Clausewitz;
using ParadoxHelper.Eu5.Install;
using ParadoxHelper.Eu5.Runtime;
using ParadoxHelper.Eu5.Snapshot;

namespace ParadoxHelper.Eu5.Analysis;

/// <summary>Neighbors of the player ordered by how weak they are in a war that the player starts.</summary>
/// <param name="YourAllies">Would be called, but may refuse, so they are not in <paramref name="You"/>.</param>
/// <param name="CoalitionAgainstYou">Members of coalitions against the player. An attack on one of them is a war with all.</param>
/// <param name="Targets">Weakest first: by the troops that may defend the target, compared with <paramref name="You"/>.</param>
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
/// <param name="Levies">Levies in the field plus the estimate of those that can be raised now.</param>
public sealed record Eu5WarSide(double Regulars, double Levies, double Total, IReadOnlyList<Eu5WarParty> Parties);

/// <param name="Role">Why the country is on this side: <c>self</c>, <c>subject</c>, <c>overlord</c>, <c>ally</c>, <c>guarantor</c>, <c>coalition</c> or the type of an international organization.</param>
/// <param name="Certain">The rules of the game make it join. False: it depends on a condition or decision that the save does not show.</param>
/// <param name="YourAlly">Also an ally of the player.</param>
public sealed record Eu5WarParty(string Tag, string? Name, string Role, bool Certain, double Regulars, double Levies, bool YourAlly = false);

/// <param name="Expected">The target and the countries that join it without being asked.</param>
/// <param name="WorstCase">The same plus everyone who can be called.</param>
/// <param name="StrengthRatio">Your troops divided by <paramref name="Expected"/>; null when it has none.</param>
/// <param name="WorstCaseRatio">Your troops divided by <paramref name="WorstCase"/>; null when it has none.</param>
/// <param name="Unresolved">International organizations that may also defend the target by rules that are not evaluated.</param>
/// <param name="SameWar">Other neighbors that fight on this side anyway, such as subjects of one overlord, so an attack on them is the same war.</param>
/// <param name="AtWarWith">Countries that already fight the target.</param>
/// <param name="CasusBelli">Stored casus belli of the player. The game can offer others that the save does not list.</param>
public sealed record Eu5EnemyTarget(
    string Tag,
    string? Name,
    int Locations,
    Eu5Contact Contact,
    double Manpower,
    Eu5WarSide Expected,
    Eu5WarSide WorstCase,
    double? StrengthRatio,
    double? WorstCaseRatio,
    IReadOnlyList<string> Unresolved,
    IReadOnlyList<Eu5CountryName> AtWarWith,
    IReadOnlyList<Eu5StoredCasusBelli> CasusBelli,
    bool Rival,
    string? OverlordTag,
    Eu5Truce? PossibleTruce,
    IReadOnlyList<Eu5CountryName> SameWar);

/// <param name="LandBorders">Pairs of touching locations.</param>
/// <param name="Straits">Pairs of locations across a strait.</param>
/// <param name="ThroughSubjects">No own location of the player touches the target, only those of subjects.</param>
public sealed record Eu5Contact(int LandBorders, int Straits, bool ThroughSubjects);

public sealed record Eu5StoredCasusBelli(string Type, string? Expires);

/// <summary>Estimated from the last war: the save has no end date of a truce.</summary>
public sealed record Eu5Truce(string LastWarEnded, string EndsNotBefore, string EndsNotAfter);

/// <param name="Reason"><c>atWar</c>, <c>ally</c>, <c>overlord</c>, <c>sameOverlord</c>, <c>truce</c> or the type of a shared international organization that defends its members.</param>
public sealed record Eu5BlockedNeighbor(string Tag, string? Name, string Reason, Eu5Truce? Truce);

public static class Eu5Enemies
{
    private const int MaxTargets = 12;

    /// <exception cref="Eu5InstallException">The installed game is missing or does not match the save.</exception>
    public static Eu5EnemyReport Compute(Eu5SaveWorld loaded, Eu5GameFiles files)
    {
        var world = loaded.World;
        var install = files.Locate();
        files.GetMap(install).RequireSameMap(world);
        var sameBuild = world.GameCodeHash is { } hash && files.IsBuild(install, hash);
        return new Calculation(loaded.Save.Snapshot, world, files.GetWarRules(install), files.GetCountryNames(install)).Report(files.GetBorders(install), sameBuild);
    }

    private sealed class Calculation
    {
        private readonly Eu5Snapshot snapshot;
        private readonly Eu5World world;
        private readonly Eu5WarRules rules;
        private readonly IReadOnlyDictionary<string, string> names;
        private readonly int player;
        private readonly Dictionary<int, Eu5WorldCountry> countries;
        private readonly Dictionary<int, (int OverlordId, string Type)> overlords;
        private readonly ILookup<int, int> subjects;
        private readonly Dictionary<int, (double Regulars, double Levies)> troops;
        private readonly HashSet<int> yourAllies;
        private readonly SortedSet<string> unknownTypes = new(StringComparer.Ordinal);

        public Calculation(Eu5Snapshot snapshot, Eu5World world, Eu5WarRules rules, IReadOnlyDictionary<string, string> names)
        {
            (this.snapshot, this.world, this.rules, this.names) = (snapshot, world, rules, names);
            player = snapshot.Player.CountryId;
            countries = world.Countries.ToDictionary(country => country.Id);
            overlords = world.Dependencies.ToDictionary(link => link.SubjectId, link => (link.OverlordId, link.Type));
            subjects = world.Dependencies.ToLookup(link => link.OverlordId, link => link.SubjectId);
            troops = snapshot.OtherCountries.ToDictionary(country => country.CountryId, country => Troops(country.Army, country.Levies));
            troops[player] = Troops(snapshot.Player.Military.Army, snapshot.Player.Military.Levies);
            yourAllies = Called(player, rules.OffensiveCalls).ToHashSet();
        }

        public Eu5EnemyReport Report(Eu5MapBorders borders, bool sameBuild)
        {
            var attackers = new Side(this, defensive: false, enemy: 0);
            attackers.Add(player, "self", true);
            var you = attackers.Total();
            var targets = new List<Eu5EnemyTarget>();
            var blocked = new List<Eu5BlockedNeighbor>();
            foreach (var (id, contact) in Neighbors(borders, attackers.Members))
            {
                var truce = Truce(id);
                if (Obstacle(id, truce) is { } reason)
                    blocked.Add(new(countries[id].Tag, Name(id), reason, reason == "truce" ? truce : null));
                else
                    targets.Add(Target(id, contact, truce, you.Total));
            }

            var ranked = targets.GroupBy(target => string.Join(' ', target.WorstCase.Parties.Select(party => party.Tag).Order(StringComparer.Ordinal))
                    + "|" + string.Join(' ', target.Expected.Parties.Select(party => party.Tag).Order(StringComparer.Ordinal)))
                .Select(war => (Main: war.OrderBy(target => target.OverlordTag is not null).ThenByDescending(target => target.Locations).First(), War: war))
                .Select(group => group.Main with { SameWar = group.War.Where(target => target != group.Main).Select(target => new Eu5CountryName(target.Tag, target.Name)).ToArray() })
                .OrderBy(target => target.WorstCase.Total).ThenBy(target => target.Expected.Total)
                .ThenBy(target => target.Tag, StringComparer.Ordinal).ToArray();
            return new(you, yourAllies.Select(id => Party(id, "ally", false)).ToArray(),
                CoalitionAgainstPlayer().SelectMany(coalition => coalition.MemberIds).Distinct().Select(Named).ToArray(), Warnings(sameBuild),
                ranked.Take(MaxTargets).ToArray(), Math.Max(0, ranked.Length - MaxTargets), blocked.OrderBy(neighbor => neighbor.Reason, StringComparer.Ordinal).ToArray());
        }

        private Eu5EnemyTarget Target(int id, Eu5Contact contact, Eu5Truce? truce, double yourTroops)
        {
            var defenders = new Side(this, defensive: true, enemy: player);
            defenders.Add(id, "self", true);
            var unresolved = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var organization in world.Diplomacy.Organizations.Where(organization => organization.MemberIds.Contains(id)))
                AddOrganization(defenders, organization, id, unresolved);
            var expected = defenders.Total();
            foreach (var caller in defenders.Members.Where(member => member == id || defenders.Role(member) == "overlord").ToArray())
            foreach (var helper in Called(caller, rules.DefensiveCalls))
                defenders.Add(helper, world.Diplomacy.Relations.Any(relation => relation.Type == "alliance" && Links(relation, caller, helper)) ? "ally" : "guarantor", false);
            var worst = defenders.Total();
            return new(countries[id].Tag, Name(id), world.Locations.Count(location => location.OwnerId == id), contact, Math.Round(countries[id].Manpower ?? 0),
                expected, worst, Ratio(yourTroops, expected.Total), Ratio(yourTroops, worst.Total), unresolved.ToArray(),
                world.Diplomacy.Wars.SelectMany(war => Opponents(war, id)).Distinct().Select(Named).ToArray(),
                world.Diplomacy.CasusBelli.Where(reason => reason.HolderId == player && reason.TargetId == id).Select(reason => new Eu5StoredCasusBelli(reason.Type, reason.Expires)).ToArray(),
                snapshot.Diplomacy.Rivals.Any(rival => rival.CountryId == id),
                overlords.TryGetValue(id, out var link) ? countries[link.OverlordId].Tag : null, truce, []);
        }

        private void AddOrganization(Side defenders, Eu5WorldOrganization organization, int id, SortedSet<string> unresolved)
        {
            if (organization.Type == CoalitionType)
            {
                if (organization.TargetId == player)
                    foreach (var member in organization.MemberIds)
                        defenders.Add(member, CoalitionType, true);
                return;
            }

            if (Rules(rules.Organizations, organization.Type) is not { } joins)
                return;
            foreach (var member in organization.MemberIds.Where(member => member != id))
            {
                var (join, certain) = Join(joins.Defensive, id, member, player);
                if (join)
                    defenders.Add(member, organization.Type, certain);
                else if (!certain || joins.Callable)
                    unresolved.Add(organization.Type);
            }
        }

        private Dictionary<int, Eu5Contact> Neighbors(Eu5MapBorders borders, IReadOnlyCollection<int> yourSide)
        {
            var yours = yourSide.Concat(AllSubjects(player)).ToHashSet();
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

        private string? Obstacle(int id, Eu5Truce? truce)
        {
            if (world.Diplomacy.Wars.Any(war => Opponents(war, player).Contains(id)))
                return "atWar";
            if (world.Diplomacy.Relations.Any(relation => relation.Type == "alliance" && Links(relation, player, id)))
                return "ally";
            if (overlords.TryGetValue(player, out var own))
            {
                if (own.OverlordId == id)
                    return "overlord";
                if (overlords.TryGetValue(id, out var other) && other.OverlordId == own.OverlordId)
                    return "sameOverlord";
            }

            var shared = world.Diplomacy.Organizations.FirstOrDefault(organization => organization.Type != CoalitionType
                && organization.MemberIds.Contains(player) && organization.MemberIds.Contains(id)
                && Rules(rules.Organizations, organization.Type) is { } joins && Join(joins.Defensive, id, player, player).Joins);
            if (shared is not null)
                return shared.Type;
            return truce is not null && Eu5Date.Parse(snapshot.Metadata.Date).CompareTo(Eu5Date.Parse(truce.EndsNotBefore)) < 0 ? "truce" : null;
        }

        private Eu5Truce? Truce(int id)
        {
            if (world.Diplomacy.PlayerLastWars.FirstOrDefault(war => war.CountryId == id) is not { } last)
                return null;
            var ended = Eu5Date.Parse(last.Date);
            var latest = ended.AddYears(rules.MaximumTruceYears);
            return latest.CompareTo(Eu5Date.Parse(snapshot.Metadata.Date)) <= 0 ? null
                : new(last.Date, ended.AddYears(rules.MinimumTruceYears).ToString(), latest.ToString());
        }

        private List<string> Warnings(bool sameBuild)
        {
            var warnings = new List<string> { "Levies that are not raised yet are an estimate." };
            if (!sameBuild)
                warnings.Add($"The installed game is not known to be the build that wrote this save ({snapshot.Metadata.GameVersion}). The map is compatible, but the war rules come from the installed build.");
            if (overlords.TryGetValue(player, out var own))
                warnings.Add($"The country is a subject of {countries[own.OverlordId].Tag} ({own.Type}); it may not be allowed to declare wars.");
            if (unknownTypes.Count > 0)
                warnings.Add($"The installed game has no rules for {string.Join(", ", unknownTypes)}, so nobody joins because of them here.");
            return warnings;
        }

        private IEnumerable<Eu5WorldOrganization> CoalitionAgainstPlayer() =>
            world.Diplomacy.Organizations.Where(organization => organization.Type == CoalitionType && organization.TargetId == player);

        private IEnumerable<int> AllSubjects(int id) => subjects[id].SelectMany(subject => AllSubjects(subject).Prepend(subject));

        /// <summary>Countries that get a call to arms from <paramref name="id"/>.</summary>
        private IEnumerable<int> Called(int id, IReadOnlyDictionary<string, Eu5CallDirection> calls) => world.Diplomacy.Relations
            .Select(relation => !calls.TryGetValue(relation.Type, out var direction) ? (int?)null
                : relation.SecondId == id && direction != Eu5CallDirection.Receiving ? relation.FirstId
                : relation.FirstId == id && direction != Eu5CallDirection.Giving ? relation.SecondId : null)
            .OfType<int>().Distinct();

        private static bool Links(Eu5WorldRelation relation, int first, int second) =>
            (relation.FirstId == first && relation.SecondId == second) || (relation.FirstId == second && relation.SecondId == first);

        private static IReadOnlyList<int> Opponents(Eu5WorldWar war, int id) =>
            war.AttackerIds.Contains(id) ? war.DefenderIds : war.DefenderIds.Contains(id) ? war.AttackerIds : [];

        private Eu5JoinRules? Rules(IReadOnlyDictionary<string, Eu5JoinRules> types, string type)
        {
            if (!types.TryGetValue(type, out var joins))
                unknownTypes.Add(type);
            return joins;
        }

        /// <summary>Conditions that the save does not answer, such as event modifiers, are exceptions and count as absent, but the result is not certain then.</summary>
        private (bool Joins, bool Certain) Join(ClausewitzNode? trigger, int actor, int recipient, int enemy)
        {
            if (trigger is null)
                return (false, true);
            var check = new Eu5JoinCheck(actor, recipient, enemy, overlords);
            return check.Evaluate(trigger) is { } known ? (known, true) : ((check with { Unknown = false }).Evaluate(trigger) == true, false);
        }

        private static (double Regulars, double Levies) Troops(Eu5Army? army, Eu5LevyEstimate? levies)
        {
            if (army is null)
                throw new InvalidDataException("The save has no regiments, so armies cannot be compared.");
            return levies?.Available is { } available ? (army.Regulars + army.Mercenaries, army.RaisedLevies + available)
                : throw new Eu5InstallException($"Levies cannot be estimated: {levies?.Unavailable ?? "no data"}");
        }

        private static double? Ratio(double yours, double theirs) => theirs > 0 ? Math.Round(yours / theirs, 2) : null;

        private Eu5WarParty Party(int id, string role, bool certain)
        {
            var (regulars, levies) = troops.GetValueOrDefault(id);
            return new(countries[id].Tag, Name(id), role, certain, Math.Round(regulars), Math.Round(levies), role != "self" && id != player && yourAllies.Contains(id));
        }

        private string? Name(int id) => countries[id].NameKey is { } key ? names.GetValueOrDefault(key, key) : null;

        private Eu5CountryName Named(int id) => new(countries[id].Tag, Name(id));

        /// <summary>Countries that fight together, with the subjects and overlords that follow them.</summary>
        private sealed class Side(Calculation world, bool defensive, int enemy)
        {
            private readonly Dictionary<int, Eu5WarParty> parties = [];

            public IReadOnlyCollection<int> Members => parties.Keys;

            public string Role(int id) => parties[id].Role;

            public void Add(int id, string role, bool certain)
            {
                if (id == enemy || (enemy != 0 && world.AllSubjects(enemy).Contains(id)) || !parties.TryAdd(id, world.Party(id, role, certain)))
                    return;
                foreach (var subject in world.subjects[id])
                    Follow(subject, "subject", world.overlords[subject].Type);
                if (defensive && world.overlords.TryGetValue(id, out var link))
                    Follow(link.OverlordId, "overlord", link.Type);

                void Follow(int other, string otherRole, string type)
                {
                    var joins = world.Rules(world.rules.Subjects, type);
                    var (join, known) = world.Join(defensive ? joins?.Defensive : joins?.Offensive, id, other, enemy);
                    if (join)
                        Add(other, otherRole, certain && known);
                }
            }

            public Eu5WarSide Total() => new(parties.Values.Sum(party => party.Regulars), parties.Values.Sum(party => party.Levies),
                parties.Values.Sum(party => party.Regulars + party.Levies), parties.Values.ToArray());
        }
    }

    private const string CoalitionType = "coalition";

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
