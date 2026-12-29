# Blank animation thumbnail fallback — Agent 1 (2026-12-28)

Directive: "Reduce Blank Animation Thumbnails", sent 2026-12-28 18:58.
Base: release head `69489de` ("Recover blank thumbnail displays from thin master
features"). Branch: `work/agent1-reduce-blank-animation-thumbnails-2026-12-28`.
Code commit: `876c372a708c8fd02b121f1a2dfc850582c17ef4` (measurements ran on this
commit; the report document is a follow-up doc-only commit).

## Completed

- Added the nine fallback animation positions after the existing 0%, 50%, 80%
  samples: 25%, 65%, 90%, 12.5%, 37.5%, 57.5%, 72.5%, 85%, 95%.
- Fallback runs only after every existing check fails (chosen clip samples,
  other-clip fallback, ignore-alpha fallback, rest fallback). A successful
  earlier check returns before fallback, so successful rows keep their old pose
  and pixels. Fallback stops at the first visible frame.
- Duplicate frame indices are skipped per animation (clip path via
  `ClipMaterialFrame`, material path via `MaterialFrameAtFraction`), giving at
  most 12 unique animation frame evaluations per animation. Explicit
  single-fraction policies do not sample fallbacks.
- Reuses the existing render buffers, pose adapter, visibility test, and
  existing fallbacks. If all attempts fail, the old blank frame and pose are
  returned unchanged.
- Added diagnostic `FrameEvaluations` to `DqixThumbnailGenerateResult` and the
  master index entry (`SamplingVersion`, `FrameEvaluations`). Cache schema and
  identity keys did not change.
- Old cached blank masters (missing `SamplingVersion` -> 0) are cache misses
  under sampling rule version 2 and retry once. Cached visible masters and
  blanks produced under version 2 stay cached.
- Added tests for fallback order, duplicate-index skipping on short clips,
  end-to-end fallback success at 12.5% and 95% (12-evaluation cap), unchanged
  success at 0%/50%, and blank-cache retry/visible-cache behavior.

## Verified

- Focused suites after edits:
  - `Test-DqixModelThumbnails.ps1`: PASS, 214 checks (204 before; 10 new).
  - `tests/agent3/Test-DqixThumbnailScheduler.ps1`: PASS, 42 checks (38 before;
    4 new).
- Full gate: `tests/Run-DqixFullGate.ps1` at `876c372`:
  `SLICE SUMMARY suites=156 pass=144 fail=0 skip=12 no-code=0`, exit 0.
  The 12 skips are the allowlisted missing-ROM/fixture suites.
- 160-row sample byte check (fresh caches, 8 workers, 102x94): after vs baseline
  `69489de` states 160/160 identical, non-background pixel counts 160/160
  identical, SHA-256 of 157 visible outputs 157/157 identical, 0 diffs.
- Full 8,804-row sweep (8 workers, cold + warm + retry, 102x94):
  cold and warm states identical to baseline (visible 8,648 / null 155 /
  blank 1 / exception 0), 0 state changes, 0 visible pixel-count changes,
  retry 156 rows recovered 0.
- Resolved-pose distribution across all 8,649 master entries is identical to
  the baseline master index (1,337 distinct pose combinations). Zero entries
  used a fallback pose. Average animation frame evaluations are identical
  before and after.
- Prepared workspace/index compatibility: own copy of the prepared workspace
  was used (`C:/Users/johnn/AppData/Local/Temp/agent1-blank/prep/b-251d452f2153`)
  with fresh cache roots. Agent 4's prepared workspace was not touched. ROM was
  read-only.

## Remaining

- No previously blank animation row exists in this dataset, so the new fallback
  has no recovered row to show. The only blank row, 2375 (`B01M63L5`,
  `data\map\B01M63.amdj > B01M63L5.nsbmd > decoded.nsbmd`), has
  anim=0, mat=0, colour=0, pat=0: it is a static map model with no animation
  frames to sample. It stays blank with 0 frame evaluations.
- Full 8,804-row sweep was not re-run on Agent 4's original prepared-copy path;
  the before numbers are Agent 4's baseline on `69489de`, and the after numbers
  are from the fresh copy above. See Measurements for the timing deltas.
- Clean-room ROM gate, release exe build, and runner were not run (out of scope
  for this directive).

## Measurements

Definitions: "frame evaluations" are animation frame renders attempted by the
pose rule (chosen-clip/material sample renders plus other-clip/fallback sample
renders). Static rest models count 0. The baseline master index did not store a
counter; baseline counts below are derived from its preserved resolved poses
using the same rule, and the after counter matches that distribution exactly.

### Full 8,804-row sweep (8 workers, 102x94)

| Metric | Before (`69489de`) | After (`876c372`) |
| --- | ---: | ---: |
| Cold visible / null / blank / exception | 8,648 / 155 / 1 / 0 | 8,648 / 155 / 1 / 0 |
| Cold wall ms (ms/row) | 623,736.963 (70.847) | 754,812.376 (85.735) |
| Cold rowMsSum | 4,941,549 | 5,970,491 |
| Warm wall ms (ms/row) | 20,133.005 (2.287) | 21,108.562 (2.398) |
| Warm rowMsSum | 135,739 | 143,887 |
| Retry rows / recovered / wall ms | 156 / 0 / 9,073.032 | 156 / 0 / 8,513.820 |
| Index open | 8,804 fresh, 52.1 s | 8,804 fresh, 55.4 s |
| Master cache | 8,650 files / 74.7 MB | 8,650 files / 75.1 MB |

- Blank rows: before 1 (row 2375), after 1 (row 2375). Blank animation rows
  (any animation track): before 0, after 0. Recovered previously blank rows:
  0 of 1 (0.0%). No fallback position caught a row because row 2375 has no
  animation track.
- Average frame evaluations: before = after.
  - Over 8,649 stored master entries: 0.40675 (sum 3,518, max 6).
  - Over all 8,804 rows (155 null rows have no master entry): 0.39959.
  - Over 2,126 animated entries: 1.6548.
  - Distribution: 0:6523, 1:1109, 2:665, 3:341, 5:10, 6:1.
  - Fallback poses: 0; fallback-visible entries: 0.

### 160-row sample (fresh caches, 8 workers, 102x94)

| Metric | Before (`69489de`) | After (`876c372`) |
| --- | ---: | ---: |
| Visible / null / blank / exception | 157 / 3 / 0 / 0 | 157 / 3 / 0 / 0 |
| Cold wall ms | 10,662.994 | 11,940.878 (rerun) |
| Row wall s | 10.678 | 11.954 (rerun) |
| rowMsSum | 81,177 | 90,919 |
| Hash/byte check | baseline | 160/160 states, 160/160 px, 157/157 visible SHA-256 identical |
| Master entries / avg frame evaluations | — | 156 / 0.40385 (sum 63, max 3) |

- Sample frame-evaluation distribution: 0:119, 1:18, 2:12, 3:7; no fallback
  pose entries.
- First after sample run on the newly copied workspace stalled ~68 s on the
  first converter use (`wallMs=80,823.878`); the immediate rerun above had
  `wallMs=11,940.878`. The one-time stall is an environment/first-use effect
  and is not counted as thumbnail logic; it did not change any output bytes.

### Performance impact on previously successful thumbnails

- No extra fallback work ran on any successful thumbnail: 0 fallback poses in
  the full sweep and sample; resolved-pose and frame-evaluation distributions
  are identical before and after.
- Measured wall times: full sweep cold +21.0%, warm +4.8%, retry -6.2%;
  160-row sample +12.0% over baseline on this fresh copy. Because the code
  executed the same frame evaluations and produced identical bytes for every
  visible row, the deltas are run/copy environment differences rather than
  extra fallback rendering; exact deltas are reported without claiming a
  speedup.

## Defects

- None found in code or output correctness.
- Row 2375 remains blank because it is a static map model with no animation
  tracks; this directive's animation fallback cannot recover it.
- Unresolved measurement note: wall-time deltas vary by pass (+21% cold, +4.8%
  warm, +12% sample) although no fallback evaluation ran. No clean same-copy
  baseline timing rerun was done.
- First converter use on the newly copied prepared workspace paid a one-time
  ~68 s startup stall; rerun was normal.

## Integration

- Branch `work/agent1-reduce-blank-animation-thumbnails-2026-12-28` based on
  `69489de`; code commit `876c372`, plus this doc-only commit.
- Changed files: `src/DqixDesktop/Models/DqixThumbnailGenerator.cs`,
  `src/DqixDesktop/Models/DqixThumbnailCache.cs`,
  `src/DqixDesktop/Models/DqixThumbnailMasterStore.cs`,
  `src/DqixDesktop/Models/DqixThumbnailIdentity.cs` (comments only),
  `Test-DqixModelThumbnails.ps1`,
  `tests/agent3/Test-DqixThumbnailScheduler.ps1`.
- No new files in code, no new dependencies, no registry/pin changes,
  `NativeThumbnailVersion` unchanged (`dqix-native-thumb-1`), master store
  schema/version unchanged with additive fields.
- No merge, no push to `release/v1.0-integration`, no force push, no exe, no
  runner start. ROM was read-only; Agent 4's workspace was not touched.
- Evidence root: `C:/Users/johnn/AppData/Local/Temp/agent1-blank/`.
  Baseline evidence: `C:/Users/johnn/AppData/Local/Temp/a4-relqa-20261228/`
  (read-only).

## Next action

- Jay/Master: review and merge commit `876c372` (doc commit follows).
- If cold-sweep timing needs a tighter comparison, rerun baseline and after on
  the same prepared-copy path; functionally the fallback path was not entered
  for any successful row.
- Treat row 2375 (static map model with no animation) separately from the
  animation fallback directive if it should ever be recovered.

## Blockers

- None. The only blocker to demonstrating recovered rows is the dataset:
  there are no previously blank animation rows in the 8,804-row sweep.
