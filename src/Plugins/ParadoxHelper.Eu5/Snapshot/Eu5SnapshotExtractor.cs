using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Snapshot;

public sealed class Eu5SnapshotExtractor
{
    public const int SchemaVersion = 1;

    public Eu5Snapshot Extract(TextReader meltedText)
    {
        ArgumentNullException.ThrowIfNull(meltedText);
        using var reader = new ClausewitzReader(meltedText, leaveOpen: true);
        var scan = new Eu5ClausewitzScan(reader);
        var state = new State();
        scan.SkipSavHeader();
        while (scan.TryReadTopLevelKey(out var key))
        {
            switch (key)
            {
                case "metadata":
                    ReadMetadata(scan, state);
                    break;
                case "ironman_manager":
                    ReadIronman(scan, state);
                    break;
                case "loan_manager":
                    ReadLoans(scan, state);
                    break;
                case "culture_manager":
                    ReadCultures(scan, state);
                    break;
                case "character_db":
                    ReadCharacters(scan, state);
                    break;
                case "religion_manager":
                    ReadReligions(scan, state);
                    break;
                case "estate_manager":
                    ReadEstates(scan, state);
                    break;
                case "countries":
                    ReadCountries(scan, state);
                    break;
                case "market_manager":
                    ReadMarkets(scan, state);
                    break;
                case "diplomacy_manager":
                    ReadDiplomacy(scan, state);
                    break;
                case "war_manager":
                    ReadWars(scan, state);
                    break;
                case "locations":
                    ReadLocations(scan, state);
                    break;
                case "played_country":
                    ReadPlayedCountry(scan, state);
                    break;
                default:
                    scan.SkipValue();
                    break;
            }
        }

        return Build(state);
    }

    private static void ReadMetadata(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            switch (key)
            {
                case "date":
                    state.Date = scan.ReadScalar();
                    break;
                case "version":
                    state.GameVersion = scan.ReadScalar();
                    break;
                case "playthrough_name":
                    state.PlaythroughName = scan.ReadScalar();
                    break;
                case "playthrough_id":
                    state.PlaythroughId = scan.ReadScalar();
                    break;
                case "save_label":
                    state.SaveLabel = scan.ReadScalar();
                    break;
                case "player_country_name":
                    state.PlayerName = scan.ReadScalar();
                    break;
                case "flag":
                    state.PlayerTag = TagFromFlag(scan.ReadScalar());
                    break;
                default:
                    scan.SkipValue();
                    break;
            }
        });
    }

    private static void ReadIronman(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key is "ironman" or "is_ironman")
            {
                state.Ironman = scan.ReadYesNo();
            }
            else
            {
                scan.SkipValue();
            }
        });
    }

    private static void ReadLoans(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key != "database")
            {
                scan.SkipValue();
                return;
            }

            scan.ReadObject(id =>
            {
                if (scan.IsNoneValue())
                {
                    scan.SkipValue();
                    return;
                }

                int? borrower = null;
                double amount = 0;
                scan.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "amount":
                            amount = scan.ReadDouble();
                            break;
                        case "borrower":
                            borrower = scan.ReadIntOrNull();
                            break;
                        default:
                            scan.SkipValue();
                            break;
                    }
                });
                if (borrower is { } idValue)
                {
                    state.Loans.Add((idValue, amount));
                }
            });
        });
    }

    private static void ReadCultures(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key != "database")
            {
                scan.SkipValue();
                return;
            }

            scan.ReadObject(idText =>
            {
                if (!scan.TryParseInt(idText, out var id) || scan.IsNoneValue())
                {
                    scan.SkipValue();
                    return;
                }

                string? name = null;
                scan.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "culture_definition":
                            name = scan.ReadScalar();
                            break;
                        case "name":
                            name ??= scan.ReadScalar();
                            break;
                        default:
                            scan.SkipValue();
                            break;
                    }
                });
                if (name is not null)
                {
                    state.Cultures[id] = name;
                }
            });
        });
    }

    private static void ReadReligions(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key != "database")
            {
                scan.SkipValue();
                return;
            }

            scan.ReadObject(idText =>
            {
                if (!scan.TryParseInt(idText, out var id) || scan.IsNoneValue())
                {
                    scan.SkipValue();
                    return;
                }

                string? name = null;
                scan.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "key":
                        case "name":
                        case "definition":
                            name ??= scan.ReadScalar();
                            break;
                        default:
                            scan.SkipValue();
                            break;
                    }
                });
                if (name is not null)
                {
                    state.Religions[id] = name;
                }
            });
        });
    }

    private static void ReadCharacters(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key != "database")
            {
                scan.SkipValue();
                return;
            }

            scan.ReadObject(idText =>
            {
                if (!scan.TryParseInt(idText, out var id) || scan.IsNoneValue())
                {
                    scan.SkipValue();
                    return;
                }

                string first = "";
                string last = "";
                var dead = false;
                scan.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "first_name":
                            first = scan.ReadScalar();
                            break;
                        case "last_name":
                            last = scan.ReadScalar();
                            break;
                        case "death_data":
                            dead = true;
                            scan.SkipValue();
                            break;
                        default:
                            scan.SkipValue();
                            break;
                    }
                });
                if (!dead)
                {
                    state.Characters[id] = (first, last);
                }
            });
        });
    }

    private static void ReadEstates(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key != "database")
            {
                scan.SkipValue();
                return;
            }

            scan.ReadObject(idText =>
            {
                if (scan.IsNoneValue())
                {
                    scan.SkipValue();
                    return;
                }

                var estate = new EstateDraft();
                scan.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "estate_type":
                            estate.Type = scan.ReadScalar();
                            break;
                        case "country":
                            estate.CountryId = scan.ReadInt();
                            break;
                        case "satisfaction":
                            estate.Satisfaction = scan.ReadDouble();
                            break;
                        case "wealth_impact":
                            estate.WealthImpact = scan.ReadDoubleOrNull();
                            break;
                        case "gold":
                            estate.Gold = scan.ReadDoubleOrNull();
                            break;
                        case "existence":
                            estate.Exists = scan.ReadYesNo();
                            break;
                        default:
                            scan.SkipValue();
                            break;
                    }
                });
                state.Estates.Add(estate);
            });
        });
    }

    private static void ReadCountries(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            switch (key)
            {
                case "tags":
                    state.Tags = scan.ReadIntToScalarMap();
                    if (state.PlayerTag.Length > 0)
                    {
                        foreach (var pair in state.Tags)
                        {
                            if (string.Equals(pair.Value, state.PlayerTag, StringComparison.OrdinalIgnoreCase))
                            {
                                state.PlayerId = pair.Key;
                                break;
                            }
                        }
                    }

                    break;
                case "database":
                    scan.ReadObject(idText =>
                    {
                        if (!scan.TryParseInt(idText, out var id) || scan.IsNoneValue())
                        {
                            scan.SkipValue();
                            return;
                        }

                        state.Countries[id] = ReadCountry(scan, id);
                    });
                    break;
                default:
                    scan.SkipValue();
                    break;
            }
        });
    }

    private static CountryDraft ReadCountry(Eu5ClausewitzScan scan, int id)
    {
        var country = new CountryDraft { Id = id };
        scan.ReadObject(key =>
        {
            switch (key)
            {
                case "country_name":
                case "flag":
                case "original_tag":
                {
                    var tag = scan.ReadScalarOrNamedObject();
                    if (tag.Length > 0)
                    {
                        country.Tag = tag;
                    }

                    break;
                }
                case "country_type":
                    country.CountryType = scan.ReadOptionalScalar() ?? country.CountryType;
                    break;
                case "currency_data":
                    scan.ReadObject(field =>
                    {
                        switch (field)
                        {
                            case "gold":
                                country.Gold = scan.ReadDoubleOrNull();
                                break;
                            case "manpower":
                                country.Manpower = scan.ReadDoubleOrNull();
                                break;
                            case "sailors":
                                country.Sailors = scan.ReadDoubleOrNull();
                                break;
                            case "stability":
                                country.Stability = scan.ReadDoubleOrNull();
                                break;
                            case "prestige":
                                country.Prestige = scan.ReadDoubleOrNull();
                                break;
                            case "government_power":
                                country.GovernmentPower = scan.ReadDoubleOrNull();
                                break;
                            case "war_exhaustion":
                                country.WarExhaustion = scan.ReadDoubleOrNull();
                                break;
                            case "inflation":
                                country.Inflation = scan.ReadDoubleOrNull();
                                break;
                            default:
                                scan.SkipValue();
                                break;
                        }
                    });
                    break;
                case "government":
                    scan.ReadObject(field =>
                    {
                        switch (field)
                        {
                            case "type":
                                country.GovernmentType = scan.ReadOptionalScalar() ?? country.GovernmentType;
                                break;
                            case "active_regent":
                                country.RegentId = scan.ReadIntOrNull();
                                break;
                            case "implemented_reforms":
                                scan.ReadObject(
                                    _ => scan.SkipValue(),
                                    onUnkeyedObject: () =>
                                    {
                                        scan.ReadObject(reformKey =>
                                        {
                                            if (reformKey == "object")
                                            {
                                                country.Reforms.Add(scan.ReadScalar());
                                            }
                                            else
                                            {
                                                scan.SkipValue();
                                            }
                                        });
                                    });
                                break;
                            default:
                                scan.SkipValue();
                                break;
                        }
                    });
                    break;
                case "economy":
                    scan.ReadObject(field =>
                    {
                        switch (field)
                        {
                            case "income":
                                country.Income = scan.ReadDoubleOrNull();
                                break;
                            case "expense":
                                country.Expense = scan.ReadDoubleOrNull();
                                break;
                            default:
                                scan.SkipValue();
                                break;
                        }
                    });
                    break;
                case "primary_culture":
                    country.CultureId = scan.ReadIntOrNull();
                    break;
                case "primary_religion":
                    country.ReligionId = scan.ReadIntOrNull();
                    break;
                case "capital":
                    country.Capital = scan.ReadIntOrNull();
                    break;
                case "last_months_population":
                    country.Population = scan.ReadDoubleOrNull();
                    break;
                case "last_month_maintenance":
                    country.ExpenseBreakdown = scan.ReadNamedAmounts();
                    break;
                case "last_month_produced":
                    country.ProducedGoods = scan.ReadNamedAmounts();
                    break;
                case "great_power":
                    country.GreatPower = scan.ReadYesNo();
                    break;
                case "great_power_rank":
                    country.GreatPowerRank = scan.ReadIntOrNull();
                    break;
                case "units":
                    country.UnitCount = scan.CountUnkeyedScalarsInObject();
                    break;
                case "owned_subunits":
                    country.SubunitCount = scan.CountUnkeyedScalarsInObject();
                    break;
                case "owned_locations":
                    country.LocationCount = scan.CountUnkeyedScalarsInObject();
                    break;
                case "amount_of_location_rank":
                    var ranks = 0;
                    scan.ReadObject(_ =>
                    {
                        ranks += scan.ReadIntOrNull() ?? 0;
                    });
                    if (country.LocationCount == 0)
                    {
                        country.LocationCount = ranks;
                    }

                    break;
                case "expected_army_size":
                    country.ExpectedArmySize = scan.ReadDoubleOrNull();
                    break;
                case "expected_navy_size":
                    country.ExpectedNavySize = scan.ReadDoubleOrNull();
                    break;
                case "max_manpower":
                    country.MaxManpower = scan.ReadDoubleOrNull();
                    break;
                case "max_sailors":
                    country.MaxSailors = scan.ReadDoubleOrNull();
                    break;
                default:
                    scan.SkipValue();
                    break;
            }
        });
        return country;
    }

    private static void ReadMarkets(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key != "database")
            {
                scan.SkipValue();
                return;
            }

            scan.ReadObject(idText =>
            {
                if (!scan.TryParseInt(idText, out var id) || scan.IsNoneValue())
                {
                    scan.SkipValue();
                    return;
                }

                var market = new MarketDraft { Id = id };
                scan.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "center":
                            market.Center = scan.ReadIntOrNull();
                            break;
                        case "price":
                            market.Price = scan.ReadDoubleOrNull();
                            break;
                        case "population":
                            market.Population = scan.ReadDoubleOrNull();
                            break;
                        default:
                            scan.SkipValue();
                            break;
                    }
                });
                state.Markets[id] = market;
            });
        });
    }

    private static void ReadDiplomacy(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            switch (key)
            {
                case "scripted_mutual":
                case "scripted_oneway":
                case "dependency":
                    ReadScriptedLink(scan, state, key);
                    break;
                default:
                    if (scan.TryParseInt(key, out var countryId))
                    {
                        ReadDiplomacyCountry(scan, state, countryId);
                    }
                    else
                    {
                        scan.SkipValue();
                    }

                    break;
            }
        });
    }

    private static void ReadDiplomacyCountry(Eu5ClausewitzScan scan, State state, int countryId)
    {
        var isPlayer = state.PlayerId is { } player && player == countryId;
        if (!isPlayer)
        {
            scan.SkipValue();
            return;
        }

        scan.ReadObject(key =>
        {
            switch (key)
            {
                case "rivals_2":
                    scan.ReadObject(field =>
                    {
                        if (field != "list")
                        {
                            scan.SkipValue();
                            return;
                        }

                        scan.ReadObject(
                            _ => scan.SkipValue(),
                            onUnkeyedObject: () =>
                            {
                                scan.ReadObject(entryKey =>
                                {
                                    if (entryKey == "country")
                                    {
                                        var rivalId = scan.ReadIntOrNull();
                                        if (rivalId is { } id)
                                        {
                                            state.RivalIds.Add(id);
                                        }
                                    }
                                    else
                                    {
                                        scan.SkipValue();
                                    }
                                });
                            });
                    });
                    break;
                case "relations":
                    scan.ReadObject(otherIdText =>
                    {
                        if (!scan.TryParseInt(otherIdText, out var otherId))
                        {
                            scan.SkipValue();
                            return;
                        }

                        string? disposition = null;
                        var opinion = 0d;
                        scan.ReadObject(field =>
                        {
                            switch (field)
                            {
                                case "disposition":
                                    disposition = scan.ReadScalar();
                                    break;
                                case "timed_biases":
                                    scan.ReadObject(bias =>
                                    {
                                        if (bias != "Opinion")
                                        {
                                            scan.SkipValue();
                                            return;
                                        }

                                        scan.ReadObject(
                                            _ => scan.SkipValue(),
                                            onUnkeyedObject: () =>
                                            {
                                                scan.ReadObject(entryKey =>
                                                {
                                                    if (entryKey == "value")
                                                    {
                                                        opinion += scan.ReadDoubleOrNull() ?? 0;
                                                    }
                                                    else
                                                    {
                                                        scan.SkipValue();
                                                    }
                                                });
                                            });
                                    });
                                    break;
                                default:
                                    scan.SkipValue();
                                    break;
                            }
                        });
                        state.Relations[otherId] = (disposition, opinion);
                    });
                    break;
                default:
                    scan.SkipValue();
                    break;
            }
        });
    }

    private static void ReadScriptedLink(Eu5ClausewitzScan scan, State state, string kind)
    {
        int? first = null;
        int? second = null;
        string? relation = null;
        scan.ReadObject(key =>
        {
            switch (key)
            {
                case "first":
                    first = scan.ReadIntOrNull();
                    break;
                case "second":
                    second = scan.ReadIntOrNull();
                    break;
                case "named_targets":
                    scan.ReadObject(
                        _ => scan.SkipValue(),
                        onUnkeyedObject: () =>
                        {
                            scan.ReadObject(entryKey =>
                            {
                                if (entryKey == "target")
                                {
                                    scan.ReadObject(targetKey =>
                                    {
                                        if (targetKey == "object")
                                        {
                                            relation = scan.ReadScalar();
                                        }
                                        else
                                        {
                                            scan.SkipValue();
                                        }
                                    });
                                }
                                else
                                {
                                    scan.SkipValue();
                                }
                            });
                        });
                    break;
                default:
                    scan.SkipValue();
                    break;
            }
        });

        if (first is null || second is null || state.PlayerId is not { } player)
        {
            return;
        }

        if (kind == "dependency")
        {
            var type = relation ?? "subject";
            if (first == player)
            {
                state.SubjectIds.Add((second.Value, type));
            }
            else if (second == player)
            {
                state.OverlordId = first;
            }
        }
        else if (kind == "scripted_mutual"
                 && relation == "alliance"
                 && (first == player || second == player))
        {
            var other = first == player ? second.Value : first.Value;
            state.AllyIds.Add(other);
        }
    }

    private static void ReadWars(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key != "database")
            {
                scan.SkipValue();
                return;
            }

            scan.ReadObject(_ =>
            {
                if (scan.IsNoneValue())
                {
                    scan.SkipValue();
                    return;
                }

                WarDraft? war = null;
                scan.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "all":
                            war ??= new WarDraft();
                            ReadWarParticipants(scan, war);
                            break;
                        case "war_name":
                            war ??= new WarDraft();
                            scan.ReadObject(nameKey =>
                            {
                                if (nameKey == "name")
                                {
                                    war.Name = scan.ReadScalar();
                                }
                                else
                                {
                                    scan.SkipValue();
                                }
                            });
                            break;
                        case "original_attacker":
                            war ??= new WarDraft();
                            war.OriginalAttacker = scan.ReadIntOrNull();
                            break;
                        default:
                            scan.SkipValue();
                            break;
                    }
                });
                if (war is { Participants.Count: > 0 } &&
                    state.PlayerId is { } player &&
                    war.Participants.Any(p => p.CountryId == player &&
                                              (p.Status is null || p.Status == "Active")))
                {
                    state.Wars.Add(war);
                }
            });
        });
    }

    private static void ReadWarParticipants(Eu5ClausewitzScan scan, WarDraft war)
    {
        scan.ReadObject(
            _ => scan.SkipValue(),
            onUnkeyedObject: () =>
            {
                var participant = new WarParticipantDraft();
                scan.ReadObject(field =>
                {
                    switch (field)
                    {
                        case "country":
                            participant.CountryId = scan.ReadInt();
                            break;
                        case "status":
                            participant.Status = scan.ReadScalar();
                            break;
                        case "all_history":
                            scan.ReadObject(
                                _ => scan.SkipValue(),
                                onUnkeyedObject: () =>
                                {
                                    scan.ReadObject(histKey =>
                                    {
                                        switch (histKey)
                                        {
                                            case "request":
                                                scan.ReadObject(reqKey =>
                                                {
                                                    if (reqKey == "side")
                                                    {
                                                        participant.Side ??= scan.ReadScalar();
                                                    }
                                                    else
                                                    {
                                                        scan.SkipValue();
                                                    }
                                                });
                                                break;
                                            case "joined":
                                                scan.ReadObject(joinKey =>
                                                {
                                                    if (joinKey == "score")
                                                    {
                                                        scan.ReadObject(scoreKey =>
                                                        {
                                                            if (scoreKey == "JoiningWar")
                                                            {
                                                                participant.Participation = scan.ReadDoubleOrNull();
                                                            }
                                                            else
                                                            {
                                                                scan.SkipValue();
                                                            }
                                                        });
                                                    }
                                                    else
                                                    {
                                                        scan.SkipValue();
                                                    }
                                                });
                                                break;
                                            default:
                                                scan.SkipValue();
                                                break;
                                        }
                                    });
                                });
                            break;
                        default:
                            scan.SkipValue();
                            break;
                    }
                });
                if (participant.CountryId != 0)
                {
                    war.Participants.Add(participant);
                }
            });
    }

    private static void ReadLocations(Eu5ClausewitzScan scan, State state)
    {
        var capital = state.PlayerId is { } pid && state.Countries.TryGetValue(pid, out var country)
            ? country.Capital
            : null;
        scan.ReadObject(key =>
        {
            if (key != "locations")
            {
                scan.SkipValue();
                return;
            }

            scan.ReadObject(idText =>
            {
                if (!scan.TryParseInt(idText, out var id) || capital is not { } cap || id != cap || scan.IsNoneValue())
                {
                    scan.SkipValue();
                    return;
                }

                scan.ReadObject(field =>
                {
                    if (field == "market")
                    {
                        state.PlayerMarketId = scan.ReadIntOrNull();
                    }
                    else
                    {
                        scan.SkipValue();
                    }
                });
            });
        });
    }

    private static void ReadPlayedCountry(Eu5ClausewitzScan scan, State state)
    {
        scan.ReadObject(key =>
        {
            if (key == "country")
            {
                state.PlayedCountryId = scan.ReadIntOrNull();
                if (state.PlayerId is null)
                {
                    state.PlayerId = state.PlayedCountryId;
                }
            }
            else
            {
                scan.SkipValue();
            }
        });
    }

    private static Eu5Snapshot Build(State state)
    {
        var playerId = state.PlayerId ?? state.PlayedCountryId
            ?? throw new InvalidDataException("Player country id was not found in tags, flag, or played_country.");
        if (!state.Countries.TryGetValue(playerId, out var playerCountry))
        {
            throw new InvalidDataException($"Player country {playerId} was not found in countries.database.");
        }

        var tag = playerCountry.Tag.Length > 0 ? playerCountry.Tag : state.PlayerTag;
        if (tag.Length == 0 && state.Tags.TryGetValue(playerId, out var mapped))
        {
            tag = mapped;
        }

        Eu5Ruler? ruler = null;
        if (playerCountry.RegentId is { } regent && state.Characters.TryGetValue(regent, out var names))
        {
            ruler = new Eu5Ruler(regent, names.First, names.Last);
        }
        else if (playerCountry.RegentId is { } regentId)
        {
            ruler = new Eu5Ruler(regentId, "", "");
        }

        var debt = 0d;
        var loanCount = 0;
        foreach (var loan in state.Loans)
        {
            if (loan.Borrower == playerId)
            {
                debt += loan.Amount;
                loanCount++;
            }
        }

        var isRepublic = playerCountry.GovernmentType?.Contains("republic", StringComparison.OrdinalIgnoreCase) == true;
        var player = new Eu5PlayerCountry(
            Tag: tag,
            Name: state.PlayerName,
            CountryId: playerId,
            GovernmentType: playerCountry.GovernmentType,
            GovernmentReforms: playerCountry.Reforms,
            Ruler: ruler,
            Religion: Lookup(state.Religions, playerCountry.ReligionId),
            Culture: Lookup(state.Cultures, playerCountry.CultureId),
            Treasury: playerCountry.Gold,
            Income: playerCountry.Income,
            Expenses: playerCountry.Expense,
            ExpenseBreakdown: playerCountry.ExpenseBreakdown,
            Debt: loanCount == 0 ? null : debt,
            LoanCount: loanCount,
            Stability: playerCountry.Stability,
            Prestige: playerCountry.Prestige,
            Legitimacy: isRepublic ? null : playerCountry.GovernmentPower,
            RepublicanTradition: isRepublic ? playerCountry.GovernmentPower : null,
            Manpower: playerCountry.Manpower,
            MaxManpower: playerCountry.MaxManpower,
            Sailors: playerCountry.Sailors,
            MaxSailors: playerCountry.MaxSailors,
            ExpectedArmySize: playerCountry.ExpectedArmySize,
            ExpectedNavySize: playerCountry.ExpectedNavySize,
            ArmyStackCount: playerCountry.UnitCount,
            SubunitCount: playerCountry.SubunitCount,
            LocationCount: playerCountry.LocationCount,
            Population: playerCountry.Population,
            WarExhaustion: playerCountry.WarExhaustion,
            Inflation: playerCountry.Inflation,
            GreatPower: playerCountry.GreatPower,
            GreatPowerRank: playerCountry.GreatPowerRank);

        var rivals = DistinctTagged(state, state.RivalIds);
        var allies = DistinctTagged(state, state.AllyIds);
        var subjects = state.SubjectIds
            .DistinctBy(s => s.Id)
            .Select(s => new Eu5Subject(TagOf(state, s.Id), NameOf(state, s.Id), s.Id, s.Type))
            .ToArray();
        Eu5TaggedCountry? overlord = state.OverlordId is { } oid
            ? new Eu5TaggedCountry(TagOf(state, oid), NameOf(state, oid), oid)
            : null;

        var relationIds = new HashSet<int>(state.RivalIds);
        foreach (var id in state.AllyIds)
        {
            relationIds.Add(id);
        }

        foreach (var s in state.SubjectIds)
        {
            relationIds.Add(s.Id);
        }

        if (state.OverlordId is { } overlordId)
        {
            relationIds.Add(overlordId);
        }

        var relations = new List<Eu5Relation>();
        foreach (var id in relationIds)
        {
            state.Relations.TryGetValue(id, out var rel);
            relations.Add(new Eu5Relation(TagOf(state, id), NameOf(state, id), id, rel.Disposition, rel.Opinion));
        }

        var wars = state.Wars.Select(w => new Eu5War(
            w.Name,
            w.OriginalAttacker is { } atk ? TagOf(state, atk) : null,
            w.Participants.Select(p => new Eu5WarParticipant(
                TagOf(state, p.CountryId),
                NameOf(state, p.CountryId),
                p.CountryId,
                p.Side,
                p.Status,
                p.Participation)).ToArray())).ToArray();

        var estates = state.Estates
            .Where(e => e.CountryId == playerId)
            .Select(e => new Eu5Estate(e.Type, e.Satisfaction, e.WealthImpact, e.Gold, e.Exists))
            .ToArray();

        Eu5Market? market = null;
        if (state.PlayerMarketId is { } marketId && state.Markets.TryGetValue(marketId, out var marketDraft))
        {
            market = new Eu5Market(
                marketId,
                marketDraft.Center,
                marketDraft.Price,
                marketDraft.Population,
                playerCountry.ProducedGoods);
        }
        else if (playerCountry.ProducedGoods.Count > 0)
        {
            market = new Eu5Market(-1, playerCountry.Capital, null, null, playerCountry.ProducedGoods);
        }

        var rivalSet = state.RivalIds.ToHashSet();
        var others = state.Countries.Values
            .Where(c => c.Id != playerId &&
                        !string.Equals(c.CountryType, "Dummy", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(c.Tag, "DUMMY", StringComparison.OrdinalIgnoreCase))
            .Select(c => new Eu5CountrySummary(
                TagOf(state, c.Id),
                NameOf(state, c.Id),
                c.Id,
                c.Gold,
                c.Population,
                c.ExpectedArmySize,
                c.ExpectedNavySize,
                c.LocationCount,
                rivalSet.Contains(c.Id),
                Neighbor: false))
            .ToArray();

        return new Eu5Snapshot(
            SchemaVersion,
            new Eu5SnapshotMetadata(
                state.Date,
                state.GameVersion,
                state.PlaythroughName,
                state.PlaythroughId,
                state.SaveLabel,
                tag,
                state.PlayerName,
                state.Ironman),
            player,
            new Eu5Diplomacy(allies, subjects, overlord, rivals, relations),
            wars,
            estates,
            market,
            others);
    }

    private static IReadOnlyList<Eu5TaggedCountry> DistinctTagged(State state, List<int> ids) =>
        ids.Distinct().Select(id => new Eu5TaggedCountry(TagOf(state, id), NameOf(state, id), id)).ToArray();

    private static string TagOf(State state, int id)
    {
        if (state.Tags.TryGetValue(id, out var tag))
        {
            return tag;
        }

        if (state.Countries.TryGetValue(id, out var country) && country.Tag.Length > 0)
        {
            return country.Tag;
        }

        return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string NameOf(State state, int id) =>
        id == state.PlayerId ? state.PlayerName : TagOf(state, id);

    private static string? Lookup(Dictionary<int, string> map, int? id) =>
        id is { } value && map.TryGetValue(value, out var name) ? name : null;

    private static string TagFromFlag(string flag)
    {
        var eq = flag.IndexOf('=');
        return eq <= 0 ? flag : flag[..eq];
    }

    private sealed class State
    {
        public string Date { get; set; } = "";
        public string GameVersion { get; set; } = "";
        public string PlaythroughName { get; set; } = "";
        public string PlaythroughId { get; set; } = "";
        public string SaveLabel { get; set; } = "";
        public string PlayerTag { get; set; } = "";
        public string PlayerName { get; set; } = "";
        public bool Ironman { get; set; }
        public int? PlayerId { get; set; }
        public int? PlayedCountryId { get; set; }
        public int? PlayerMarketId { get; set; }
        public Dictionary<int, string> Tags { get; set; } = new();
        public Dictionary<int, string> Cultures { get; } = new();
        public Dictionary<int, string> Religions { get; } = new();
        public Dictionary<int, (string First, string Last)> Characters { get; } = new();
        public List<(int Borrower, double Amount)> Loans { get; } = [];
        public List<EstateDraft> Estates { get; } = [];
        public Dictionary<int, CountryDraft> Countries { get; } = new();
        public Dictionary<int, MarketDraft> Markets { get; } = new();
        public List<int> RivalIds { get; } = [];
        public List<int> AllyIds { get; } = [];
        public List<(int Id, string Type)> SubjectIds { get; } = [];
        public int? OverlordId { get; set; }
        public Dictionary<int, (string? Disposition, double Opinion)> Relations { get; } = new();
        public List<WarDraft> Wars { get; } = [];
    }

    private sealed class CountryDraft
    {
        public int Id { get; set; }
        public string Tag { get; set; } = "";
        public string CountryType { get; set; } = "";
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
        public int? RegentId { get; set; }
        public int? Capital { get; set; }
        public int? CultureId { get; set; }
        public int? ReligionId { get; set; }
        public int UnitCount { get; set; }
        public int SubunitCount { get; set; }
        public int LocationCount { get; set; }
        public bool GreatPower { get; set; }
        public int? GreatPowerRank { get; set; }
        public IReadOnlyList<Eu5NamedAmount> ExpenseBreakdown { get; set; } = [];
        public IReadOnlyList<Eu5NamedAmount> ProducedGoods { get; set; } = [];
    }

    private sealed class EstateDraft
    {
        public string Type { get; set; } = "";
        public int CountryId { get; set; }
        public double Satisfaction { get; set; }
        public double? WealthImpact { get; set; }
        public double? Gold { get; set; }
        public bool Exists { get; set; }
    }

    private sealed class MarketDraft
    {
        public int Id { get; set; }
        public int? Center { get; set; }
        public double? Price { get; set; }
        public double? Population { get; set; }
    }

    private sealed class WarDraft
    {
        public string Name { get; set; } = "";
        public int? OriginalAttacker { get; set; }
        public List<WarParticipantDraft> Participants { get; } = [];
    }

    private sealed class WarParticipantDraft
    {
        public int CountryId { get; set; }
        public string? Side { get; set; }
        public string? Status { get; set; }
        public double? Participation { get; set; }
    }
}
