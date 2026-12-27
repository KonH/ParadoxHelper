# EU5 melted save → snapshot field map

Source: rakaly-melted Clausewitz text (SAV0300), EU5 1.4.7 sample `.tmp/sample_melted.eu5` (date 1530.4.1, player Velikiy Novgorod / `NOV` / country id 2020). Paths are top-level keys then nested keys. Numeric ids are resolved after the streaming pass via `countries.tags`, `religion_manager`, `culture_manager`, and `character_db`.

Schema version: `Eu5SnapshotExtractor.SchemaVersion` (currently 1).

## Metadata

| Snapshot field | Save path | Notes |
|---|---|---|
| `Date` | `metadata.date` | `Y.M.D` unquoted, e.g. `1530.4.1`. |
| `GameVersion` | `metadata.version` | Quoted, e.g. `"1.4.7"`. |
| `PlaythroughName` | `metadata.playthrough_name` | |
| `PlaythroughId` | `metadata.playthrough_id` | GUID string. |
| `SaveLabel` | `metadata.save_label` | e.g. Autosave. |
| `PlayerName` | `metadata.player_country_name` | Localized display name. Other countries do **not** store a localized name in the save. |
| `PlayerTag` | `metadata.flag` | Quoted Clausewitz blob whose first token before `=` is the tag (`NOV={...}`). Confirmed by `countries.tags` (`2020=NOV`) and `played_country.country`. |
| `Ironman` | *(not present as a boolean in this sample)* | Searched: top-level `ironman`, `is_ironman`; `ironman_manager` (sample: `date=1337.4.1`, `storage=local` only). No `ironman=yes`. Snapshot is `false` unless `ironman_manager.ironman` or `is_ironman` is `yes`. Needs an ironman melt to confirm the live flag (plan D7). |

`played_country` (end of file): `country=<id>` is a fallback player id.

## Player country (`countries.database.<id>`)

Tag map: `countries.tags.<id>=TAG` (before `database`).

| Snapshot field | Save path | Notes |
|---|---|---|
| `Tag` | `country_name` / `flag` / `original_tag` / tags map | Tag string, not localized. |
| `CountryId` | database key | Integer. |
| `GovernmentType` | `government.type` | e.g. `republic`. |
| `GovernmentReforms` | `government.implemented_reforms[].object` | Script keys, e.g. `veche_republic`. |
| `Ruler` | `government.active_regent` → `character_db.database.<id>` | `first_name` is a loc key (`name_alexis`); `last_name` is a raw surname when present. Skip `dna`. Dead characters have `death_data`. |
| `Religion` | `primary_religion` → `religion_manager.database.<id>.key` | Integer id in country; sample `12` = `catholic`. |
| `Culture` | `primary_culture` → `culture_manager.database.<id>.culture_definition` | Sample `873` = novgorodian. |
| `Treasury` | `currency_data.gold` | Ducats (fractional). |
| `Income` / `Expenses` | `economy.income` / `economy.expense` | Last-month totals. `last_month_gold_income` is also present (not used if `economy.income` exists). |
| `ExpenseBreakdown` | `last_month_maintenance` | Named amounts: `CourtMaintenance`, `ArmyMaintenance`, … |
| `Debt` / `LoanCount` | `loan_manager.database.*` where `borrower=<country id>` | Sum of `amount`. Entries may be `none`. Borrower can also be a location id — those are ignored for country debt. |
| `Stability` | `currency_data.stability` | Not 0–3 EU4-style; sample ~29. |
| `Prestige` | `currency_data.prestige` | |
| `Legitimacy` / `RepublicanTradition` | `currency_data.government_power` | No field named `legitimacy`. For `government.type` containing `republic`, mapped to `RepublicanTradition`; otherwise `Legitimacy`. |
| `Manpower` / `MaxManpower` | `currency_data.manpower` / `max_manpower` | Scaled, not raw men (sample ~1.4 / 20.4). |
| `Sailors` / `MaxSailors` | `currency_data.sailors` / `max_sailors` | Same scaling. |
| `ExpectedArmySize` / `ExpectedNavySize` | `expected_army_size` / `expected_navy_size` | Fractional army size. |
| `ArmyStackCount` | `units` list length | Army/navy stacks. |
| `SubunitCount` | `owned_subunits` list length | Mixed land/sea subunits. |
| `LocationCount` | `owned_locations` length or sum of `amount_of_location_rank` | Rank keys: `city`, `town`, `rural_settlement`. |
| `Population` | `last_months_population` | Scaled pops, not individuals. |
| `WarExhaustion` / `Inflation` | `currency_data.war_exhaustion` / `inflation` | |
| `GreatPower` / `GreatPowerRank` | `great_power` / `great_power_rank` | `yes` / integer. |

## Diplomacy (`diplomacy_manager`)

Per-country block `diplomacy_manager.<countryId>` plus later unkeyed `dependency` / `scripted_mutual` / `scripted_oneway` members.

| Snapshot field | Save path | Notes |
|---|---|---|
| `Rivals` | `<player>.rivals_2.list[].country` | Country ids. |
| `Allies` | `scripted_mutual` where `named_targets[].target.object=alliance` and `first` or `second` is the player | |
| `Subjects` | `dependency` with `first=player`; type from `named_targets[].target.object` (`vassal`, `dominion`, `fiefdom`, …) | `first` is overlord, `second` is subject. |
| `Overlord` | `dependency` with `second=player` | |
| `Relations` | `<player>.relations.<otherId>` | `disposition` plus sum of `timed_biases.Opinion[].value`. Only rivals, allies, subjects, and overlord are kept (full map is huge). |

`scripted_oneway` (guarantees, tariff exemptions, …) is not in the snapshot model.

## Wars (`war_manager.database`)

The `names=` blob is skipped. Database values may be `none`, a war object (`all`, `war_name`, `original_attacker`), or unrelated unit AI objects (skipped unless they have `all`).

| Snapshot field | Save path | Notes |
|---|---|---|
| `Name` | `war_name.name` | Loc key, e.g. `CIVIL_WAR_NAME`. |
| `OriginalAttackerTag` | `original_attacker` resolved via tags | |
| `Participants` | `all[]` | `country`, `status` (`Active`), `all_history[].request.side` (`Attacker`/`Defender`), `all_history[].joined.score.JoiningWar` as participation. |

Only wars that include the player with missing or `Active` status are kept.

## Estates (`estate_manager.database`)

Country points at estate ids in `government.estates` (`nobles_estate=16161`, …). Snapshot reads the estate rows for the player country.

| Snapshot field | Save path | Notes |
|---|---|---|
| `Type` | `estate_type` | `crown_estate`, `nobles_estate`, … |
| `Satisfaction` | `satisfaction` | 0–1 scale in the sample. |
| `WealthImpact` | `wealth_impact` | |
| `Gold` | `gold` | Absent on some estates (e.g. crown). |
| `Exists` | `existence` | `yes` when present. |

**Not in the save:** no `estate_power` / influence share field. Omitted from the model.

## Market (`market_manager` + capital location)

| Snapshot field | Save path | Notes |
|---|---|---|
| `MarketId` | `locations.locations.<capital>.market` | Capital from `countries.database.<id>.capital`. `market_manager` is **before** `locations` in the file, so all markets are kept compact and joined after. |
| `CenterLocationId` | `market_manager.database.<id>.center` | |
| `Price` | `…price` | Single food/market price, **not** a per-good price table. No `prices={}` map in the sample. |
| `Population` | `…population` | |
| `ProducedGoods` | player `last_month_produced` | Country-level goods output (key goods). |

## Other countries

Compact rows from every non-dummy `countries.database` entry except the player: tag (no localized name), treasury, population, expected army/navy, location count, `Rival` from the player rival list.

**Neighbor:** location records have `owner` but **no adjacency / neighbor list**. `Neighbor` is always `false`. Do not infer it.

## Intentionally omitted (not in save or too heavy)

- Ironman boolean (sample has none; see metadata).
- Estate power/influence.
- Per-good market prices.
- Localized names for AI countries.
- Land adjacency / neighbors.
- Character DNA, dead characters, most diplomacy timed-bias types other than Opinion.
- `war_manager.names` localization trees.

## Streaming notes

One pass over a `TextReader`. Unused top-level sections use `ClausewitzReader.SkipValue` (brace depth, quoted strings not allocated when not peeked). Inside `countries.database`, only listed keys are materialized; the rest are skipped. Ids (religion, culture, ruler, market, tags) are resolved after the pass.
