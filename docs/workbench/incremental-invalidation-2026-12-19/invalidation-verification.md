# Incremental invalidation and determinism verification (2026-12-19)

> **Final status (2026-12-21):** all 10 matrix rows pass with `CleanBuildMatch=True`; the branch is merged into `release/v1.0-integration` at `092541206808b2bae489f68944558ce581dc1503`, and the 145-suite ROM-free gate passed there. The earlier dated sections below are kept as history; the final merge and gate record is at the end of this document.

Canonical head: `fe7589d` on `release/v1.0-integration`. Work branch: `work/incremental-invalidation`.
Deliverables in this folder:

- `resource-invalidation-matrix.csv`: one row per scenario. Known expectations are filled
  (`ExpectedStagesRerun`, `ExpectedStagesReused`, `ExpectedDenominator`, `ExpectedResourceOutcome`,
  `CleanComparator`); measured columns (`MeasuredDenominator`, `ResourcesProcessed`, `ResourcesReused`,
  `ResourcesInvalidated`, `ResourcesAdded`, `StagesReran`, `StagesReused`, `ElapsedSeconds`, `CleanBuildMatch`)
  are empty until the real-ROM run supplies them. Every row currently says `not run`.
- `invalidation-verification.md`: this document.
- `logs/fixture-mechanics.log`: ROM-free mechanics evidence from this turn.
- `logs/real/`: created by the driver when `-Execute` runs (logs and per-scenario JSON).

Driver: `tests/workbench/Invoke-DqixIncrementalInvalidation.ps1` (registered under `Drivers` in
`tests/registry.json`; not a gate suite).

## Status this turn

This turn defines the ten scenarios, writes the driver, sets up the matrix, and runs only ROM-free
mechanics checks. No real-ROM preparation was run: the PC is busy with another agent and only one full
preparation may run at a time. All ten real-ROM scenarios are recorded as `not run` in the CSV with that
reason. The fixture mechanics log is not a real-ROM result.

## What is measured and how

- **Stage key / stage rerun.** Each of the 13 stages has a key derived from the ROM SHA-256, its declared
  data/tool files, its C# bodies and scripts, and its upstream stage keys (`dqix-preparation-stages.json`,
  `DqixPreparationStages.ps1`, `src/DqixDesktop/Preparation/PreparationIdentity.cs`). A full `-Prepare`
  run records `executed`, `verified` or `reused` per stage in `preparation-run.json`; `executed` means the
  stage ran. Stage-only runs (`-Stage <stage>`) work on a seeded build folder and always run the named
  stage; "stages rerun" is that one stage, and all other stages are untouched by construction.
- **Resources processed / reused / invalidated / added.** The denominator is the resources in the four
  wired resource stores: `textures`, `2d`, `candidates` and `library`, each under
  `<build>/.prepared-resources/<stage>/resource-manifest.json`. Prior head `6e984b0` counts were
  7,481 + 14,844 + 1,997 + 21,042 = 45,364; the driver records the actual `fe7589d` counts as the
  measured denominator. Per stage, the stage's generation log line
  `<Stage> resource store: N processed, M reused` supplies processed and reused. The driver also diffs
  the baseline store records against the after-run records by identity and compressed record content:
  `added` = identities only after; `invalidated` = identities whose record changed; when a stage reports
  more processed resources than added identities, `invalidated` is `processed - added`. Resource
  records contain content SHA-256, bytes, decoder version, processor version, dependencies, artifacts
  and fields, so a changed record means the cached output was not reused.
- **Elapsed time.** Wall-clock seconds of the scenario's incremental invocation (the `-Stage` or `-Prepare`
  process, measured by the driver). The clean comparator time is in that scenario's log; if the CSV has
  no comparator column, it is recorded in `Notes` / the per-scenario JSON.
- **Clean-build match.** The driver compares the incremental build with a clean build of the same
  inputs:
  - Stage-only scenarios 2, 3, 4, 8, 9: a fresh seeded build folder with the same inputs and mutation,
    no resource store, no target-stage output and no stage receipt. Compare target stage receipt
    (stage, directory, ROM, stage key, dependency hashes, upstream keys, output file list with sizes
    and SHA-256), resource store manifest/index bytes (SHA-256) and object file names (rehashed with
    `-RehashStoreObjects`). Support logs present in both builds are also compared.
  - Full scenarios 5, 6, 7: a fresh empty workspace, full `-Prepare` with the same ROM and the same
    edited private source copy. Compare all 13 stage receipts on the same projection, every resource
    store manifest/index/objects, the support logs (`2d-generation.log`, `maps-generation.log`,
    `candidates-generation.log`, `context-generation.log`, `library-generation.log`,
    `checkpoint-generation.log`) and `AREA_MODEL_MANIFEST` files.
  - Scenarios 1 and 10: the baseline clean build (scenario 10 uses the same prepared-data inputs because
    the viewer-only edit changes no data file or stage key; the driver compares all 13 stage receipts
    and stores). `comparison` ignores only volatile timing fields because the receipt projection selects
    stage key, dependencies, upstream keys and output file hashes, not timestamps. Known volatile files
    not compared: stage receipt timing fields, `preparation-run.json` total time, and
    `prepared-database.json` `CreatedUtc` (also inside `AREA_MODEL_MANIFEST` if that database file is
    tracked there, the run must show the exact difference and it is recorded as a defect, not waived).
- **Clean-build non-equality.** Any receipt/store/support difference sets `CleanBuildMatch=false` and
  records the problem list in the JSON/log. A scenario that cannot run (for example no shared library
  image referenced by at least 2 eligible rows) is recorded `not run` with the reason, never passed.

## Scenario definitions and what must hold

Resource counts in this table are expected counts from the prior head; the run replaces them with the
`fe7589d` measured values. Every count names its denominator: the four-store total of 45,364 resources
for full-preparation scenarios, or the named stage store for stage-level scenarios.

| # | Key | Change injected | Expected stages rerun | Expected stages reused | Expected resource outcome (denominator) | Clean comparator |
|---|---|---|---|---|---|---|
| 1 | `no-change` | None: rerun `-Prepare` on the completed baseline workspace | none (0 of 13) | all 13 | 0 processed, 45,364 reused, 0 invalidated, 0 added (45,364 four-store records) | baseline clean build |
| 2 | `one-texture` | Append marker to one source file of one `2d` directory group (first resolvable row of `TEXTURE_EXPORT/files.csv`; row and path logged) | `2d` | not run by stage-only invocation | 1 processed, 14,843 reused, 1 invalidated, 0 added (14,844 `2d` group resources) | fresh seeded `-Stage 2d` |
| 3 | `one-model` | Append marker to one decoded `.nsbmd` source referenced by `TEXTURE_EXPORT/files.csv` (first existing decoded file; path logged) | `candidates` | not run by stage-only invocation | 0 tracked processed, 1,997 reused, 0 tracked invalidated, 0 added (1,997 `candidates` 2D resources). Nitro model contexts regenerate but have no per-resource record in the store: not tracked, stated as a limitation and checked by clean comparison | fresh seeded `-Stage candidates` |
| 4 | `one-archive-member` | Flip one byte of the last member of one NARC archive in `UNPACKED/data` (first archive resource of the `textures` store with valid NARC structure; path, member and offset logged) | `textures` | not run by stage-only invocation | 1 processed, 7,480 reused, 1 invalidated, 0 added (7,481 `textures` root resources) | fresh seeded `-Stage textures` |
| 5 | `texture-decoder` | Append a comment to `DqixGraphics.cs` in a private source copy; full `-Prepare` on a copy of the baseline workspace | `symbols`, `2d`, `maps`, `recovery`, `candidates`, `context`, `metadata`, `library`, `checkpoint`, `inventory` (10) | `extraction`, `fonts`, `textures` (3) | `2d` 14,844 processed + `candidates` 1,997 processed; `library` 0 processed / 21,042 reused; `textures` 0 processed / 7,481 reused; total 16,841 processed, 28,523 reused, 16,841 invalidated, 0 added (45,364). `candidates` reprocessing is stage-scoped processor-version over-invalidation: record as observed current behavior | fresh empty workspace, full `-Prepare`, same edited source |
| 6 | `model-decoder` | Append a comment to `src/DqixDesktop/Preparation/CandidateNitro.cs` in a private source copy; full `-Prepare` on a baseline copy | `candidates`, `context`, `metadata`, `library`, `checkpoint` (5) | `extraction`, `fonts`, `symbols`, `textures`, `2d`, `maps`, `recovery`, `inventory` (8) | `candidates` 1,997 processed; `textures` 0/7,481 reused; `2d` 0/14,844 reused; `library` 0/21,042 reused; total 1,997 processed, 43,367 reused, 1,997 invalidated, 0 added (45,364). Reprocessing all 2D candidate resources for a Nitro-only body change is stage-scoped processor-version over-invalidation: record as observed current behavior | fresh empty workspace, full `-Prepare`, same edited source |
| 7 | `metadata-decoder` | Append a comment to `DqixRawMaterialContext.cs` in a private source copy; full `-Prepare` on a baseline copy | `metadata`, `library`, `checkpoint` (3) | the other 10 | 0 processed, 45,364 reused, 0 invalidated, 0 added (45,364). `metadata` is not wired to the resource store; `library` reruns its full stage with unchanged store versions and reuses all 21,042 rows | fresh empty workspace, full `-Prepare`, same edited source |
| 8 | `shared-dependency` | Append marker to the candidate image referenced by the most eligible rows of `TEXTURE_METADATA/candidates.csv` (English/Neutral language or `sprite-part` kind; at least 2 rows required; path and row count logged) | `library` | not run by stage-only invocation | N processed (every eligible row that references the changed image), `library` 21,042-N reused, N invalidated, 0 added (21,042 `library` row resources); if no image has >=2 eligible rows the scenario records `not run` with that reason | fresh seeded `-Stage library` |
| 9 | `new-resource` | Add `UNPACKED/data/<archive folder>/zzzz_invalidation_new_archive.nsarc` as a byte copy of the first baseline NARC archive under `UNPACKED/data` | `textures` | not run by stage-only invocation | 1 processed (the new archive), 7,481 reused, 0 invalidated, 1 added (7,482 `textures` root resources after the addition) | fresh seeded `-Stage textures` |
| 10 | `viewer-only` | Append a comment to `src/DqixDesktop/DqixTextureViewer.cs` in a private source copy; full `-Prepare` on a baseline copy | none (0 of 13) | all 13 | 0 processed, 45,364 reused, 0 invalidated, 0 added (45,364). Application fingerprint changes; data fingerprint and all 13 stage keys stay equal | baseline clean build (same prepared-data inputs; data fingerprint equality asserted) |

### Why stage-level scenarios use seeded builds

A real ROM and source tree cannot change one texture, one model, one archive member or a shared image
by editing the ROM. In this pipeline, resource contents under a build folder come from the ROM and the
declared stage files; the stage keys cover source/tool changes and upstream keys, not workspace bytes.
The documented validation method from `quiet-pc-validation-2026-12-19.md` is therefore used: seed a
build folder with the baseline stage inputs and that stage's resource store, apply one mutation to both
the incremental seed and a clean seed, run `-Stage <stage>` on both, and compare. This proves the
resource-level invalidation rule and clean parity. It does not claim that a plain full `-Prepare` rerun
detects hand-edited workspace bytes; that is recorded as a known scope limit. Scenarios 5, 6, 7 and 10
exercise the full `-Prepare` path because source edits move declared stage keys or the application
fingerprint.

## Expected ordering and deterministic expectations

1. Scenario 1 with no change: all 13 stages `verified`/`reused`, zero resource logs for processing,
   0 processed / 45,364 reused; this must be the cheapest full run and must match the baseline.
2. Scenario 10 viewer-only: same zero-rerun outcome, application fingerprint changed, data fingerprint
   and stage keys unchanged.
3. Stage-level scenarios 2, 9, 4, 8, 3 (one stage run each): exactly the expected changed set; every
   unchanged resource record stays byte-identical in the store.
4. Full decoder scenarios 7, 6, 5: stage rerun sets are the declared closures above; metadata decoder
   moves no wired resource version; the model decoder only moves `candidates` versions; the texture
   decoder moves both `2d` and `candidates` versions. Any extra processed resource or extra rerun stage
   is a defect to record, not a pass.

## ROM-free mechanics evidence (this turn)

Run:

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\workbench\Invoke-DqixIncrementalInvalidation.ps1 -Fixture
```

The fixture mode loads the real shared stage table and identity function, the real
`DqixPreparationCache.cs` resource store and `StageResources.cs` stage session against a temp fixture
workspace, and checks (208 checks in the recorded run):

- all ten scenario stage-key effects (including data-only changes not moving keys, viewer-only changing
  only the application fingerprint, metadata decoder moving only `metadata`/`library`/`checkpoint`, and
  the shared stage-table dependency moving all 13 keys);
- resource-store mechanics for no change (0 processed / 3 reused), one texture (1 processed / 2 reused,
  clean store equal), one model (0 tracked processed / 2 reused), one archive/member (1/2, clean equal),
  texture decoder (3 processed / 0 reused for `2d`, 0/2 reused for `textures` control, clean equal),
  model decoder (candidates 2/0 processed for a stage-scoped processor change, `2d` control 0/1, clean
  equal), metadata decoder (0 processed / 1 reused for each of the four wired stores), shared dependency
  (2 processed / 2 reused, only the two rows sharing the image, clean equal), new resource (1 processed
  / 3 reused of 4, clean equal) and viewer-only (0 processed / 1 reused for each wired store).

The log is `logs/fixture-mechanics.log`. These are fixture mechanics checks, not real-ROM results.

## Real-ROM run sequence (still to do, in order)

All runs need the quiet PC and only one full preparation at a time. Run from the worktree with the
Release executable at `src\DqixDesktop\bin\Release\net10.0-windows\win-x64` (or pass `-AppPath`) and ROM
`C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds` (SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, confirm before running).

1. Fresh baseline clean full preparation into a new workspace folder:
   `Invoke-DqixIncrementalInvalidation.ps1 -Execute -PrepareBaseline -RomPath <rom> -WorkspaceRoot <new-root> -SourceRoot <release-src>`.
   Confirm the baseline counts (expected 7,481 / 14,844 / 1,997 / 21,042 = 45,364; confirm at
   `fe7589d`) and save `preparation-run.json` + logs.
2. Scenario 1 `no-change`: full `-Prepare` on a copy of the baseline workspace (expect 0 stages rerun,
   0 processed / 45,364 reused, clean baseline match).
3. Scenario 10 `viewer-only`: full `-Prepare` on a baseline copy with private `DqixTextureViewer.cs`
   edit (expect 0 stages rerun, 0 processed / 45,364 reused, data/stage keys unchanged).
4. Scenario 9 `new-resource`: stage-only `textures` seeded build with copied archive (expect 1
   processed / 7,481 reused / 1 added, clean comparator match).
5. Scenario 4 `one-archive-member`: stage-only `textures`, one NARC member byte flipped (expect 1
   processed / 7,480 reused, clean comparator match).
6. Scenario 2 `one-texture`: stage-only `2d`, one group input edited (expect 1 processed / 14,843
   reused, clean comparator match).
7. Scenario 8 `shared-dependency`: stage-only `library`, most-referenced eligible image edited (expect
   N processed / 21,042-N reused, N>=2, clean comparator match; record `not run` with reason if no
   shared image qualifies).
8. Scenario 3 `one-model`: stage-only `candidates`, one decoded `.nsbmd` edited (expect 0 tracked
   processed / 1,997 reused; Nitro contexts untracked; clean comparator match).
9. Scenario 7 `metadata-decoder`: full `-Prepare` with private `DqixRawMaterialContext.cs` edit and
   fresh clean workspace comparator (expect `metadata`/`library`/`checkpoint` rerun, 0 processed /
   45,364 reused).
10. Scenario 6 `model-decoder`: full `-Prepare` with private `CandidateNitro.cs` edit and fresh clean
    comparator (expect `candidates`/`context`/`metadata`/`library`/`checkpoint` rerun; 1,997 processed /
    43,367 reused; clean match).
11. Scenario 5 `texture-decoder`: full `-Prepare` with private `DqixGraphics.cs` edit and fresh clean
    comparator (expect ten stages rerun, `2d`+`candidates` resources processed = 16,841, library/textures
    reused = 28,523; clean match).

Each scenario command is:
`Invoke-DqixIncrementalInvalidation.ps1 -Execute -Scenario <key> -RomPath <rom> -WorkspaceRoot <root> -BaselineWorkspace <baseline-ws>/ -SourceRoot <src> -RehashStoreObjects -UpdateMatrix` (keep one `-WorkspaceRoot` across the run; run only one scenario at a time; confirm the machine is quiet before starting). A scenario that fails its comparison or exits non-zero is recorded `fail` or `not run` with the log path; it is not skipped and not waived.

## What will be verified against this document

- Each CSV row gets measured denominator, processed, reused, invalidated, added, stages reran/reused,
  elapsed seconds and clean-build match from `logs/real/<nn>-<key>.json`.
- Any mismatch between the expected stage/rerun/resource sets above and the real-ROM result is recorded
  under Defects in the final report; stage-scoped over-invalidation already identified (scenarios 5 and
  6) is reported as current behavior unless the run shows a different set.
- The ROM-free gate (145 suites, `ExpectedSuiteCount = 145`) must be green before any merge; this
  branch stays unmerged until real-ROM results are in and the gate is green.

## Real-ROM run results (2026-12-20, partial, inside the 120-minute turn)

Branch `work/incremental-invalidation` was rebased onto `6033c83` (commit `76736bf`) and pushed to both remotes; the branch stays unmerged. ROM `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, 268,435,456 B, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` confirmed. Workload workspace: `J:/dqix-invalidation-2026-12-20` (SSD, 104 GB free); the existing `ws-real` workspace was not used or changed. Label: quiet PC, no other heavy job; only one preparation ran at a time. The Recovery executable was the master worktree Release build (`6033c83`), with `-SourceRoot` set to this worktree.

### Baseline clean full preparation (fresh workspace)

- Run: `logs/real/baseline-prepare.log`; 14:23:31 to 15:10:43 local, wall 2,832.2 s, exit 0; `preparation-run.json` `Complete: true`, `TotalMilliseconds` 2,805,147.
- All 13 stages executed. Store resources: textures 7,481; 2d 14,844; candidates 1,997; library 21,042 = **45,364**, all processed, 0 reused. Stage log lines confirm 7,481 / 14,844 / 1,997 / 21,042 processed, 0 reused.
- DataFingerprint `cbd933b01a0b09a50d23a05f64b120f1cef32d3abf62088d50697b1cf8c01695`; ApplicationFingerprint `2211a20a40e8dc942b87f31050809eba9366d04c05da9f64754271d34157590a`.

### Scenario 1 `no-change` (prepare complete, comparison not completed)

- Copy of the 2.05 GB baseline workspace to `scenarios/01-no-change/inc/ws` took about 8.5 minutes (154k small files on J:).
- Incremental `-Prepare` log `logs/real/01-no-change.log`: all 13 stages `verified`, 0 `executed`, no resource store processing. `preparation-run.json` `Complete: true`, `TotalMilliseconds` 447,265 (447.3 s).
- Measured CSV row: denominator 45,364; processed 0; reused 45,364; invalidated 0; added 0; stages reran none; 13 verified; elapsed 447.3 s.
- Clean comparison against baseline was stopped after 16:08 because PowerShell-per-file rehashing of 211,374 small object files on J: did not fit the turn. The harness now has a C# fast hasher (same SHA-256 per file) for later runs. CSV Result stays `not run`; this row is not a pass.

### Scenario 10 `viewer-only` (prepare complete, comparison not completed)

- Private source copy with a comment appended to `src/DqixDesktop/DqixTextureViewer.cs`; workspace copy plus incremental `-Prepare` log `logs/real/10-viewer-only.log`: all 13 stages `verified`, 0 `executed`, no resource store processing. `Complete: true`, `TotalMilliseconds` 516,432 (516.4 s).
- DataFingerprint stayed `cbd933b0...`; ApplicationFingerprint changed from `2211a20a...` to `4ea33049...`.
- CSV Result stays `not run` because the clean comparison did not complete inside the turn.

### Scenarios not run this turn

2 `one-texture`, 3 `one-model`, 4 `one-archive-member`, 5 `texture-decoder`, 6 `model-decoder`, 7 `metadata-decoder`, 8 `shared-dependency`, 9 `new-resource`: **not run**. The 120-minute limit was used by the 47-minute baseline, two workspace copies on J:, and the slow J: small-file object hashing. They remain `not run` in the CSV with their original reasons.

### Deviations and findings

- The per-scenario driver `-RehashStoreObjects` comparison did not finish for scenarios 1 and 10; both rows are `not run`, not pass.
- J: volume small-file copy (~154k files) costs about 8.5 min per full workspace copy; object rehashing (~105k files per store set) is I/O-bound there.
- The harness change is performance-only (C# SHA-256 per object file replaces one PowerShell `Get-FileHash` call per file); the 208 fixture checks still pass.

## Real-ROM results continuation (2026-12-20 later turn)

Quiet PC; baseline from the earlier turn unchanged at 45,364 resources (textures 7,481; 2d 14,844; candidates 1,997; library 21,042). Workspaces remain under `J:/dqix-invalidation-2026-12-20`. Harness only changed (parallel C# SHA-256 object hashing; raw-hash shortcut for byte-identical stage receipts; explicit mutation target parameter). Fixture still passes 208 checks.

### Clean comparisons for scenarios 1 and 10 (now pass)

`logs/real/compare-01-10.log`:

- Scenario 1 `no-change`: pass. Denominator 45,364; processed 0; reused 45,364; invalidated 0; added 0; stages reran none; 13/13 verified; elapsed 447.3 s. Compared equal to baseline: 13/13 stage receipts, 4/4 store manifests and indexes (SHA-256), 105,687 object files per build rehashed with SHA-256, 6/6 support logs, 672 `AREA_MODEL_MANIFEST` files.
- Scenario 10 `viewer-only`: pass with the same 45,364 denominator and compared counts (105,687 object files per build, 672 area files). Elapsed 516.4 s; data fingerprint equal `cbd933b0...`; application fingerprint changed `2211a20a...` to `4ea33049...`.

### Scenario 9 `new-resource` (pass)

- Seeded stage builds for `textures`: incremental seed copied the baseline `UNPACKED` and `textures` store; clean seed copied `UNPACKED` only. Mutation: added `UNPACKED\data\data\bin\zzzz_invalidation_new_archive.nsarc` as a byte copy of `UNPACKED\data\data\bin\actdef.nsarc` to both seeds.
- Incremental `-Stage textures`: `Textures resource store: 1 processed, 7481 reused`; stage 930.5 s; driver-measured invocation 932.9 s. Clean comparator ran full seeded textures: 1,420.7 s; log `logs/real/09-new-resource.log.clean.log`.
- Measured row: denominator 7,482 (baseline 7,481 + 1); processed 1; reused 7,481; invalidated 0; added 1; stages reran `textures`; clean-build match True. Receipts, store manifest/index, object hashes and support log equal to the clean comparator.
- First attempt failed before any stage ran because the harness mutation scriptblock did not receive its target variable; the row stayed `not run`, the attempt folder is preserved as `scenarios/09-new-resource-attempt1-driver-error`, and the fix is commit `8f6245b`.

### Not run in this turn

4 `one-archive-member`, 2 `one-texture`, 8 `shared-dependency`, 3 `one-model`, 7 `metadata-decoder`, 6 `model-decoder`, 5 `texture-decoder`. Scenario 4 uses the same textures stage and measured about 46-48 minutes for scenario 9, which did not fit the remaining turn time, so it was not started. All remain `not run` in the CSV.

## Real-ROM results continuation 2 (2026-12-20 late turn)

Quiet PC; baseline unchanged at 45,364 resources (textures 7,481; 2d 14,844; candidates 1,997; library 21,042). Harness fix from the prior turn `46e9eea` (NARC helper returns `$null` for non-NARC files; fixture 208 PASS) was the starting point. Product code untouched; branch unmerged.

### Scenario 4 `one-archive-member` (measured, clean comparison FAILED, row `not run`)

- First attempt failed before any stage ran (`The property 'Offset' cannot be found on this object`) because the NARC helper returned -1 for non-NARC files; fixed in `46e9eea`; failed attempt folder preserved as `scenarios/04-one-archive-member-attempt1-driver-error` with `logs/real/04-one-archive-member-attempt1.json` and `driver-04-console-attempt1.log`.
- Fresh run: seeded `textures` stage builds; mutation flipped the last byte of NARC member 0 at offset 5963 in `UNPACKED\data\data\bin\actdef.nsarc` (in both seeds).
- Incremental `-Stage textures`: `Textures resource store: 1 processed, 7480 reused`; stage 983.0 s; invocation 988.1 s. Clean comparator ran full seeded textures: stage 1392.1 s (`logs/real/04-one-archive-member.log.clean.log`).
- Measured outcome: denominator 7,481; processed 1; reused 7,480; invalidated 1; added 0; stages reran `textures`; CleanBuildMatch **False**.
- Exact comparison (`logs/real/04-one-archive-member-compare.txt`): stage receipt projection equal except `TotalMilliseconds`; `resource-manifest.json` and `resource-index.json` SHA-256 byte-equal; 7,481 output resource records equal. The `objects` directory has **54,667 files incremental vs 54,666 clean**; the incremental-only file is `c58d6e4f0591b5cb086e060aed80bd3865b56a74efdd126b8f663d2e48253b29` with 0 references in the manifest. No clean-only objects. **Defect:** when a record is invalidated, the store writes the new object but leaves the old object file as an unreferenced orphan, so the incremental store is not byte-identical to a clean build.
- Row 4 recorded `not run` (not a pass) with measured values, False match, defect note and evidence; commit `5c759f4`, pushed to both remotes.

### Scenario 2 `one-texture` (measured, clean comparison FAILED, row `not run`)

- Original harness wrote no first attempt; scenario 2 ran once with seeded `2d` stage builds. Mutation appended a marker to `UNPACKED\data\data\ani\al_qu.spr` (row a000001 of `TEXTURE_EXPORT/files.csv`). Seeding copies UNPACKED + TEXTURE_EXPORT (77,359 small files on J:) took about 5 minutes per seed.
- Incremental `-Stage 2d`: `2d resource store: 1 processed, 14843 reused`; stage 1013.4 s; invocation 1016.0 s. Clean comparator: `14844 processed, 0 reused`; stage 1067.2 s (`logs/real/02-one-texture.log.clean.log`).
- Measured outcome: denominator 14,844; processed 1; reused 14,843; invalidated 1; added 0; stages reran `2d`; CleanBuildMatch **False**.
- Exact comparison (`logs/real/02-one-texture-compare.txt`): stage receipt projection equal except `TotalMilliseconds`; manifest SHA-256 equal `34754dbd...`; index SHA-256 equal `ab2c3b80...`; `2d-generation.log` differs only in the store processed/reused line. The `objects` directory has **25,441 files incremental vs 25,440 clean**; incremental-only file `417798cdfcbb4322b3cfe9095826e0b8f9db78ad0455c91e3dd85d17160123b2` has 0 references in the manifest. Same **orphan-object defect** as scenario 4.
- Row 2 recorded `not run` (not a pass) with measured values, False match, defect note and evidence.

### Timing measured this turn

- Scenario 4: total turn use about 47 minutes (startup/seed/compare overhead ~4 min, incremental 988 s, clean comparator 1392 s, post-compare ~4 min).
- Scenario 2: total about 47 minutes (started 18:27:09, finished 19:12:48; seed ~8 min, incremental 1016 s, clean comparator 1069 s, post-compare ~3 min). Cold J: 2d inventory of 77,359 inputs dominates.

### Not run this turn

8 `shared-dependency`, 3 `one-model`, 7 `metadata-decoder`, 6 `model-decoder`, 5 `texture-decoder`. No further scenario was started because less than the measured ~45-47 minute floor remained after scenario 2 (and scenario 4 and 2 both failed their clean comparisons). They remain `not run` in the CSV.

## Orphan object defect fix (2026-12-20, ROM-free)

The scenario 4 and 2 clean comparisons exposed one product defect: when a resource record was invalidated and reprocessed, `DqixResourceStore` wrote the new object but left the old unreferenced object file in `objects/`.

### Pre-fix reproduction

`docs/workbench/incremental-invalidation-2026-12-19/repro-orphan.ps1` builds a one-resource store, reprocesses content v1 to v2, and compares with a clean build. Pre-fix output (`logs/pre-fix-orphan-repro.log`): old v1 object `c49e897d...` stayed on disk with 0 manifest references; incremental objects 2 vs clean 1; `ORPHAN_REPRODUCED: True`.

### Fix

`DqixPreparationCache.cs` (`DqixResourceStore.Apply`) now calls `PruneUnreferencedObjects` only after `resource-manifest.json` has been atomically replaced. It builds the referenced SHA-256 set from all records in the new manifest and deletes only top-level `objects/<64 lowercase hex>` files that are not referenced. No manifest or index bytes, record fields or schema changed. No object is deleted before the manifest commit; if the run fails or is interrupted before the commit, the old manifest and its objects stay valid and any pre-existing or newly written unreferenced object is tolerated until the next successful commit. If a run stops during cleanup, the manifest is already committed and the next successful commit removes the remaining unreferenced objects. Post-fix reproduction (`logs/post-fix-orphan-repro.log`): old v1 object absent, incremental objects 1 vs clean 1, `ORPHAN_REPRODUCED: False`.

### Regression tests and suite results

`Test-DqixResourceIncremental.ps1` adds coverage for: an invalidated record leaves no orphan; a shared object referenced by a second record is kept; an interrupted reprocess keeps the committed manifest/index and referenced objects, then recovers and removes the old object after the next commit; a pre-fix store with an existing unreferenced object keeps it unchanged when a run does not commit and removes it on the next successful commit without changing manifest/index bytes; and the incremental object set equals the clean full build's object set. The pre-fix store behavior is **cleaned** after a successful commit and **tolerated** unchanged before a commit; both are safe because no manifest record references the orphan, and every referenced object is checked by the store before reuse.

| Suite | Result | Time |
|---|---|---|
| `Test-DqixPreparationCache.ps1` | PASS, 29 checks | 2 s |
| `Test-DqixResourceIncremental.ps1` | PASS, 185 checks | 6 s |
| `Test-DqixStageWiringTextures.ps1` | PASS, 39 checks | 8 s |
| `Test-DqixStageWiringTwoD.ps1` | PASS, 46 checks | 7 s |
| `Test-DqixStageWiringCandidates.ps1` | PASS, 31 checks | 9 s |
| `Test-DqixStageWiringLibrary.ps1` | PASS, 34 checks | 8 s |
| `Test-DqixTestRegistry.ps1` | PASS, 3,175 checks (278 scripts, 14 drivers, 145 gate suites, 5 unverified) | 5 s |

Scenario 4 was not re-run this turn: the fix is in C# compiled into `DQIXAssetExplorer.exe`, and this turn forbids building the exe. Scenario 4 with a fresh workspace and an exe built from this branch is the next run; row 4 stays `not run`.

## Test build and real-application verification (2026-12-20, after fix `273cf23`)

Jay approved a test build. This is a test build only: no portable package, no release tag, no version text change. Source tree is `work/incremental-invalidation` at commit `273cf233f1291660a45aa430e189640302f37331` (`273cf23`), clean working tree at build time.

- Build command: `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64 -p:SourceCommit=273cf233f1291660a45aa430e189640302f37331 --nologo`
- Build result: exit 0, 0 errors, 12 warnings, 20.35 s (22 s wall); log `logs/real/build-273cf23.log`.
- Built Release app folder: `C:\Users\johnn\Desktop\dqix-wt\incremental-invalidation\src\DqixDesktop\bin\Release\net10.0-windows\win-x64`.
- Exe: `C:\Users\johnn\Desktop\dqix-wt\incremental-invalidation\src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.exe`; 162,816 bytes; SHA-256 `2c09b231aef3923125a0a4df98315cfe8fec6a36391845110127eeb894afc2c1`.
- App DLL: same folder `DQIXAssetExplorer.dll`; SHA-256 `cd8107d9625931c06fd07df200dd98a8aaf4307d188fc8a500e69206cf859364`.
- Build id from `-Version`: `0.8.0+273cf233f1291660a45aa430e189640302f37331.273cf233f1291660a45aa430e189640302f37331` (report `logs/real/build-273cf23-version.txt`). Preparation manifest beside exe: 13 stages.
- Copy for Jay: `C:\ci\artifacts\DQIXAssetExplorer-273cf233f129` (full Release app folder; exe SHA-256 matches the build above). No single-file portable package was produced.
- Manual visual check note (2026-12-21): Jay's pass of the Models tab at 1350 x 850 at 150% scaling was on this `273cf23` build only. This build predates and does not contain the `c009dd3` Models tab changes (`work/agent1-models-gui`); those changes are not visually checked yet. A test build of merged head `2e562b0` is at `C:\ci\artifacts\DQIXAssetExplorer-2e562b04a5c1`. See `docs/workbench/models-tab-gui-2026-12-21.md`.
- Fresh scenario workspace root: `J:/dqix-invalidation-2026-12-20-fixed`; baseline reference remains `J:/dqix-invalidation-2026-12-20/baseline/ws`.

### Scenario 4 `one-archive-member` after fix (PASS)

- Fresh workspace root `J:/dqix-invalidation-2026-12-20-fixed`; seeded builds under `scenarios/04-one-archive-member`; mutation flipped the last byte of NARC member 0 at offset 5963 in `UNPACKED\data\data\bin\actdef.nsarc`.
- Incremental `-Stage textures`: `Textures resource store: 1 processed, 7480 reused`; stage 890.7 s; driver-measured invocation 893 s. Incremental `objects` folder: 54,666 files; the old orphan object `c58d6e...` from the pre-fix run is absent.
- Clean comparator: full seeded `-Stage textures`; stage 1370.3 s; driver comparator 1,372.2 s.
- Measured row: denominator 7,481; processed 1; reused 7,480; invalidated 1; added 0; stages reran `textures`; CleanBuildMatch **True**; Result **pass**.
- Pre-fix logs preserved as `logs/real/*-pre-fix.*`; new evidence `logs/real/04-one-archive-member.log`, `.log.clean.log`, `.json`, `driver-04-console.log`.

### Scenario 2 `one-texture` after fix (store parity equal, harness comparison still False; row `not run`)

- Ran on the same fresh workspace root and test build `273cf23`; seeded builds under `scenarios/02-one-texture`; mutation appended a marker to `UNPACKED\data\data\ani\al_qu.spr` (row a000001).
- Incremental `-Stage 2d`: `2d resource store: 1 processed, 14843 reused`; stage 976.3 s; invocation 978.6 s. Incremental `objects`: 25,440 files; old pre-fix orphan `417798...` absent.
- Clean comparator: `2d resource store: 14844 processed, 0 reused`; stage 956.0 s; driver comparator 958 s.
- Measured row: denominator 14,844; processed 1; reused 14,843; invalidated 1; added 0; stages reran `2d`; CleanBuildMatch **False**; Result **not run**.
- Exact comparison (`logs/real/02-one-texture-compare-post-fix.txt`): manifest SHA-256 equal `34754dbd...`; index SHA-256 equal `ab2c3b80...`; objects 25,440 = 25,440 with equal object name sets; stage-2d receipt projection equal except `TotalMilliseconds`. The only difference `Compare-Builds` reports is support log `2d-generation.log`, which differs in the expected store statistics line (`1 processed, 14843 reused` vs `14844 processed, 0 reused`). The harness includes the target stage's generation log in the raw support-log hash comparison, so scenario 2 cannot match even though every store byte set matches. Recorded as a harness comparison defect; row 2 stays `not run`.

### Harness fix: support-log comparison and resource-store statistics (2026-12-20)

`tests/workbench/Invoke-DqixIncrementalInvalidation.ps1` now compares each support log through `Get-SupportLogComparable`: it removes only a complete line that matches the anchored resource-store statistics pattern `^(Textures|2d|Candidates|Library) resource store: <n> processed, <n> reused[, <n> invalidated][, <n> added][, <n> ms|s|seconds]` and keeps every other byte exactly. No support-log file is excluded, and the byte comparison is still exact for all remaining lines. This is a harness fix, not an acceptance waive: a stage generation log that is also a support log records run-specific reuse counts by design, while the store manifest, index, objects and stage receipt are compared separately in full. Fixture mode adds eight checks: the matcher accepts the exact statistics lines for all four stages and rejects a line with trailing text or a non-statistics line; two logs differing only in the statistics line compare equal; two logs differing in any other line compare different. Fixture result: PASS, 216 checks, 8 s. Earlier scenario 2 attempt logs/folder are preserved as `*-attempt1-harness-log` / `scenarios/02-one-texture-attempt1-harness-log`.

### Scenario 2 one-texture rerun after harness fix (2026-12-20)

Rerun in fresh scenario folder `J:/dqix-invalidation-2026-12-20-fixed/scenarios/02-one-texture` (attempt 1 preserved as `02-one-texture-attempt1-harness-log`; attempt 1 logs preserved as `*-attempt1-harness.*`). Result: PASS, `CleanBuildMatch=True`; denominator 14,844; 1 processed; 14,843 reused; 1 invalidated; 0 added; elapsed 1,001.1 s; clean comparator 1,076.4 s. Incremental `2d-generation.log` line 2 is `2d resource store: 1 processed, 14843 reused`; clean line 2 is `2d resource store: 14844 processed, 0 reused`; all other generation-log bytes match, and the store manifest/index/objects and stage receipt compare equal. Matrix row 2: `pass`.

### Scenario 8 shared-dependency (2026-12-20)

Stage-only run in `J:/dqix-invalidation-2026-12-20-fixed/scenarios/08-shared-dependency` with the `273cf23` build. Target: shared library image `TEXTURE_CANDIDATES\images\i0001692.png`, referenced by 3 eligible rows. Result: PASS, `CleanBuildMatch=True`; denominator 21,042; 3 processed; 21,039 reused; 3 invalidated; 0 added; elapsed 530.8 s; clean comparator 700.2 s. Incremental `library-generation.log` line 1 is `Library resource store: 3 processed, 21039 reused`; clean line 1 is `Library resource store: 21042 processed, 0 reused`; all other generation-log bytes match, and store and receipt compare equal. Matrix row 8: `pass`. Rows 3, 7, 6, 5 remain `not run`; the turn ended before their 60-minute start threshold.

### Scenario 3 one-model (2026-12-20)

Stage-only run in `J:/dqix-invalidation-2026-12-20-fixed/scenarios/03-one-model` with the `273cf23` build. Target: append marker to `TEXTURE_EXPORT\assets\a001449\files\kanoke.nsbmd` (row a008181). Result: PASS, `CleanBuildMatch=True`; denominator 1,997; 0 processed; 1,997 reused; 0 invalidated; 0 added; elapsed 653.0 s; clean comparator 745.6 s. The model input is not a declared candidates resource-store record, so the candidates store stays fully reused while model contexts regenerate. Stage receipt, store and all non-statistics support-log bytes match. Matrix row 3: `pass`.

### Scenario 7 metadata-decoder (2026-12-20)

Full-preparation run in `J:/dqix-invalidation-2026-12-20-fixed/scenarios/07-metadata-decoder` with the `273cf23` build. Incremental result: 0 processed; 45,364 reused; 0 invalidated; 0 added; elapsed 962.2 s; stages reran `metadata;library;checkpoint`; all other stages verified. Driver comparison result: **FAIL**, `CleanBuildMatch=False`; the only reported problem is `stage checkpoint receipt differs from clean build`. Matrix row 7 is recorded as `not run` with the measured values retained.

Cause: `checkpoint/viewer-checkpoint.json` is not reproducible across equivalent runs at `273cf23`. It embeds SHA-256 values of `stage-fonts.json`, `stage-symbols.json` and `stage-extraction.json` plus the fonts `Fingerprint`. The incremental side uses receipts from the copied baseline workspace (`PreparationVersion 0.8.0+uncommitted.4585a7b01457a395c838e5439f332baca9221631`, `Fingerprint cbd933b01a0b09a50d23a05f64b120f1cef32d3abf62088d50697b1cf8c01695`), while the fresh clean side writes receipts at `273cf23` with new timings and `Fingerprint d733ba3ebce4cff6389210ca6aa61a9fc80fb0e872945f3eb3ef9414cde8878a`. The viewer checkpoint therefore differs only in `ResourcePackages.Fingerprint`, `Packages[fonts].ReceiptSHA256`, `Packages[symbols].ReceiptSHA256` and `ExtractionReceiptSHA256` (incremental SHA-256 `160e15db...` vs clean `514588b7...`). All stage receipt projections (stage key, dependencies, upstream keys, files) match; support logs match after the exact statistics-line rule; store digests match.

This is a product reproducibility defect plus a baseline-version mismatch in the test fixture; no comparison was weakened and the row is not accepted. Evidence: `logs/real/07-metadata-decoder.json`, driver console, and `logs/real/07-metadata-decoder-compare.txt`. Rows 6 and 5 will likely hit the same checkpoint-receipt mismatch because they also rerun `checkpoint`.

### Scenario 6 model-decoder (2026-12-20)

Full-preparation run in `J:/dqix-invalidation-2026-12-20-fixed/scenarios/06-model-decoder` with the `273cf23` build. Incremental result: 1,997 processed; 43,367 reused; 1,997 invalidated; 0 added; elapsed 1,015.4 s; stages reran `candidates;context;metadata;library;checkpoint`; all other stages verified. Driver comparison result: **FAIL**, `CleanBuildMatch=False`; the only reported problem is `stage checkpoint receipt differs from clean build`. Matrix row 6 is recorded as `not run` with the measured values retained.

Cause is the same checkpoint reproducibility defect as scenario 7: `viewer-checkpoint.json` embeds fonts/symbols/extraction receipt SHA-256 values and the fonts receipt fingerprint that differ between copied baseline receipts and fresh `273cf23` clean receipts (plus run-specific receipt timings). Incremental checkpoint SHA-256 is `160e15db...`; scenario 6 clean is `e4b19baa...` (scenario 7 clean was `514588b7...`); only `ResourcePackages.Fingerprint` (`cbd933b0...` vs clean `4123fee1...`), fonts/symbols `ReceiptSHA256`, and `ExtractionReceiptSHA256` differ. Support logs match after the exact statistics-line rule (incremental library `0 processed, 21042 reused` vs clean `21042 processed, 0 reused`); all stage receipt projections match; store digests match.

Row 5 was not started: only about 30 minutes of turn time remained, below the 60-minute threshold. Evidence: `logs/real/06-model-decoder.json`, driver console, and `logs/real/06-model-decoder-compare.txt`.

## Checkpoint reproducibility fix and aligned baseline (2026-12-21)

Product fix commit `c573f549c7297424660b4b78f8e16c34886da8ce`:

- `DqixPreparationFiles.ReceiptPin` additionally masks the receipt `PreparationVersion` field, beside the existing timing fields, before hashing the receipt for a checkpoint pin. The code comment states that `PreparationVersion` stays in the stage receipt for diagnosis but is a creation label, not a stage output, so a timestamp or version change alone cannot change a checkpoint. `ReceiptPinMatches` still accepts the new version-masked pin, the previous timing-only pin, and whole-file receipt hashes from older checkpoints. Receipt schema and fields are unchanged; the receipt still shows `PreparationVersion`. No user-facing UI, export or prepared data format changed; only the internal checkpoint receipt binding and its receipt pins changed.
- Unit tests added in `Test-DqixResourcePackages.ps1` and `Test-DqixCheckpointStage.ps1`: two fresh checkpoint executions on the same inputs give identical `viewer-checkpoint.json` bytes; changing one stage output changes the pin and checkpoint bytes; changing a receipt timestamp or creation version alone keeps identical pins and bytes; timing-only and whole-file legacy pins still verify.
- Tests: `Test-DqixResourcePackages.ps1` PASS 30 checks; `Test-DqixCheckpointStage.ps1` PASS 27 synthetic assertions (the prepared-build parity block skipped because no prepared build exists under repo `DQIX_DATA`).
- Release build from `c573f54`: `C:/Users/johnn/Desktop/dqix-wt/incremental-invalidation/src/DqixDesktop/bin/Release/net10.0-windows/win-x64/DQIXAssetExplorer.exe`, SHA-256 `e5f167585dda8468a81bf7c089a140b63058db7b9df812bbc408d7d37f4fe251`; `DQIXAssetExplorer.dll` SHA-256 `9ec9e698bc7562fc2c50d4bdc5a280e61716efb7ea3d4c7ff606e95f61dfd6b7`.

Baseline alignment choice: **rebuilt the baseline from the fixed build**, not normalized. The old baseline `J:/dqix-invalidation-2026-12-20/baseline/ws` is preserved untouched as evidence. Normalizing only receipt version/timestamps would not align it: its old receipts also carry the older `uncommitted.4585a` `Fingerprint` (`cbd933b0...`) and `ApplicationFingerprint` (`2211a20a...`), which the checkpoint binding still binds through `ResourcePackages.Fingerprint`. A baseline prepared by the same `c573f54` build aligns source identity and receipts without rewriting evidence.

Aligned baseline:

- Workspace: `J:/dqix-invalidation-2026-12-20-fixed/baseline/ws/a5bbe96f69256d97/b-251d452f2153`; log `logs/real/baseline-prepare-c573f54.log`; 02:09:46 to 02:48:37 local, wall 2,331 s, exit 0; `preparation-run.json` `Complete: true`, `TotalMilliseconds` 2,306,634.
- All 13 stages executed. Store resources: textures 7,481; 2d 14,844; candidates 1,997; library 21,042 = **45,364**, all processed, 0 reused.
- Receipts: `PreparationVersion 0.8.0+c573f549c7297424660b4b78f8e16c34886da8ce.c573f549c7297424660b4b78f8e16c34886da8ce` (SDK appends the source revision to the csproj informational version), `Fingerprint 4f626ef8600ca7ab318a4314e6c28ec1776d93d94864d574a41c2fe44ad7495d`, `ApplicationFingerprint 94d5bf204365babf4f8719114506e578caab30c6435d81a5d5fa2983ec78ae8c`.
- `checkpoint/viewer-checkpoint.json` SHA-256 `0756fe52abc9f337f5ef7519fa2da8ad35fb611c4bebf9316808d9803c81a28f`.

Scenarios 5, 7 and 6 were not rerun in this turn. The baseline rebuild finished at 02:48; the remaining 120-minute turn time was not enough to finish a full scenario (baseline copy, incremental `-Prepare`, clean full `-Prepare`, and comparison took roughly 75-80 minutes in the earlier rows), so no scenario was started. Rows 5, 6 and 7 stay `not run` with their previous measured failure evidence until fresh reruns under `J:/dqix-invalidation-2026-12-20-fixed/scenarios` use the aligned baseline and the `c573f54` build.

## Scenario 5 texture-decoder attempt and checkpoint binding defect (2026-12-21 continued)

- Attempt in fresh folder `J:/dqix-invalidation-2026-12-20-fixed/scenarios/05-texture-decoder` with the `c573f54` build and aligned baseline `J:/dqix-invalidation-2026-12-20-fixed/baseline/ws`. The driver copied the baseline to `inc/ws`, made the private source copy with the validation comment appended to `DqixGraphics.cs`, and started incremental `-Prepare` at 03:01:58. Log: `logs/real/05-texture-decoder.log`; console: `logs/real/driver-05-console.log`; result JSON: `logs/real/05-texture-decoder.json`; matrix row 5 stays `not run` with no `CleanBuildMatch`.
- Stages `symbols`, `2d`, `maps`, `recovery`, `candidates`, `context`, `metadata` and `library` ran; `extraction`, `fonts` and `textures` were reused. Log counts before the failure: `2d` 14,844 processed / 0 reused; `candidates` 1,997 processed / 0 reused; `library` 0 processed / 21,042 reused. Then `checkpoint` failed with exit 2 and message `Resource stages have different application fingerprints.` The clean comparator never started.
- Root cause: the checkpoint resource-package binding still checks receipt `Fingerprint` equality and still writes that value into `ResourcePackages.Fingerprint`. Receipt `Fingerprint` is the global `DataFingerprint`, computed over every stage's Files/Bodies/Scripts/Tools in `PreparationIdentity.cs`. Editing `DqixGraphics.cs` changed `DataFingerprint` from `4f626ef8...` to `de970d55...`. The rerun `symbols` receipt carries the new `Fingerprint de970d55...` and `ApplicationFingerprint f4cce374...`; the reused `fonts` receipt keeps the baseline `Fingerprint 4f626ef8...` and `ApplicationFingerprint 94d5bf20...`. `DqixResourcePackages.ps1` line 14 and `CheckpointStage.cs` line 509 compare the two receipt `Fingerprint` values and reject the build; the error text says application fingerprints but the compared field is `Fingerprint` (data fingerprint).
- The same defect also breaks scenarios 7 and 6 at the clean comparison: with an edited decoder file, the clean build writes new `Fingerprint`/`ApplicationFingerprint` values in all receipts, so `ResourcePackages.Fingerprint` and the receipt pins change, while the incremental side reuses old baseline receipts for unchanged stages. This is the same class as the fixed creation-version binding, but the remaining global-fingerprint fields were not yet excluded. The fix likely needs a checkpoint-binding change (mask or replace `Fingerprint`/`ApplicationFingerprint` in receipt pins and bind the resource packages by their manifest digests and stage identities instead of requiring global `DataFingerprint` equality), which changes what the app writes in `viewer-checkpoint.json`; the work stopped here for approval instead of changing that output silently.
- True matrix after this turn: rows 1, 2, 3, 4, 8, 9 and 10 are `pass`; rows 5, 6 and 7 are `not run`. Rows 2 and 4 passed at `273cf23` after the orphan-object fix (commits `3a48e9c` and `95ba5d6`). The `c573f54` checkpoint pin change does not invalidate rows 2 and 4: `DqixPreparationFiles.cs` is declared only under the `checkpoint` stage, and rows 2 and 4 are stage-only runs of `2d` and `textures` that do not run the checkpoint or call receipt pins; their stage keys, receipts and store outputs are unchanged. No rerun is needed for rows 2 and 4.

## Checkpoint binding fix and new aligned baseline (2026-12-21 continued)

Product fix commit `3420903b429547c99415acacf2c20e6cf19faeeb` (approved checkpoint binding fix):

- `DqixPreparationFiles.ReceiptPin` additionally masks `Fingerprint` and `ApplicationFingerprint` before hashing a receipt. Both fields stay in each receipt for diagnosis; the code comment says they are labels about the build that made the receipt, not stage outputs. `ReceiptPinMatches` still accepts the current pin, the earlier `c573f54` version-masked pin, the timing-only pin, and whole-file receipt hashes of older checkpoints.
- `DqixResourcePackages.ps1` and `CheckpointStage.cs` no longer require global `DataFingerprint` equality between fonts, symbols and extraction. Each resource stage remains bound by its stage key/upstream extraction key, its receipt pin over its dependencies and output files, and its manifest digest; package directories and manifest entries are verified against the extraction receipt as before. Stage keys are now required on all three receipts.
- `ResourcePackages.Fingerprint` is derived from stable outputs: SHA-256 of canonical text `dqix-resource-packages-1`, ROM SHA-256, extraction receipt pin, and the fonts/symbols package lines `kind:directory:manifestSHA256:receiptSHA256`. Changing a stage output, receipt, manifest digest, package digest or stage identity changes the receipt pin or derived fingerprint and fails confirmation; a missing stage receipt or package manifest fails. Older checkpoints whose binding fingerprint is the shared global label are accepted only while both resource receipts still name that label, after all keys, pins, manifests, sources and outputs verify.
- Unit tests: `Test-DqixResourcePackages.ps1` PASS 38 checks (global-fingerprint-only changes keep pins/binding bytes; reused old fingerprints pass; one changed output/manifest/package digest/missing stage/refused binding fingerprint fail); `Test-DqixCheckpointStage.ps1` PASS 29 synthetic assertions (parity skipped without a repo prepared build): fresh executions give identical bytes, timestamp/version/global-fingerprint changes alone keep identical bytes, a changed stale output fails, one changed output changes bytes, missing stage fails.
- New Release build from `3420903`: `C:/Users/johnn/Desktop/dqix-wt/incremental-invalidation/src/DqixDesktop/bin/Release/net10.0-windows/win-x64/DQIXAssetExplorer.exe`, SHA-256 `fb1c75ab5656250fe99d981dc03016d67b744eea4fda52c73279dc6f927d8e51`; `DQIXAssetExplorer.dll` SHA-256 `2fda048a1e4289987c4d2bb89ae14748b6fbd52a425a11de8929e9f6bbbcc33f`.

New aligned baseline (fresh workspace; earlier `baseline/ws` preserved):

- Workspace: `J:/dqix-invalidation-2026-12-20-fixed/baseline-3420903/ws/a5bbe96f69256d97/b-251d452f2153`; log `logs/real/baseline-prepare-3420903.log`; 03:44:14 to 04:21:32 local, wall 2,238 s, exit 0; `preparation-run.json` `Complete: true`, `TotalMilliseconds` 2,236,889.
- All 13 stages executed. Store resources: textures 7,481; 2d 14,844; candidates 1,997; library 21,042 = **45,364**, all processed, 0 reused.
- Receipts: `PreparationVersion 0.8.0+3420903b...3420903b...`, `Fingerprint 4ea706b318720f5981d3b730dff5640d60145c3c6535ae3e328664a4728252bb`, `ApplicationFingerprint 9e01ab487b27ba9497b7b4b8ce8e356fecb1fbbd6974828b312a19da2397582a`; resource stage keys unchanged (`extraction 388ec813...`, `fonts 12c679ae...`, `symbols 725fa4c3...`, `checkpoint 59963b81...`).
- `checkpoint/viewer-checkpoint.json` SHA-256 `7e27461e70643aabc53246319b5f90ae39d283f93f862bb6aded211266c167d3`; `ResourcePackages.Fingerprint` `300fb3bffd40907fca5bc117fd8db6cdf839bb3b54824cc2d297680a1989541d`; fonts receipt pin `292DCCEA...`, symbols receipt pin `A0AD3666...`, extraction receipt pin `61B263C0...`. `Confirm-DqixResourcePackages` verified the new baseline binding.

Scenarios 5, 7 and 6 were not rerun in this turn. The baseline rebuild finished at 04:21, about 48 minutes into the turn, which left less than the 90-minute minimum allowed for starting a scenario because the baseline time counts toward it. Rows 5, 6 and 7 stay `not run`; next turn starts scenario 5 in a fresh folder with this exe and `J:/dqix-invalidation-2026-12-20-fixed/baseline-3420903/ws`, then 7 and 6. True matrix remains rows 1, 2, 3, 4, 8, 9 and 10 `pass`; 5, 6 and 7 `not run`. Rows 2 and 4 are not invalidated and need no rerun.

## Scenario 5 texture-decoder pass with the checkpoint binding fix (2026-12-21 continued)

Scenario 5 ran in a fresh folder with the `3420903` exe (`fb1c75ab...`) and `-BaselineWorkspace J:/dqix-invalidation-2026-12-20-fixed/baseline-3420903/ws`. The failed `c573f54` attempt folder was preserved by renaming it to `J:/dqix-invalidation-2026-12-20-fixed/scenarios/05-texture-decoder-c573f54-attempt1-fail`; its failure log remains in git history before this commit.

- Result: **pass**, `CleanBuildMatch=True`, notes `clean comparison equal`; no checkpoint binding failure.
- Stage reuse: `extraction;fonts;textures` reused. Stages reran: `symbols;2d;maps;recovery;candidates;context;metadata;library;checkpoint;inventory`.
- Resources: 16,841 processed, 28,523 reused, 16,841 invalidated, 0 added; all four stores equal to the clean comparator. Processed: 2d 14,844, candidates 1,997; textures and library reused.
- Incremental preparation `TotalMilliseconds` 1,594,838 (1,594.8 s); clean comparator preparation `TotalMilliseconds` 2,244,073 (2,244.1 s). The incremental run was **649.2 s (10.8 min) faster**, 28.9% less preparation time, 1.41x speedup over the clean comparator.
- Incremental and clean `checkpoint/viewer-checkpoint.json` SHA-256 both `262d489942fcb54ba35e746a726391c615703cb57ec856c3ba3ee0913399ce58`.
- Evidence: `logs/real/05-texture-decoder.log`, `05-texture-decoder.log.clean.log`, `05-texture-decoder.json`, `driver-05-console-3420903.log`; scenario folder `J:/dqix-invalidation-2026-12-20-fixed/scenarios/05-texture-decoder` kept.
- Row 5 is recorded `pass` in `resource-invalidation-matrix.csv`. True matrix is now rows 1, 2, 3, 4, 5, 8, 9 and 10 `pass`; rows 6 and 7 `not run`.

Scenarios 7 and 6 were not started this turn. Scenario 5 finished at 05:45, about 82 minutes into the turn, which left less than the 90-minute minimum needed to start another scenario. Next turns run scenario 7 in a fresh folder with the same exe and baseline, then scenario 6.

## Scenario 7 metadata-decoder pass with the checkpoint binding fix (2026-12-21 continued)

Scenario 7 ran in a fresh folder with the `3420903` exe (`fb1c75ab...`) and `-BaselineWorkspace J:/dqix-invalidation-2026-12-20-fixed/baseline-3420903/ws`. The earlier failed `273cf23` attempt folder was preserved by renaming it to `J:/dqix-invalidation-2026-12-20-fixed/scenarios/07-metadata-decoder-273cf23-attempt1-fail`; its failure logs remain in git history before this commit.

- Result: **pass**, `CleanBuildMatch=True`, notes `clean comparison equal`.
- Stages reran: `metadata;library;checkpoint`. Stages reused: `extraction;fonts;symbols;textures;2d;maps;recovery;candidates;context;inventory`.
- Resources: 0 processed, 45,364 reused, 0 invalidated, 0 added; 0 processed in library, 21,042 reused. All outputs equal to the clean comparator.
- Incremental preparation `TotalMilliseconds` 690,520 (690.5 s); clean comparator preparation `TotalMilliseconds` 2,328,744 (2,328.7 s). The incremental run was **1,638.2 s (27.3 min) faster**, 70.3% less preparation time, 3.37x speedup over the clean comparator.
- Incremental and clean `checkpoint/viewer-checkpoint.json` SHA-256 both `7e27461e70643aabc53246319b5f90ae39d283f93f862bb6aded211266c167d3`, equal to the baseline checkpoint.
- Evidence: `logs/real/07-metadata-decoder.log`, `07-metadata-decoder.log.clean.log`, `07-metadata-decoder.json`, `driver-07-console-3420903.log`; scenario folder `J:/dqix-invalidation-2026-12-20-fixed/scenarios/07-metadata-decoder` kept.
- Row 7 is recorded `pass` in `resource-invalidation-matrix.csv`. True matrix is now rows 1, 2, 3, 4, 5, 7, 8, 9 and 10 `pass`; row 6 `not run`.

Scenario 6 was not started this turn. Scenario 7 finished at 06:56, about 69 minutes into the turn, which left less than the 90-minute minimum needed to start another scenario. The next turn runs scenario 6 in a fresh folder with the same exe and baseline; the full 10-row matrix and merge-readiness note follow after row 6 is recorded.

## Scenario 6 model-decoder pass with the checkpoint binding fix (2026-12-21 continued)

Scenario 6 ran in a fresh folder with the `3420903` exe (`fb1c75ab...`) and `-BaselineWorkspace J:/dqix-invalidation-2026-12-20-fixed/baseline-3420903/ws`. The earlier failed `273cf23` attempt folder was preserved by renaming it to `J:/dqix-invalidation-2026-12-20-fixed/scenarios/06-model-decoder-273cf23-attempt1-fail`; its failure logs remain in git history before this commit.

- Result: **pass**, `CleanBuildMatch=True`, notes `clean comparison equal`.
- Stages reran: `candidates;context;metadata;library;checkpoint`. Stages reused: `extraction;fonts;symbols;textures;2d;maps;recovery;inventory`.
- Resources: 1,997 processed, 43,367 reused, 1,997 invalidated, 0 added. Candidates 1,997 processed; library 0 processed, 21,042 reused. All outputs equal to the clean comparator.
- Incremental preparation `TotalMilliseconds` 1,039,187 (1,039.2 s); clean comparator preparation `TotalMilliseconds` 2,410,848 (2,410.8 s). The incremental run was **1,371.7 s (22.9 min) faster**, 56.9% less preparation time, 2.32x speedup over the clean comparator.
- Incremental and clean `checkpoint/viewer-checkpoint.json` SHA-256 both `7e27461e70643aabc53246319b5f90ae39d283f93f862bb6aded211266c167d3`, equal to the baseline checkpoint.
- Evidence: `logs/real/06-model-decoder.log`, `06-model-decoder.log.clean.log`, `06-model-decoder.json`, `driver-06-console-3420903.log`; scenario folder `J:/dqix-invalidation-2026-12-20-fixed/scenarios/06-model-decoder` kept.
- Row 6 is recorded `pass` in `resource-invalidation-matrix.csv`. All 10 rows are now `pass` with `CleanBuildMatch=True` and `not run` is absent.

## Full 10-row invalidation matrix

Times are preparation run totals in seconds. For rows 5, 6 and 7 both columns are `preparation-run.json` `TotalMilliseconds`; their recorded driver invocation `ElapsedSeconds` in the CSV are 1595.5, 1040 and 691.3 s. Clean comparator types differ by scenario definition: rows 1 and 10 compare with the full clean baseline; rows 2, 3, 4, 8 and 9 compare with a fresh seeded stage-only clean build; rows 5, 6 and 7 compare with a fresh full `-Prepare` clean build using the same edited source.

| # | Scenario | Exe | Incremental s | Clean s | Difference s | CleanBuildMatch | Result |
|---|---|---|---:|---:|---:|---|---|
| 1 | `no-change` | `6033c83` | 447.3 | 2,805.1 | 2,357.8 | True | pass |
| 2 | `one-texture` | `273cf23` | 1,001.1 | 1,076.4 | 75.3 | True | pass |
| 3 | `one-model` | `273cf23` | 653.0 | 745.6 | 92.6 | True | pass |
| 4 | `one-archive-member` | `273cf23` | 893.0 | 1,372.2 | 479.2 | True | pass |
| 5 | `texture-decoder` | `3420903` | 1,594.8 | 2,244.1 | 649.2 | True | pass |
| 6 | `model-decoder` | `3420903` | 1,039.2 | 2,410.8 | 1,371.7 | True | pass |
| 7 | `metadata-decoder` | `3420903` | 690.5 | 2,328.7 | 1,638.2 | True | pass |
| 8 | `shared-dependency` | `273cf23` | 530.8 | 700.2 | 169.4 | True | pass |
| 9 | `new-resource` | `6033c83` | 932.9 | 1,420.7 | 487.8 | True | pass |
| 10 | `viewer-only` | `6033c83` | 516.4 | 2,805.1 | 2,288.7 | True | pass |

Evidence and exe records:

- Rows 5, 6 and 7 ran on the `3420903` Release exe, SHA-256 `fb1c75ab5656250fe99d981dc03016d67b744eea4fda52c73279dc6f927d8e51`, with baseline `J:/dqix-invalidation-2026-12-20-fixed/baseline-3420903/ws`. Evidence is kept at `logs/real/05-texture-decoder.*`, `06-model-decoder.*`, `07-metadata-decoder.*` and their `driver-*-console-3420903.log` files; the `3420903` baseline evidence is `baseline-prepare-3420903.log` and the checkpoint binding fix section above.
- Rows 2, 3, 4 and 8 ran on the `273cf23` test-build exe, SHA-256 `2c09b231aef3923125a0a4df98315cfe8fec6a36391845110127eeb894afc2c1`; their evidence logs are `logs/real/02-one-texture.*`, `03-one-model.*`, `04-one-archive-member.*` and `08-shared-dependency.*`.
- Rows 1, 9 and 10 ran on the master worktree Release build at `6033c83`; the row 1 and 10 clean comparator is the existing full clean baseline `logs/real/baseline-prepare.log` (`TotalMilliseconds` 2,805,147; baseline receipts created at `uncommitted.4585a`), and row 9 compares with its fresh seeded textures stage (`09-new-resource.log.clean.log`, 1,420.7 s). Their evidence logs are `logs/real/01-no-change.*`, `09-new-resource.*` and `10-viewer-only.*` plus `compare-01-10.log`.
- Rows 2 and 4 were not invalidated by the later checkpoint changes: those changes touch code declared only for the `checkpoint` stage, while rows 2 and 4 are stage-only `2d` and `textures` runs that do not run the checkpoint. Rows 3 and 8 are likewise stage-only runs and their recorded exe remains `273cf23`.

## Merge readiness of `work/incremental-invalidation`

- Target: local `release/v1.0-integration` head `6033c832292861d44fe50fbaaf189dcdbc7dd2b4`. Merge base is `6033c832292861d44fe50fbaaf189dcdbc7dd2b4`; the release branch has no commits outside this branch, so the target has not diverged.
- Commits in the branch not in release: **26** including this documentation commit. The branch contains the harness and matrix (`76736bf`), orphan-object fix (`273cf23`), checkpoint receipt-pin fixes (`c573f54`) and output-derived resource-package binding fix (`3420903`), plus the evidence, tests and documentation commits through this commit.
- Files touched versus `6033c83`: **89** files. Production code and harness: `DqixPreparationCache.cs`, `DqixPreparationFiles.cs`, `DqixResourcePackages.ps1`, `src/DqixDesktop/Preparation/CheckpointStage.cs`, `tests/workbench/Invoke-DqixIncrementalInvalidation.ps1`; tests/registry: `Test-DqixCheckpointStage.ps1`, `Test-DqixPreparationIncremental.ps1`, `Test-DqixResourceIncremental.ps1`, `Test-DqixResourcePackages.ps1`, `tests/registry.json`; docs: `invalidation-verification.md`, `resource-invalidation-matrix.csv`, `repro-orphan.ps1`, `preparation-cache.md`, `incremental-resource-processing-2026-12-18.md`; evidence logs under `docs/workbench/incremental-invalidation-2026-12-19/logs/` (74 files including fixtures and real-ROM logs). Exact list: `git diff --name-only release/v1.0-integration...HEAD`.
- Conflict risk: **none detected**. `git merge-tree --write-tree --messages release/v1.0-integration HEAD` exits 0 with no conflict messages, and the target is an ancestor of the branch head. No merge was done in this work.
- Recommended exact merge command (after both remotes have the final branch commit):

```powershell
git switch release/v1.0-integration && git merge --ff-only work/incremental-invalidation
```

- After the merge, run `git push gitlab-dqix release/v1.0-integration` (and `git push origin release/v1.0-integration` if that remote holds the release branch). No merge or push to the release branch was done here.

## Merge and ROM-free gate result (2026-12-21)

### Merge

- `work/incremental-invalidation` (`092541206808b2bae489f68944558ce581dc1503`) was merged into `release/v1.0-integration` with `git merge --ff-only` from base `6033c832292861d44fe50fbaaf189dcdbc7dd2b4`. The release branch had no commits outside the branch, so this is a fast-forward with **no merge commit and no squash**. The merge added 26 commits and changed 89 files.
- Both remotes were pushed before the gate: `gitlab-dqix` and `origin` `release/v1.0-integration` both moved from `6033c83` to `0925412`. GitLab is the main remote; GitHub is the mirror.
- The merge-tree check (`git merge-tree --write-tree release/v1.0-integration work/incremental-invalidation`) exited 0 with no conflicts.

### Registry and gate

- The new harness driver `tests/workbench/Invoke-DqixIncrementalInvalidation.ps1` is already registered once in `tests/registry.json` under `Drivers` with classification `fresh-rom`; it is not a gate suite and no new `Test-Dqix*.ps1` script was added. Gate count stays **145**; `Test-DqixPublicReadiness.ps1` and `ci/Run-DqixPipeline.ps1` already pin 145.
- Gate run on merged head `092541206808b2bae489f68944558ce581dc1503` (tree `72af76ff01ea0fe4beaba6cd06594b970aa95fb4`), in the `incremental-invalidation` worktree whose tree is identical to the release head, using its existing Release build (`3420903` code tree, exe SHA-256 `fb1c75ab5656250fe99d981dc03016d67b744eea4fda52c73279dc6f927d8e51`). No exe was built in this job.
- Command: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1`.
- Result: **PASS**, exit 0: `PASS: all 145 ROM-free readiness suites with 14 skip report(s). Local-ROM clean-room validation remains a separate mandatory binary release gate.`
  - Suites: **145 total: 136 ran, 9 skipped, 0 failed**.
  - Duration: **304,711 ms** (304.7 s; wall 15:23:57Z to 15:29:02Z on 2026-12-21).
  - Skips: the same 9 suites that need ROM-built or private fixtures absent from this checkout (`Test-DqixPreviewBackground.ps1`, `Test-DqixOptionalFonts.ps1`, `Test-DqixFontSealedExport.ps1`, `Test-DqixGpcVerifier.ps1`, `Test-DqixOverlayEvidence.ps1`, `Test-DqixPlayerPreviewRealSample.ps1`, `Test-DqixPlayerPreviewWorkspaceInventory.ps1`, `Test-DqixTextureCoverage.ps1`, `Test-DqixTextureEvidence.ps1`). Skips are not passes.
  - Registry suite: `PASS: 3175 test registry checks (278 scripts, 14 drivers, 145 gate suites, 5 unverified).`
  - Log: `C:\Users\johnn\Desktop\v1-acceptance\gate-incremental-0925412-2026-12-21\gate-romfree.log`.
- Changed gate suites ran and passed: `Test-DqixPreparationIncremental.ps1` (15,209 ms), `Test-DqixResourceIncremental.ps1` (10,355 ms), `Test-DqixResourcePackages.ps1` (8,245 ms) and `Test-DqixTestRegistry.ps1` (3,681 ms), plus `Test-DqixReproducibility.ps1` (3,685 ms).
- `Test-DqixCheckpointStage.ps1` is classified `real-checkpoint` (`Gate: false`), so the 145-suite ROM-free gate does not run it. It was run separately on the same merged head and existing build: exit 0, **29 assertions passed**, parity block skipped because that worktree has no prepared build under `DQIX_DATA` (log `C:\Users\johnn\Desktop\v1-acceptance\gate-incremental-0925412-2026-12-21\checkpoint-stage.log`).

### Comparison and check review

- The checkpoint pin masks only timing fields, `PreparationVersion`, `Fingerprint` and `ApplicationFingerprint`. Stage identity (`StageKey`), upstream keys, declared dependency hashes and output file paths/sizes/SHA-256 values stay covered. Legacy pin forms stay readable without accepting a changed stage key or changed output.
- `Confirm-DqixResourcePackages` still checks both resource stage keys against the extraction stage key, every output file hash through `Verify`, every manifest and source hash, and the canonical output-derived binding fingerprint. The old fingerprint-label fallback requires both resource receipts to name that same label. Tests in `Test-DqixResourcePackages.ps1` and `Test-DqixCheckpointStage.ps1` cover changed output with a stale receipt (refused), changed extraction stage key (refused), missing resource stage receipt (refused), and timestamp/version/global-label-only changes (accepted with identical checkpoint bytes).
- `PruneUnreferencedObjects` runs only after the manifest atomic commit succeeds and while the store lock is held. It scans only `<store>\objects`, touches only files whose names are exactly 64 lowercase hex characters, and deletes only files not referenced by any artifact SHA-256 in the new manifest. Tests in `Test-DqixResourceIncremental.ps1` cover a shared object kept while another record still references it, cleanup after a successful commit, and no deletion when a run does not commit or is interrupted.
- The support-log comparison helper in the harness removes only a whole line that matches the anchored resource-store statistics shape and keeps every other byte. Fixture checks cover all four stage statistics lines, reject trailing text and non-statistics lines, and require any non-statistics line change to compare different.
- Exe provenance in the matrix evidence: rows 5, 6 and 7 ran with `3420903` against `J:/dqix-invalidation-2026-12-20-fixed/baseline-3420903/ws`; rows 2, 3, 4 and 8 ran with `273cf23`; rows 1, 9 and 10 ran with `6033c83`. All 10 rows are `pass` with `CleanBuildMatch=True` as recorded above.

### CI

- GitLab CI pipeline status could not be checked from this machine: the GitLab project is private and no API token or `glab` client is available here. The push to `gitlab-dqix` succeeded; the local 145-suite gate result above is the gate result recorded for this merge.
