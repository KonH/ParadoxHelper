using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Snapshot;

/// <summary>Regiments and levy inputs. Rules and evidence: docs/eu5-save-format.md, "Army and levies".</summary>
public sealed partial class Eu5SnapshotExtractor
{
    private const double NoSocietalValue = -999;

    /// <summary>Levies treat lower control as this value (<c>MILITARY_CONTROL_FLOOR</c>).</summary>
    private const double ControlFloor = 0.1;

    /// <summary>A province below this share of its levies cannot raise any (<c>LEVY_RECRUIT_THRESHOLD</c>).</summary>
    private const double RaiseThreshold = 0.2;

    private static double People(double thousands) => Math.Round(thousands * 1000);

    private static void ReadTimedModifiers(ClausewitzNode modifiers, Eu5SnapshotParse parse, CountryDraft country)
    {
        foreach (var modifier in modifiers.Children())
        {
            if (modifier.OptScalar("modifier", parse) is { } name)
            {
                country.ScaledLevySources.Add(new("static_modifiers/" + name, modifier.OptDouble("size", parse) ?? 1));
            }
        }
    }

    private static void ReadPops(Eu5SnapshotParse parse, State state)
    {
        parse.ReadLargeDatabaseEntries(id =>
        {
            string? type = null, estate = null;
            int? culture = null, owner = null;
            double size = 0;
            parse.ReadObject(field =>
            {
                switch (field)
                {
                    case "type":
                        type = state.Shared(parse.ReadScalar());
                        break;
                    case "estate":
                        estate = state.Shared(parse.ReadScalar());
                        break;
                    case "culture":
                        culture = parse.ReadInt();
                        break;
                    case "owner":
                        owner = parse.ReadInt();
                        break;
                    case "size":
                        size = parse.ReadDouble();
                        break;
                    default:
                        parse.Skip();
                        break;
                }
            });
            state.Pops[id] = new(type ?? throw parse.Error($"pop {id} is missing type"), estate, culture, owner, size);
        });
    }

    private static void ReadRegiments(Eu5SnapshotParse parse, State state)
    {
        state.Armies = [];
        parse.ReadLargeDatabaseEntries(id =>
        {
            int? owner = null, controller = null;
            string? type = null;
            // The game leaves out a strength of exactly 1 and writes 0.
            double strength = 1;
            bool mercenary = false, prisoner = false;
            List<uint>? levies = null;
            parse.ReadObject(field =>
            {
                switch (field)
                {
                    case "owner":
                        owner = parse.ReadInt();
                        break;
                    case "controller":
                        controller = parse.ReadInt();
                        break;
                    case "type":
                        type = parse.ReadScalar();
                        break;
                    case "strength":
                        strength = parse.ReadDouble();
                        break;
                    case "mercenary":
                        mercenary = true;
                        parse.Skip();
                        break;
                    case "prisoner":
                        prisoner = parse.ReadYesNo();
                        break;
                    case "levies":
                        levies = [];
                        parse.ReadObject(_ => parse.Skip(), pop => levies.Add(parse.ParseId(pop)));
                        break;
                    default:
                        parse.Skip();
                        break;
                }
            });
            if (type is null || owner is null)
            {
                throw parse.Error($"regiment {id} is missing type or owner");
            }

            if (!type.StartsWith("a_", StringComparison.Ordinal))
            {
                return;
            }

            state.RaisedPops.UnionWith(levies ?? []);
            if (prisoner)
            {
                return;
            }

            var country = mercenary ? controller ?? owner.Value : owner.Value;
            var army = state.Armies.GetValueOrDefault(country) ?? new(0, 0, 0);
            state.Armies[country] = mercenary ? army with { Mercenaries = army.Mercenaries + strength }
                : levies is not null ? army with { RaisedLevies = army.RaisedLevies + strength }
                : army with { Regulars = army.Regulars + strength };
        });
    }

    /// <summary>Army strength in people; null when the save has no regiments section.</summary>
    private static Eu5Army? ArmyOf(State state, int countryId)
    {
        if (state.Armies is null)
        {
            return null;
        }

        var army = state.Armies.GetValueOrDefault(countryId) ?? new(0, 0, 0);
        return new(People(army.Regulars), People(army.RaisedLevies), People(army.Mercenaries),
            People(state.LeviesBeingRaised.GetValueOrDefault(countryId)));
    }

    /// <summary>Raising levies takes days; until then their pops look free.</summary>
    private static void ReadLeviesBeingRaised(Eu5SnapshotParse parse, State state)
    {
        parse.ReadLargeDatabaseEntries(id =>
        {
            int? country = null;
            string? type = null;
            var levy = false;
            double? strength = null;
            parse.ReadObject(field =>
            {
                switch (field)
                {
                    case "type":
                        type = parse.ReadScalar();
                        break;
                    case "country":
                        country = parse.ReadInt();
                        break;
                    case "levy":
                        levy = parse.ReadYesNo();
                        break;
                    case "army":
                        parse.ReadObject(member =>
                        {
                            if (member == "values")
                            {
                                strength = parse.Value().OptDouble("RawStrength", parse);
                            }
                            else
                            {
                                parse.Skip();
                            }
                        });
                        break;
                    default:
                        parse.Skip();
                        break;
                }
            });
            if (levy && type == "ARMY")
            {
                var raiser = country ?? throw parse.Error($"levy construction {id} is missing country");
                state.LeviesBeingRaised[raiser] = state.LeviesBeingRaised.GetValueOrDefault(raiser)
                    + (strength ?? throw parse.Error($"levy construction {id} is missing army.values.RawStrength"));
            }
        });
    }

    private static void ReadLevyRecovery(Eu5SnapshotParse parse, State state)
    {
        parse.ReadLargeDatabaseEntries(province => parse.ReadObject(field =>
        {
            if (field != "army_levies")
            {
                parse.Skip();
                return;
            }

            parse.ReadObject(country =>
            {
                var record = parse.Value();
                if (record.OptDouble("max", parse) is > 0 and var maximum)
                {
                    state.LevyRecovery[(province, parse.ParseInt(country))] =
                        Math.Clamp(record.NonZeroDouble("current", parse) / maximum, 0, 1);
                }
            });
        }));
    }

    private static Eu5LevyData? BuildLevies(State state)
    {
        if (state.Pops.Count == 0)
        {
            return null;
        }

        var satisfaction = state.Estates.Where(estate => estate.Exists != false && estate.Satisfaction is not null)
            .ToLookup(estate => estate.CountryId, estate => new Eu5NamedAmount(estate.Type, estate.Satisfaction!.Value));
        var countries = new List<Eu5LevyCountry>();
        foreach (var owned in state.LevyLocations.GroupBy(location => location.OwnerId))
        {
            if (!state.Countries.TryGetValue(owned.Key, out var country))
            {
                throw new InvalidDataException($"Location owner {owned.Key} was not in countries.database.");
            }

            var groups = new Dictionary<(string Type, string? Estate, int? Culture), (int Count, double Size, double Ready)>();
            foreach (var location in owned)
            {
                // A pop without an owner belongs to the owner of the location. Pops of other countries give it no levies.
                var pops = location.Pops.Where(id => state.Pops.TryGetValue(id, out var pop) && (pop.OwnerId ?? owned.Key) == owned.Key).ToArray();
                // Without a record the province did not raise levies lately, so nothing has to recover.
                var recovery = location.ProvinceId is { } province ? state.LevyRecovery.GetValueOrDefault((province, owned.Key), 1) : 1;
                var blocked = recovery < RaiseThreshold || (location.ControllerId ?? owned.Key) != owned.Key
                    || pops.Any(state.RaisedPops.Contains);
                foreach (var pop in pops.Select(id => state.Pops[id]))
                {
                    var size = pop.Size * Math.Max(location.Control, ControlFloor);
                    var key = (pop.Type, pop.Estate, pop.CultureId);
                    var group = groups.GetValueOrDefault(key);
                    groups[key] = (group.Count + 1, group.Size + size, group.Ready + (blocked ? 0 : size * recovery));
                }
            }

            var sources = country.LevySources;
            if (Lookup(state.Religions, country.ReligionId) is { } religion)
            {
                sources.Add(state.LevySource("religions/" + religion));
            }

            var scaled = country.ScaledLevySources;
            if (country.GovernmentType == "tribe")
            {
                scaled.Add(new("auto_modifiers/high_tribal_cohesion", (country.GovernmentPower ?? 0) / 100));
            }

            countries.Add(new(owned.Key, country.GovernmentType, sources, scaled, satisfaction[owned.Key].ToArray(),
                groups.Select(group => new Eu5LevyPops(
                    group.Key.Type,
                    group.Key.Estate,
                    Lookup(state.Cultures, group.Key.Culture),
                    group.Key.Culture is { } culture && (culture == country.CultureId || country.AcceptedCultures.Contains(culture)),
                    group.Value.Count,
                    Math.Round(group.Value.Size, 5),
                    Math.Round(group.Value.Ready, 5))).ToArray()));
        }

        return new(state.EnabledDlcs, state.LevySourceNames, countries);
    }

    private readonly record struct PopDraft(string Type, string? Estate, int? CultureId, int? OwnerId, double Size);

    private sealed record LevyLocationDraft(int OwnerId, int? ControllerId, uint? ProvinceId, double Control, IReadOnlyList<uint> Pops);

    private sealed partial class State
    {
        private readonly Dictionary<string, string> _shared = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _levySources = new(StringComparer.Ordinal);

        public List<string> EnabledDlcs { get; } = [];
        public Dictionary<uint, PopDraft> Pops { get; } = [];
        public Dictionary<int, Eu5Army>? Armies { get; set; }
        public HashSet<uint> RaisedPops { get; } = [];
        public Dictionary<(uint ProvinceId, int CountryId), double> LevyRecovery { get; } = [];
        public Dictionary<int, double> LeviesBeingRaised { get; } = [];
        public List<LevyLocationDraft> LevyLocations { get; } = [];
        public List<string> LevySourceNames { get; } = [];

        /// <summary>One instance per distinct text: saves have about 200,000 pops.</summary>
        public string Shared(string text)
        {
            if (_shared.TryGetValue(text, out var shared))
            {
                return shared;
            }

            return _shared[text] = text;
        }

        public int LevySource(string name)
        {
            if (!_levySources.TryGetValue(name, out var index))
            {
                index = _levySources[name] = LevySourceNames.Count;
                LevySourceNames.Add(name);
            }

            return index;
        }
    }
}
