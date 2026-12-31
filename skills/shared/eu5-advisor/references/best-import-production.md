# Set up export production from imported resources

The tool finds a good to produce for export when at least one input has to be imported. All money is ducats per month for the **whole country**. In-game: create the imports in the market that provides the capacity, build or change the building, then create the export.

**Imported resources:** at least one added input is not covered by goods produced in the building's market (left after current demand). The missing part comes from a new import. Options whose inputs are all covered are in [best-export-production](best-export-production.md). A local sale of the new output does not qualify.

## Check

`eu5_get_status`, then `eu5_best_import_production`. If either returns an error or **`snapshotError`**, report it and stop. Else quote **`dataAge`**.

| JSON | Notes |
|---|---|
| `noProduction` | Why there is nothing to suggest. Omitted when there are options |
| `options[]` | Up to 8 alternatives, the largest `buildingGain` first, one per good. Each assumes that it is the **only** change |
| `good`, `building`, `location`, `market` | What to produce, where, and in which market |
| `action`, `levels`, `method` | `build` one level, `upgrade` by one level, or `changeMethod` of every level |
| `inputs[]` | Added inputs: `good`, `amount`, `source` (`local`, `imported`, `partlyImported`), `ownAvailable`, estimated `playerShare`, current `price` |
| `inputs[].import` | The new import: `from`, `to`, `volume`, `capacity`, `capacityMarket`, `direction`, `gain`, `buyPriceNow`/`After`, `sellPriceNow`/`After`, `replaces`, `risks`, `access` |
| `output`, `export` | Extra goods per month and the export route that takes all of them |
| `capacity` | Trade capacity of the imports and the export together |
| `gain` | Total: `productionProfit` + each `inputs[].import.gain` + `export.gain`. A quote `gain` can be negative |
| `importAloneGain` | What the best part of the same imports earns without the building and the export; 0 when none gains |
| `buildingGain` | `gain` − `importAloneGain`: what the building adds. It ranks the options |
| `unverifiedOptions[]` | A location rule, method, level cap or route access is not fully checked. Listed only when better than every open option, or when there is none |
| `warnings`, `model.limits` | Build mismatch, first year, omitted modifiers, and what the model leaves out |

## Advice

- Name the best option: good, building, location, action, method, `buildingGain` and then `gain` with its `importAloneGain` part. Then the steps in order: each import (good, from, to, volume, capacity market), the building, the export.
- Say for every input whether it is local or imported. An import volume above the missing amount is the smallest possible trade.
- With `importAloneGain` above `buildingGain`, say that most of the gain comes from the imports, which work without the building.
- With `buildingGain` near 0 or below, say that the building is not worth it. Only with a positive `importAloneGain`, add that trading alone is; `eu5_best_trades` lists trades.
- With `replaces` in any quote, name the trades to shrink.
- `gain` is an estimate: say "about". Do not compute a treasury share.
- `noProduction`: give the reason in plain words.
- Options are alternatives. Never add their gains.

## Label as unverified

- Every option in `unverifiedOptions`: call it unverified, give the reason (`unverified` of the option and of each quote) and tell the player to check in game.
- Other demand in the market can take the imported goods before the building does.
- Production efficiency modifiers other than 1% per building level are not in the save as totals.
- Construction gold cost and payback are not shown.
- Repeat each warning. The first year of a game and another game build make the numbers unreliable.

**Not in tools:** construction cost, the treasury's share, wages as a separate term.
