# Expansion

Wiki: [Diplomacy](https://eu5.paradoxwikis.com/Diplomacy) (antagonism), [Warfare](https://eu5.paradoxwikis.com/Warfare) (CB, peace), [Economy](https://eu5.paradoxwikis.com/Economy) (control), [Subjects](https://eu5.paradoxwikis.com/Subjects).

## Check

`eu5_get_status`, `eu5_get_country_overview`, `eu5_get_diplomacy`, `eu5_get_wars`. Add `eu5_get_recent_events` for wars/colonization in the log; `eu5_find_country` for a target tag.

| Field | Notes |
|---|---|
| Size | `LocationCount`, `Population` (scaled), ranks in locations if present |
| Power | `GreatPower`, `GreatPowerRank` |
| Diplomacy | subjects, overlord, rivals, allies |
| Wars | active wars involving the player |

**Location adjacency is not in the save.** Never list “neighbors.”

## Warnings

- **Antagonism** is **not** in the snapshot. Wiki: others with **> 50** antagonism toward you can form a **coalition**. After conquest, tell the player to read antagonism/coalition in the diplomacy UI before the next war.
- **Control:** conquered **−10%** max control, integrated **+5%**, core **+20%**. Low control cuts tax base. Integration status is **not** in the snapshot.
- Peace **demands** need **≥ 10** warscore (not in snapshot) and raise **your** antagonism. No-CB and truce-break costs: see [war-readiness](war-readiness.md).
- **Vassalize** in peace requires **equal or higher rank** than the target (rank not in snapshot).

## Actions

- Take land **with a CB**; pause for control/integration buildings and cabinet **Increase Province Control** rather than chaining wars if gold/stability/WE are already bad (use finance/military tools).
- Prefer **subjects** on distant or wrong-culture land if you cannot staff control — then check **loyalty in game** before relying on them in the next war.
- Split expansion across regions so one coalition crowd (culture/religion/proximity) does not all jump at once — qualitative only, no antagonism numbers from tools.

**Not in data:** cores, integration, control, antagonism, coalitions, neighbors, casus belli list, warscore.
