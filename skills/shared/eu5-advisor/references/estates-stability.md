# Estates and stability

Wiki: [Estate](https://eu5.paradoxwikis.com/Estate), [Government](https://eu5.paradoxwikis.com/Government), [Economy](https://eu5.paradoxwikis.com/Economy) (stability investment).

## Check

`eu5_get_status`, `eu5_get_estates`, `eu5_get_country_overview`. If **`snapshotError`**, report it and stop. Else quote **`dataAge`**.

| JSON | Notes |
|---|---|
| estates `type`, `satisfaction` (0–1), `wealthImpact`, `gold`, `exists` | Keys omitted when absent; no influence |
| `player.stability`, `player.prestige` | Stability not EU4 0–3 (wiki **−100…+100**) |
| `player.government.type`, `governmentPower`, `reforms`, `ruler`, `regent` | `governmentPower` is **not** relabeled (tradition vs legitimacy is `type`) |
| `metadata.playerName`, `player.tag` | |

**Estate power is not in the save.**

## Warnings

Map `satisfaction` **0.50 → 50%**, **0.25 → 25%**, **0.01 → 1%**.

- **< 0.50:** wiki estate penalties. **< 0.25:** no levies. **< 0.01:** no tax.
- Negative `stability`: wiki **−0.3%** satisfaction equilibrium per point. Decay **0.5%** of |stability| toward 0 / month.
- Equilibrium and privilege lists are **not** in tools.

## Actions

- Stability investment slider (wiki **10%** tax base full; **+0.005** monthly stability per 1% paid) — slider % **not** in overview.
- Bribe: wiki **+10%** current satisfaction, not equilibrium; gold cost **not** in tools.
- Privileges: wiki **5** `governmentPower` to grant; revoke stability scales with **power** (unknown — read the tooltip).

**Not in tools:** estate power, equilibrium, privileges, parliament, tax rates, legitimacy/republicanTradition field names.
