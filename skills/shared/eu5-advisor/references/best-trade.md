# Set up the best trade

The tool computes new trades between markets from the save and the rules in the installed game files. All money is ducats per month for the **whole country**: the treasury gets only a part, the estates the rest. In-game: the trade view of the market that provides the capacity.

## Check

`eu5_get_status`, then `eu5_best_trades`. If either returns an error or **`snapshotError`**, report it and stop: there is no trade advice without the installed game. Else quote **`dataAge`**.

| JSON | Notes |
|---|---|
| `noTrade` | Why there is nothing to suggest. Omitted when there are routes |
| `current` | `trades` and their `estimatedProfit` at current prices. `crownIncome` = what the treasury received last month, recorded by the game; omitted when nothing is recorded. `capacityCheck` = share of trades whose capacity use the model reproduces. `losing` = up to 5 trades that lose the most |
| `markets[]` | Markets where you have trade capacity: `capacity`, `free`, `trades`, `estimatedProfit` |
| `routes[]` | Up to 8 alternatives, the largest `gain` first, one per good. Each assumes that it is the **only** new trade: never add their gains |
| `direction` | `export` uses the capacity of `from`, `import` the capacity of `to`. Set the trade up in that market |
| `volume`, `available` | Goods per month to move, and how much `from` can still export |
| `limitedBy` | `supply` = `from` has no more; `capacity` = no more capacity is usable; `diminishingReturns` = more gains less, because prices move or the replaced trades earn more |
| `capacity`, `capacityPerUnit` | Trade capacity to assign. A high `capacityPerUnit` means a heavy good or a route beyond `model.tradeRange` |
| `gain` | What the country gets more: `profit` minus `replaces.profitGivenUp` plus `effectOnOwnTrades` |
| `profit`, `profitAtCurrentPrices` | Profit of the trade after prices have fully moved, and before they move |
| `effectOnOwnTrades` | What your other trades of this good in the same markets lose through that price effect; 0 or negative |
| `breakdown` | `buy`, `sell` (with efficiency bonuses), `maintenance`, `toll`, `tariff`. Costs are positive numbers |
| `buyPrice`, `sellPrice` | `now` and `after` full adjustment. Each month covers `model.monthlyPriceChange` of the remaining way |
| `replaces` | Omitted when free capacity is enough. Otherwise `count` current trades of that market give up `capacity`, the weakest first; `trades` names the first 5, `more` counts the rest. Losing trades count as 0 in `profitGivenUp` |
| `volumes[]` | The same route at other volumes |
| `risks` | What can change the profit: demand from events or construction, tariffs or subventions left out, a trade larger than any seen in saves |
| `unverifiedRoutes[]` | `access` = `unverified`: the route may be closed, for the reasons in `unverified`. Listed only when better than every open route, or when there is none |
| `excluded` | How many otherwise profitable routes are closed, by reason: `undiscovered`, `embargo`, `isolation`, `exportBan`, `importBan` |
| `model` | `tradeRange`, `notModeled` (your modifiers with conditions that are not evaluated), `limits` |

## Advice

- Name the best route: good, both markets, which market provides the capacity, the capacity to assign, the volume and the gain. Then one or two alternatives.
- Explain how to get the most out of it, with the numbers of this route:
  - **Volume:** why this amount (`limitedBy`) and what a smaller or larger one gives (`volumes`). When half the volume brings most of the gain, say so.
  - **Capacity:** use free capacity first. With `replaces`, name the trades to cancel or shrink and what they earn now. When `more` is large, say that the plan rebuilds most of that market's trade.
  - **Price effect:** how far both prices can move and what that costs (`profitAtCurrentPrices` against `profit`). The first months are closer to `profitAtCurrentPrices`.
  - **Costs:** point out a toll, a tariff or maintenance when it takes a large share.
- A route that needs more than 50 capacity (`risks` says so): suggest starting with a part and growing it while the goods keep arriving.
- With `risks`, say what depends on them. Prefer a similar route without risks.
- `current.losing`: suggest checking these trades in game and cancelling those that were not set up on purpose, for example to supply your own buildings.
- `noTrade`: give the reason in plain words. Without capacity, the country needs trade capacity in a market first, for example from marketplaces. Mention `excluded` when it shows many closed routes.
- Give `crownIncome` only as the recorded treasury income of last month. Do not compute a treasury share of `gain`.
- A bar chart of `gain` over `volumes` can show the best size.

## Label as unverified

- Every route in `unverifiedRoutes`: call it unverified, give the reason and tell the player to check in game whether the trade can be created. Never present it as the main advice while `routes` has one.
- `gain`, `profit` and the `after` prices are estimates: say "about". The price effect assumes that nothing else changes; real prices moved much less within a year. Over one to two years the best routes kept their order, but earned up to a quarter less than predicted.
- Whether the goods will be there: other countries with more merchant power buy first.
- Everything when `warnings` names another game build, the start of the game or a poor capacity check. Repeat each warning in your own words. Mention `model.notModeled` when it is not empty.

**Not in tools:** the treasury's share of a new trade, growing a trade you already have, trade orders, the slave trade, the value of goods for your own buildings and pops, tariffs that others pay to you, how to get more capacity.
