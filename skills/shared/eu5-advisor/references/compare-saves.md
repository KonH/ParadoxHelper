# Comparing two saves (“what changed”)

Wiki: [Economy](https://eu5.paradoxwikis.com/Economy), [Warfare](https://eu5.paradoxwikis.com/Warfare). No separate diff mechanic.

## Check

`eu5_get_status` then **`eu5_compare_saves`**. If **`snapshotError`**, report it and stop. Else quote **`dataAge`** (newer) and **`older`**. Parameters: both `olderSave` and `newerSave` as **file names**, or **neither**. Explicit names are **reordered by write time**; `change` is always **newer − older**. Same playthrough and player tag required.

Do not call every other tool unless a field the player asked about is not in this payload.

| JSON | Notes |
|---|---|
| `metrics.*` | `before`, `after`, `change` (newer − older) when both exist: `treasury`, `income`, `expenses`, `debt`, `stability`, `prestige`, `manpower`, `sailors`, `population`, `regularTroops`, `leviesAvailable` (estimate), `locationCount`, `expectedArmySize`, `expectedNavySize`, `warExhaustion`, `inflation` |
| `allies` / `rivals` | `added`/`removed` **tags** |
| `subjects` | `added`/`removed` `tag:subjectType` |
| `wars` | `name:originalAttackerTag:originalDefenderTag:sortedParticipantTags` |

## Warnings

- Name both `inGameDate`s and `saveName`s. Newer is `dataAge`.
- Treasury drop + `debt` change → loans/bankruptcy, not a battle unless `wars` also changed.
- No map. Location/pop jumps without `wars.added` may be colonization or events — say you cannot see the map.
- **Not compared:** `loanCount`, estates, `governmentPower`, market, events.

## Actions

- Largest `metrics.*.change` first, then list `added`/`removed`.
- Next steps: matching playbook.
- Wrong pair: ask for two file names.

**Not in this tool:** causes, occupations, antagonism, estate satisfaction, AI names.

## Chart

For several changes with the same units, plot `metrics.*.change` as signed bars and include zero on the axis. For a trend line, use three or more dated observations of one metric if the tools supplied them. Replace these example dates and values with tool data.

```mermaid
xychart-beta
    title "Treasury across saves"
    x-axis ["1444-11", "1444-12", "1445-01"]
    y-axis "Ducats" 0 --> 300
    line [120, 180, 240]
```
