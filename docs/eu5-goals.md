# EU5 metrics, goals and health rules

Code: `src/Plugins/ParadoxHelper.Eu5/Analysis/`. Rules are data in `goals.json` and `health.json`, embedded in `ParadoxHelper.Eu5.dll`. Field sources and units: [eu5-save-format.md](eu5-save-format.md). Game figures come from the advisor playbooks in `skills/shared/eu5-advisor/references/`, which cite the EU5 wiki.

## Metrics

`Eu5Metrics` computes the built-in set from one `Eu5Snapshot`; [extensions](eu5-extensions.md) can add metrics and goals. A metric is `null` when the snapshot lacks the data; it is never defaulted here. Zeros that the game leaves out of a save are already filled in by the extractor ([eu5-save-format.md](eu5-save-format.md#values-the-game-leaves-out)).

| Id | Source | Null when |
|---|---|---|
| `treasury` | `Finances.Treasury` | gold missing |
| `income` | `Finances.Income` (last month) | missing |
| `expenses` | `Finances.Expenses` (last month) | missing |
| `balance` | `income − expenses` | either is missing |
| `debt` | `Finances.Debt` (sum of the player loans, 0 without loans) | the save has no loan database |
| `loanCount` | `Finances.LoanCount` | the save has no loan database |
| `inflation` | `Finances.Inflation` | missing |
| `stability` | `Stability` (−100…+100, not EU4 0–3) | missing |
| `prestige` | `Prestige` | missing |
| `governmentPower` | `Government.GovernmentPower` (meaning depends on government type) | missing |
| `manpower` / `maxManpower` | `Military.Manpower` / `MaxManpower` (people) | missing. A maximum of 0 is a normal state: nothing in the country produces manpower now |
| `regularTroops` | `Military.Army.Regulars`: current strength of the regular land regiments | the save has no regiment data |
| `leviesAvailable` / `leviesMaximum` | `Military.Levies.Available` / `Maximum`, an [estimate](eu5-save-format.md#levies-that-can-still-be-raised) | it could not be calculated: no readable EU5 install, mods, missing save data, no owned locations, or a much larger local levy that is not modeled |
| `sailors` / `maxSailors` | `Military.Sailors` / `MaxSailors` | missing |
| `expectedArmySize` / `expectedNavySize` | `Military.ExpectedArmySize` / `ExpectedNavySize` | missing |
| `warExhaustion` | `Military.WarExhaustion` | missing |
| `activeWars` | number of wars with the player as an active participant | never |
| `allies` / `subjects` / `rivals` | list lengths in `Diplomacy` | never |
| `population` | `Population` (people) | missing |
| `locationCount` | `LocationCount` (owned locations) | never |
| `lowestEstateSatisfaction` | minimum `Satisfaction` (0–1) over existing estates | no estate has a satisfaction |

The Dashboard shows population, levies available to raise (with the share of the maximum), regular army and manpower (with the maximum). A metric marked `Approximate` gets a "≈" and is rounded to three significant digits; in the Save diff view its change is the difference of the rounded values.

Save comparison (`Eu5SaveComparison`, used by the Save diff view and `eu5_compare_saves`) uses a subset of these ids: treasury, income, expenses, debt, stability, prestige, manpower, sailors, population, regularTroops, leviesAvailable, locationCount, expectedArmySize, expectedNavySize, warExhaustion, inflation. A metric is omitted when either save lacks it.

## Rule format

```json
{ "id": "negative-balance", "title": "Monthly balance is negative", "metric": "balance",
  "comparison": "ge", "value": 0, "severity": "warning", "tip": "..." }
```

- A rule states the **healthy or desired** condition `metric comparison value`. `comparison` is one of `lt`, `le`, `gt`, `ge`, `eq` (lowercase).
- Evaluation: **Passed** when the condition holds, **Failed** when it does not, **Unknown** when the metric is `null`.
- Every `null` metric is explained (`Eu5Metrics.UnavailableReason`): which input is missing from the save, why levies could not be estimated, that the save has no loan data, or that no estate has a recorded satisfaction. The dashboard prints it next to the dash and the goal or health tip starts with "Not checked: …".
- Goal checks have no `severity`; their `title` names the target ("Treasury is not negative"). Health rules require `severity` (`info`, `warning`, `critical`); their `title` names the problem raised when the rule fails ("Monthly balance is negative").
- Loading fails with `InvalidDataException` on an unknown metric, comparison or severity, a duplicate id (goal ids and check ids are unique per file), a missing or unknown field, a non-number value or a goal without checks.

Prefer sign checks (grounded in game rules about negative gold, stability and balance) and ratio checks. Thresholds marked **heuristic** are app choices, not game mechanics; the tip only quotes game figures from the playbooks.

No rule checks manpower, levies or army size: how much is enough depends on the target of the war. `war-levies` and `estate-no-levies` check estate satisfaction, which does not depend on it.

## Goals

A goal may carry `"advice"`: instructions that are added to the agent prompt for that goal. No built-in goal uses it yet.

| Goal | Playbook | Check | Condition | Reason |
|---|---|---|---|---|
| `get-out-of-debt` Get out of debt | economy-debt | `debt-treasury` | treasury ≥ 0 | Negative gold at month end takes an automatic loan; no lender means bankruptcy. |
| | | `debt-balance` | balance ≥ 0 | A deficit drains gold into new loans. |
| | | `debt-loans` | loanCount = 0 | The goal is no outstanding loans (60-month repayment, ~10% interest). |
| `prepare-for-war` Prepare for war | war-readiness | `war-exhaustion` | warExhaustion < 1 | **Heuristic**: under one point costs less than 2% morale (−2% morale per point). |
| | | `war-levies` | lowestEstateSatisfaction ≥ 0.25 | An estate below 25% gives no levies. |
| | | `war-balance` | balance ≥ 0 | A deficit leads to loans. |
| `stabilize-estates` Stabilize estates | estates-stability | `estates-stability` | stability ≥ 0 | Negative stability lowers satisfaction equilibrium by 0.3% per point. |
| | | `estates-satisfaction` | lowestEstateSatisfaction ≥ 0.5 | Below 50% an estate applies penalties. |
| | | `estates-treasury` | treasury > 0 | Bribes and stability investment cost money. |
| `expand` Expand | expansion | `expand-stability` | stability ≥ 0 | The playbook pauses expansion when stability is bad. |
| | | `expand-balance` | balance ≥ 0 | The playbook pauses expansion when finances are bad. |
| | | `expand-exhaustion` | warExhaustion ≤ 5 | **Heuristic**: at 5 points: −10% morale, −5% production and trade. |
| `secure-diplomacy` Secure diplomacy | diplomacy | `diplomacy-ally` | allies ≥ 1 | **Heuristic**: at least one alliance. Trust, favors and opinion are not in the save. |
| | | `diplomacy-rival` | rivals ≥ 1 | **Heuristic**: at least one rival. The slot count is not in the save. |

## Health

| Rule | Severity | Condition (healthy) | Reason |
|---|---|---|---|
| `negative-treasury` | critical | treasury ≥ 0 | Month-end negative gold auto-loans; no lender means bankruptcy (−50 stability, 60 months of penalties). |
| `estate-no-levies` | critical | lowestEstateSatisfaction ≥ 0.25 | Below 25% no levies; below 1% no tax. |
| `negative-balance` | warning | balance ≥ 0 | Expenses above income drain the treasury. |
| `outstanding-loans` | warning | loanCount = 0 | Loans cost interest for 60 months. |
| `negative-stability` | warning | stability ≥ 0 | −0.3% satisfaction equilibrium per negative point. |
| `unhappy-estate` | warning | lowestEstateSatisfaction ≥ 0.5 | Below 50% estate penalties apply. |
| `high-war-exhaustion` | warning | warExhaustion ≤ 5 | **Heuristic**, same bar as `expand-exhaustion`. |
| `at-war` | info | activeWars = 0 | Informational: the player is in an active war. |

## UI state

The selected goal id is stored in `<DataDirectory>/eu5/ui-state.json` (`{"selectedGoalId": "expand"}`) by `Eu5UiStateStore`. A corrupt file or a goal id that no longer exists is shown as an error on the EU5 page and in the overlay; no goal is selected and the file is not rewritten until the user picks one.
