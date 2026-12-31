# EU5 melted save → snapshot field map

Source: rakaly-melted Clausewitz text (SAV0300), EU5 1.4.7 sample save (date 1530.4.1, player Velikiy Novgorod / `NOV` / country id 2020; "sample" below). War-record notes also include EU5 1.4.10 ironman save melted 2026-12-28 (date 1337.4.1, player Pisa / `PIS` / country id 1512).

Schema version: `Eu5SnapshotExtractor.SchemaVersion` (currently 9).

**Ids vs tags.** The only tag source is `countries.tags.<id>=TAG`. `country_name` / `flag` / `original_tag` on a country are not used as tags (`original_tag` is the pre-formation tag, e.g. GBR vs ENG). `metadata.flag` is a CoA blob (prefixes such as `JAP_monarchy`, or another tag like CHI/`YUA`) and is ignored. The player country id is `played_country.country` (end of file). Compact relations are buffered for every country and filtered by that id.

## Metadata

| Snapshot field | Save path | Notes |
|---|---|---|
| `Date` | `metadata.date` | `Y.M.D`. |
| `GameVersion` | `metadata.version` | |
| `PlaythroughName` / `PlaythroughId` | `metadata.playthrough_name` / `playthrough_id` | |
| `SaveLabel` | `metadata.save_label` | |
| `PlayerName` | `metadata.player_country_name` | Only localized country name in the save. Other countries have no display name. |
| `Ironman` | `metadata.ironman` | `bool?`. See [Ironman](#ironman). |

## Ironman

`metadata={ ironman=yes … }` means ironman; a metadata block without the key means not ironman. `null` (unknown) only when the save has no metadata block.

`rakaly melt` drops every binary `ironman` key by default, so that the game does not turn ironman back on when it loads the melted file ([`eu5save/src/melt.rs`](https://github.com/rakaly/jomini/blob/41a2ef1bef4346623f22bd5fe5564dbce3a24282/crates/eu5save/src/melt.rs)). The app melts with `--retain`, which keeps it. A plaintext save is passed through as written, so one melted without `--retain` reads as not ironman, which is how the game loads it.

Evidence: with `--retain`, the one available ironman campaign (Pisa, 1337.4.1, 1.4.10) has `metadata.ironman=yes`; 16 normal saves of one Novgorod campaign (1.4.6–1.4.7, manual and autosaves) have no `ironman` key anywhere. So the positive case rests on a single save, and no save with `ironman=no` has been seen (it is read as not ironman). `ironman_manager={ date, storage }` is present in all of them and says nothing. `save_label` and the file name are not used: both can be changed or localized.

## People

The save stores populations, manpower, sailors and regiment strength in thousands. The extractor converts them to people, rounded to one, so every such snapshot field is a headcount. Evidence:

- `building_types/readme.txt`: "`employment_size` 1 = 1000 people"; `MIN_REBEL_POP_SIZE_THRESHOLD = 5 (in thousand)`.
- Raising levies moves the same amount from the pop to the `strength` of the regiment. `prices/02_units.txt` says "All manpower costs scale by max_strength, so army units should be at 1 manpower", so strength and manpower share the unit too.
- `max_manpower` and `max_sailors` have the same display format in `modifier_type_definitions` (`FormatManPower`).

`expected_army_size` and `expected_navy_size` have no confirmed unit and stay as written.

## Values the game leaves out

EU5 does not write a number that is zero in the places below, so a missing key there is read as 0.

| Snapshot field | Save path | Read as 0 only when |
|---|---|---|
| `Inflation`, `Prestige`, `GovernmentPower`, `Manpower`, `Sailors`, `WarExhaustion` | `currency_data.*` | `currency_data` is a written block |
| `Military.MaxManpower` / `MaxSailors` | `max_manpower` / `max_sailors` (country field) | `currency_data` is a written block |
| market good `Supply` / `Demand` | `goods.<good>.supply` / `demand` | the good has a `price` (other goods are skipped) |

Without `currency_data`, or with `currency_data=none`, these country values stay unknown (`null`); a written maximum is still kept. Any other non-block `currency_data` throws.

Evidence, from 16 Novgorod saves (1370.5.30–1530.4.1, not ironman) and one Pisa ironman save (1337.4.1), 1.4.6–1.4.10, 42,716 country records:

- None of these keys is ever written as `0`, among thousands of values each, while countries lack them. `war_exhaustion` is present for 9 of 2354 countries in 1337, and the Novgorod player has it in some saves and not in others.
- Each of these `currency_data` keys disappears and reappears for the same country between saves; its median before disappearing is below the overall median (prestige 3.3 vs 19.1, government power 5.3 vs 100).
- `max_manpower` is about 60 months of gross income, `last_month_manpower_income` (within 2% in 4499 of 4606 cases; 1530 Novgorod: 20.43 vs 0.342). `monthly_manpower` is net and can be negative (−1.51 there). Every country with locations, and every `army` or `building` country, that has gross income has `max_manpower`. Only `location` countries that have lost all their locations keep an income without it. A country with locations but without the maximum has no income, and its stored manpower usually stays unchanged from save to save. The same holds for sailors. Manpower comes from buildings and advances, so most countries have none in 1337.
- A good's `supply` is missing exactly when its `supplied` breakdown is missing, and `demand` exactly when `demanded` is (checked in the 1337 and 1407 saves).

Other missing keys stay unknown:

- `currency_data.gold` and `stability` are present in every record, so there is no evidence for their omission.
- `economy.income` and `economy.expense` are sometimes missing although the country records a positive income part or maintenance (in 1337, CYA has maintenance but no `expense`, LIN has `last_months_subject_tax` but no `income`).
- `expected_army_size`, estate `satisfaction` and `wealth_impact` are written as explicit zeros.
- `last_months_population` is missing for some countries with locations.

## Player country (`countries.database.<id>`)

Grouped as `Government`, `Finances`, `Military` plus identity fields.

| Snapshot field | Save path | Notes |
|---|---|---|
| `Tag` | `countries.tags` | |
| `Government.Type` | `government.type` | `republic`, `monarchy`, `tribe`, `theocracy`, `steppe_horde`, … |
| `Government.Reforms` | `government.implemented_reforms[].object` | |
| `Government.Ruler` | `government.ruler` → `character_db` | Monarchies. `first_name` is a loc key (`name_alexis`); `last_name` raw when present. Missing character → id with null names. Dead characters are omitted from the map. |
| `Government.Regent` | `government.active_regent` | Present during a regency (NOV: `republican_election_regency`). |
| `Government.GovernmentPower` | `currency_data.government_power` | Meaning depends on `Type` (republican tradition, legitimacy, tribal equivalent). Not relabeled. |
| `Religion` | `primary_religion` → `religion_manager.database.<id>.key` | Sample `12` = `catholic`. |
| `Culture` | `primary_culture` → `culture_manager.database.<id>.culture_definition` | Sample `873` = novgorodian. |
| `Finances.Treasury` | `currency_data.gold` | Ducats. |
| `Finances.Income` / `Expenses` | `economy.income` / `economy.expense` | Last-month totals. |
| `Finances.IncomeBreakdown` | `last_months_tax_income`, `last_months_tariff_income`, `last_months_subject_tax`, `monthly_trade_balance`, `last_months_burgher_tariff_revenue` | Non-exhaustive. |
| `Finances.MaintenanceBreakdown` | `last_month_maintenance` | Partial vs `expense` (sample ~800 of 939). |
| `Finances.Debt` / `LoanCount` | `loan_manager.database.*` where `borrower` is the country id | Sum of `amount`, 0 without loans. Both are `null` when `loan_manager.database` is absent or `none`. `borrower` and `amount` are required on a loan object (missing throws). Entries may be `none`. Every id, including those of `none` entries, must be a unique integer. Unkeyed or other malformed entries, duplicate fields and duplicate databases throw. Sample: no loan with `borrower=2020`. |
| `Finances.Inflation` | `currency_data.inflation` | |
| `Stability` / `Prestige` | `currency_data.stability` / `prestige` | Stability is not EU4 0–3 (sample ~28.95). |
| `Military.Manpower` / `MaxManpower` | `currency_data.manpower` / `max_manpower` | Sample 1,396 / 20,429 people. A maximum of 0 is normal: 1,502 of 1,566 countries with land have it on 1337.4.1, because nothing in them produces manpower yet. |
| `Military.ExpectedArmySize` / `ExpectedNavySize` | `expected_army_size` / `expected_navy_size` | |
| `Military.UnitCount` | `units` list length | Stacks; land and navy mixed. |
| `Military.SubunitCount` | `owned_subunits` list length | |
| `Military.WarExhaustion` | `currency_data.war_exhaustion` | |
| `LocationCount` | `owned_locations` length | Not `amount_of_location_rank`. |
| `Population` | `last_months_population` | Sample 5,179,310 people. |
| `ProducedGoods` | `last_month_produced` | Country goods output. |
| `GreatPower` / `GreatPowerRank` | `great_power` / `great_power_rank` | |

## Diplomacy (`diplomacy_manager`)

Per-country blocks plus `dependency` / `scripted_mutual` / `scripted_oneway`.

| Snapshot field | Save path | Notes |
|---|---|---|
| `Rivals` | `<id>.rivals_2.list[].country` | Buffered for every country; filtered to the player in `Build`. |
| `Allies` | `scripted_mutual` with `named_targets[].target.object=alliance` | |
| `Subjects` | `dependency` with `first=player`; type from `named_targets[].target.object` | `first` overlord, `second` subject. |
| `Overlord` | `dependency` with `second=player` | |
| `Relations` | `diplomacy_manager.<playerId>.relations.<otherId>` | Compact `(from,to)` rows with `disposition` and/or Opinion biases are buffered for every country; `Build` keeps rivals, allies, subjects and overlord of `played_country`. `TimedOpinion` = sum of `timed_biases.Opinion[].value` (null if none). `metadata.flag` is not used. |

`scripted_oneway` is not in the model.

## Wars (`war_manager.database`)

`names=` is skipped when present. The 1.4.10 ironman melt has `war_manager.database` and no `names=` block. Entries may be `none`, a war, or unrelated unit objects (ignored unless they have `all`).

War records in 1.4.10 also carry fields the snapshot skips, including `has_civil_war`, `original_defenders`, wargoal blocks (`take_province`, `superiority`), `action`, `locations`, `start_date`, and participant `all_history[].joined.losses`.

| Snapshot field | Save path | Notes |
|---|---|---|
| `Name` | `war_name.name` or scalar `war_name` | Loc key. Required on a war that has `all` participants; missing throws. 1.4.7 and most 1.4.10 wars use `war_name={ name=... ordinal=... bases={ ... } }`; `bases.First` / `Second` is a tag (`First="MOR"`) or a block (`First={ name="HZR" override_adj="HZR_ADJ" }`) and is not read. One 1.4.10 war uses a scalar: `war_name=SCALIGER_WAR_NAME`. |
| `OriginalAttackerTag` | `original_attacker` via tags | |
| `OriginalDefenderTag` | `original_attacker_target` via tags | |
| `AttackerScore` / `DefenderScore` | `attacker_score` / `defender_score` | Nullable when absent. |
| `Participants` | `all[]` with `status=Active` only | `country` is required (missing throws). `Left` / `Declined` / `Potential` are dropped. |
| `Score` | `all_history[].joined.score` | Named amounts (`Combat`, `Siege`, `JoiningWar`, …). |
| `Participation` | sum of those amounts | `JoiningWar` alone is 1 in the sample and is not participation. |

Only wars where the player is an **Active** participant are kept. The sample player is at peace.

## Estates (`estate_manager.database`)

| Snapshot field | Save path | Notes |
|---|---|---|
| `Type` | `estate_type` | Required; missing throws. `country` is required. |
| `Satisfaction` | `satisfaction` | Nullable. 0–1 in the sample. No `estate_power` field exists. |
| `WealthImpact` / `Gold` | `wealth_impact` / `gold` | |
| `Exists` | `existence` | Nullable. Rows with `existence=no` or no `satisfaction` are omitted. |

## Market (`market_manager.database` + capital location)

`market_manager` is before `locations`. Compact markets are kept and joined to the player capital (`countries.database.<id>.capital` → `locations.locations.<id>.market`). If that join fails, `Market` is **null** (no fake id).

| Snapshot field | Save path | Notes |
|---|---|---|
| `MarketId` | location `market` | Sample capital 5272 → market 3. |
| `CenterLocationId` | `center` | |
| `FoodPrice` | `price` | Sits with the `food*` keys; food price, not a generic market price. |
| `Population` | `population` | |
| `Goods` | `goods.<good>.price` / `supply` / `demand` | Per-good prices; a missing `supply` or `demand` is 0. `history` and other sub-objects skipped. |

## Other countries

Rows from `countries.database` except the player, **only if `owned_locations` length > 0** (about 1800 sample rows are dead tags with stale population; living countries based on pops or buildings are left out too). `Rival` from the player rival list. `AtWar` is true when that country is an **Active** participant on the opposite side of a player **Active** war (`enemies` is not used; it is an attitude list). No adjacency in the save: neighbors come from the installed map ([architecture.md](architecture.md#installed-game-files)).

## World data (`Eu5World`)

Cached next to the snapshot, for analysis in C# only.

| Field | Save path | Notes |
|---|---|---|
| `GameCodeHash` | `metadata.code_version_info.game_code_info.code_hash_long` | Also present in the `eu5.exe` that wrote the save. |
| `HasPlayset` | `metadata.playthrough_playset_info` | True when the block is not empty. Empty in every save seen, all without mods; a save with mods was not available. |
| `LocationNames` | `metadata.compatibility.locations` | All 28,573 location keys in id order, first id 1. |
| `Locations` | `locations.locations.<id>.owner` / `possible_tax` | `owner` is absent for unowned land. A missing `possible_tax` counts as 0. |
| `Countries` | `great_power`, `regional_power`, `great_power_points`, `great_power_rank` | Missing points are 0: every country without the key also gets 0 from the area rule in the 1.4.10 save. |
| `Dependencies` | `diplomacy_manager.dependency` | `first` overlord, `second` subject. |
| `Levies` | see [Army and levies](#army-and-levies) | Pops grouped by country, type, estate and culture, and the sources that can modify levies. |
| `Trade` | see [Trade](#trade) | Markets, goods, trades and trade routes. |

### Who joins a war

`Eu5World.Diplomacy` holds the treaties, `Eu5WarRules` the rules of the installed game.

| Field | EU5 path | Notes |
|---|---|---|
| `Relations` | `diplomacy_manager.scripted_mutual` / `scripted_oneway` | In a one-way relation `first` gives, for example the guarantor. |
| `Organizations` | `international_organization_manager.database.<id>` | `type`, `all_members`, `leader` (absent when there is none), `target` (the country a coalition, crusade or independence movement is against), policies in `implemented_laws.<law>.object` ordered by `date`, `countries_with_special_status_v2.<status>`, `variables.data[].flag`, `timed_modifiers`. |
| `CasusBelli` | `diplomacy_manager.casus_belli` | `first` holds it against `second`; the type is the target flagged `casus_belli`. |
| `Wars` | `war_manager.database.<id>.all` | Active participants by `side`. `RevolterId` is the active `original_attacker` of a war with `has_civil_war=yes`: in 78 of 80 civil wars of the checked saves that participant has `revolter=Yes`, and the 1337 start war lacks the flag. |
| `PlayerLastWars` | `diplomacy_manager.<id>.relations.<id>.last_war` | End of the last war between the two. The sides can differ (32 recent pairs in the sample), so the later date counts. |
| `Countries` | `countries.database.<id>` | `variables.data[].flag`, names in `timed_modifiers`, `government.implemented_reforms`. |
| `NameKey` | `countries.database.<id>.country_name` | A scalar, or an object with `name`. Localized from `country_names`, `province_names`, `area` and `location_names/location_names`; a text that is only `$key$` takes that key's text. |

The save has no truces. Defines give 5 years (`TRUCE_YEARS`) plus up to 10 by war score (`SCALED_TRUCE_YEARS`); how the score scales is not known, so the tool reports the range.

Subject types, international organizations and the policies of organization laws have triggers such as `join_defensive_wars_always` (`scope:actor` is the country in the war, `scope:recipient` the one that may join, `scope:target` the enemy). `auto_call` and `can_call` triggers send a call that may be refused. A policy replaces the same rule of its organization, a newer policy an older one. `only_leader_country_joins_*` limits the rule to the leader; `joins_*_as_co_belligerent` and `take_over_wars_when_called` let the joiner call its own allies. In the checked saves, union partners and the emperor also joined through a defending overlord. Scripted relations call their parties through `called_in_defensively` and `called_in_offensively`.

`Eu5JoinCheck` evaluates logic, scripted triggers and what the save answers: subjects, membership, leadership, special statuses and policies of organizations, wars, alliances, variables, reforms and modifiers. Modifiers come from timed modifiers, government reforms, special statuses, scripted relations (`<type>`, `giving_<type>`, `receiving_<type>`), organizations and their policies. A modifier that none of these gives, and any other condition, is unknown. For joining, unknown conditions are first assumed absent: a rule that holds then counts as uncertain. Otherwise an uncertain subject or overlord goes to the worst case, an uncertain defender from an organization to `unresolved`, and an uncertain attacker to `yourAllies`, with `unknownCondition` when the rule is an `always` one. Members of an organization with `declare_war_on_target_casus_belli` do not join an attack when `declare_enabled` of that casus belli is false.

A war is forbidden by `disallow_war` of a relation and by `can_declare_war` of the organizations of the attacker and the defender. The rule of a union also forbids wars on subjects of its members, but three such wars occurred in 1.4.7 saves, one of them an ordinary conquest, so a refusal by an organization of the defender's overlords only goes to `possiblyBlocked`. The engine adds rules that only its texts show (`NO_WAR_TOGETHER`, `NO_WAR_ON_REVOLTER`, `NO_WAR_ALREADY_OVERLORD`, `NO_WAR_TRUCE_OVERLORD`). `allow_declaring_wars` of a subject type, absent meaning no, and the modifiers `blocked_from_declaring_war` and `subject_not_obligated_to_join_war` (offensive wars only) are read too. Opinion, stability, rebels and raised levies can also forbid a war and are not checked.

### Great power points

`great_power=yes` is written exactly for the countries with at least 40 points (`GREAT_POWER_POINTS_THRESHOLD`) in the checked saves, `regional_power=yes` for those with 20 to 39 (`REGIONAL_POWER_POINTS_THRESHOLD`). The projection is refused when these flags and the installed thresholds disagree. The rule that reproduces the points:

- An area (`map_data/definitions.txt`) counts for a country that holds at least two thirds of its ownable locations (all except `sea_zones`, `lakes`, `impassable_mountains` and `non_ownable` in `default.map`).
- Its points are the sum of `possible_tax` divided by a fifth (`GREAT_POWER_AREA_WEALTH_DIVISOR`) of the median over areas with tax, rounded, from 1 to 20.
- Locations of direct and indirect subjects count in full. The game text says "at a reduced rate", but lower weights fit the saves worse.
- Subjects themselves have no points, whatever land they hold.

Result for independent countries: 65 of 65 exact in the 1.4.10 Pisa save; 76 of 77, 74 of 77 and 63 of 75 in the last three 1.4.7 Novgorod saves, where the other countries differ by 1 to 3 points. Over all 17 checked saves (1.4.6, 1.4.7, 1.4.10) at least 84% of the countries match and the worst miss is 10. The game probably refreshes points less often than ownership and tax. `RealGreatPowerTests` (developer) repeats this check.

## Army and levies

### Regiments (`subunit_manager.database`)

`Army` exists for the player and every country in `OtherCountries`; it is null when the save has no `subunit_manager`. `OtherCountries` holds only countries that own locations, so other countries based on pops or buildings have neither `Army` nor `Levies`.

| Field | Regiments with a `type` that starts with `a_` (ships start with `n_`) |
|---|---|
| `Regulars` | neither `levies` nor `mercenary`; summed for `owner` |
| `RaisedLevies` | with `levies` (ids of the pops they came from); summed for `owner` |
| `Mercenaries` | with `mercenary`; summed for `controller`, the country that hired them |
| `LeviesBeingRaised` | no regiments yet: `army.values.RawStrength` of the `construction_manager.database` entries with `type=ARMY` and `levy=yes`, summed for `country`. Raising takes 15 days |

`strength` is the current number of troops. The game leaves out a strength of exactly 1 and writes 0. Regiments with `prisoner=yes` are not counted. The in-game regular army size is the maximum strength, so it is higher after losses.

### Levies that can still be raised

The save has no total. `Eu5LevyEstimate` (`Available`, `Maximum`, or the reason in `Unavailable`) is an **estimate**: `Eu5Levies` applies the formula of the game's own tooltip (`POP_LEVY_CALC_*`) to the pops in the save, with the rules read from the installed game (`Eu5LevyRules`). It is computed when a save is loaded and never cached, so it follows game updates.

Levies of a pop = size × levy size × culture × control × modifiers × recovery, cut down to a thousandth (the estimate subtracts half a thousandth per pop).

| Factor | Source |
|---|---|
| Size, type, estate, culture | `population.database.<id>`; pops of a location in `locations.locations.<id>.population.pops`. A pop belongs to its `owner`, or without one to the owner of the location. The checked saves write `owner` only when the two differ. Only pops of the location's owner count |
| Levy size | `in_game/common/levies`: 2% for most pops, 10% for nobles, nothing for a type without a levy (clergy; burghers until gunpowder levies). Needs the unlocking advance, DLC (`metadata.enabled_dlcs`) and government type. `unit_is_tribal_pop_trigger` (chieftains) is read as the tribe government. The game picks the strongest unit; the estimate takes the largest size |
| Culture | 1 for the primary and accepted cultures, otherwise 1 + `wrong_culture_levy_size` (−0.75 before bonuses) |
| Control | `control` of the location, at least 0.10 (`MILITARY_CONTROL_FLOOR`) |
| Modifiers | 1 + `global_levy_size_modifier` + `global_army_levy_size_modifier` + `<estate>_levy_size` from advances, laws, privileges, reforms, religion, societal values, timed modifiers and tribal cohesion |
| Recovery | `provinces.database.<id>.army_levies.<country>`: `current / max`. No record: nothing was raised lately, so 1 |

`Available` leaves out provinces below 20% recovery (`LEVY_RECRUIT_THRESHOLD`), locations whose levies are in the field, occupied locations and estates below 25% satisfaction (`ESTATE_LEVY_SATISFACTION_THRESHOLD`). Raising takes 15 days and shows in neither the pops nor the recovery until it ends, so `Available` also subtracts `Army.LeviesBeingRaised`. `Maximum` counts all of them in full.

There is no estimate, only the reason, when the installed game cannot be read, the save has a mod playset or no population data, the country owns no locations (pop-based and building-based countries), or the country has unlocked a levy that takes more than the common peasant levy from every pop type under a condition that is not evaluated. In the current game files these are the reformed and late gallowglass: 10% of everyone in a location with a `gallowglass_sept`, which can make the estimate several times too low. The check looks only at the unlocked advance, so it also refuses a country that has no such building.

Not modeled:

- Levy modifiers of buildings, single locations, characters, chivalric orders, bureaucracies, parliament debates, subject types (`subject_types`) and cabinet actions; modifiers with other conditions.
- Other levies with conditions that are not evaluated. Most have the size of the common levy. Heavy camelry (10% of soldiers, clergy and burghers where camels are produced), crusader knights (10% of clergy) and a few others take more, so the estimate is somewhat low where they apply.
- Horde nobles are counted at 10% once noble cavalry is unlocked, although the game sometimes raises them as the 2% steppe horde.
- Pops that a country with land owns outside its locations; sieges.

`army_levies.max` is the full number at the last time a province raised its levies, which gives values to compare with. On 1337.4.1 every country at war has just raised everything: 63 of 64 such countries are within 5% of the stored sum, median 0.975 (`RealLevyTests`, developer). Later saves were checked once the same way (countries with a record in every province they hold and at least 300 stored levies):

| Save | Countries | Within 5% | Within 10% | Median estimate / stored |
|---|---|---|---|---|
| 1453.7.22 | 183 | 98 (54%) | 126 (69%) | 1.013 |
| 1453.7.22, with levies in the field | 123 | 78 (63%) | 97 (79%) | 1.002 |
| 1530.4.1 | 139 | 73 (53%) | 95 (68%) | 1.008 |
| 1530.4.1, with levies in the field | 62 | 42 (68%) | 50 (81%) | 1.001 |

Many of these stored values are old, and the larger misses are mostly estimates above them.

## Trade

`Eu5World.Trade` holds raw markets, goods and trades of the whole world; it is null when the save has no `trade_path_manager`. `Eu5TradeRules` reads the rules from the installed game and `Eu5BestTrades` computes profit from both. Evidence below comes from eight saves of the Novgorod campaign (1370–1530, 1.4.6–1.4.7, 45,010 trades) and the Pisa start save (1.4.10, 2,697 trades).

| Field | Save path | Notes |
|---|---|---|
| `Age`, `StartDate`, `GameRules` | `current_age`, `start_date`, `game_rules.setting` | Top level. |
| `Automated` | `countries.database.<id>.automated_systems` | Contains `Trade`, the name of that system in `eu5.exe`. No checked save has it on. |
| `Markets[].OwnerId` | `owner` of the `center` location | |
| `Markets[].Food`, `Dialect` | `market_manager.database.<id>.food` / `dialect` | `food` is the food in stock. |
| `Markets[].Discovered` | `terra_incognita.countries.<id>` | Pairs of a first location and the distance to the last one that the country knows. |
| `Markets[].EventDemands` | `market_manager.database.<id>.temporary[]`: `type`, `months` | `type` is an entry of `in_game/common/goods_demand`. `months` is the time left; negative means no end date (`months = -1` or `years = -1` in scripts). Every `Temporary` demand in 17 saves belongs to such an entry. |
| `Merchants` | repeated `merchant` blocks: `country`, `power`, `capacity`, `used` | `used` equals the summed `size` of the country's trades there (845 of 845 on 1530.4.1). |
| `Goods` | `goods.<good>`: `price`, `supplied`, `demanded`, `possible`, `allowed_export_amount` | A missing `price` means the base price. Empty goods are skipped. |
| `Trades` | `trade_manager.database.<id>` | `trade_owner`; `capacity` = the market whose capacity is used; `size` = capacity assigned; `effect` = goods moved; `cached` = capacity used; `which` = good; `trade_path` → `trade_path_manager.database.<id>.from` / `to`. |
| `Routes` | `trade_path_manager.market_pair_costs[]` | `trade_sea_cost`, `trade_land_cost`, `trade_port_cost`, `trade_mixed_cost`, `path`, `sound_toll` (65535 = none). Only routes from or to a market where the player has capacity are kept; pairs with a market that no longer exists are dropped. |
| `Countries` | `countries.database.<id>` | The player, market owners and owners of land on the routes. Advances, laws, privileges, reforms, religion and societal values as for levies; `religious_aspects`; `timed_modifiers` scaled by `last_applied_decay_size` or `size`; `goods_export_tariffs`, `goods_import_tariffs`, `court_language`. |

Missing numbers in these records are 0.

### Trade profit

Monthly profit of one trade for the whole country, with volume v and capacity c:

- buy = v × buy price × (1 − efficiency). Efficiency is `export_efficiency` when the capacity comes from the source market, otherwise `import_efficiency`, plus `foreign_export_from_market_efficiency` of a foreign owner of the source.
- margin = v × sell price − buy. A positive margin is multiplied by 1 + `selling_efficiency`.
- maintenance = 0.25 (`MERCHANT_MAINTENANCE_COST`) × c / (1 + `merchant_maintenance_efficiency`). For current trades c is the capacity used, so a trade that moved nothing costs nothing.
- toll = 0.1 (`SOUND_TOLL_FACTOR`) × max(0, margin before `selling_efficiency` − maintenance), unless the trader owns the toll or has `is_exempt_from_sound_toll`.
- tariff = rate × v × buy price, for the export tariff of a foreign owner of the source when both markets have different owners. `is_exempt_from_import_tariff` of a relation and the tariff exemptions of subject types waive it.
- profit = margin − maintenance − toll − tariff.

Modifiers come from `country_base_values`, the age, advances, laws (also of organizations), privileges, reforms, religion, religious aspects, societal values, the subject type, timed modifiers, game rules (`apply_modifier`) and `court_language_is_market_language` when `court_language` equals the `dialect` of the capital market. Conditions evaluated: leadership of an organization and a country variable. Other conditions and scaled blocks are reported in `notModeled`. Buildings, bureaucracies, parliament, town rights, traits and gods are left out.

**Recorded profit.** The save has no profit per trade. It records the crown's share (`monthly_trade_balance`) and the estates' income (`last_month.trade_income`). Their plain sum is larger than the profit: the estates' income fits 2 × F × (1 − crown/F) × (1 − crown/F + `trade_income`), where F is the profit of the whole country. This relation was fitted on the saves and is used only for the check below. On 1530.4.1 the crown got 251.6 and the estates 519.7, which gives F = 557.7.

Countries with F > 0.2 on the first day of a month, when the recorded income matches the trades in the save:

| Save | Countries | Median model / F | Within 2% | Within 5% | Within 10% | Total | One trade: within 10% | Player model / F |
|---|---|---|---|---|---|---|---|---|
| 1493.12.1 | 405 | 1.000 | 78% | 83% | 93% | 0.988 | 68 of 68 | 339 / 347 |
| 1528.5.1 | 365 | 1.000 | 77% | 83% | 94% | 0.989 | 51 of 51 | 578 / 588 |
| 1529.5.1 | 363 | 1.000 | 77% | 85% | 94% | 0.990 | 45 of 45 | 587 / 600 |
| 1530.4.1 | 353 | 1.000 | 74% | 81% | 90% | 0.986 | 43 of 46 | 546 / 558 |

- In four saves from the middle of a month (1370–1453) 69–88% of 379–422 countries are within 10% and the total is 0.96–0.98, probably because trades changed after the income was recorded. The 1337 start save has no income yet.
- The buy cost equals `monthly_trade_value` for 480 of 516 countries on 1530.4.1.
- Single losing trades: 21 of 23 within 0.02. Single trades through a toll: 15 of 16 within 1%.
- Tariffs: within 2% of `last_month_tariffs_paid_by_country` for 83% of 782 payer and market pairs on 1530.4.1. A country pays no tariff in its own markets: none of 3,237 such trades has a payment, and for 91 affected countries the median ratio is 1.0 without and 0.45 with it.
- Maintenance on used instead of assigned capacity fits better for 112 of 163 countries where the two differ.
- Import tariffs and subventions (negative rates) occur in no checked save. `goods_import_tariffs` is known only from `eu5.exe`, and the price that an import tariff applies to is unknown. Both are left out of the profit. A route with an import tariff is therefore unverified, a warning names current trades that pay one, and subventions are named as a risk.

### Trade capacity

Capacity per unit = `transport_cost` of the good (1 when absent) × (1 + max(0, distance − range) / 800 (`MERCHANT_DISTANCE_COST_DIVISOR`)).

- distance = 5 (`MERCHANT_ROUTE_COST_MULTIPLIER`) × (sea / (1 + `trade_sea_efficiency`) + land / (1 + `trade_land_efficiency`) + port + mixed).
- range = `trade_range` × (1 + `trade_range_modifier`).

The factor is within 0.01 of `cached` / (`effect` × transport cost) for 2,098 of 2,098 trades in 1.4.10 and for 96–99% of 2,127–7,560 trades per Novgorod save. The range is no hard limit: the game text says longer routes "remain possible", and 69 of 1,309 trades created or grown in the last two months on 1530.4.1 are longer than three times the range. The smallest new trade is 0.1 capacity (`TRADE_ORDER_MIN_TRADE_CAPACITY`). The largest trade seen in 17 saves was assigned 57 capacity. The model considers new trades up to 50 capacity.

### Trade access

A trade uses the capacity of one of its two markets. The trader needs no presence in the other one (5,415 of 7,604 trades on 1530.4.1).

| Rule | Effect | Evidence in the checked saves |
|---|---|---|
| Center of the other market undiscovered | excluded | Known in all 45,010 trades |
| Owner of either market embargoes the trader (`embargo` of a relation, or a coalition against the trader) | excluded | No trade under an embargo, 4 under a coalition in two mid-month saves. The reverse direction is common |
| Owner in isolation (`trade_isolation`) without `is_exempt_from_isolation` | excluded | No trade without an exemption |
| `ban_exports_of_<good>` of the source owner or `ban_imports_of_<good>` of the target owner, owners differ | excluded | Banned goods move only between markets of one owner |
| `deny_market_access` | none | 342 trades on 1530.4.1 |
| Owner is an enemy in a war, or may be in isolation by an unknown condition | unverified | The game refuses such paths (`TRADE_PATH_ENEMY`, `TRADE_PATH_ISOLATION`), yet some trades exist |
| The usual path crosses an enemy, an embargoing or isolated country, or undiscovered locations | unverified | Same `TRADE_PATH_*` texts; trades exist, possibly on another path |
| Food good from a market without food in stock | unverified | `TRADE_CANCELLED_NO_FOOD`; 2 such trades on 1530.4.1 |
| Import tariff of a foreign owner of the target | unverified | Cost unknown, see above |

### Available goods and prices

`possible` = supply − demand, both without burgher trades and without trade demand (8,643 of 8,643 on 1530.4.1). `allowed_export_amount` can add goods from the stockpile. The available volume is max(0, min(`allowed_export_amount`, `possible` − trade demand)). Of about 5,200 goods with at least 1 available, 77–79% still had half of it 11–12 months later, counting the trade demand of the later date.

Target price = base price × clamp((D + p·S) / (S + p·D), p, max), where p and max are `price_stability` and `max_price` of the age. S and D are supply and demand plus 1 (`SUPPLY_AND_DEMAND_STABILITY_OFFSET_CONSTANT`); demand below 0, which events can cause, counts as 0 before that (Paris cotton on 1453.7.22 with demand −3: implied target 2.4605, computed 2.4603); trade counts 0.75 and burgher trade 0.25 (`TRADE_IMPACT_ON_*`, `BURGHER_TRADE_IMPACT_ON_*`), and export demand is multiplied by 1 + `export_impact_on_demand` of the market owner. Each month the price covers 5% of the way (`MONTHLY_PRICE_CHANGE`). The target implied by the last step of the price `history` is within 1% for 8,815 of 9,201 goods on 1530.4.1.

Price after a new trade = saved price × target with the trade / target without it. The trade adds to the demand of the source and the supply of the target.

This is the full effect when nothing else changes, and the output presents it as a worst case of that effect. Observed effects are much smaller: after 11–12 months prices had moved 0.02–0.13 of the full shift, depending on the measure, where 0.43–0.46 was expected, and about 0.03–0.04 after 23 months, where 0.69 was expected. After 845 fresh trades the response was 0.06 at 3 months and 0.055 at 12. Across 4,574 traded goods on one date, about half of the shift that existing trade causes shows in prices. The model keeps the full effect, which favors deep markets and errs on the low side of profit. Most chosen volumes (about 80% in 16 saves) stop where this effect makes more volume gain less.

On the start date prices are far from their targets: the median absolute log ratio is 0.17 against 0.05–0.06 in later saves. No save between 1337 and 1370 was available; the warning lasts for the first 12 months, in which the game closes about half of a fixed gap.

### Choosing trades

For every route from or to a market with capacity, and every good that is dearer at the target, the model tries 40 geometrically spaced volumes between the smallest trade and the maximum (supply, usable capacity or 50 capacity), plus the volume that uses exactly the free capacity, and refines around the best. Capacity comes first from what is free, then from current trades of that market in order of profit per assigned capacity. Trades that moved nothing and slave trades are not replaced. In the middle of a month most trades without movement have not run yet (464 of 465 on 1453.7.22), so their capacity is shown as idle. The gain deducts their profit (losses count as 0) and the loss of remaining own trades of the same good in the same markets.

Risks name construction and timed event demand that make up at least a quarter of the demand at the target, with the months left, and negative event demand that frees at least a quarter of the available goods at the source. Event demand without an end date is a risk only when a situation or scripted effect removes it (`remove_temporary_demand`: `procure_remedies`, `procure_remedies_no_liquor`, `italian_wars_militarization`); nothing removes `tea_and_sugar_for_britain` or `coke_smelting`. When the installed game lacks a demand type of the market, the length counts as unknown. A target without any supply or demand of the good is a risk too; the 5 trades found into markets with an empty record of the good had moved nothing.

**Backtest.** The 8 best routes for Novgorod, one per good, chosen on one date by an approximation of this ranking (same net gain and limit of 50 capacity, without the effect on own trades) and valued at the prices 11, 12 and 23 months later. Volume and the profit given up stay the same. "Later" applies the same assumed price effect to the later prices.

| Dates | Predicted | Later | Later without price effect | Later, volume cut to later supply | Still gaining (same three) | Rank correlation, top 8 | Rank correlation, 69 goods |
|---|---|---|---|---|---|---|---|
| 1528.5 → 1529.5 | 71.6 | 68.4 | 78.5 | 60.2 | 8 / 8 / 8 | 0.55 | 0.87 |
| 1529.5 → 1530.4 | 73.4 | 57.4 | 67.3 | 48.1 | 8 / 8 / 7 | 0.81 | 0.88 |
| 1528.5 → 1530.4 | 71.6 | 65.5 | 75.4 | 61.1 | 7 / 8 / 6 | 0.50 | 0.81 |

One tea route gives about two thirds of these sums. Without it the later gain is 21–61% below the prediction (23.7 → 18.8, 27.2 → 10.7, 23.7 → 15.3), and 1.4–10.9 with the volume cut to the later supply. In an earlier backtest of profit alone, routes chosen without any price effect and with a limit of 10 capacity kept 64–84% of their predicted profit. The backtest covers one campaign and cannot show how other countries react to the new trade itself.

`RealTradeTests` (developer) ranks trades in the latest save of each playthrough and checks the capacity model.

## Export production

`Eu5World.Production` holds the player's advances, locations in the player's markets, and buildings in those locations. `Eu5ProductionRules` reads buildings, recipes, unlocks and level caps from the installed game. `Eu5BestExportProduction` ranks legal export production.

**Own resources.** A good is own when it is produced in the market where the building stands. Available own amount = max(0, `Production` − all current demand, including trade demand). Supply that arrives as `Trade` or `BurgherTrades` does not count. Where the market also contains locations of other countries, `playerShare` is the share of reconstructed local production that comes from the player's locations; it is an estimate.

**Building profit.** Recorded profit fits (employed / employment size) × market access × (output × price × (1 + 0.01 × level) − inputs × price). `PRODUCTION_EFFIENCY_BONUS_PER_LEVEL` is 0.01. Other production-efficiency modifiers are not stored as totals, so the gain is an estimate. Province bonus is left out: 10% overcorrected Novgorod. Construction gold in saves is not a fixed multiple of the base price, so cost and payback are omitted. The installed 1.4.10 build disables the establishment ramp, so a new level is assumed fully staffed when unemployed pops of the building type cover `employment_size`.

On open employed buildings in the player's markets with `|profit| > 0.05` and `|predicted| > 0.05`, Pisa 1337 had median recorded/predicted 1.005 (202/314 within 10%). Novgorod 1530 had median 1.046 (875/2380 within 10%). Ranking of existing Novgorod player guilds matched the recorded top 8.

**Gain.** The new output must have an export route under the trade rules, and that route must take the new output. Extra production and input demand change the source price before the export is priced. Production uses the same weighted demand as trade, including `export_impact_on_demand` of the market owner. Production revenue uses the source price after production and that export; input cost uses the source price after the extra demand. Current trades are valued at the saved prices; what new supply or demand takes from current trades of the same good counts against the export. An upgrade keeps the saved method input share. Gain = that production profit + export gain − current building profit. Export gain can be negative when the route replaces more profitable current trades; the option is kept when the country still gains. The local sale price is not added a second time. A local sale does not qualify. Options are alternatives. The open list keeps the best verified option of each good. An unverified option of the same good is listed separately when it gains more than every open option.

`RealProductionTests` (developer) ranks export production in the latest save of each playthrough.

## Export production from imports

`Eu5BestImportProduction` uses the same buildings, recipes, legality and profit formula as export production on own resources (`Eu5ProductionPlanner`) and the same routes, access rules and capacity as a new trade.

**Imported.** An option belongs here when at least one added input exceeds the own amount of the building's market (see above). Otherwise it belongs to export production on own resources. The missing amount, or the smallest trade of 0.1 capacity when that is more, comes from one new import from one source. A source needs that volume available now. Inputs the building already takes are not imported again.

**Accounting.** The import is a trade: it pays the source price and sells into the building's market. The building buys from that market. So gain = production profit (inputs at the price after the new demand and the import) + import gain (as a trade, selling at that same price) + export gain − current building profit. For the imported amount, the market price cancels between the sale and the purchase, so only the source price and the trade costs matter. An option is left out when this total is not positive.

**Ranking.** Part of the total can be a trade that pays without any building. So options are ranked, and the option of each good is picked, by the building's contribution: total gain − what the same imports earn alone. Alone means the same route, volume and capacity market, in the market without the building's demand and output, with the capacity shared only between these imports. Without the building any part of them can be set up, so every part is priced and the best one counts, or 0 when none gains: one import can take the free capacity that a better one needs. The contribution can be negative. Of the two route orders the one with the larger contribution is kept. Each route is still the one with the largest trade gain; a source with a smaller total and a larger contribution is not searched.

**Capacity.** The imports and the export take capacity from one budget per market: free capacity first, then current trades. A current trade gives up each unit once, and what a route takes from the price of a current trade counts only for the capacity that no other route of the option takes. A trade that already brings one of the imported inputs to the building's market is not given up. Routes are chosen one after another, once imports first and once the export first; a better combination may exist. An option is verified only when the building and every route are.

**Evidence.** Capacity use of current trades that use the capacity of their target market is within 0.01 per unit for 122 of 122 trades of the player on 1530.4.1 and 3 of 3 on the Pisa start save. Trade profit, price and tariff evidence is under [Trade](#trade); building profit is under [Export production](#export-production). Not measured: whether the building gets the imported goods before other demand of the market, and the price response to the whole plan.

`RealProductionTests` (developer) also ranks production on imports.

## Intentionally omitted

- Estate power.
- Land adjacency (not in the save).
- Character DNA, dead characters.
- Non-Active war participants.
- `war_manager.names`.

## Streaming

One `TextReader` pass. Unused top-level keys: `SkipValue`. Small records (`loan`, `estate`, `culture`, `religion`, diplomacy links, war `all` participants) use `ReadValue`. Large country and character bodies stream selected keys. `SkipValue` without a prior peek does not allocate quoted strings (DNA).

## Test saves

`tests/ParadoxHelper.Eu5.Tests/Saves/Fixtures/reference.eu5` (Git LFS, ~84 KB) is a plaintext save with header `SAV0300000000000000000000000000`; rakaly melts it unchanged. It was cut from the 1.4.10 ironman melt: only the sections and keys the extractor reads, in their original order and shapes (`compatibility.locations` keeps three names; pops, regiments and levy records cover only the capital province of Morocco). `played_country` is switched to Morocco (`MOR`, id 1583) so that the player has an ally, a vassal, two rivals and an active war. Kept rows: the player, its partners and war participants, Byzantium (`BYZ`, `currency_data.inflation` and `war_exhaustion`) and Scotland (`SCO`, `government.active_regent`), one country without locations, their rulers, cultures, religions, capitals, the player market and one other, the player estates plus one other country's, one loan, one dead character, the player war and the scalar-`war_name` war. `playthrough_id`, `playthrough_name` and `player_country_name` are neutral values; the multiplayer `name` is dropped. The player itself has no regent or timed opinion.

`ironman.eu5` and `not_ironman.eu5` in the same folder are hand-written uncompressed binary saves (header type `01`) that differ only by `metadata.ironman`; they test the ironman flag through real rakaly. `reference.eu5` was melted without `--retain`, so it reads as not ironman despite its `save_label`. The developer format check does not cover `metadata.ironman`; it prints the value of each real save.

Extractor fields absent from the reference because EU5 writes them only after the start date (none exist on 1337.4.1): regiment `mercenary` and `prisoner`, `last_months_tax_income`, `last_months_tariff_income`, `monthly_trade_balance`, `last_months_burgher_tariff_revenue`, war `attacker_score` and `defender_score`. The developer format check does not cover them; a rename of one of these would make the extractor return null without a test failure.

`country_name` as an object (Scotland) has the shape of a later 1.4.7 save: none exists on 1337.4.1. Other fields absent from the reference for the same reason: `casus_belli` and the `target` of a coalition. `has_civil_war` and `timed_modifiers` of organizations are not in the reference either. The `leader` of the empire in the reference is one of its listed members.

For trade the reference keeps one trade of Morocco, one route, one merchant per market, the supply and demand of one good and two `game_rules` settings. The center of the second market (location 3662) is given to Byzantium, because its real owner is not in the reference. `goods_export_tariffs`, `goods_import_tariffs`, `religious_aspects`, `last_applied_decay_size` and `trade_mixed_cost` are absent from it; the first two and `religious_aspects` are covered by generated saves in `Eu5BestTradesTests`.

`Snapshot/Fixtures/great_power.eu5` is a hand-written save for the tiny map in `Install/Fixtures`: 36 locations, six areas with ownable land, five countries. `Snapshot/Fixtures/levies.eu5` is one for the small levy rules in `Install/Fixtures/game`.

The developer format check (`Category=Developer`, `SaveShape`) reads the reference as a key tree, then streams each real melt guided by it and skips every key the reference lacks. Numeric ids become `#`; keys of goods, produced goods, maintenance categories and war score become `*`; unkeyed list items become `[]`; a scalar `none` is an empty slot. Entries are merged, so a field present in any entry counts. A reference key missing from the save fails, as does a scalar where the reference has only a block or vice versa; a key with both shapes in the reference (`war_name`) accepts either. Children are compared only where both sides have a block. Only `loan_manager.database.#` and `war_manager.database.#` may be absent (a world with no loans or wars).
