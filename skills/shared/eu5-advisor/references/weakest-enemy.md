# Find the weakest enemy

Who joins a war comes from the rules in the installed game files, applied to the treaties in the save. In-game: the declare war window shows the final list of participants.

## Check

`eu5_get_status`, then `eu5_weakest_enemies`. If either returns an error or **`snapshotError`**, report it and stop: there is no comparison without the installed game. Else quote **`dataAge`**. Add `eu5_get_military` for manpower and war exhaustion.

| JSON | Notes |
|---|---|
| `you` | Your troops with the subjects and partners that join your attacks: `regulars` (mercenaries included), `raisedLevies` (those being raised included), `availableLevies` (estimate), `total` of these three. `maximumLevies` is the estimate after recovery and is outside `total`. All are people |
| `leviesUnknown` | On a side: countries whose unraised levies cannot be estimated, so `total` is **too low** and may be far too low. Such targets come last |
| `yourAllies` | Not in `you`: they may refuse the call. Each entry includes its subjects. `unknownCondition` true = joins by rule when a condition holds that is unknown here, such as low opinion of the target. On a target: further helpers possible against it, in addition to the main list |
| `yourSide` | On a target: your side in that war when it differs from `you`, for example with a coalition against the target. Use it for that target |
| `targets[]` | Neighbors by land, strait or through your subjects, weakest `worstCase` first. `name` can be a raw game key when there is no plain name |
| `expected`, `worstCase` | `expected` = the target and those who join by rule; `worstCase` adds allies, guarantors and others who may refuse, such as the emperor (`hre`). `strengthRatio`, `worstCaseRatio` = your `total` divided by theirs; omitted when they have no troops or have `leviesUnknown` |
| `parties[]` | `role` = `self`, `subject`, `overlord` or the game key of a treaty or organization; `certain` false = depends on a condition or decision that the save does not show; `yourAlly` true = your ally would be **on the other side** |
| `sameWar` | Other neighbors in the same war, such as subjects of one overlord. Each has its own `contact`, `casusBelli`, `possibleTruce`, `unresolved` and `possiblyBlocked` |
| `possibleTruce` | A truce may still run until `endsNotAfter`. `withTag` = the truce is with that overlord |
| `casusBelli` | Stored casus belli only. Empty does not mean that there is none: the game offers others by script |
| `unresolved` | Organizations that may also defend the target. Their troops are **not** in `worstCase` |
| `possiblyBlocked` | Organizations that may forbid this war, such as `union` for a subject whose overlord is in one |
| `atWarWith` | Already fighting the target |
| `blocked[]` | `atWar`, `fightingTogether`, `revolter`, `overlord`, `sameOverlord`, `overlordAtWar`, `truce`, or the treaty or organization that forbids the war, such as `alliance` or `union` |
| `coalitionAgainstYou` | An attack on one member is a war with all |

## Advice

- Name one main target and one or two others. For each: troops of both sides, who joins and why, truce, casus belli, and what could go wrong.
- The first row is the weakest, not always the best: a country with one or two locations gives little. Compare `locations`.
- A `worstCaseRatio` below about 1.5 is not a safe war. This is a rule of thumb, not a game rule: say so.
- Levies fight worse than regulars. When your `total` is mostly levies and theirs is mostly regulars, the ratio flatters you.
- When their `maximumLevies` is far above `raisedLevies` plus `availableLevies`, say that the weakness is temporary and they will recover.
- With `leviesUnknown` on their side, do not call the target weak: tell the player to check its levies in game. On your side, say that the ratios understate you.
- With `unknownCondition` in `yourAllies`, name that partner apart from ordinary allies: it joins without being asked when that condition allows, and the declare war window shows whether it does.
- With `yourAlly` true, warn first: the war would set you against your own ally.
- With `possibleTruce`, tell the player to look at the truce in the diplomacy view before anything else.
- With `unresolved`, say that the real defense may be stronger than `worstCase` and tell the player to check the participants in the declare war window. Prefer a similar target without it.
- With `possiblyBlocked`, tell the player to check in game that the war can be declared.
- Look through `sameWar`: a member with a casus belli or without a truce can be the better way into the same war.
- Every neighbor stronger than you: say that there is no weak enemy now, and what would change it.

## Label as unverified

- Whether allies and other parties with `certain` false answer the call, and the exact end of a truce.
- `unresolved` and `possiblyBlocked` organizations.
- Levies that are not raised yet, on both sides. Later in the game about a third of the estimates are more than 10% off.
- Everything when `warnings` names another game build. Repeat each warning in your own words.

**Not in tools:** forts, terrain, generals, morale, supply, naval power, antagonism, targets across open sea, wars forbidden by high opinion, low stability, rebels or raised levies.
