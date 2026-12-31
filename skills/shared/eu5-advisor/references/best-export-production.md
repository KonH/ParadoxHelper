# Set up the best export production

The tool finds a good that the country can produce from resources of its own markets and sell on an export route. All money is ducats per month for the **whole country**. In-game: build or change the building in the named location, then set up the export in the market that provides the capacity.

**Own resources:** goods produced in the market where the building stands, left after current demand and export commitments. Goods that reach that market only through imports do not count. A local sale of the new output does not qualify.

## Check

`eu5_get_status`, then `eu5_best_export_production`. If either returns an error or **`snapshotError`**, report it and stop. Else quote **`dataAge`**.

| JSON | Notes |
|---|---|
| `noProduction` | Why there is nothing to suggest. Omitted when there are options |
| `options[]` | Up to 8 alternatives, the largest `gain` first, one per good. Each assumes that it is the **only** change |
| `good`, `building`, `location`, `market` | What to produce, where, and in which market the inputs must be available |
| `action` | `build` one level, `upgrade` an existing building by one level, or `changeMethod` of every level of that building |
| `levels`, `method` | Levels after the change, and the production method |
| `inputs[]` | `good`, `amount`, `ownAvailable`, `price`. `playerShare` is the estimated share of that input produced in the player's locations; omitted when it cannot be reconstructed |
| `output` | Extra goods per month to export |
| `export` | The export route: markets, `volume`, `capacity`, `gain`, prices, `replaces`, `risks`, `access` |
| `gain` | Estimated monthly gain of the country: production at the prices after the change, plus the export, minus the current building. `export.gain` can be negative when replacing current trades costs more than the new export earns |
| `productionProfit` | The production part of `gain` |
| `unverifiedOptions[]` | Options whose location rule, method, level cap or export access is not fully checked. Listed only when better than every open option, or when there is none |
| `warnings`, `model.limits` | Build mismatch, first year, omitted modifiers, and what the model leaves out |

## Advice

- Name the best option: good, building, location, action, method, inputs and `ownAvailable`, output, export markets, capacity and `gain`. Then one or two alternatives.
- Say that the inputs must already be produced in that market. Do not treat imported goods as own resources.
- With `playerShare`, say how much of a shared market's input comes from the player's locations, and call it an estimate.
- The export follows the same capacity, replacement and risk rules as a new trade. With `export.replaces`, name the trades to shrink.
- `gain` is an estimate: say "about". Do not compute a treasury share.
- `noProduction`: give the reason in plain words.
- Options are alternatives. Never add their gains: they share inputs, workers and trade capacity.

## Label as unverified

- Every option in `unverifiedOptions`: call it unverified, give the reason and tell the player to check in game.
- Production efficiency modifiers other than 1% per building level are not in the save as totals.
- Construction gold cost and payback are not shown.
- Repeat each warning. The first year of a game and another game build make the numbers unreliable.

Inputs that have to be imported: [best-import-production](best-import-production.md).

**Not in tools:** construction cost, the treasury's share, wages as a separate term.
