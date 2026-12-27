# War readiness and threat

Wiki: [Warfare](https://eu5.paradoxwikis.com/Warfare), [Military](https://eu5.paradoxwikis.com/Military), [Economy](https://eu5.paradoxwikis.com/Economy) (manpower/sailors).

## Check

`eu5_get_status`, `eu5_get_military`, `eu5_get_wars`. Add `eu5_get_diplomacy` for allies/rivals/subjects; `eu5_find_country` for a named tag; `eu5_get_estates` before recommending levies.

| Field | Notes |
|---|---|
| Manpower / sailors | `Manpower`, `MaxManpower`, `Sailors`, `MaxSailors` — **scaled**, not raw men. Cap is **5 years** of income (wiki). |
| Force size | `ExpectedArmySize`, `ExpectedNavySize` (fractional “Army Size” style); `ArmyStackCount`, `SubunitCount` |
| Exhaustion | `WarExhaustion` |
| Wars | Player wars with `Active` (or missing) status: name, attacker tag, participants/side |
| Others | Compact rows: tag, expected army/navy, locations, `Rival`. **`Neighbor` is always false** — do not infer borders. |

## Warnings

- **War exhaustion:** each point **−2%** army/navy morale, **−1%** production/trade efficiency, **−0.03%** pop growth. Decays **−0.1/month** at peace. Wiki does **not** give the “forced peace” threshold — if WE is high, say the player should check whether the game is forcing peace.
- Manpower or sailors **low vs max** while at war or planning one: regulars and repairs will stall.
- Target **ExpectedArmySize** much larger than yours: treat as a threat signal, not a battle predictor (no morale, generals, forts, or food in the snapshot).
- Estate **satisfaction < 0.25** (25%): **no levies** from that estate.

## Actions

- Prefer a **casus belli**. No-CB war: **+50** stability cost, **+1** WE (and righteousness/karma if that religion uses it). Truce break: **+50** stability, **+1** WE, **+25** antagonism (reduced by power projection — not in snapshot).
- Raise **levies** only from estates ≥25% satisfaction; they cut local food/RGO while raised. Regulars cost manpower.
- If already at war: snapshot has **no warscore**, occupations, or food — tell the player to use the war UI; you can only list participants and WE/manpower.

**Not in data:** warscore, battles, forts, food/supply, tradition, levy headcount, visibility.
