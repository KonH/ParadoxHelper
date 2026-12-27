# Estates and stability

Wiki: [Estate](https://eu5.paradoxwikis.com/Estate), [Government](https://eu5.paradoxwikis.com/Government) (stability), [Economy](https://eu5.paradoxwikis.com/Economy) (stability investment).

## Check

`eu5_get_status`, `eu5_get_estates`, `eu5_get_country_overview`.

| Field | Notes |
|---|---|
| Estates | `Type` (`crown_estate`, `nobles_estate`, …), `Satisfaction` **0–1**, `WealthImpact`, `Gold` (may be absent), `Exists` |
| Stability | `Stability` — wiki **−100…+100**, not EU4 0–3. Sample start ~**30**. |
| Government power | `Legitimacy` or `RepublicanTradition` from `government_power` by government type |
| Prestige | `Prestige` |

**Estate power / influence share is not in the save.** Do not quote EU4 influence.

## Warnings

Map satisfaction **0.50 → 50%**, **0.25 → 25%**, **0.01 → 1%**.

- **< 0.50:** estate penalties (nobles prestige/legitimacy, clergy research, burghers trade, commoners food/levies, …).
- **< 0.25:** **no levies** from that estate.
- **< 0.01:** **no tax** from that estate.
- **Stability ≪ 0:** **−0.3%** estate satisfaction equilibrium per negative point (positive stability is only **+0.05%** per point). Decays **0.5%** of the absolute value toward 0 per month.

Wiki equilibrium bonuses at 50%+ are **not** in the snapshot (no equilibrium field).

## Actions

- **Stability investment** slider: **10%** of tax base when full; **+0.005** monthly stability **per 1%** paid.
- **Bribe** an estate: **+10%** current satisfaction, **not** equilibrium (gold cost not in snapshot).
- **Privileges:** grant costs **5** government power; revoke costs stability that **scales with estate power** (power unknown — warn the player to read the revoke tooltip). Granting shifts satisfaction between estates (wiki: grant gives 3× that privilege’s equilibrium to the estate, half that penalty to others).
- Court spending feeds monthly government power (legitimacy / republican tradition / …).

**Not in data:** estate power, satisfaction equilibrium, privilege list, parliament, tax rates.
