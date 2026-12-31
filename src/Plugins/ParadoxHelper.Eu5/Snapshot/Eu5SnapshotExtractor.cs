using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Snapshot;

public sealed partial class Eu5SnapshotExtractor
{
    public const int SchemaVersion = 9;

    public Eu5Snapshot Extract(TextReader meltedText) => ExtractAll(meltedText).Snapshot;

    public (Eu5Snapshot Snapshot, Eu5World World) ExtractAll(TextReader meltedText)
    {
        ArgumentNullException.ThrowIfNull(meltedText);
        using var reader = new ClausewitzReader(meltedText, leaveOpen: true);
        var parse = new Eu5SnapshotParse(reader);
        var state = new State();
        parse.SkipSavHeader();
        while (parse.TryTopLevel(out var key))
        {
            switch (key)
            {
                case "metadata":
                    ReadMetadata(parse, state);
                    break;
                case "loan_manager":
                    if (state.HasLoanManager)
                    {
                        throw parse.Error("loan_manager appears more than once");
                    }

                    state.HasLoanManager = true;
                    state.HasLoanDatabase = parse.ReadStrictDatabase("loan_manager", node =>
                    {
                        var borrower = node.OptInt("borrower", parse)
                            ?? throw parse.Error("loan is missing borrower");
                        var amount = node.OptDouble("amount", parse)
                            ?? throw parse.Error("loan is missing amount");
                        state.Loans.Add((borrower, amount));
                    });
                    break;
                case "culture_manager":
                    parse.ReadDatabase((id, node) =>
                    {
                        var name = node.OptScalar("culture_definition", parse) ?? node.OptScalar("name", parse);
                        if (name is not null)
                        {
                            state.Cultures[id] = name;
                        }
                    });
                    break;
                case "character_db":
                    ReadCharacters(parse, state);
                    break;
                case "religion_manager":
                    parse.ReadDatabase((id, node) =>
                    {
                        var name = node.OptScalar("key", parse) ?? node.OptScalar("name", parse) ?? node.OptScalar("definition", parse);
                        if (name is not null)
                        {
                            state.Religions[id] = name;
                        }
                    });
                    break;
                case "estate_manager":
                    parse.ReadDatabaseEntries(_ => state.Estates.Add(ReadEstate(parse)));
                    break;
                case "countries":
                    ReadCountries(parse, state);
                    break;
                case "market_manager":
                    ReadMarkets(parse, state);
                    break;
                case "trade_manager":
                    ReadTrades(parse, state);
                    break;
                case "trade_path_manager":
                    ReadTradePaths(parse, state);
                    break;
                case "terra_incognita":
                    ReadDiscovered(parse, state);
                    break;
                case "current_age":
                    state.Age = parse.ReadScalar();
                    break;
                case "start_date":
                    state.StartDate = parse.ReadScalar();
                    break;
                case "game_rules":
                    parse.ReadObject(field =>
                    {
                        if (field == "setting")
                            parse.ReadObject(_ => parse.Skip(), state.GameRules.Add);
                        else
                            parse.Skip();
                    });
                    break;
                case "diplomacy_manager":
                    ReadDiplomacy(parse, state);
                    break;
                case "international_organization_manager":
                    ReadOrganizations(parse, state);
                    break;
                case "war_manager":
                    ReadWars(parse, state);
                    break;
                case "population":
                    ReadPops(parse, state);
                    break;
                case "subunit_manager":
                    ReadRegiments(parse, state);
                    break;
                case "construction_manager":
                    ReadLeviesBeingRaised(parse, state);
                    break;
                case "building_manager":
                    ReadBuildings(parse, state);
                    break;
                case "provinces":
                    ReadLevyRecovery(parse, state);
                    break;
                case "locations":
                    ReadLocations(parse, state);
                    break;
                case "played_country":
                    parse.ReadObject(field =>
                    {
                        if (field == "country")
                        {
                            state.PlayedCountryId = parse.ReadInt();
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
        }

        return (Build(state, parse), BuildWorld(state, parse));
    }

    private static void ReadMetadata(Eu5SnapshotParse parse, State state)
    {
        parse.ReadObject(key =>
        {
            // EU5 writes metadata.ironman only for ironman saves.
            state.Ironman ??= false;
            switch (key)
            {
                case "ironman":
                    state.Ironman = parse.ReadYesNo();
                    break;
                case "date":
                    state.Date = parse.ReadScalar();
                    break;
                case "version":
                    state.GameVersion = parse.ReadScalar();
                    break;
                case "playthrough_name":
                    state.PlaythroughName = parse.ReadScalar();
                    break;
                case "playthrough_id":
                    state.PlaythroughId = parse.ReadScalar();
                    break;
                case "save_label":
                    state.SaveLabel = parse.ReadScalar();
                    break;
                case "player_country_name":
                    state.PlayerName = parse.ReadScalar();
                    break;
                case "flag":
                    parse.Skip();
                    break;
                case "enabled_dlcs":
                    parse.ReadObject(_ => parse.Skip(), state.EnabledDlcs.Add);
                    break;
                case "code_version_info":
                    if (parse.Value().TryGet("game_code_info", out var code))
                    {
                        state.GameCodeHash = code.OptScalar("code_hash_long", parse);
                    }

                    break;
                case "compatibility":
                    parse.ReadObject(field =>
                    {
                        if (field == "locations")
                        {
                            parse.ReadObject(_ => throw parse.Error("Unexpected key in compatibility.locations"), state.LocationNames.Add);
                        }
                        else
                        {
                            parse.Skip();
                        }
                    });
                    break;
                case "playthrough_playset_info":
                    state.HasPlayset = parse.Value().Children().Any();
                    break;
                default:
                    parse.Skip();
                    break;
            }
        });
    }

    private static void ReadCharacters(Eu5SnapshotParse parse, State state)
    {
        parse.ReadDatabaseEntries(id =>
        {
            string? first = null;
            string? last = null;
            var dead = false;
            parse.ReadObject(field =>
            {
                switch (field)
                {
                    case "first_name":
                        first = parse.ReadScalar();
                        break;
                    case "last_name":
                        last = parse.ReadScalar();
                        break;
                    case "death_data":
                        dead = true;
                        parse.Skip();
                        break;
                    default:
                        parse.Skip();
                        break;
                }
            });
            if (!dead)
            {
                state.Characters[id] = (first, last);
            }
        });
    }

    private static EstateDraft ReadEstate(Eu5SnapshotParse parse)
    {
        string type = "";
        int? country = null;
        double? satisfaction = null, wealth = null, gold = null;
        bool? exists = null;
        parse.ReadObject(field =>
        {
            switch (field)
            {
                case "estate_type":
                    type = parse.ReadScalar();
                    break;
                case "country":
                    country = parse.ReadInt();
                    break;
                case "satisfaction":
                    satisfaction = parse.ReadDouble();
                    break;
                case "wealth_impact":
                    wealth = parse.ReadDouble();
                    break;
                case "gold":
                    gold = parse.ReadDouble();
                    break;
                case "existence":
                    exists = parse.ReadYesNo();
                    break;
                default:
                    parse.Skip();
                    break;
            }
        });
        if (type.Length == 0)
        {
            throw parse.Error("estate is missing estate_type");
        }

        if (country is not { } countryId)
        {
            throw parse.Error("estate is missing country");
        }

        return new EstateDraft(type, countryId, satisfaction, wealth, gold, exists);
    }

    private static void ReadCountries(Eu5SnapshotParse parse, State state)
    {
        parse.ReadObject(key =>
        {
            switch (key)
            {
                case "tags":
                    parse.ReadObject(idText =>
                    {
                        state.Tags[parse.ParseInt(idText)] = parse.ReadScalar();
                    });
                    break;
                case "database":
                    parse.ReadObject(idText =>
                    {
                        if (parse.IsNone())
                        {
                            parse.Skip();
                            return;
                        }

                        var id = parse.ParseInt(idText);
                        state.Countries[id] = ReadCountry(parse, state, id);
                    });
                    break;
                default:
                    parse.Skip();
                    break;
            }
        });
    }

    private static CountryDraft ReadCountry(Eu5SnapshotParse parse, State state, int id)
    {
        var country = new CountryDraft { Id = id };
        parse.ReadObject(key =>
        {
            switch (key)
            {
                case "currency_data":
                    if (parse.IsNone())
                    {
                        parse.Skip();
                    }
                    else
                    {
                        ReadCurrency(parse.Value(), parse, country);
                    }

                    break;
                case "government":
                    ReadGovernment(parse, state, country);
                    break;
                case "economy":
                    var economy = parse.Value();
                    country.Income = economy.OptDouble("income", parse);
                    country.Expense = economy.OptDouble("expense", parse);
                    break;
                case "primary_culture":
                    country.CultureId = parse.ReadInt();
                    break;
                case "accepted_cultures":
                    parse.ReadObject(_ => parse.Skip(), culture => country.AcceptedCultures.Add(parse.ParseInt(culture)));
                    break;
                case "primary_religion":
                    country.ReligionId = parse.ReadInt();
                    break;
                case "researched_advances":
                    parse.ReadObject(advance =>
                    {
                        parse.Skip();
                        country.LevySources.Add(state.LevySource("advances/" + advance));
                        (state.Advances.TryGetValue(country.Id, out var known) ? known : state.Advances[country.Id] = []).Add(advance);
                    });
                    break;
                case "variables":
                    country.Variables = ReadVariables(parse, state);
                    break;
                case "timed_modifiers":
                    var timed = parse.Value();
                    country.Modifiers = ModifierNames(timed, parse);
                    if (timed.TryGet("timed_modifiers", out var modifiers))
                    {
                        ReadTimedModifiers(modifiers, parse, country);
                        ReadTimedTradeModifiers(modifiers, parse, country);
                    }

                    break;
                case "goods_export_tariffs":
                    country.ExportTariffs = ReadAmounts(parse, state);
                    break;
                case "goods_import_tariffs":
                    country.ImportTariffs = ReadAmounts(parse, state);
                    break;
                case "court_language":
                    country.CourtLanguage = state.Shared(parse.ReadScalar());
                    break;
                case "religious_aspects":
                    parse.ReadObject(_ => parse.Skip(), country.ReligiousAspects.Add);
                    break;
                case "automated_systems":
                    parse.ReadObject(_ => parse.Skip(), system => country.TradeAutomated |= system == "Trade");
                    break;
                case "capital":
                    country.Capital = parse.ReadInt();
                    break;
                case "last_months_population":
                    country.Population = People(parse.ReadDouble());
                    break;
                case "last_month_maintenance":
                    country.Maintenance = parse.Value().NamedAmounts(parse);
                    break;
                case "last_month_produced":
                    country.Produced = parse.Value().NamedAmounts(parse);
                    break;
                case "last_months_tax_income":
                case "last_months_tariff_income":
                case "last_months_subject_tax":
                case "monthly_trade_balance":
                case "last_months_burgher_tariff_revenue":
                    country.IncomeParts.Add(new Eu5NamedAmount(key, parse.ReadDouble()));
                    break;
                case "country_name":
                    var name = parse.Value();
                    country.NameKey = name.Kind == ClausewitzNodeKind.Scalar ? name.Scalar : name.OptScalar("name", parse);
                    break;
                case "great_power":
                    country.GreatPower = parse.ReadYesNo();
                    break;
                case "regional_power":
                    country.RegionalPower = parse.ReadYesNo();
                    break;
                case "great_power_rank":
                    country.GreatPowerRank = parse.ReadInt();
                    break;
                case "great_power_points":
                    country.GreatPowerPoints = parse.ReadInt();
                    break;
                case "units":
                    country.UnitCount = parse.CountScalars();
                    break;
                case "owned_subunits":
                    country.SubunitCount = parse.CountScalars();
                    break;
                case "owned_locations":
                    country.LocationCount = parse.CountScalars();
                    break;
                case "expected_army_size":
                    country.ExpectedArmySize = parse.ReadDouble();
                    break;
                case "expected_navy_size":
                    country.ExpectedNavySize = parse.ReadDouble();
                    break;
                case "max_manpower":
                    country.MaxManpower = People(parse.ReadDouble());
                    break;
                case "max_sailors":
                    country.MaxSailors = People(parse.ReadDouble());
                    break;
                case "country_type":
                    country.CountryType = parse.ReadScalar();
                    break;
                default:
                    parse.Skip();
                    break;
            }
        });

        // The game leaves out a zero maximum; without currency_data the record is incomplete, so it stays unknown.
        if (country.HasCurrency)
        {
            country.MaxManpower ??= 0;
            country.MaxSailors ??= 0;
        }

        return country;
    }

    private static void ReadCurrency(ClausewitzNode node, Eu5SnapshotParse parse, CountryDraft country)
    {
        if (node.Kind != ClausewitzNodeKind.Object)
        {
            throw parse.Error($"Expected object for 'currency_data', got {node.Kind}");
        }

        country.HasCurrency = true;
        country.Gold = node.OptDouble("gold", parse);
        country.Manpower = People(node.NonZeroDouble("manpower", parse));
        country.Sailors = People(node.NonZeroDouble("sailors", parse));
        country.Stability = node.OptDouble("stability", parse);
        country.Prestige = node.NonZeroDouble("prestige", parse);
        country.GovernmentPower = node.NonZeroDouble("government_power", parse);
        country.WarExhaustion = node.NonZeroDouble("war_exhaustion", parse);
        country.Inflation = node.NonZeroDouble("inflation", parse);
    }

    private static void ReadGovernment(Eu5SnapshotParse parse, State state, CountryDraft country)
    {
        parse.ReadObject(key =>
        {
            switch (key)
            {
                case "type":
                    country.GovernmentType = parse.ReadScalar();
                    break;
                case "ruler":
                    country.RulerId = parse.ReadInt();
                    break;
                case "active_regent":
                    country.RegentId = parse.ReadInt();
                    break;
                case "implemented_reforms":
                    foreach (var child in parse.Value().Children())
                    {
                        var name = child.OptScalar("object", parse);
                        if (name is not null)
                        {
                            country.Reforms.Add(name);
                            country.LevySources.Add(state.LevySource("government_reforms/" + name));
                        }
                    }

                    break;
                case "implemented_laws":
                    AddLevySources("laws/");
                    break;
                case "implemented_privileges":
                    AddLevySources("estate_privileges/");
                    break;
                case "societal_values":
                    foreach (var value in parse.Value().NamedAmounts(parse).Where(value => value.Amount != NoSocietalValue))
                    {
                        var side = value.Amount < 0 ? "left_modifier" : "right_modifier";
                        country.ScaledLevySources.Add(new($"societal_values/{value.Name}/{side}", Math.Abs(value.Amount) / 100));
                    }

                    break;
                default:
                    parse.Skip();
                    break;
            }
        });

        void AddLevySources(string prefix)
        {
            foreach (var name in parse.Value().Children().Select(child => child.OptScalar("object", parse)).OfType<string>())
            {
                country.LevySources.Add(state.LevySource(prefix + name));
            }
        }
    }

    private static void ReadMarkets(Eu5SnapshotParse parse, State state)
    {
        parse.ReadDatabaseEntries(id =>
        {
            var market = new MarketDraft { Id = id };
            parse.ReadObject(field =>
            {
                switch (field)
                {
                    case "center":
                        market.Center = parse.ReadInt();
                        break;
                    case "price":
                        market.FoodPrice = parse.ReadDouble();
                        break;
                    case "population":
                        market.Population = People(parse.ReadDouble());
                        break;
                    case "food":
                        market.Food = parse.ReadDouble();
                        break;
                    case "dialect":
                        market.Dialect = parse.ReadScalar();
                        break;
                    case "merchant":
                        ReadMerchant(parse, market);
                        break;
                    case "temporary":
                        ReadEventDemands(parse, market);
                        break;
                    case "goods":
                        parse.ReadObject(good =>
                        {
                            double? price = null;
                            // Left out by the game when zero, like the values read by NonZeroDouble.
                            double supply = 0, demand = 0, possible = 0, allowed = 0;
                            Dictionary<string, double>? supplied = null, demanded = null;
                            parse.ReadObject(member =>
                            {
                                switch (member)
                                {
                                    case "price":
                                        price = parse.ReadDouble();
                                        break;
                                    case "supply":
                                        supply = parse.ReadDouble();
                                        break;
                                    case "demand":
                                        demand = parse.ReadDouble();
                                        break;
                                    case "supplied":
                                        supplied = ReadAmounts(parse, state);
                                        break;
                                    case "demanded":
                                        demanded = ReadAmounts(parse, state);
                                        break;
                                    case "possible":
                                        possible = parse.ReadDouble();
                                        break;
                                    case "allowed_export_amount":
                                        allowed = parse.ReadDouble();
                                        break;
                                    default:
                                        parse.Skip();
                                        break;
                                }
                            });
                            if (price is { } p)
                            {
                                market.Goods.Add(new Eu5GoodPrice(good, p, supply, demand));
                            }

                            if (price is not null || supplied is not null || demanded is not null || possible != 0 || allowed != 0)
                            {
                                market.TradeGoods.Add(new(state.Shared(good), price, supplied, demanded, possible, allowed));
                            }
                        });
                        break;
                    default:
                        parse.Skip();
                        break;
                }
            });
            state.Markets[id] = market;
        });
    }

    private static void ReadDiplomacy(Eu5SnapshotParse parse, State state)
    {
        parse.ReadObject(key =>
        {
            switch (key)
            {
                case "scripted_mutual":
                case "scripted_oneway":
                case "dependency":
                    ReadLink(parse, state, key);
                    break;
                case "casus_belli":
                    ReadCasusBelli(parse, state);
                    break;
                default:
                    if (parse.TryParseInt(key, out var id))
                    {
                        ReadDiplomacyCountry(parse, state, id);
                    }
                    else
                    {
                        parse.Skip();
                    }

                    break;
            }
        });
    }

    private static void ReadDiplomacyCountry(Eu5SnapshotParse parse, State state, int countryId)
    {
        parse.ReadObject(key =>
        {
            switch (key)
            {
                case "rivals_2":
                    parse.ReadObject(field =>
                    {
                        if (field != "list")
                        {
                            parse.Skip();
                            return;
                        }

                        parse.ReadObject(
                            _ => parse.Skip(),
                            onUnkeyedObject: () =>
                            {
                                var node = parse.Value();
                                var rival = node.OptInt("country", parse);
                                if (rival is { } r)
                                {
                                    state.Rivals.GetOrAdd(countryId).Add(r);
                                }
                            });
                    });
                    break;
                case "relations":
                    parse.ReadObject(otherText =>
                    {
                        var other = parse.ParseInt(otherText);
                        string? disposition = null;
                        double? opinion = null;
                        string? lastWar = null;
                        parse.ReadObject(field =>
                        {
                            switch (field)
                            {
                                case "last_war":
                                    lastWar = parse.ReadScalar();
                                    break;
                                case "disposition":
                                    disposition = parse.ReadScalar();
                                    break;
                                case "timed_biases":
                                    parse.ReadObject(bias =>
                                    {
                                        if (bias != "Opinion")
                                        {
                                            parse.Skip();
                                            return;
                                        }

                                        var sum = 0d;
                                        var any = false;
                                        parse.ReadObject(
                                            _ => parse.Skip(),
                                            onUnkeyedObject: () =>
                                            {
                                                var entry = parse.Value();
                                                var value = entry.OptDouble("value", parse);
                                                if (value is { } v)
                                                {
                                                    sum += v;
                                                    any = true;
                                                }
                                            });
                                        if (any)
                                        {
                                            opinion = (opinion ?? 0) + sum;
                                        }
                                    });
                                    break;
                                default:
                                    parse.Skip();
                                    break;
                            }
                        });
                        if (lastWar is not null)
                        {
                            state.LastWars[(countryId, other)] = lastWar;
                        }

                        if (disposition is not null || opinion is not null)
                        {
                            state.Relations[(countryId, other)] = (disposition, opinion);
                        }
                    });
                    break;
                default:
                    parse.Skip();
                    break;
            }
        });
    }

    private static void ReadLink(Eu5SnapshotParse parse, State state, string kind)
    {
        var node = parse.Value();
        var first = node.OptInt("first", parse);
        var second = node.OptInt("second", parse);
        string? relation = null;
        if (node.TryGet("named_targets", out var targets))
        {
            foreach (var target in targets.Children())
            {
                if (target.TryGet("target", out var inner))
                {
                    relation = inner.OptScalar("object", parse) ?? relation;
                }
            }
        }

        if (first is { } a && second is { } b)
        {
            state.Links.Add((kind, a, b, relation));
        }
    }

    private static void ReadWars(Eu5SnapshotParse parse, State state)
    {
        parse.ReadDatabaseEntries(_ =>
        {
            WarDraft? war = null;
            parse.ReadObject(field =>
            {
                switch (field)
                {
                    case "all":
                        war ??= new WarDraft();
                        parse.ReadObject(
                            _ => parse.Skip(),
                            onUnkeyedObject: () => war.Participants.Add(ReadParticipant(parse.Value(), parse)));
                        break;
                    case "war_name":
                        war ??= new WarDraft();
                        war.Name = ReadWarName(parse);
                        break;
                    case "has_civil_war":
                        war ??= new WarDraft();
                        war.CivilWar = parse.ReadYesNo();
                        break;
                    case "original_attacker":
                        war ??= new WarDraft();
                        war.OriginalAttacker = parse.ReadInt();
                        break;
                    case "original_attacker_target":
                        war ??= new WarDraft();
                        war.OriginalDefender = parse.ReadInt();
                        break;
                    case "attacker_score":
                        war ??= new WarDraft();
                        war.AttackerScore = parse.ReadDouble();
                        break;
                    case "defender_score":
                        war ??= new WarDraft();
                        war.DefenderScore = parse.ReadDouble();
                        break;
                    default:
                        parse.Skip();
                        break;
                }
            });
            if (war is { Participants.Count: > 0 })
            {
                if (war.Name.Length == 0)
                {
                    throw parse.Error("war is missing war_name");
                }

                state.Wars.Add(war);
            }
        });
    }

    private static string ReadWarName(Eu5SnapshotParse parse)
    {
        var node = parse.Value();
        if (node.Kind == ClausewitzNodeKind.Scalar)
        {
            return node.Scalar;
        }

        return node.OptScalar("name", parse)
            ?? throw parse.Error("war_name is missing name");
    }

    private static WarParticipantDraft ReadParticipant(ClausewitzNode node, Eu5SnapshotParse parse)
    {
        IReadOnlyList<Eu5NamedAmount> score = [];
        string? side = null;
        if (node.TryGet("all_history", out var history))
        {
            foreach (var entry in history.Children())
            {
                if (entry.TryGet("request", out var request))
                {
                    side ??= request.OptScalar("side", parse);
                }

                if (entry.TryGet("joined", out var joined) && joined.TryGet("score", out var scoreNode))
                {
                    score = scoreNode.NamedAmounts(parse);
                }
            }
        }

        return new WarParticipantDraft(
            node.OptInt("country", parse) ?? throw parse.Error("war participant is missing country"),
            side,
            node.OptScalar("status", parse),
            score);
    }

    private static void ReadLocations(Eu5SnapshotParse parse, State state)
    {
        parse.ReadObject(key =>
        {
            if (key != "locations")
            {
                parse.Skip();
                return;
            }

            parse.ReadObject(idText =>
            {
                if (parse.IsNone())
                {
                    parse.Skip();
                    return;
                }

                var id = parse.ParseInt(idText);
                int? owner = null, controller = null, market = null, provinceId = null;
                uint? province = null;
                double possibleTax = 0, control = 0, development = 0, access = 0, maxRgo = 0, population = 0, rgo = 0;
                string rank = "rural_settlement";
                string? raw = null;
                var unemployed = new Dictionary<string, double>(StringComparer.Ordinal);
                List<uint> pops = [];
                parse.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "market":
                            market = parse.ReadInt();
                            state.LocationMarket[id] = market.Value;
                            break;
                        case "owner":
                            owner = parse.ReadInt();
                            break;
                        case "possible_tax":
                            possibleTax = parse.ReadDouble();
                            break;
                        case "controller":
                            controller = parse.ReadInt();
                            break;
                        case "province":
                            province = parse.ParseId(parse.ReadScalar());
                            provinceId = (int)province.Value;
                            break;
                        case "control":
                            control = parse.ReadDouble();
                            break;
                        case "rank":
                            rank = parse.ReadScalar();
                            break;
                        case "development":
                            development = parse.ReadDouble();
                            break;
                        case "market_access":
                            access = parse.ReadDouble();
                            break;
                        case "raw_material":
                            raw = parse.ReadScalar();
                            break;
                        case "max_raw_material_workers":
                            maxRgo = parse.ReadDouble();
                            break;
                        case "population":
                            parse.ReadObject(member =>
                            {
                                if (member == "pops")
                                    parse.ReadObject(_ => parse.Skip(), pop => pops.Add(parse.ParseId(pop)));
                                else if (member == "pop_stats")
                                    ReadPopStats(parse, unemployed, ref population, ref rgo);
                                else
                                    parse.Skip();
                            });
                            break;
                        default:
                            parse.Skip();
                            break;
                    }
                });
                state.Locations.Add(new(id, possibleTax, owner));
                if (market is { } marketId)
                    state.ProductionLocations.Add(new(id, marketId, rank, development, population, access, maxRgo, unemployed, rgo, owner, raw, provinceId));
                if (owner is { } ownerId && pops.Count > 0)
                {
                    state.LevyLocations.Add(new(ownerId, controller, province, control, pops));
                }
            });
        });
    }

    private static Eu5Snapshot Build(State state, Eu5SnapshotParse parse)
    {
        if (state.Tags.Count == 0)
        {
            throw new InvalidDataException("countries.tags was missing.");
        }

        if (state.PlayedCountryId is not { } playerId)
        {
            throw new InvalidDataException("played_country.country was missing.");
        }

        if (!state.Countries.TryGetValue(playerId, out var playerCountry))
        {
            throw new InvalidDataException($"Player country {playerId} was not in countries.database.");
        }

        var tag = TagOf(state, playerId, parse);
        var debt = 0d;
        var loans = 0;
        foreach (var loan in state.Loans.Where(l => l.Borrower == playerId))
        {
            debt += loan.Amount;
            loans++;
        }

        var player = new Eu5PlayerCountry(
            tag,
            playerId,
            new Eu5Government(
                playerCountry.Reforms,
                playerCountry.GovernmentType,
                Character(state, playerCountry.RulerId),
                Character(state, playerCountry.RegentId),
                playerCountry.GovernmentPower),
            new Eu5Finances(
                playerCountry.IncomeParts,
                playerCountry.Maintenance,
                state.HasLoanDatabase ? loans : null,
                playerCountry.Gold,
                playerCountry.Income,
                playerCountry.Expense,
                state.HasLoanDatabase ? debt : null,
                playerCountry.Inflation),
            new Eu5Military(
                playerCountry.UnitCount,
                playerCountry.SubunitCount,
                playerCountry.Manpower,
                playerCountry.MaxManpower,
                playerCountry.Sailors,
                playerCountry.MaxSailors,
                playerCountry.ExpectedArmySize,
                playerCountry.ExpectedNavySize,
                playerCountry.WarExhaustion,
                ArmyOf(state, playerId)),
            playerCountry.LocationCount,
            playerCountry.GreatPower,
            playerCountry.Produced,
            Lookup(state.Religions, playerCountry.ReligionId),
            Lookup(state.Cultures, playerCountry.CultureId),
            playerCountry.Population,
            playerCountry.Stability,
            playerCountry.Prestige,
            playerCountry.GreatPowerRank);

        var rivalIds = state.Rivals.GetValueOrDefault(playerId) ?? [];
        var allies = new List<Eu5TaggedCountry>();
        var subjects = new List<Eu5Subject>();
        Eu5TaggedCountry? overlord = null;
        foreach (var (kind, first, second, relation) in state.Links)
        {
            if (kind == "dependency")
            {
                if (first == playerId)
                {
                    subjects.Add(new Eu5Subject(TagOf(state, second, parse), second, relation ?? "subject"));
                }
                else if (second == playerId)
                {
                    overlord = new Eu5TaggedCountry(TagOf(state, first, parse), first);
                }
            }
            else if (kind == "scripted_mutual" && relation == "alliance")
            {
                if (first == playerId)
                {
                    allies.Add(new Eu5TaggedCountry(TagOf(state, second, parse), second));
                }
                else if (second == playerId)
                {
                    allies.Add(new Eu5TaggedCountry(TagOf(state, first, parse), first));
                }
            }
        }

        var relationIds = rivalIds.Concat(allies.Select(a => a.CountryId)).Concat(subjects.Select(s => s.CountryId)).ToHashSet();
        if (overlord is { } o)
        {
            relationIds.Add(o.CountryId);
        }

        var relations = relationIds.Select(id =>
        {
            state.Relations.TryGetValue((playerId, id), out var rel);
            return new Eu5Relation(TagOf(state, id, parse), id, rel.Disposition, rel.Opinion);
        }).ToArray();

        var wars = state.Wars
            .Where(w => w.Participants.Any(p => p.CountryId == playerId && p.Status == "Active"))
            .Select(w => new Eu5War(
                w.Name,
                w.Participants.Where(p => p.Status == "Active").Select(p =>
                {
                    var sum = p.Score.Count == 0 ? (double?)null : p.Score.Sum(s => s.Amount);
                    return new Eu5WarParticipant(TagOf(state, p.CountryId, parse), p.CountryId, p.Score, p.Side, p.Status, sum);
                }).ToArray(),
                w.OriginalAttacker is { } atk ? TagOf(state, atk, parse) : null,
                w.OriginalDefender is { } def ? TagOf(state, def, parse) : null,
                w.AttackerScore,
                w.DefenderScore))
            .ToArray();

        var estates = state.Estates
            .Where(e => e.CountryId == playerId && e.Exists != false && e.Satisfaction is not null)
            .Select(e => new Eu5Estate(e.Type, e.Satisfaction, e.WealthImpact, e.Gold, e.Exists))
            .ToArray();

        Eu5Market? market = null;
        if (playerCountry.Capital is { } cap && state.LocationMarket.TryGetValue(cap, out var marketId) &&
            state.Markets.TryGetValue(marketId, out var draft))
        {
            market = new Eu5Market(marketId, draft.Goods, draft.Center, draft.FoodPrice, draft.Population);
        }

        var rivalSet = rivalIds.ToHashSet();
        var atWar = AtWarWith(wars, playerId);
        var others = state.Countries.Values
            .Where(c => c.Id != playerId && c.LocationCount > 0)
            .Select(c => new Eu5CountrySummary(
                TagOf(state, c.Id, parse),
                c.Id,
                c.LocationCount,
                rivalSet.Contains(c.Id),
                atWar.Contains(c.Id),
                c.Gold,
                c.Population,
                c.ExpectedArmySize,
                c.ExpectedNavySize,
                ArmyOf(state, c.Id)))
            .ToArray();

        return new Eu5Snapshot(
            SchemaVersion,
            new Eu5SnapshotMetadata(
                state.Date,
                state.GameVersion,
                state.PlaythroughName,
                state.PlaythroughId,
                state.SaveLabel,
                state.PlayerName,
                state.Ironman),
            player,
            new Eu5Diplomacy(
                allies,
                subjects,
                rivalIds.Select(id => new Eu5TaggedCountry(TagOf(state, id, parse), id)).ToArray(),
                relations,
                overlord),
            wars,
            estates,
            others,
            market);
    }

    private static Eu5World BuildWorld(State state, Eu5SnapshotParse parse)
    {
        var trade = BuildTrade(state, parse);
        return new(
        SchemaVersion,
        state.HasPlayset,
        state.LocationNames,
        state.Locations,
        state.Countries.Values
            .Select(c => new Eu5WorldCountry(c.Id, TagOf(state, c.Id, parse), c.GreatPower, c.RegionalPower, c.GreatPowerPoints, c.GreatPowerRank, c.Manpower, c.NameKey))
            .ToArray(),
        state.Links.Where(link => link.Kind == "dependency").Select(link => new Eu5Dependency(link.First, link.Second, link.Relation ?? throw parse.Error($"dependency of {link.Second} is missing its subject type"))).ToArray(),
        BuildDiplomacy(state),
        state.GameCodeHash,
        BuildLevies(state),
        trade,
        BuildProduction(state));
    }

    private static HashSet<int> AtWarWith(IReadOnlyList<Eu5War> wars, int playerId)
    {
        var ids = new HashSet<int>();
        foreach (var war in wars)
        {
            var player = war.Participants.First(p => p.CountryId == playerId);
            foreach (var other in war.Participants)
            {
                if (other.CountryId == playerId)
                {
                    continue;
                }

                if (player.Side is null || other.Side is null || other.Side != player.Side)
                {
                    ids.Add(other.CountryId);
                }
            }
        }

        return ids;
    }

    private static Eu5Ruler? Character(State state, int? id)
    {
        if (id is not { } characterId)
        {
            return null;
        }

        state.Characters.TryGetValue(characterId, out var names);
        return new Eu5Ruler(characterId, names.First, names.Last);
    }

    private static string TagOf(State state, int id, Eu5SnapshotParse parse)
    {
        if (state.Tags.TryGetValue(id, out var tag))
        {
            return tag;
        }

        throw parse.Error($"Country id {id} is missing from countries.tags");
    }

    private static string? Lookup(Dictionary<int, string> map, int? id) =>
        id is { } value && map.TryGetValue(value, out var name) ? name : null;

    private sealed partial class State
    {
        public string Date { get; set; } = "";
        public string GameVersion { get; set; } = "";
        public string PlaythroughName { get; set; } = "";
        public string PlaythroughId { get; set; } = "";
        public string SaveLabel { get; set; } = "";
        public string PlayerName { get; set; } = "";
        public bool? Ironman { get; set; }
        public string? GameCodeHash { get; set; }
        public bool HasPlayset { get; set; }
        public List<string> LocationNames { get; } = [];
        public List<Eu5WorldLocation> Locations { get; } = [];
        public int? PlayedCountryId { get; set; }
        public Dictionary<int, string> Tags { get; } = new();
        public Dictionary<int, string> Cultures { get; } = new();
        public Dictionary<int, string> Religions { get; } = new();
        public Dictionary<int, (string? First, string? Last)> Characters { get; } = new();
        public bool HasLoanManager { get; set; }
        public bool HasLoanDatabase { get; set; }
        public List<(int Borrower, double Amount)> Loans { get; } = [];
        public List<EstateDraft> Estates { get; } = [];
        public Dictionary<int, CountryDraft> Countries { get; } = new();
        public Dictionary<int, MarketDraft> Markets { get; } = new();
        public Dictionary<int, List<int>> Rivals { get; } = new();
        public List<(string Kind, int First, int Second, string? Relation)> Links { get; } = [];
        public Dictionary<(int From, int To), (string? Disposition, double? Opinion)> Relations { get; } = new();
        public List<WarDraft> Wars { get; } = [];
        public Dictionary<int, int> LocationMarket { get; } = new();
        public Dictionary<int, List<string>> Advances { get; } = new();
        public List<Eu5ProductionLocation> ProductionLocations { get; } = [];
        public List<Eu5ProductionBuilding> Buildings { get; } = [];
    }

    private sealed partial class CountryDraft
    {
        public int Id { get; set; }
        public string CountryType { get; set; } = "";
        public bool HasCurrency { get; set; }
        public double? Gold { get; set; }
        public double? Manpower { get; set; }
        public double? MaxManpower { get; set; }
        public double? Sailors { get; set; }
        public double? MaxSailors { get; set; }
        public double? Stability { get; set; }
        public double? Prestige { get; set; }
        public double? GovernmentPower { get; set; }
        public double? Income { get; set; }
        public double? Expense { get; set; }
        public double? Population { get; set; }
        public double? ExpectedArmySize { get; set; }
        public double? ExpectedNavySize { get; set; }
        public double? WarExhaustion { get; set; }
        public double? Inflation { get; set; }
        public string? GovernmentType { get; set; }
        public List<string> Reforms { get; } = [];
        public int? RulerId { get; set; }
        public int? RegentId { get; set; }
        public string? NameKey { get; set; }
        public List<string> Variables { get; set; } = [];
        public string[] Modifiers { get; set; } = [];
        public int? Capital { get; set; }
        public int? CultureId { get; set; }
        public int? ReligionId { get; set; }
        public HashSet<int> AcceptedCultures { get; } = [];
        public List<int> LevySources { get; } = [];
        public List<Eu5NamedAmount> ScaledLevySources { get; } = [];
        public int UnitCount { get; set; }
        public int SubunitCount { get; set; }
        public int LocationCount { get; set; }
        public bool GreatPower { get; set; }
        public int? GreatPowerRank { get; set; }
        public int GreatPowerPoints { get; set; }
        public bool RegionalPower { get; set; }
        public IReadOnlyList<Eu5NamedAmount> Maintenance { get; set; } = [];
        public IReadOnlyList<Eu5NamedAmount> Produced { get; set; } = [];
        public List<Eu5NamedAmount> IncomeParts { get; } = [];
    }

    private sealed record EstateDraft(string Type, int CountryId, double? Satisfaction, double? WealthImpact, double? Gold, bool? Exists);

    private sealed partial class MarketDraft
    {
        public int Id { get; set; }
        public int? Center { get; set; }
        public double? FoodPrice { get; set; }
        public double? Population { get; set; }
        public List<Eu5GoodPrice> Goods { get; } = [];
    }

    private sealed class WarDraft
    {
        public string Name { get; set; } = "";
        public int? OriginalAttacker { get; set; }
        public bool CivilWar { get; set; }
        public int? OriginalDefender { get; set; }
        public double? AttackerScore { get; set; }
        public double? DefenderScore { get; set; }
        public List<WarParticipantDraft> Participants { get; } = [];
    }

    private sealed record WarParticipantDraft(int CountryId, string? Side, string? Status, IReadOnlyList<Eu5NamedAmount> Score);
}

internal static class Eu5Dict
{
    public static List<int> GetOrAdd(this Dictionary<int, List<int>> map, int key)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }

        return list;
    }
}
