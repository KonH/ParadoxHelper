# Diplomacy (allies, rivals, subjects)

Wiki: [Diplomacy](https://eu5.paradoxwikis.com/Diplomacy), [Subjects](https://eu5.paradoxwikis.com/Subjects), [Game concepts](https://eu5.paradoxwikis.com/Game_concepts) (Alliance, Rival).

## Check

`eu5_get_status` then `eu5_get_diplomacy`. `eu5_find_country` to resolve a tag the player named.

| Field | Notes |
|---|---|
| Allies | Mutual alliance treaties |
| Rivals | Player’s rival list (rivalry is **not** automatically mutual) |
| Subjects / overlord | Dependency type (`vassal`, `dominion`, `fiefdom`, …); `first` = overlord |
| Relations | Only vs rivals, allies, subjects, overlord: `disposition` + opinion from timed biases |

Guarantees and other one-way treaties are **not** in the snapshot.

## Warnings

- **Opinion** range **−200…+200**. Declaring a rival: **−100** opinion (**−200** if they see you as threatening). Shared rival: **+50** opinion (does not stack).
- **Empty rival slots:** each missing rival **+10%** antagonism received, **−10%** counterespionage and spy construction. Slot count depends on rank (not in snapshot) — if the rival list looks short, tell the player to check the diplomacy UI.
- **Subjects:** wiki loyalty **0–100**; below **50** they skip your wars and **cannot be annexed**. Liberty desire subtracts from loyalty **1:1**. **Neither is in the snapshot** — do not invent loyalty.
- You are a **subject** if `Overlord` is set: limited diplomacy.

## Actions

- Fill useful **rival** slots (similar great-power score, poor opinion). Removing a rival costs **5** stability.
- **Alliances** need diplomatic range and acceptable opinion/trust; rivals will not take friendly treaties. Snapshot has **no** trust, favors, diplomats, or range — phrase as “in the diplomacy menu, check acceptance”.
- **Annex** subjects only if the in-game loyalty/opinion/years checks pass; raise loyalty via diplomatic spending (wiki **+0.3** loyalty per 1% of that slider) and opinion.
- Do not recommend actions that need antagonism or coalition numbers from the save — those are missing.

**Not in data:** trust, favors, antagonism, diplomatic reputation, subject loyalty, liberty desire, diplo range, full relation map.
