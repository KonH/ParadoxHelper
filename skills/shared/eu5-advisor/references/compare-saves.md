# Comparing two saves (“what changed”)

Wiki: interpret gold with [Economy](https://eu5.paradoxwikis.com/Economy); wars with [Warfare](https://eu5.paradoxwikis.com/Warfare). There is no separate “diff” mechanic.

## Check

`eu5_get_status` (current snapshot age/date) then **`eu5_compare_saves`**. Do not rebuild a diff by calling every other tool unless the compare payload is missing a field the player asked about.

Read whatever the compare tool returns. Typical useful deltas (if present): in-game date, treasury, income/expenses, debt/loans, inflation, stability, war exhaustion, manpower/sailors, location count, population, wars, allies/rivals/subjects, estate satisfaction.

## Warnings

- Both sides are **saves**, not live. Name **both dates** and which file is newer.
- A big treasury drop with new **Debt**/**LoanCount** is loans or bankruptcy, not “lost a battle” unless wars also changed.
- Location/population jumps without a war in the diff may be colonization, events, or subjects — **say you cannot see the map**.
- Estate satisfaction moves without privilege data: could be tax, stability, events, or bribes — do not pick one.

## Actions

- Summarize the **largest numeric deltas** first, then diplomacy/war list changes.
- Point to the matching playbook for what to do next (pay loans, recover WE, fix estates).
- If the player wanted “since last session” and the older save is the wrong pair, say so and ask which two files.

**Not in data unless the compare payload includes it:** causes, map, battles, antagonism, estate power.
