# MCP tools

Server: `paradox-helper`, stdio (`ParadoxHelper.Mcp.exe`, or `dotnet ParadoxHelper.Mcp.dll`). Tool names are game-prefixed except the host diagnostic tool. Results are compact JSON text in MCP text content. Failures are MCP tool errors with actionable messages; no partial snapshot is returned.

## Shared snapshot envelope

Snapshot section tools return `data` plus `dataAge`. Unavailable nullable fields are omitted, including `data` when no market was captured. Numbers retain the save's units; manpower, sailors and population are not converted to individual people. Script keys and unlocalized tags remain unchanged.

```json
{"dataAge":{"saveName":"autosave.eu5","saveWriteTimeUtc":"2026-12-27T12:00:00+00:00","ageSeconds":120,"inGameDate":"1530.4.1"},"data":{}}
```

Examples below abbreviate the envelope to `dataAge: {}` for readability. Every real snapshot response supplies all four age fields above. Data is as fresh as the latest manual save or autosave, not the live process. See [eu5-save-format.md](eu5-save-format.md) for field availability and units.

## get_server_status

Parameters: none. Diagnose missing game tools. Includes plugins that failed to load or construct, with directory and error. A loaded non-game plugin may have no MCP tools.

```json
{"loadedPlugins":[{"id":"eu5","displayName":"Europa Universalis V","directory":"C:/ParadoxHelper/plugins/eu5"}],"failedPlugins":[{"directory":"C:/plugins/broken","error":"Assembly is missing"}]}
```

## eu5_get_status

Parameters: none. Check process state, phase from `debug.log`, latest save freshness, ironman and bundled rakaly availability. Resolves the latest snapshot, potentially melting it; no saves or a failed melt is an error. A stopped game may still have a usable save. `rakalyPresent` checks the executable's existence, not its version. Unknown ironman state follows snapshot availability.

```json
{"processRunning":true,"phase":"InGame","dataAge":{},"ironman":false,"rakalyPresent":true}
```

## eu5_get_country_overview

Parameters: none. Start country analysis. `data.metadata` contains date, version, playthrough, label and player identity; `data.player` contains all captured player metrics, government, ruler, religion and culture.

```json
{"dataAge":{},"data":{"metadata":{"date":"1530.4.1","playerTag":"NOV","playerName":"Velikiy Novgorod"},"player":{"tag":"NOV","name":"Velikiy Novgorod","countryId":2020,"governmentType":"republic","treasury":197468.6,"stability":29}}}
```

## eu5_get_finances

Parameters: none. Budget analysis: treasury, income, expenses, expense breakdown, debt, loan count and inflation. Income and expenses are last-month totals.

```json
{"dataAge":{},"data":{"treasury":197468.6,"income":383.7,"expenses":939.4,"expenseBreakdown":[{"name":"ArmyMaintenance","amount":100}],"debt":12.5,"loanCount":1,"inflation":0.1}}
```

## eu5_get_military

Parameters: none. Military capacity: manpower/max, sailors/max, expected army/navy size, stack count, mixed land/sea subunit count, war exhaustion. Expected sizes are fractional game metrics, not regiment inventories.

```json
{"dataAge":{},"data":{"manpower":1.4,"maxManpower":20.4,"sailors":4,"maxSailors":8,"expectedArmySize":12.5,"expectedNavySize":3,"armyStackCount":2,"subunitCount":3,"warExhaustion":0}}
```

## eu5_get_diplomacy

Parameters: none. Player allies, subjects (with type), overlord when present, rivals and selected relations. Relations cover the player's relevant diplomatic partners, not every country.

```json
{"dataAge":{},"data":{"allies":[{"tag":"SWE","countryId":42}],"subjects":[{"tag":"PSK","countryId":43,"subjectType":"vassal"}],"rivals":[],"relations":[{"tag":"SWE","countryId":42,"disposition":"friendly","opinion":7}]}}
```

## eu5_get_wars

Parameters: none. Active player wars with captured leaders and participants; names may be localization keys. Missing scores or participant details are omitted.

```json
{"dataAge":{},"data":[{"name":"TEST_WAR","originalAttackerTag":"NOV","participants":[{"tag":"NOV","countryId":2020,"side":"Attacker","status":"Active","participation":1}]}]}
```

## eu5_get_estates

Parameters: none. Estate satisfaction and captured wealth fields. Satisfaction is a fraction in the current save format. No influence share is inferred.

```json
{"dataAge":{},"data":[{"type":"nobles_estate","satisfaction":0.5,"wealthImpact":0.1,"gold":12,"exists":true}]}
```

## eu5_get_market

Parameters: none. Capital market and country-level produced goods; serialize only the market fields captured by the snapshot. Absence of a field is not a zero price or production value.

```json
{"dataAge":{},"data":{"marketId":7,"centerLocationId":100,"price":1.5,"population":20,"producedGoods":[{"name":"fur","amount":2}]}}
```

## eu5_get_recent_events

Parameters: `category` (optional, case-insensitive enum name), `limit` (integer, default 50, minimum 1). Categories: `General`, `WarDeclared`, `Colonisation`, `Exploration`, `NewYear`, `Religion`, `CivilWar`, `Revolt`. Invalid filters or limits are errors.

Newest events first, filtered before limiting. Reads the current `game.log` on each request, so repeated requests can return the same events; replacement or truncation of the log does not retain old events. Missing log is an error. No `dataAge`: events come from logs, not a save. Dates appear only when the log supplies them; `knownYear` may exist without a full date.

```json
{"events":[{"category":"WarDeclared","rawText":"WAR: Xia declared war on Wuding","knownYear":1527}]}
```

## eu5_compare_saves

Parameters: `olderSave` and `newerSave` (optional strings; supply both or neither). Defaults to the previous save versus latest, ordered by UTC write time with file name as tie-breaker. Explicit inputs are file names such as `autosave.eu5`, never paths. Only existing regular `.eu5` files in the save folder are accepted. At least two saves are required for default comparison. Different playthrough IDs or player tags are rejected.

`older` is the older source's full age object; `dataAge` describes the newer source. `metrics` includes before, after and signed change where both values exist: treasury, income, expenses, debt, stability, prestige, manpower, sailors, population, location count, expected army/navy size, war exhaustion and inflation. Lists return `added`/`removed`: tags for allies/rivals, `tag:subjectType` for subjects, and `name:originalAttackerTag:sortedParticipantTags` for wars. War identity is limited to fields available in the snapshot; participant changes can appear as removal and addition.

```json
{"older":{"saveName":"previous.eu5","saveWriteTimeUtc":"2026-12-27T11:00:00+00:00","ageSeconds":3720,"inGameDate":"1530.3.1"},"dataAge":{},"metrics":{"treasury":{"before":100,"after":120,"change":20}},"wars":{"added":[],"removed":[]},"allies":{"added":["SWE"],"removed":[]},"subjects":{"added":["PSK:vassal"],"removed":[]},"rivals":{"added":[],"removed":["DAN"]}}
```

## eu5_find_country

Parameters: `query` (required nonempty string). Match an exact tag or case-insensitive name substring. Searches the player and other captured countries. AI localized names may be absent; use tags. Empty results are valid; no saves is an error. Summary fields are tag, name when available, country ID, treasury, population, expected army/navy size and location count.

```json
{"dataAge":{},"data":[{"tag":"NOV","name":"Velikiy Novgorod","countryId":2020,"treasury":197468.6,"population":20,"expectedArmySize":12.5,"expectedNavySize":3,"locationCount":2}]}
```
