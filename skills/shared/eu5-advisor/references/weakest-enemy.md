# Find the weakest enemy

Who joins a war comes from the rules in the installed game files, applied to the treaties in the save. In-game: the declare war window shows the final list of participants.

## Check

`eu5_get_status`, then `eu5_weakest_enemies`. If either returns an error or **`snapshotError`**, report it and stop: there is no comparison without the installed game. Else quote **`dataAge`**. Add `eu5_get_military` for manpower and war exhaustion.

| JSON | Notes |
|---|---|
| `you` | Your troops with the subjects that join you: `regulars` (mercenaries included), `levies` (raised plus an estimate of those that can be raised), `total`. All are people |
| `yourAllies` | Not in `you`: an ally may refuse the call |
| `targets[]` | Neighbors by land, strait or through your subjects, weakest `worstCase` first. `name` can be a raw game key when there is no plain name |
| `expected`, `worstCase` | `expected` = the target and those who join by rule; `worstCase` adds allies and guarantors, who may refuse. `strengthRatio`, `worstCaseRatio` = your `total` divided by theirs; omitted when they have no troops |
| `parties[]` | `role`; `certain` false = depends on a condition or decision that the save does not show; `yourAlly` true = your ally would be **on the other side** |
| `sameWar` | Other neighbors in the same war, such as subjects of one overlord |
| `possibleTruce` | A truce may still run until `endsNotAfter` |
| `casusBelli` | Stored casus belli only. Empty does not mean that there is none: the game offers others by script |
| `unresolved` | Organizations such as `hre` that may also defend the target |
| `atWarWith` | Already fighting the target |
| `blocked[]` | `atWar`, `ally`, `overlord`, `sameOverlord`, `truce` or a shared organization |
| `coalitionAgainstYou` | An attack on one member is a war with all |

## Advice

- Name one main target and one or two others. For each: troops of both sides, who joins and why, truce, casus belli, and what could go wrong.
- The first row is the weakest, not always the best: a country with one or two locations gives little. Compare `locations`.
- A `worstCaseRatio` below about 1.5 is not a safe war. This is a rule of thumb, not a game rule: say so.
- Levies fight worse than regulars. When your `total` is mostly levies and theirs is mostly regulars, the ratio flatters you.
- With `yourAlly` true, warn first: the war would set you against your own ally.
- With `possibleTruce`, tell the player to look at the truce in the diplomacy view before anything else.
- Every neighbor stronger than you: say that there is no weak enemy now, and what would change it.

## Label as unverified

- Whether allies answer the call, and the exact end of a truce.
- Levies that are not raised yet, on both sides.
- Everything when `warnings` names another game build. Repeat each warning in your own words.

**Not in tools:** forts, terrain, generals, morale, supply, naval power, antagonism, targets across open sea.
