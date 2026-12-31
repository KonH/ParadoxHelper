# MCP tools

Server: `paradox-helper`, stdio (`ParadoxHelper.exe mcp`, or `dotnet ParadoxHelper.Mcp.dll` from a build). Tool names are game-prefixed except the host diagnostic tool. Results are compact JSON text in MCP text content. Failures are MCP tool errors with actionable messages; no partial snapshot is returned.

## Shared snapshot envelope

Snapshot section tools return `data` plus `dataAge`. Unavailable nullable fields are omitted (for `eu5_get_market`, the market fields; `data` itself is always present). Zeros the game leaves out of a save are returned as `0` ([which fields](eu5-save-format.md#values-the-game-leaves-out)). Manpower, sailors, population, army strength and levies are numbers of people; other numbers retain the save's units. Script keys and unlocalized tags remain unchanged.

```json
{"dataAge":{"saveName":"autosave.eu5","saveWriteTimeUtc":"2026-12-27T12:00:00+00:00","ageSeconds":120,"inGameDate":"1530.4.1"},"data":{}}
```

Examples below abbreviate the envelope to `dataAge: {}` for readability. Every real snapshot response supplies all four age fields above. Data is as fresh as the latest manual save or autosave, not the live process. See [eu5-save-format.md](eu5-save-format.md) for field availability and units.

## get_server_status

Parameters: none. Diagnose missing game tools. Includes plugins that failed to load or construct, with directory and error. A loaded non-game plugin may have no MCP tools.

```json
{"loadedPlugins":[{"id":"eu5","displayName":"Europa Universalis V","directory":"C:/Users/me/AppData/Local/Temp/.net/ParadoxHelper/a1b2c3/plugins/eu5"}],"failedPlugins":[{"directory":"C:/plugins/broken","error":"Assembly is missing"}]}
```

## eu5_get_status

Parameters: none. Check process state, phase from `debug.log`, bundled rakaly availability, latest save freshness and ironman. `processRunning`, `phase` and `rakalyPresent` are always returned (`rakalyPresent` checks the executable's existence, not its version). The latest snapshot is resolved too, potentially melting it. If that fails (no saves, rakaly missing, melt or extraction failure), `dataAge` and `ironman` are omitted and `snapshotError` carries the message; the call itself still succeeds. A stopped game may still have a usable save. A running game without `debug.log` is an error.

```json
{"processRunning":true,"phase":"InGame","rakalyPresent":true,"dataAge":{},"ironman":false}
```

```json
{"processRunning":false,"phase":"NoGame","rakalyPresent":true,"snapshotError":"No EU5 saves found. Create a manual save or enable autosaves in EU5."}
```

`ironman` is `true` or `false` from the save metadata; it is omitted when there is no readable save or the save has no metadata block.

## eu5_get_country_overview

Parameters: none. Start country analysis. `data.metadata` contains date, version, playthrough, label and player name (`ironman` omitted when unknown). `data.player` is schema 6: `government`, `finances`, `military`, religion, culture, locations. Tag is only on `player`, not metadata.

```json
{"dataAge":{},"data":{"metadata":{"date":"1530.4.1","playerName":"Velikiy Novgorod"},"player":{"tag":"NOV","countryId":2020,"government":{"type":"republic","governmentPower":100},"finances":{"treasury":197468.6},"stability":28.95}}}
```

## eu5_get_finances

Parameters: none. Budget analysis from `Player.Finances`: treasury, last-month income/expenses, non-exhaustive `incomeBreakdown`, partial `maintenanceBreakdown`, debt, loan count and inflation. `debt` and `loanCount` are 0 without loans and omitted when the save has no loan database.

```json
{"dataAge":{},"data":{"treasury":197468.6,"income":383.7,"expenses":939.4,"incomeBreakdown":[{"name":"last_months_tax_income","amount":98.6}],"maintenanceBreakdown":[{"name":"ArmyMaintenance","amount":75.2}],"debt":12.5,"loanCount":1,"inflation":0.001}}
```

## eu5_get_military

Parameters: none. Military capacity from `Player.Military`: manpower/max, sailors/max, `army` (current strength of regular regiments, raised levies and hired mercenaries, plus `leviesBeingRaised`: levies ordered in the last 15 days that are not in the field yet and are no longer in `levies.available`), `levies`, expected army/navy size, `unitCount` (land and navy stacks mixed), subunit count, war exhaustion. Expected sizes are fractional game metrics, not regiment inventories. `maxManpower` / `maxSailors` of 0 means that nothing in the country produces them now; it is normal for most countries early in the game.

`levies` is an **estimate** of the levies that can still be raised: `available` now and the `maximum` with every province recovered. It needs the installed game; when it cannot be calculated, `unavailable` holds the reason instead ([method and accuracy](eu5-save-format.md#levies-that-can-still-be-raised)). `army` is omitted when the save has no regiment data.

```json
{"dataAge":{},"data":{"manpower":1396,"maxManpower":20429,"sailors":2900,"maxSailors":3800,"expectedArmySize":16.3,"expectedNavySize":7,"unitCount":2,"subunitCount":3,"warExhaustion":0.09,"army":{"regulars":4646,"raisedLevies":0,"mercenaries":0,"leviesBeingRaised":0},"levies":{"available":19642,"maximum":22352}}}
```

## eu5_get_diplomacy

Parameters: none. Player allies, subjects (with type), overlord when present, rivals and selected relations. Relations cover the player's relevant diplomatic partners, not every country.

```json
{"dataAge":{},"data":{"allies":[{"tag":"SWE","countryId":3}],"subjects":[{"tag":"SWE","countryId":3,"subjectType":"vassal"}],"rivals":[{"tag":"SWE","countryId":3}],"relations":[{"tag":"SWE","countryId":3,"disposition":"friendly","timedOpinion":7}]}}
```

## eu5_get_wars

Parameters: none. Active player wars only (`status=Active`). Leaders: `originalAttackerTag` and `originalDefenderTag`. War-level `attackerScore`/`defenderScore` when present. Each participant has named `score` amounts (`Combat`, `Siege`, `JoiningWar`, …) and `participation` as their sum. Names may be localization keys.

```json
{"dataAge":{},"data":[{"name":"NORMAL_WAR_NAME","originalAttackerTag":"NOV","originalDefenderTag":"SWE","attackerScore":11,"defenderScore":25,"participants":[{"tag":"NOV","countryId":2020,"side":"Attacker","status":"Active","score":[{"name":"Combat","amount":277.48},{"name":"Siege","amount":1.12},{"name":"JoiningWar","amount":1}],"participation":279.6}]}]}
```

## eu5_get_estates

Parameters: none. Estate satisfaction and captured wealth fields. Satisfaction is a fraction in the current save format. No influence share is inferred.

```json
{"dataAge":{},"data":[{"type":"nobles_estate","satisfaction":0.5,"wealthImpact":0.1,"gold":12,"exists":true}]}
```

## eu5_get_market

Parameters: none. Capital market `foodPrice`, per-good `goods` (`price`/`supply`/`demand`), and country `producedGoods`. `data` omits market id/prices when the capital has no market join; missing fields are not zeros. A good always has `supply` and `demand`, 0 when there is none.

```json
{"dataAge":{},"data":{"marketId":3,"centerLocationId":5272,"foodPrice":0.01163,"population":10000,"goods":[{"name":"clay","price":0.35348,"supply":12.5,"demand":11.2}],"producedGoods":[{"name":"fur","amount":505.5}]}}
```

## eu5_great_power_gap

Parameters: none. Great power status and what changes it. Saved facts are always returned: `player`, `greatPowerCount`, `weakestGreatPower`, `pointsVersusWeakest`, and `overlordTag` for a subject.

`areas` is a projection from the save plus the [installed game files](architecture.md#installed-game-files). When it is not possible (game not found, other map, mod playset, thresholds that contradict the saved great and regional power flags, or fewer than 75% of the countries matching their saved points), `areas` is omitted and `areasUnavailable` has the reason; the call still succeeds.

- `greatPowerThreshold`, `regionalPowerThreshold`; `startPoints` = saved points, or for a subject (which has none) the points its land would give after independence; `pointsAboveGreatPower` = `startPoints` minus the threshold, negative when points are missing; `pointsWithAllCandidates` = `startPoints` plus every candidate.
- `check`: points of all independent countries, recomputed and compared with the save. `sameGameBuild` is false when the install is not the build that wrote the save.
- `warnings`: what makes this projection less certain.
- `counted`: areas that give points now. `spare` = locations that can be lost before the area stops counting, with land of subjects in full; `spareWithoutSubjects` = the same for own land, negative when the area counts only because of subjects.
- `candidates`: the 12 best areas that give no points yet, plus those used by a route, in regions where the country or a subject holds land, by points per `missing` location. `missing` counts own land only; `missingIfSubjectsCount` adds `heldBySubjects` in full. `holders` lists the other owners, largest first; `tag` is omitted for unowned land; `relation` is `ally`, `rival`, `atWar`, `subject`, `overlord` or `unowned`; `locations` is omitted above 10. `candidatesOmitted` counts the rest.
- `regionalPowerRoute`, `fewestLocationsRoute`: the set of candidate areas that reaches the threshold with the fewest locations. It says nothing about difficulty. Omitted when reached, or when `pointsWithAllCandidates` is below the threshold.

Area rule and evidence: [eu5-save-format.md](eu5-save-format.md#great-power-points).

```json
{"dataAge":{},"data":{"player":{"tag":"PIS","greatPower":false,"points":0,"rank":1397},"greatPowerCount":9,"weakestGreatPower":{"tag":"ENG","greatPower":true,"points":46,"rank":9},"pointsVersusWeakest":-46,"areas":{"greatPowerThreshold":40,"regionalPowerThreshold":20,"startPoints":0,"pointsAboveGreatPower":-40,"pointsWithAllCandidates":125,"check":{"sameGameBuild":true,"countriesCompared":65,"countriesExact":65,"largestDifference":0,"playerRecomputedPoints":0},"warnings":[],"counted":[],"candidates":[{"area":"tuscany_area","region":"italy_region","points":16,"owned":4,"heldBySubjects":0,"needed":16,"missing":12,"missingIfSubjectsCount":12,"holders":[{"tag":"LUC","count":3,"overlordTag":"VER","locations":["lucca","massa","pescia"]}]}],"candidatesOmitted":2,"regionalPowerRoute":{"targetPoints":20,"projectedPoints":24,"locations":21,"areas":["tuscany_area","lazio_area"]},"fewestLocationsRoute":{"targetPoints":40,"projectedPoints":40,"locations":42,"areas":["tuscany_area","campania_area","lazio_area","liguria_area"]}}}}
```

## eu5_weakest_enemies

Parameters: none. Neighbors of the player ordered by how weak they are in a war that the player starts. Needs the [installed game files](architecture.md#installed-game-files) for borders, war rules, levies and names; without them, or with another map or mods, the call fails with the reason.

- A side (`you`, `expected`, `worstCase`) has `regulars` (mercenaries included), `raisedLevies` (those being raised included), `availableLevies` (estimate of those that can be raised now), `maximumLevies` (estimate with every province recovered), `total` and `parties`. `total` is regulars plus raised and available levies. All troops are people.
- `leviesUnknown` of a side: tags of parties whose levies cannot be estimated. Their `availableLevies` and `maximumLevies` are omitted, the sums of the side leave them out, and `warnings` gives the reason. When no country can have an estimate, the call fails.
- `parties[].role`: `self`, `subject`, `overlord`, or the game key of the treaty or organization, such as `alliance`, `guarantee`, `union`, `hre`. `certain` is false for a country that may refuse or whose rule has an unknown condition. `yourAlly` marks a defender allied with the player.
- `you`: the player and those who join its attacks by rule (subjects, an overlord, members of organizations), computed against an outsider without treaties. `yourAllies` are listed apart because they may refuse or depend on an unknown condition; each entry includes the subjects that follow it. `unknownCondition` marks one that joins without being asked when a condition holds that the save does not answer.
- `yourSide` of a target: present only when other countries join against this target, for example a coalition against it. The ratios and the order use it. `yourAllies` of a target: helpers possible against it that are not in the list above and do not defend it.
- `targets`: the 12 weakest by `worstCase.total` relative to the player's side, then by `expected.total`; `targetsOmitted` counts the rest. Targets with `worstCase.leviesUnknown` come last and are always listed. `expected` = countries that join by the rules of the game. `worstCase` adds those who can be called. The target, its overlords and co-belligerents such as the emperor bring their allies and organizations.
- `sameWar`: other neighbors with the same sides, each with its own `contact`, `casusBelli`, `possibleTruce`, `unresolved` and `possiblyBlocked`.
- `strengthRatio`, `worstCaseRatio`: the player's side divided by the total of the side; omitted when it has no troops or has `leviesUnknown`. `manpower` is omitted when the save has none.
- `contact`: touching pairs of locations by land and across straits, from the land of the player and of subjects that join; `throughSubjects` when only land of subjects touches. Countries across open sea are not neighbors.
- `possibleTruce`: the save has no end date, so `endsNotBefore` and `endsNotAfter` are the end of the last war plus the shortest and longest truce. `withTag` names the overlord when its truce is the later one. Before `endsNotBefore` the neighbor is in `blocked`.
- `casusBelli`: stored ones of the player against the target. The game can offer more by script.
- `coalitionAgainstYou`: members of every organization whose target is the player.
- `unresolved`: organizations that may defend the target by a condition the save does not answer, such as the state of a situation. `possiblyBlocked`: organizations that may forbid the war, by such a condition or by a rule of an organization that only the target's overlord belongs to.
- `blocked[].reason`: `atWar`, `fightingTogether` (on the player's side in another war), `revolter` (in a civil war), `overlord`, `sameOverlord`, `overlordAtWar`, `truce`, or the game key of a treaty or organization that forbids the war, such as `alliance` or `union`.
- `warnings` also names countries left out because they own no locations, and whether a subject player may declare wars.

How a rule is evaluated: [eu5-save-format.md](eu5-save-format.md#who-joins-a-war).

```json
{"dataAge":{},"data":{"you":{"regulars":4646,"raisedLevies":2977,"availableLevies":19642,"maximumLevies":26313,"total":27265,"parties":[{"tag":"NOV","name":"Velikiy Novgorod","role":"self","certain":true,"regulars":4646,"raisedLevies":0,"availableLevies":19642,"maximumLevies":22352,"yourAlly":false}]},"yourAllies":[],"coalitionAgainstYou":[],"warnings":["Levies that are not raised yet are an estimate."],"targets":[{"tag":"LIV","name":"Livonia","locations":10,"contact":{"landBorders":16,"straits":0,"throughSubjects":false},"manpower":4850,"expected":{"regulars":2100,"raisedLevies":0,"availableLevies":9991,"maximumLevies":9991,"total":12091,"parties":[{"tag":"LIV","name":"Livonia","role":"self","certain":true,"regulars":2100,"raisedLevies":0,"availableLevies":4217,"maximumLevies":4217,"yourAlly":false}]},"worstCase":{"regulars":3500,"raisedLevies":0,"availableLevies":15268,"maximumLevies":15268,"total":18768,"parties":[{"tag":"LIV","name":"Livonia","role":"self","certain":true,"regulars":2100,"raisedLevies":0,"availableLevies":4217,"maximumLevies":4217,"yourAlly":false}]},"strengthRatio":2.25,"worstCaseRatio":1.45,"unresolved":[],"possiblyBlocked":[],"atWarWith":[],"casusBelli":[],"rival":false,"sameWar":[{"tag":"AAA73","name":"Semigalia","contact":{"landBorders":3,"straits":0,"throughSubjects":false},"casusBelli":[],"unresolved":[],"possiblyBlocked":[]}]}],"targetsOmitted":2,"blocked":[{"tag":"SMO","name":"Smolensk","reason":"truce","truce":{"lastWarEnded":"1530.2.10","endsNotBefore":"1535.2.10","endsNotAfter":"1545.2.10"}}]}}
```

## eu5_best_trades

Parameters: none. New trades between markets, ranked by the monthly profit they add for the whole country (treasury and estates together). Needs the [installed game files](architecture.md#installed-game-files) for goods, costs, modifiers and names; without them, or with another map or mods, the call fails with the reason. A save without trade paths returns only `noTrade` and empty lists.

- `noTrade`: why there is nothing to suggest (no capacity, too little capacity, all capacity in idle trades, no profitable route, or no route better than the current trades). Omitted when there are routes.
- `current`: `trades` and their `estimatedProfit` at current prices. `crownIncome` is the treasury's trade income of last month as recorded by the game, omitted when nothing is recorded; the treasury's share of a new trade is not predicted. `capacityCheck` is the share of current trades whose capacity use the model reproduces within 0.01 per unit of transport cost, omitted without trades. `losing`: up to 5 trades that lose the most.
- `markets`: markets where the player has trade capacity, largest first. `idle` is capacity of trades that moved nothing; new trades do not use it.
- `warnings`: another game build, the first year of the game, automated trade, a `capacityCheck` below 0.8, current trades without a path or with an import tariff, a tenth or more of the capacity idle.
- `routes`: up to 8 alternatives, the largest `gain` first, one per good. Each assumes that it is the only new trade, so gains cannot be added. Routes the player already trades and the slave trade are left out.
- `direction`: `export` uses the capacity of `from`, `import` the capacity of `to`.
- `volume`: goods per month with the largest gain. `available`: what `from` can still export. `limitedBy`: `supply`, `capacity` (free and replaceable capacity of that market is used up), `tradeSize` (50 capacity, the largest trade considered) or `diminishingReturns` (more gains less because prices move or replaced trades earn more).
- `capacity`: capacity to assign. `capacityPerUnit` is above the transport cost of the good beyond `model.tradeRange`.
- `gain` = `profit` − `replaces.profitGivenUp` + `effectOnOwnTrades`. `profit` uses the `after` prices, the worst case of the price effect; `profitAtCurrentPrices` assumes that prices stay. `effectOnOwnTrades` is what current trades of this good in the same markets lose through that price effect; never positive.
- `breakdown`: parts of `profit`; `buy` and `sell` include efficiency modifiers, costs are positive numbers.
- `buyPrice`, `sellPrice`: `now` and `after`, the price with the full effect of this trade when nothing else changes. `after` is a worst case of that effect and no forecast: observed prices moved far less, even over two years.
- `replaces`: omitted when free capacity is enough. Otherwise `trades` names every current trade of that market that gives up capacity, the least profitable per capacity first. Losing trades count as 0 in `profitGivenUp`.
- `volumes`: the same route at half and 1.5 times the volume and at the maximum.
- `risks`: at least a quarter of the demand comes from construction or an event with an end date (with the months left) or one that a situation ends; at least a quarter of the available goods comes from an event that lowers demand; the target has no supply or demand of the good; a subvention that is left out.
- `unverifiedRoutes`: `access` is `unverified` and `unverified` says what may close the route, or names an import tariff whose cost is unknown and left out. Up to 3 that gain more than the best open route, or the best 3 when there is none.
- `excluded`: number of otherwise profitable routes closed to the player, by reason: `undiscovered`, `embargo`, `isolation`, `exportBan`, `importBan`.
- `model`: `tradeRange`, `notModeled` (modifiers of the player with conditions that are not evaluated) and `limits`.

Formulas, evidence and accuracy: [eu5-save-format.md](eu5-save-format.md#trade).

```json
{"dataAge":{},"data":{"current":{"trades":388,"estimatedProfit":546.23,"crownIncome":251.63,"capacityCheck":1,"losing":[{"good":"Pepper","from":"Pest","to":"London","capacity":2.39,"profit":-2.16}]},"markets":[{"market":"Genoa","capacity":13.91,"free":0,"idle":0,"trades":4,"estimatedProfit":6.7}],"warnings":[],"routes":[{"good":"Coffee","from":"Debra Berhan","to":"Genoa","access":"open","unverified":[],"direction":"import","volume":4.79,"available":5.28,"limitedBy":"capacity","capacity":12.91,"capacityPerUnit":2.69,"gain":24.74,"profit":30.87,"profitAtCurrentPrices":38.41,"effectOnOwnTrades":0,"breakdown":{"buy":13.56,"sell":46.05,"maintenance":1.61,"toll":0,"tariff":0},"buyPrice":{"now":2.28,"after":2.83},"sellPrice":{"now":9.74,"after":8.88},"replaces":{"capacity":12.91,"profitGivenUp":6.13,"trades":[{"good":"Iron","from":"Kraków","to":"Genoa","capacity":0.78,"profit":0.31},{"good":"Silver","from":"Pest","to":"Genoa","capacity":9.28,"profit":4.16},{"good":"Copper","from":"Pest","to":"Genoa","capacity":2.85,"profit":1.66}]},"volumes":[{"volume":2.4,"capacity":6.46,"profit":17.26,"gain":14.41},{"volume":4.79,"capacity":12.91,"profit":30.87,"gain":24.74}],"risks":["99% of the demand in Genoa comes from an event with 15 months left."]}],"unverifiedRoutes":[],"excluded":{"exportBan":48,"importBan":103,"undiscovered":11546},"model":{"tradeRange":880,"notModeled":[],"limits":["Profit is for the whole country. The split between treasury and estates is not predicted."]}}}
```

## eu5_best_export_production

Parameters: none. Export production from goods produced in the country's own markets, ranked by the monthly gain for the whole country. Needs the installed game files. A save without trade paths or buildings returns only `noProduction` and empty lists.

- `noProduction`: why there is nothing to suggest. Omitted when there are options.
- `options`: up to 8 alternatives, the largest `gain` first, one per good. Each assumes that it is the only change.
- `action`: `build`, `upgrade` or `changeMethod`. `changeMethod` applies to every level of the existing building.
- `inputs`: extra own-market goods the change needs, with `ownAvailable` and estimated `playerShare`.
- `output`: extra goods per month. `export` is the route that takes that output, with the trade tool's capacity, replacement and risk fields. `export.buyPriceNow` is the source price after the new production; `export.buyPriceAfter` is that price after the export; `sellPriceNow` and `sellPriceAfter` are the prices at the destination.
- `gain`: production at the prices after the change, plus the export gain, minus the current building. The local sale is not counted twice.
- `unverifiedOptions`: location rules, methods, caps or export access that are not fully checked. Listed only when better than every open option. A verified option of the same good can still appear in `options`.
- `model.limits`: own-resource rule, omitted modifiers, omitted construction cost, and that options are alternatives.

Own means produced in the market where the building stands, after current demand and export commitments. Imports do not count. A local sale does not qualify.

Formulas and evidence: [eu5-save-format.md](eu5-save-format.md#export-production).

## eu5_best_import_production

Parameters: none. Export production where at least one added input has to be imported, ranked by what the building adds to the monthly gain of the whole country. Needs the installed game files. A save without trade paths or buildings returns only `noProduction` and empty lists.

- `noProduction`, `options`, `unverifiedOptions`, `warnings`, `model.limits`: as in `eu5_best_export_production`.
- `inputs`: every added input with `amount`, `source` (`local`, `imported`, `partlyImported`), `ownAvailable`, estimated `playerShare` and the current `price` in the building's market.
- `inputs[].import`: the new trade that brings the missing amount, omitted for a local input. It has the fields of `export`; `capacityMarket` names the market whose capacity it takes, `direction` is `export` when that is the source. The volume can be above the missing amount because of the smallest trade.
- `capacity`: trade capacity of the imports and the export together. A current trade appears in several `replaces` when they share it.
- `gain`: the total, `productionProfit` + each `inputs[].import.gain` + `export.gain`. Options without a positive total are left out.
- `importAloneGain`: what the best part of the same imports (route, volume, capacity market) earns without the building and the export; 0 when none gains.
- `buildingGain` = `gain` − `importAloneGain`, the building's contribution. It orders `options` and picks the option of each good; a low or negative value only ranks lower, and `risks` says so.

An option whose added inputs are all covered by own production belongs to `eu5_best_export_production` and is not listed. A local sale does not qualify.

Formulas and evidence: [eu5-save-format.md](eu5-save-format.md#export-production-from-imports).

## eu5_get_recent_events

Parameters: `category` (optional, case-insensitive enum name; numbers are rejected), `limit` (integer, default 50, range 1-500). Categories: `General`, `WarDeclared`, `Colonisation`, `Exploration`, `NewYear`, `Religion`, `CivilWar`, `Revolt`. Invalid filters or limits are errors.

World-wide `game.log` lines from the current game session, not limited to the player and not tied to the latest save. Newest first, filtered before limiting. Reads the current `game.log` on each request, so repeated requests can return the same events; replacement or truncation of the log does not retain old events. Missing log is an error. No `dataAge`: events come from logs, not a save. Dates appear only when the log supplies them; `knownYear` may exist without a full date.

`rawText` is the log line as written: it keeps the `[time][source.cpp:line]: ` prefix and any trailing whitespace, and some lines contain raw markup such as `TOOLTIP:AREA,...` (cleaning is not done here).

```json
{"events":[{"category":"WarDeclared","rawText":"[20:45:34][diplomatic_action_war.cpp:482]: WAR: Xià declared war on Wǔdìng ","knownYear":1527}]}
```

## eu5_compare_saves

Parameters: `olderSave` and `newerSave` (optional strings; supply both or neither). Defaults to the previous save versus latest, ordered by UTC write time with file name as tie-breaker. Explicit inputs are file names such as `autosave.eu5`, never paths; if they are given in the wrong order they are swapped by write time, so `change` is always newer minus older. An invalid name error names the offending parameter. Only existing regular `.eu5` files in the save folder are accepted. At least two saves are required for default comparison. Different playthrough IDs or player tags are rejected.

`older` is the older source's full age object; `dataAge` describes the newer source. `metrics` includes before, after and signed change where both values exist: treasury, income, expenses, debt, stability, prestige, manpower, sailors, population, regular troops, available levies (estimate), location count, expected army/navy size, war exhaustion and inflation. Lists return `added`/`removed`: tags for allies/rivals, `tag:subjectType` for subjects, and `name:originalAttackerTag:originalDefenderTag:sortedParticipantTags` for wars. Participant changes can appear as removal and addition.

```json
{"older":{"saveName":"previous.eu5","saveWriteTimeUtc":"2026-12-27T11:00:00+00:00","ageSeconds":3720,"inGameDate":"1530.3.1"},"dataAge":{},"metrics":{"treasury":{"before":100,"after":120,"change":20}},"wars":{"added":[],"removed":[]},"allies":{"added":["SWE"],"removed":[]},"subjects":{"added":["PSK:vassal"],"removed":[]},"rivals":{"added":[],"removed":["DAN"]}}
```

## eu5_find_country

Parameters: `query` (required nonempty string, validated before any save is loaded). Match an exact tag, or a case-insensitive substring of the **player** localized name. Other countries have no display names in the save; search them by tag. Countries without owned locations are omitted: dead tags and countries based on pops or buildings. Empty results are valid; no saves is an error. Summary fields: tag, player `name` only, country ID, treasury, population, expected army/navy size, location count, `rival`, `atWar`, `army` and `levies` (as in `eu5_get_military`). For the player row `atWar` is true when the player has an active war and `rival` is omitted.

```json
{"dataAge":{},"data":[{"tag":"NOV","name":"Velikiy Novgorod","countryId":2020,"treasury":197468.6,"population":5179313,"expectedArmySize":16.3,"expectedNavySize":7,"locationCount":2,"atWar":true,"army":{"regulars":4646,"raisedLevies":0,"mercenaries":0,"leviesBeingRaised":0},"levies":{"available":19642,"maximum":22352}}]}
```
