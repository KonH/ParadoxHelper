# War readiness and threat

Wiki: [Warfare](https://eu5.paradoxwikis.com/Warfare), [Military](https://eu5.paradoxwikis.com/Military), [Economy](https://eu5.paradoxwikis.com/Economy) (manpower/sailors).

## Check

`eu5_get_status`, then `eu5_get_military`. If **`snapshotError`**, report it and stop. Else quote **`dataAge`**. `eu5_find_country` (`query`) for a tag or the player name. Call `eu5_get_wars` when you need scores, sides, or participants — not because `atWar` is untrustworthy. Add `eu5_get_diplomacy`; `eu5_get_estates` before levies.

| JSON | Notes |
|---|---|
| `manpower`, `maxManpower`, `sailors`, `maxSailors` | Save units, not men. Wiki store cap: **5 years** of income (income rate **not** in military). |
| `expectedArmySize`, `expectedNavySize` | Fractional game size, not regiment lists |
| `unitCount` | Land **and** navy stacks mixed |
| `subunitCount`, `warExhaustion` | |
| Wars | Active player wars only: `name`, `originalAttackerTag`, `originalDefenderTag`, `attackerScore`, `defenderScore`, participants `tag`/`side`/`status`/`score[]`/`participation` |
| `eu5_find_country` | `tag`, expected sizes, `locationCount`, `atWar`. Player: real `atWar`, **`rival` omitted**, `name` only. Others: `rival`; `atWar` = active war **with the player** |

Scores omitted when the save has none. `participation` is the sum of named `score` amounts (not `JoiningWar` alone).

## Warnings

- Each point of **`warExhaustion`:** wiki **−2%** morale, **−1%** production/trade, **−0.03%** pop growth; **−0.1/month** at peace. Forced-peace threshold **not** in tools.
- Low `manpower`/`sailors` vs max while at war: regulars stall.
- `maxManpower` 0: no manpower capacity (usually no manpower buildings or advances), not missing data. Do not compute a ratio. Leftover `manpower` may remain but does not regrow, so look at levies and mercenaries.
- Compare `expectedArmySize` via `eu5_find_country` — threat signal, not a battle predictor.
- Estate `satisfaction` **< 0.25**: no levies (wiki).

## Actions

- Prefer a CB. No-CB / truce-break costs (stability, WE, antagonism) are wiki; antagonism is **not** in tools.
- Levies only if estate satisfaction ≥ 0.25. Occupations, food, forts, generals: **not** in tools — use war UI plus listed scores.

To choose a target, use [weakest-enemy](weakest-enemy.md).

**Not in tools:** morale, tradition, levy headcount, visibility, AI names.
