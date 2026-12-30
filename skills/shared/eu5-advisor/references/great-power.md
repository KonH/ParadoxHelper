# Become or stay a great power

Rules below come from the installed game files and were checked against saves of 1.4.7 and 1.4.10. In-game: hover **Great Power Points** in the country view.

- Status depends on **points**, not on rank or score: `greatPowerThreshold` for a great power, `regionalPowerThreshold` for a regional power. There is no fixed number of places.
- Points come from **areas**: at least two thirds of an area's ownable locations. An area gives 1–20 points, more when its potential tax is high for the world.
- A subject cannot be a great power (`overlordTag` present): independence comes first. Its projection starts from the points its land would give after independence.

## Check

`eu5_get_status`, then `eu5_great_power_gap`. If **`snapshotError`**, report it and stop. Else quote **`dataAge`**. Before you name a target, add `eu5_get_diplomacy`, `eu5_get_military` and `eu5_get_wars`.

| JSON | Notes |
|---|---|
| `player`, `weakestGreatPower`, `greatPowerCount`, `pointsVersusWeakest` | Saved facts. Always present when the world has a great power |
| `areasUnavailable` | No projection: give the saved facts, quote this reason, name no areas. Say that the gap to the status itself is unknown: only the gap to the weakest great power is left |
| `areas.pointsAboveGreatPower` | `startPoints` minus the threshold. Negative = points to gain; positive = margin |
| `areas.check` | Recomputed against saved points: `countriesExact` of `countriesCompared` match, worst miss `largestDifference` |
| `areas.warnings` | Repeat each one in the answer, in your own words |
| `areas.counted[]` | Areas that give points now. `spare` = locations that can be lost before all the area's points go; `spareWithoutSubjects` = the same without land of subjects, negative = counts only because of them |
| `areas.candidates[]` | Ranked by points per missing location, only in regions where the country already holds land. `missing` = own locations to add; `missingIfSubjectsCount` = the same if land of subjects (`heldBySubjects`) counts in full. `holders[].relation`: `ally`, `rival`, `atWar`, `subject`, `overlord`, `unowned`; `overlordTag` = overlord of the holder, may join a war |
| `areas.fewestLocationsRoute`, `regionalPowerRoute` | Fewest **locations**, not the easiest or fastest way. Omitted when already reached, or when `pointsWithAllCandidates` is below the threshold: then the regions where the country or its subjects hold land are not enough; other regions were not checked |

The gap to the threshold and the gap to the weakest great power are different numbers. The threshold decides. Without `areas` it is unknown.

## Advice

- **Not a great power:** the gap in points, then two or three candidate areas with `missing` and holders. Give the route with its holders, and say that it is the shortest, not the easiest. Name the regional power milestone when it comes first.
- **Already a great power:** the margin first, then counted areas with a low `spare` and high `points`, then the cheapest candidates to widen the margin.
- Land of own subjects: annexation only works for some types. Check `subjectType` in `eu5_get_diplomacy`; these cannot be annexed: `colonial_nation`, `familial_governor`, `hanseatic_member`, `imperial_free_city`, `march`, `pradhana_maha_samanta`, `samanta`, `state_bank`, `trade_company`, `tributary`, `tusi`. Subjects of subjects are not listed there, so their type is unknown. A route that needs such land may be out of reach: say so.
- Do not propose land of an ally or overlord without saying what it costs.
- Development raises the points of an area below 20, but points are relative to the world, so the gain is not guaranteed.
- Losing an area removes all its points at once. When the game takes the status away after that is not known: watch the in-game alert.

## Label as unverified

- Every projected gain: points are today's values, and the tools do not show whether the land can be reached or taken.
- Points gained through **subjects**: the game says they count at a reduced rate; the rate is not confirmed. `spareWithoutSubjects` below 0 marks counted areas that need them.
- With `sameGameBuild` false: the rules come from another version than the save.

**Not in tools:** adjacency, truces, casus belli, antagonism, allies of the holders, time needed.
