# Diplomacy (allies, rivals, subjects)

Wiki: [Diplomacy](https://eu5.paradoxwikis.com/Diplomacy), [Subjects](https://eu5.paradoxwikis.com/Subjects), [Game concepts](https://eu5.paradoxwikis.com/Game_concepts) (Alliance, Rival).

## Check

`eu5_get_status` then `eu5_get_diplomacy`. If **`snapshotError`**, report it and stop. Else quote **`dataAge`**. `eu5_find_country` (`query`): exact tag, or substring of the **player** name only. On the player row `rival` is omitted; `atWar` is real.

| JSON | Notes |
|---|---|
| `allies[]` | `tag`, `countryId` |
| `rivals[]` | Player list; not automatically mutual |
| `subjects[]` | `tag`, `countryId`, `subjectType` (`vassal`, …) |
| `overlord` | Omitted if independent |
| `relations[]` | Partners only: `disposition`, `timedOpinion` (timed Opinion biases; omitted if none) |

One-way treaties (`scripted_oneway`) are **not** in the tool.

## Warnings

- Wiki opinion **−200…+200**. `timedOpinion` is **not** full opinion — say so if you cite it.
- Rival-slot count and “missing rival” penalties are **not** in the tool; if `rivals` looks short, send the player to the diplomacy UI.
- Subject **loyalty** / liberty desire: **not** in the tool. Wiki: loyalty **< 50** → skip wars, cannot annex — check in game.
- Subject if `overlord` is present.

## Actions

- Rivals / alliances: no trust, favors, diplomats, or range in the tool. Phrase as diplomacy-menu checks.
- Annex: loyalty/opinion/years in game, not from JSON.
- No antagonism or coalition numbers from tools.

**Not in tools:** trust, favors, antagonism, diplo reputation, loyalty, liberty desire, diplo range, full relation map, AI names.
