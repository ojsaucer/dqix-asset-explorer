# Optimization backlog, canonical compiled app (2026-12-14)

> Historical backlog from the 2026-12-14 baseline. Item 1 (movie folder walk) was
> fixed at `0ae02cd` (merged `49decf6`). Current fixed metric names and
> measurements are in [load-metrics-2026-12-15.md](load-metrics-2026-12-15.md). The
> numbers below keep their original build and date.

Prioritised from the measurements in `performance-baseline-2026-12-14.md`.
Nothing here is implemented. This category measures only, so an item is a
candidate with its measured cost, not a plan.

Rank = measured cost x how often the user meets it x likely benefit, divided by
implementation risk. A before/after measurement is required for any item before
an improvement is claimed; the baseline gives the "before".

| # | Problem | Measured cost | How often | Likely benefit | Risk | Rank |
| --- | --- | ---: | --- | --- | --- | ---: |
| 1 | Recursive folder walks over the prepared workspace | 31,175 ms and 53,047 ms inside the app; 93,944 ms from a shell walk | Every movie list build (`Shell/MoviesPage.cs:153`, recursive `*.mods` at depth 12) and `-FamilyProbe movie` (`Program.cs:1650`); grows with the file count | High: the walk alone is seconds to a minute before a list can show | Medium: the build catalog already holds the same six rows, so a walk can be replaced by a catalog read, but the movie population must keep identical identities | 1 |
| 2 | Open and validate the prepared workspace on every start | 13,480 ms warm (n=9, p95 21,951), 15,961 ms cold (n=6, p95 25,258) | Every start | High: it is the whole of startup that the app can currently measure | High: it sits on the cache identity and hash-verification guards; weakening a guard is not allowed | 2 |
| 3 | Cold catalog build when the cache is empty or stale | 15,961 ms median, 25,258 ms p95 (n=6), on 15,961 assets | First start after a preparation, and after any cache clear | Medium: paid once per build, but it doubles the worst start | High: the same guards as item 2 | 3 |
| 4 | Hashing and parsing are not separable in the open path | none: the app reports one number | Every start | Medium: without the split, items 2 and 3 cannot be aimed at the right cost | Low: counters only, no behavior change | 4 |
| 5 | Movie per-frame playback cost is unknown | aggregate only: 7,000 ms export+playback, 45 frames painted | Every movie play | Medium: it is the one category whose cost mixes export with playback | Low to measure, medium to change | 5 |
| 6 | Nothing measures previews, thumbnails, search, category changes, animation or shutdown | none | Every session | High for later work, but no user cost is proved today | High: it needs a window session and UI workers | not ranked |

## Why the first three

1. **Workspace walks** are the largest measured cost of anything in the data
   layout, and they are the one place where a slower machine or a bigger
   workspace turns a list into a visible pause. The walk was measured twice in
   the app and once from a shell, and all three agree in order of magnitude. The
   movie category in the current work already shows the fixed shape of the
   problem: its population is a folder walk, while the build catalog
   (`TEXTURE_EXPORT/files.csv`, ids `a006407`–`a006412`) holds the same six rows.
2. **Open and validation** is what a user waits for on every launch: 13.5 s warm,
   16.0 s cold. It is the largest cost paid most often. It is second only
   because a wrong change here can weaken a hash guard, which the project rules
   forbid.
3. **Cold catalog build** is item 2's worst case: 16.0 s median and 25.3 s p95.
   It is separate because it happens only when the cache is missing, and because
   any fix to item 2 changes it too.

## Rules for a later optimization

- Keep the "before" row from the baseline table, then measure the same item with
  the same probe, the same workspace and at least the same sample count.
- Report median and p95, the workload size and the cache state. A single warm
  sample is not an improvement claim.
- Do not widen an allowlist, skip a hash check or drop file identities to make a
  timing smaller.
- Do not turn this into a new framework: reuse `-PerformanceProbe`, the stage
  receipts and `-Version`.
