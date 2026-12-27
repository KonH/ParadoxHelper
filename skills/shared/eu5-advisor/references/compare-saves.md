# Comparing two saves (“what changed”)

Wiki: [Economy](https://eu5.paradoxwikis.com/Economy), [Warfare](https://eu5.paradoxwikis.com/Warfare). No separate diff mechanic.

## Check

`eu5_get_status` then **`eu5_compare_saves`**. Quote **`dataAge`** (newer save) and **`older`** (same four age fields). Parameters: both `olderSave` and `newerSave` as **file names** (`autosave.eu5`), or **neither** (previous vs latest by UTC write time). Same playthrough and player tag required.

Do not call every other tool unless a field the player asked about is not in this payload.

| JSON | Notes |
|---|---|
| `metrics.*` | `before`, `after`, `change` when both exist: `treasury`, `income`, `expenses`, `debt`, `stability`, `prestige`, `manpower`, `sailors`, `population`, `locationCount`, `expectedArmySize`, `expectedNavySize`, `warExhaustion`, `inflation` |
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
