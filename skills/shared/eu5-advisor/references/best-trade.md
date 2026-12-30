# Set up the best trade

The tool computes new trades between markets from the save and the rules in the installed game files. All money is ducats per month for the **whole country**: the treasury gets only a part, the estates the rest. In-game: the trade view of the market that provides the capacity.

## Check

`eu5_get_status`, then `eu5_best_trades`. If either returns an error or **`snapshotError`**, report it and stop: there is no trade advice without the installed game. Else quote **`dataAge`**.

| JSON | Notes |
|---|---|
| `noTrade` | Why there is nothing to suggest. Omitted when there are routes |
| `current` | `trades` and their `estimatedProfit` at current prices. `crownIncome` = what the treasury received last month, recorded by the game; omitted when nothing is recorded. `capacityCheck` = share of trades whose capacity use the model reproduces. `losing` = up to 5 trades that lose the most |
| `markets[]` | Markets where you have trade capacity: `capacity`, `free`, `idle` (in trades that moved nothing, often new ones; not used here), `trades`, `estimatedProfit` |
| `routes[]` | Up to 8 alternatives, the largest `gain` first, one per good. Each assumes that it is the **only** new trade: never add their gains |
| `direction` | `export` uses the capacity of `from`, `import` the capacity of `to`. Set the trade up in that market |
| `volume`, `available` | Goods per month to move, and how much `from` can still export |
| `limitedBy` | `supply` = `from` has no more; `capacity` = no more capacity is usable; `tradeSize` = 50 capacity, the largest trade the tool considers; `diminishingReturns` = more gains less, because prices move in the worst case or the replaced trades earn more |
| `capacity`, `capacityPerUnit` | Trade capacity to assign. A high `capacityPerUnit` means a heavy good or a route beyond `model.tradeRange` |
| `gain` | What the country gets more: `profit` minus `replaces.profitGivenUp` plus `effectOnOwnTrades` |
| `profit`, `profitAtCurrentPrices` | Profit of the trade in the worst case of the price effect, and if prices stay where they are |
| `effectOnOwnTrades` | What your other trades of this good in the same markets lose through that price effect; 0 or negative |
| `breakdown` | `buy`, `sell` (with efficiency bonuses), `maintenance`, `toll`, `tariff`. Costs are positive numbers |
| `buyPrice`, `sellPrice` | `now` and `after`: the **worst case** of the price effect if nothing else in the market changes. It is no forecast and has no timeline |
| `replaces` | Omitted when free capacity is enough. Otherwise `trades` names every current trade of that market that gives up `capacity`, the weakest first. Losing trades count as 0 in `profitGivenUp` |
| `volumes[]` | The same route at other volumes. A smaller one replaces trades from the top of the same list |
| `risks` | What can change the profit: demand from construction or from an event with months left or one that can end at any time, goods freed by an event, a target without any trade in the good, subventions left out |
| `unverifiedRoutes[]` | `access` = `unverified`: the route may be closed or pays an import tariff of unknown cost, as `unverified` says. Listed only when better than every open route, or when there is none |
| `excluded` | How many otherwise profitable routes are closed, by reason: `undiscovered`, `embargo`, `isolation`, `exportBan`, `importBan` |
| `model` | `tradeRange`, `notModeled` (your modifiers with conditions that are not evaluated), `limits` |

## Advice

- Name the best route: good, both markets, which market provides the capacity, the capacity to assign, the volume and the gain. Then one or two alternatives.
- Explain how to get the most out of it, with the numbers of this route:
  - **Volume:** why this amount (`limitedBy`) and what a smaller or larger one gives (`volumes`). When half the volume brings most of the gain, say so.
  - **Capacity:** use free capacity first. With `replaces`, name the trades to cancel or shrink and what they earn now. For a long list, give the total and name the largest ones, and offer the full list.
  - **Price effect:** give the range from `profit` (worst case of the price effect) to `profitAtCurrentPrices`, and how far both prices can move in that worst case. Do not say when or that prices will get there.
  - **Costs:** point out a toll, a tariff or maintenance when it takes a large share.
- `tradeSize`: say that the tool stops at 50 capacity. For such a large trade, suggest starting with the smaller volume in `volumes` and growing it while the goods keep arriving.
- With `risks`, say what depends on them. Prefer a similar route without risks. An event with only a few months left is a poor reason to replace trades; one with years left matters little.
- `current.losing`: suggest checking these trades in game and cancelling those that were not set up on purpose, for example to supply your own buildings.
- `noTrade`: give the reason in plain words. Without capacity, the country needs trade capacity in a market first, for example from marketplaces. Mention `excluded` when it shows many closed routes.
- Give `crownIncome` only as the recorded treasury income of last month. Do not compute a treasury share of `gain`.
- A bar chart of `gain` over `volumes` can show the best size.

## Label as unverified

- Every route in `unverifiedRoutes`: call it unverified, give the reason and tell the player to check in game whether the trade can be created and what it earns. Never present it as the main advice while `routes` has one.
- `gain`, `profit` and the `after` prices are estimates: say "about". In real saves prices moved far less than the worst case, even after two years. Other changes in the markets can still lower the profit below it.
- The order of routes with similar gains is uncertain. In a backtest in one late Novgorod campaign, 23 of 24 top routes still gained at the prices 11 to 23 months later, but without the one dominant route their summed gain was 21–61% lower than computed. `model.limits` has the details.
- Whether the goods will be there: other countries with more merchant power buy first.
- Everything when `warnings` names another game build, the first year of the game, import tariffs or a poor capacity check. Repeat each warning in your own words. Mention `model.notModeled` when it is not empty.

**Not in tools:** the treasury's share of a new trade, growing a trade you already have, trade orders, the slave trade, the value of goods for your own buildings and pops, tariffs that others pay to you, how to get more capacity.
