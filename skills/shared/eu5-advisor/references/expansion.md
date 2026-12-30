# Expansion

Wiki: [Diplomacy](https://eu5.paradoxwikis.com/Diplomacy) (antagonism), [Warfare](https://eu5.paradoxwikis.com/Warfare), [Economy](https://eu5.paradoxwikis.com/Economy) (control), [Subjects](https://eu5.paradoxwikis.com/Subjects).

## Check

`eu5_get_status`, `eu5_get_country_overview`, `eu5_get_diplomacy`, `eu5_get_wars`. If **`snapshotError`**, report it and stop. Else quote **`dataAge`**. `eu5_get_recent_events`: `category` **name** only (e.g. `WarDeclared`), `limit` 1–500; world log, **no `dataAge`**. `eu5_find_country` (`query`) for a target **tag** (`atWar` = war with the player; player `rival` omitted).

| JSON | Notes |
|---|---|
| `player.locationCount`, `player.population` | Location count = owned locations, not ranks |
| `player.greatPower`, `greatPowerRank` | Omitted/false if not |
| `player.stability`, `player.military.warExhaustion`, `player.finances` | Pause-for-control if already bad |
| diplomacy / wars | tags and subject types; war `attackerScore`/`defenderScore` |

Neighbors and their strength: `eu5_weakest_enemies` ([weakest-enemy](weakest-enemy.md)). Never invent neighbors.

## Warnings

- **Antagonism / coalitions:** not in tools. Wiki: **> 50** antagonism can coalition — check diplomacy UI.
- **Control / integration / cores:** not in tools. Wiki: conquered **−10%** max control, integrated **+5%**, core **+20%**.
- Peace demands: wiki **≥ 10** warscore. Tools give **war-level** `attackerScore`/`defenderScore` when present, not peace-cost or occupation lists.
- Vassalize: wiki equal-or-higher rank — country rank **not** in tools.

## Actions

- Expand with a CB; if `treasury`/`stability`/`warExhaustion` are already bad, pause (finances/military fields).
- Subjects for land you cannot control — **loyalty in game**.
- Log events can be newer than `inGameDate`; do not merge them into save metrics.

**Not in tools:** cores, integration, control, antagonism.

## Chart

Use a flowchart when expansion advice depends on a sequence of checks or a choice. Link each branch to an action the player can take.

```mermaid
flowchart LR
    A[Review treasury and war exhaustion] --> B{Ready to expand?}
    B -->|Yes| C[Check CB and peace terms]
    B -->|No| D[Recover and reassess]
```
