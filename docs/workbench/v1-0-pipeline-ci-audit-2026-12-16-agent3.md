# V1.0 consolidation - Agent 3 pipeline, gate and CI/CD audit (2026-12-16)

Status: audit corrected and extended on branch `v1/18-ci-reliability-and-speedup`
from canonical `gitlab-dqix/release/v1.0-integration` at
`24f2be72621ce216193cf418fb0ffd3b264826c4` (12:37 MST refetch; unchanged).
The first version of this audit was written on `v1/17-a3-a4-consolidation`
(`a26bf6a`) with an inferred pipeline map; Jay verified the map through his
connected GitLab account on 2026-12-16. The mapping below is now verified.
No product behavior, tag, receipt or accepted workspace was changed.
`accept:release` was not run; `v1.0.0` was not moved; no exe was built or
packaged; Jay's desktop, accepted workspace and ROM were not touched.

## 1. Work completed

### 1.1 Pipeline mapping and latest canonical state

Canonical head at the 12:21 MST refetch is still
`24f2be72621ce216193cf418fb0ffd3b264826c4` (`Refresh All Files page registry
count after v1/15 merge`, committed 11:54:39 MST). These branches are not
merged into it: `v1/14-viewer-gap-closeout` (`7227bf9`),
`v1/15-battle-action-viewer` (`55b4a59`), `v1/16-event-script-viewer`
(`7f1181c`), `v1/16-qa-realdata-viewer-proof` (`662b05c`).

GitLab pipeline IIDs and job results were verified through Jay's connected
GitLab account on 2026-12-16. The earlier candidate map on `v1/17` was wrong
because it was inferred from pipeline refs observed after the labels had
shifted; this table replaces it:

| Jay's label / IID | GitLab pipeline ID | Commit and ref | Result and jobs |
| --- | --- | --- | --- |
| #147 / IID 147 | `3209113220` | `3685d08` `release/v1.0-integration` | FAILED. Gate job `19049503017` failed with `script_failure` after 63.4 s on the keyboard-editing regression. `docs`, `validate`, `build` and `smoke` succeeded. |
| #150 / IID 150 | `3209220247` | `1f3f823` | Canceled, not green. Gate job `19050349061` ran 443.75 s and finished; the pipeline was canceled at 18:27:32 UTC when newer commits were pushed, and the two package jobs were canceled. |
| Newest integration / IID 158 | `3209369039` | `24f2be72621ce216193cf418fb0ffd3b264826c4` `release/v1.0-integration` | SUCCESS. Created 18:54:45 UTC, last update 19:08:54 UTC (about 14 min 10 s total including queue wait). Jobs: `smoke:runner` 12.6 s (queued 468.4 s), `validate:repository` 23.7 s (queued 482.7 s), `build:desktop` 28.9 s, `test:rom-free-gate` 308.7 s (queued 30.5 s); `package:portable` and `build:linux-portable` manual. |

Queue note: the long wait was caused by stuck canceled job `19051350545` on
pipeline `3209346538` (IID 155, canceled), which was cleared at about 19:01
UTC. Other recent pipeline IIDs as recorded: 144, 145 and 147 failed; 142
failed on helper drift; 153, 154, 155, 158, 159, 160, 161, 162, 163 and 164
were success/canceled as recorded. The prior local API limit is historical:
the private project API returned 404 and no token or `glab` existed on this
PC; the verified numbers above came from Jay's GitLab account.

### 1.2 Keyboard-editing regression in the newest integration pipeline

Verified in GitLab: newest integration pipeline IID 158 (`3209369039`) on
`24f2be7` is SUCCESS with 139 suites and `Test-DqixKeyboardEditing` passed.
The earlier failing state is verified too: IID 147 (`3209113220`) failed on
`3685d08` when gate job `19049503017` stopped after 63.4 s on the keyboard
regression, and IID 150 (`3209220247`) ran the gate for 443.75 s but was
canceled at 18:27:32 UTC before it could be green.

Independently of local runs, the GitLab Windows runner workspace
`C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer` was checked out
at `24f2be7` while pipeline `3209369039` ran its full test job. Its gate log:

`C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-10f44e81748c4f8e811254919b480e01.log`

was written from `2026-12-16T12:03:59.6134672-07:00` to
`2026-12-16T12:08:44.6101248-07:00` and ended:

- `PASS: all 139 ROM-free readiness suites with 14 skip report(s).`
- `GATE-END|2026-12-16T12:08:44.6101248-07:00|285157|JAY`, exit 0.
- `Test-DqixKeyboardEditing.ps1` line:
  `GATE-SUITE|Test-DqixKeyboardEditing.ps1|ran|12446|0|0` (ranked ran,
  12,446 ms, 0 skip reports, exit 0).
- `Test-DqixResearchGuidance.ps1`: `ran`, 7,285 ms, 0 skip reports, exit 0.
- 624 `PASS` check lines plus 1 summary line (625 total), 14 skip reports from
  13 suites, 10 suites with status `skipped` and 3 suites that ran with an
  internal skip report.
- The 10 skipped suite names are identical to the serial baseline:
  `Test-DqixPreviewBackground`, `Test-DqixOptionalFonts`,
  `Test-DqixFontSealedExport`, `Test-DqixPreparationRecovery`,
  `Test-DqixGpcVerifier`, `Test-DqixOverlayEvidence`,
  `Test-DqixPlayerPreviewRealSample`,
  `Test-DqixPlayerPreviewWorkspaceInventory`, `Test-DqixTextureCoverage`,
  `Test-DqixTextureEvidence`.

This is the GitLab runner job, not a local rerun. The pipeline status and
job durations are verified through Jay's GitLab account; the uploaded JUnit
web counts were not read, and the runner gate log remains the direct evidence
for per-suite details.

### 1.3 Parallel gate review

`Test-DqixPublicReadiness.ps1` at `24f2be7`:

- Default worker count is `max(1, min(4, floor(logical CPUs / 2)))`; this runner
  reports 12 logical CPUs and `GATE-METRIC|workers|4`.
- `Test-DqixKeyboardEditing.ps1` and `Test-DqixResearchGuidance.ps1` are
  exclusive. The launch loop refuses to start any suite while an exclusive
  suite is active, and refuses to start an exclusive suite while any suite is
  active. In this run they ran first, alone, for 12,446 ms + 7,285 ms =
  19,731 ms.
- Suite order is slowest-first after the two exclusive suites. All 139 suites
  are listed once. The observed packing is near ideal: the other 137 suites
  sum to 1,050,698 ms; at 4 workers that is an ideal 262,674 ms, plus 19,731 ms
  exclusive = 282,406 ms. Actual gate wall was 285,157 ms, only 2,751 ms
  (0.96%) above the ideal; the longest suite was 48,110 ms, so no long tail.
- Shared compile cache: the gate creates a fresh
  `%TEMP%\dqix-gate-compile-<guid>`, sets `DQIX_COMPILE_CACHE` for every child,
  and restores/removes it in `finally`. `CompileAll2.ps1` fingerprints each
  helper's full path, bytes and referenced assembly list with SHA-256, takes a
  named mutex for the key's first 24 hex characters, compiles to a unique
  `.<PID>.<guid>.tmp.dll`, and moves it atomically to
  `dqix-helpers-<key>.dll`. Later suites load that DLL with `Add-Type -Path`.
  No duplicate compile or write collision was seen in the latest run.
- Race/determinism points checked: exclusive-suite mutual exclusion is sound;
  none of the parallel suites share a mutable output folder by name; the
  compile cache is per gate run; results are ordered by suite index, not
  completion order; failure stops new launches and still waits for active jobs.
  No retry keys exist in `.gitlab-ci.yml`.
- Edge defects found in this audit and fixed on `v1/18` (see section 9):
  `Mutex.WaitOne(180000)` returned false after 180 seconds but compilation
  still continued and wrote the shared DLL without owning the lock; timeout
  handling called `Process.Kill()` on the direct PowerShell child only, not a
  descendant process tree; the final cache cleanup used `Remove-Item ...
  -ErrorAction SilentlyContinue`, which hid cleanup errors and could leave a
  stale temp cache folder; forced child kill waited at most 5 seconds per
  active process.

### 1.4 Recent Windows runner failures and retries

Existing gate logs in `%TEMP%` show these recent non-passing runs before the
latest fix chain:

| Local time | Result | Cause |
| --- | --- | --- |
| 10:29:17 | Failed after 2 suites | `Test-DqixHelperDrift.ps1` failed because `DqixTextureViewer.cs` drift was 4,367 differing lines in 206 hunks versus reviewed 4,298 in 196; fixed by refreshing the drift baseline at `beac37f` |
| 10:42:05, 10:47:09, 10:55:25 | Failed in first suite | `Test-DqixKeyboardEditing.ps1` exit 1, `Owned UI readiness timed out.`; deterministic test-harness mismatch after All Files became the default section hid the shared Search control; fixed by `1f3f823` (navigate to Textures in the tests) and exclusive suite scheduling |
| 11:51:16 | No `GATE-END`; stopped at 38 suites | Runner job/work was interrupted or replaced; not a gate PASS/FAIL result |
| 11:20, 11:31, 11:42, 12:03 | PASS all 139 suites | Four consecutive complete gate passes after the fix chain; 12:03 is the integration pipeline above |
| GitLab IID 147 (`3209113220`, 3685d08) | FAILED gate job after 63.4 s | Verified through Jay's GitLab account; keyboard-editing regression, `script_failure`; docs/validate/build/smoke succeeded |
| GitLab IID 150 (`3209220247`, 1f3f823) | Canceled pipeline | Gate job `19050349061` ran 443.75 s and finished; newer pushes canceled the pipeline at 18:27:32 UTC and canceled the two package jobs |
| GitLab IID 158 (`3209369039`, 24f2be7) | SUCCESS | Newest integration pipeline; `test:rom-free-gate` 308.7 s (30.5 s queued), all 139 suites passed, 14 skip reports |

Failure/retry measurement: `.gitlab-ci.yml` has no `retry:` keys, so CI retries
are 0; repeated runs were manual/local reruns or new pipeline attempts during
active merges. The latest integration gate has 0 failed suites and 0 failed
tests. Skips are not passes (14 skip reports from 13 suites).

### 1.5 Artifacts and package job inputs

- `test:rom-free-gate` runs `ci/Run-DqixPipeline.ps1 -Stage test`, writes
  `dist/gate-junit.xml` from the gate's own results and verifies it exists, then
  writes `dist/gate-summary.txt` (suite count, commit, temp log path, skip
  lines). Artifacts use `when: always`, `expire_in: 3 days`; upload paths are
  `$CI_PROJECT_DIR/dist/gate-summary.txt` and JUnit report
  `dist/gate-junit.xml`.
- `test:rom-free-gate` needs `validate:repository` only; `build:desktop` can run
  beside it. It no longer waits for `build:desktop`, which is why
  `Test-DqixPreparationRecovery.ps1` reports its known skip in clean CI (no
  Release DLL).
- `package:portable` needs both `test:rom-free-gate` and `build:desktop`, has
  `timeout: 60m`, `resource_group: dqix-package`, runs
  `ci/Clear-DqixJobOutput.ps1` then `ci/Get-DqixToolchain.ps1`, then
  `Run-DqixPipeline.ps1 -Stage package` and `ci/Save-DqixArtifact.ps1`.
  Package stage verifies the exe and receipt in the same job (verify is not a
  separate job). Only `dist/artifact.json` is uploaded; the ~300 MB exe stays at
  `C:\ci\artifacts\DQIXAssetExplorer-<commit12>.exe` and is re-hashed by
  `Save-DqixArtifact.ps1`.
- Jay's packaging rule is present: `package:portable` is automatic on tags
  (`when: on_success`), optional manual with `allow_failure: true` on
  `release/v1.0-integration` and the default branch, and is not automatic on
  ordinary branch pushes. `accept:release` remains tag-only manual with
  `allow_failure: false`. The latest integration branch run did not execute
  packaging (no package job run observed).
- Required package inputs: `apicula-latest-windows/apicula.exe` is tracked and
  hash-pinned (`b546d359...97d8`); `tools/ffmpeg/ffmpeg.exe` is not tracked,
  and `package:portable` sets `DQIX_FFMPEG_URL` to the pinned dated release.
  `ci/Get-DqixToolchain.ps1` checks `C:\ci\toolcache` first (pinned FFmpeg
  archive and exe are present from 2026-12-14), then the workspace, then
  downloads with two retries and archive/exe SHA-256 checks. The `validate`
  job also calls `Get-DqixToolchain.ps1` but does not declare
  `DQIX_FFMPEG_URL` itself; it succeeded from the toolcache. On a fresh runner
  without that cache and without a project-level URL variable, validate would
  fail on missing FFmpeg. This is an integration risk, not a current failure.
- Artifact edge: on gate failure, `Run-DqixPipeline.ps1` does not write
  `gate-summary.txt`; the gate's JUnit is written if the gate reaches its error
  handler. `when: always` will still upload whatever exists, but failure
  summaries are not guaranteed.

### 1.6 Five slowest suites and repeated expensive operations

Latest integration gate, per-suite wall:

| Rank | Suite | Wall (ms) | Notes |
| ---: | --- | ---: | --- |
| 1 | `Test-DqixSymbols.ps1` | 48,110 | 206 checks; includes product symbol library build and native read/export work |
| 2 | `Test-DqixRomCheckpoint.ps1` | 34,464 | 53 checks; repeated map-index import/hash checks |
| 3 | `Test-DqixViewerCheckpoint.ps1` | 34,410 | 60 assertions; repeated map-index import/hash checks |
| 4 | `Test-DqixNavigationDpi.ps1` | 33,811 | UI/DPI and navigation checks |
| 5 | `Test-DqixExportThroughput.ps1` | 32,747 | 11 assertions; writes/verifies 256 fixture exports |

Next: `Test-DqixModelAutoLoad.ps1` 26,899; `Test-DqixAllFilesPage.ps1`
21,404; `Test-DqixMapAreaAutoSelect.ps1` 21,287; `Test-DqixAllFilesBrowser.ps1`
21,234; `Test-DqixPreviewBackground.ps1` 20,634. The v1/12 refactors are
visible: `Test-DqixPreparationCleanup.ps1` is 12,145 ms in the latest log
versus 63,605 ms in the serial baseline; `Test-DqixBundleReadiness.ps1` is
8,702 ms versus 44,750 ms.

Repeated expensive operations and recommendations (no blind optimization;
product behavior must not change for speed):

| Operation | Evidence | Recommendation | Expected gain | Risk / guard |
| --- | --- | --- | --- | --- |
| Symbols library build and native read/export in `Test-DqixSymbols.ps1` | 48,110 ms; v1/13 measured main build about 20.9 s, `ReadNative` 106 calls about 10 s, export 53 calls about 7.9 s | Reuse an immutable built library fixture keyed by source/fixture hash, or cache the product build output for tests only; keep at least one uncached build check | 15-30 s suite wall; roughly 5-10 s gate wall at 4 workers | Stale cache can hide drift; key must include helper bytes and fixture inputs; keep a negative/rebuild test |
| Repeated map-index validation in `Test-DqixRomCheckpoint.ps1` and `Test-DqixViewerCheckpoint.ps1` | 34,464 + 34,410 ms; prior review found about 30-40 calls each re-import/hash the 268-row OBG index | Add an in-process validated-manifest cache keyed by full file bytes/length and identity, with mutation checks preserved | 20-40 s combined suite wall; roughly 5-10 s gate wall | A stale validation could miss changed map files; keep changed-file negative cases and hash checks |
| `Test-DqixExportThroughput.ps1` export work | 32,747 ms; fixture export writes are about 25 s of standalone work; v1/13 already reused second-run hashes | Profile remaining export path; avoid reducing row coverage just for speed | 5-15 s suite wall if write path or fixture size can be safely reduced | Weakened throughput or hash coverage; do not change exporter behavior for speed |
| `Test-DqixNavigationDpi.ps1` UI/timing harness | 33,811 ms; owned UI and DPI waits | Profile startup/focus/timer waits separately from assertions before changing anything | Unknown; measure first | Focus-sensitive UI test can become flaky under parallel load; keep exclusive if it owns focus |
| Worker cap | Gate wall is 285,157 ms with 4 workers and 8 of 12 logical CPUs left free; packing overhead is only 2,751 ms | Measure one quiet-run gate at 5 or 6 workers, keeping exclusive suites serialized | Potentially 10-20% gate wall if suite times do not inflate | Shared-machine contention can make suites slower/flaky; measure per-suite ratios and failure rate before adopting |
| Duplicate validation work in package | `Publish-DqixSingleFile.ps1` runs `dotnet build` then `dotnet publish`; `build:desktop` already built earlier; prior package job took 91.453 s and build job 27.494 s | Evaluate `--no-build` or a single publish that still produces/embeds the preparation manifest and passes `SourceCommit` | About 20-25 s on tag/manual package jobs only | Manifest embedding and commit identity must remain exact; verify package stage and receipt |
| Registry check runs twice | `Test-DqixTestRegistry.ps1` runs in `validate:repository` and as the last gate suite (3,986 ms in latest gate) | Keep registry validation in validate; optionally avoid duplicate full work in gate if registry pin remains proven | Low single-digit seconds per pipeline | Do not weaken registry gate coverage |
| Toolchain cache/runner dependency | `Get-DqixToolchain.ps1` checks `C:\ci\toolcache`; package job sets URL, validate job relies on cache/project variable | Ensure project-level `DQIX_FFMPEG_URL` is set or pre-seed toolcache on every runner; record `TOOLCHAIN: cache hit` / `already present` in job logs | Removes an ~8-minute download failure mode on a new runner | Needs owner/GitLab project access; do not invent a different URL |

## 2. Files changed

Branch `v1/18-ci-reliability-and-speedup` from `24f2be7`:

- `ci/Run-DqixPipeline.ps1`: failed gate always writes `dist/gate-summary.txt`
  and a valid failing JUnit; preserves a gate-written failing JUnit and replaces
  a missing or empty JUnit with a fallback failure report.
- `Test-DqixPublicReadiness.ps1`: kills the whole child process tree on suite
  timeout and cancellation cleanup; retries compile-cache deletion and prints a
  named warning if a permanent lock remains; records the timed-out suite as a
  failure in JUnit; timeout accepts fractional minutes for focused tests.
- `CompileAll2.ps1`, `Initialize-DqixSymbolsHelpers.ps1`,
  `Initialize-DqixViewerStartup.ps1`, `Test-DqixModelAutoLoad.ps1`: bounded
  mutex wait (default 180 s, optional internal `DQIX_COMPILE_CACHE_WAIT_MS` for
  focused tests) falls back to in-memory compile instead of writing a cache DLL
  without the lock; handles a destination race; retries temporary cleanup.
- `Test-DqixSymbols.ps1`: immutable built-package fixture cache keyed by the
  fixture input hashes and the script/helper source hashes; negative check
  proves a changed palette changes the cache key; 206 checks preserved.
- `tests/workbench/Invoke-DqixCiReliabilityChecks.ps1`: new focused harness,
  19 checks, not named `Test-Dqix*.ps1` and not a gate suite.
- `docs/workbench/v1-0-pipeline-ci-audit-2026-12-16-agent3.md`: this corrected
  audit and v1/18 record.
- `docs/workbench/v1-0-windows-standalone-acceptance-plan-2026-12-16-agent4.md`:
  unchanged 38-check plan copied from `v1/17-a3-a4-consolidation` so this
  branch carries it.

No product C# behavior, tag, receipt or accepted workspace was changed.
`tests/registry.json` is unchanged because no new `Test-Dqix*.ps1` was added.
No build, package, clean-room or `accept:release` was run.

## 3. Functionality improved

No product behavior was changed (feature freeze). CI reliability improved:
- Failed gate jobs now produce `gate-summary.txt` and JUnit with failure detail.
- Suite timeout kills the whole process tree, so no descendant can hold the
  GitLab job open; JUnit records the timeout as one failure.
- Compile-cache lock timeouts never write an unlocked shared DLL; each site
  falls back to in-process compilation. Cache deletion retries transient locks
  and names a permanent leftover.
- `Test-DqixSymbols.ps1` reuses an immutable verified build fixture on repeat
  runs on the same runner/temp; changed fixture inputs or helper sources change
  the key and force a rebuild. All 206 checks still run.
- The 38-check standalone Windows acceptance plan is present on the branch and
  ready for the settled-head build.

## 4. Tests executed

Original v1/17 audit evidence: `git ls-remote` pipeline refs, runner gate log,
and baseline JUnit XMLs (139 suites, 0 failures, 14 skip reports from 13
suites, 10 identical skipped suites); Jay's GitLab verification supplied the
pipeline IIDs, job durations and queue waits in sections 1 and 5.

v1/18 checks (all 2026-12-16 MST):
- Parser check on the seven edited `.ps1` files: `PARSE_OK` for each.
- Full gate before (canonical `24f2be7`, before changes):
  `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File ./scripts/Test-DqixPublicReadiness.ps1 -JunitPath <temp>\dqix-v18-before.xml`
  exit 0, 460,809 ms, 139 suites, 0 failures, 14 skip reports/13 suites,
  625 `^PASS` lines (624 check lines + summary), Symbols suite 83,409 ms.
  Artifacts: `%TEMP%\dqix-v18-before.log`, `dqix-v18-before.xml`.
- Full gate after (branch code, warm Symbols fixture cache): same command with
  `dqix-v18-after.xml`, exit 0, 821,321 ms, 139 suites, 0 failures, 14 skip
  reports, 625 `^PASS` lines, all 139 suite status/exit/skip tuples identical to
  before, 206 checks in `Test-DqixSymbols.ps1`. Host CPU load was 100% during
  this run, so wall time is not a valid speed comparison (median per-suite
  ratio 1.742). Artifacts: `%TEMP%\dqix-v18-after.log`, `dqix-v18-after.xml`.
- Focused reliability harness:
  `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\workbench\Invoke-DqixCiReliabilityChecks.ps1`
  exit 0, 77,572 ms, 19 PASS checks, synthetic fixtures removed; log
  `%TEMP%\dqix-v18-ci-reliability-checks.log`.
- Before/after reproductions: old `Run-DqixPipeline.ps1` on a failed fake gate
  left `gate-summary.txt=no`, `gate-junit.xml=no`; new writes both (summary
  `gate FAIL: exit 7`, JUnit `tests=1 failures=1`). Old gate timeout left the
  grandchild alive (`OLD_CHILD_ALIVE=YES`) and wrote JUnit `tests=0 failures=0`;
  new kills the child (`CHILD_ALIVE=NO`) and writes `tests=1 failures=1`. Old
  `CompileAll2.ps1` with a held cache mutex and 50 ms wait wrote one cache DLL
  (`BEFORE_DLL_COUNT=1`); new wrote zero DLL/tmp and exited 0 through the
  in-memory fallback (9,082 ms).
- Symbols fixture cache standalone: all runs exit 0 with 206 checks. Default
  cache cold then warm: 57,637 ms then 44,721 ms (-12,916 ms); another cold/warm
  sample 65,551 ms then 40,455 ms (-25,096 ms). Paired old vs new under 100%
  host load: old 103,257 ms, new warm 86,548 ms (-16,709 ms, -16.2%). Lighter
  paired samples: old 35,545/new 34,649 (-896 ms) and old 36,718/new 33,781
  (-2,937 ms). Logs in `%TEMP%\dqix-ab-*.log`, `dqix-v18-symbols-*.log`.
- Docs stage and `git diff --check` are run after commit; expected PASS on 362
  tracked markdown files and a clean diff check.

Known limits: no build, package, clean-room or `accept:release` run; no quiet
host period for a second full-gate wall comparison; Symbols cache is warm on
repeat runs only; GitLab will show its benefit on later pipelines on the same
runner, not on a clean temp/runner. `docs:check` did not run on IID 158.

## 5. Measured performance impact

Latest integration gate, pipeline candidate `3209369039` on `24f2be7`, from the
GitLab runner gate log:

| Metric | Value |
| --- | ---: |
| Workers | 4 |
| Gate wall `total` | 285,157 ms (4 m 45 s) |
| `suite_run` wall sum | 1,070,429 ms |
| `process_wait` | 1,065,026 ms |
| `output_scan` | 1,357 ms |
| `setup` | 190 ms |
| `summary` | 45 ms |
| Suites / failures | 139 / 0 |
| Skip reports / skipped suites | 14 / 10 |
| Suites that ran with internal skip reports | 3 |
| Exit code | 0 |

Comparison to documented baselines:

| Baseline | Baseline value | Latest change |
| --- | ---: | ---: |
| CI pipeline `3205338495` metric on `6b50b5e` | 510,546 ms | -225,389 ms (-44.14%, 1.79x faster) |
| CI baseline pipeline #105 metric | 525,792 ms | -240,635 ms (-45.77%, 1.84x faster) |
| Local serial baseline `300922a`, Workers 1 | 1,283,022 ms | -997,865 ms (-77.77%, 4.50x faster) |
| Local v1/12 JUnit `gate_wall_ms` | 489,826 ms | -204,669 ms (-41.78%) |
| Local v1/12 JUnit `suite_sum_ms` | 1,868,014 ms | -797,585 ms (-42.70%) |
| Local v1/13 JUnit `gate_wall_ms` (busy host) | 648,790 ms | -363,633 ms (-56.05%) |

The latest run is a CI runner run with 4 workers and the v1/12/v1/13 test
refactors and shared cache. It is not a quiet-machine apples-to-apples sample
against every local baseline, and suite wall sum varies with host load.

Verified GitLab timings for newest integration pipeline IID 158
(`3209369039` on `24f2be7`):

| Item | Duration / time |
| --- | ---: |
| Pipeline created | 18:54:45 UTC |
| Pipeline last update | 19:08:54 UTC |
| Pipeline total including queue wait | about 14 min 10 s (850 s) |
| `smoke:runner` | 12.6 s, queued 468.4 s |
| `validate:repository` | 23.7 s, queued 482.7 s |
| `build:desktop` | 28.9 s |
| `test:rom-free-gate` | 308.7 s, queued 30.5 s |
| `package:portable` | manual; not run |
| `build:linux-portable` | manual; not run |

The gate job wall (308.7 s) is 23.5 s above its 285.157 s gate metric total,
which covers checkout, job setup, summary write and job close. The long queue
wait came from stuck canceled job `19051350545` on pipeline `3209346538`
(IID 155, canceled), cleared at about 19:01 UTC. Package duration is not
available because package is manual on branches and was not run. `docs:check`
did not run on this code change (branch pipeline rules run docs only on
markdown changes). Cache hit/miss is not printed by the runner; the gate's
fresh per-run compile cache removes repeated helper compiles, and the new
Symbols fixture cache is measured in section 9. For reference, documented
pipeline `3205438347` timings were docs 11.795 s, smoke 9.443 s, validate
16.725 s, build 27.494 s, gate 447.555 s and package 91.453 s.

## 6. Remaining defects

- The full-gate after run was taken while the host was 100% busy, so it proves
  suite/check parity but not full-gate wall speedup. A quiet runner pipeline
  after merge is still needed to measure the gate-wall effect.
- The Symbols fixture cache only saves time on a repeat run with the same
  input/script hashes and the same temp directory; a clean runner or changed
  fixture pays the build once.
- Compile-cache cleanup retries transient locks for about 1 s, then prints
  `GATE-WARNING|compile_cache_cleanup_failed|<path>`; a permanently locked
  leftover stays for manual or later removal instead of failing the gate.
- `validate:repository` relies on runner toolcache or a project-level
  `DQIX_FFMPEG_URL` for FFmpeg; fresh runners without either will fail.
- 14 skip reports from 13 suites remain in the ROM-free gate; skips are not
  passes.
- Package job stores the exe at `C:\ci\artifacts` and uses the shell-executor
  shared build folder; another runner or wiped artifacts directory needs the
  documented setup.
- No fresh portable exe exists for current canonical `24f2be7`; see the Agent 4
  acceptance plan.

## 7. Integration risks

- Canonical advanced from `24f2be7` to `add919b5` while this task ran (merges
  v1/16 and v1/17 viewer work and `v1/17-a3-a4-consolidation` docs). This
  branch is based on `24f2be7`. Merging it into `add919b5` will conflict on the
  two shared docs paths; resolve by keeping this branch's corrected audit doc
  and acceptance plan, then rerun the gate on the settled head.
- Re-fetch and re-map pipeline IDs before quoting section 1/5 numbers after
  canonical advances.
- The Symbols fixture cache persists under the runner's system temp; a stale or
  partially copied cache entry is detected and removed on check, but a locked
  cache directory can warn and fall back to a rebuild.
- Raising worker count or optimizing suites without a quiet-run comparison can
  increase flaky UI/test timing failures; keep exclusive suites serialized.
- Tag/manual package jobs can run on the shared runner and overwrite
  `C:\ci\artifacts` files by commit name; no package run was triggered here.
- The new focused harness is not part of the 139-suite gate and is not in
  `tests/registry.json` by design (its name is not `Test-Dqix*.ps1`).

## 8. Exact next action

1. Canonical is now `add919b5` (`v1/17-a3-a4-consolidation` merged). Rebase or
   merge `v1/18-ci-reliability-and-speedup` onto the settled canonical, keep
   this branch's corrected audit doc and acceptance plan on the two doc
   conflicts, then review and merge; do not merge into canonical from here.
2. After the merge settles, run one quiet Windows runner pipeline on the new
   canonical head and record gate wall, job durations and queue waits; check
   that a second gate run reuses the Symbols fixture cache without changing 139
   suites or 206 Symbols checks.
3. Keep the 38-check acceptance plan ready. Do not build or package now. When
   Master confirms the canonical head is settled and asks for the fresh
   portable exe, alert Buffy as soon as Jay's on-screen check is needed, say
   why, then run the clean-environment acceptance with Jay's on-screen check.
4. Do not run `accept:release`, move tag `v1.0.0`, or touch Jay's desktop,
   accepted workspace or ROM until that evidence exists.

## 9. v1/18 CI reliability fixes and Symbols speedup

### Fixes verified on `v1/18-ci-reliability-and-speedup`

| Defect before | Fix | Focused evidence |
| --- | --- | --- |
| Failed gate left no `dist/gate-summary.txt` and no JUnit if the gate wrote none (`OLD_SUMMARY=no OLD_JUNIT=no`) | `Invoke-TestStage` always writes the summary and a fallback failing JUnit; preserves a gate-written failing JUnit; replaces empty JUnit on nonzero exit | Fake failed gate: summary `gate FAIL: exit 7, 1 suite result(s), 1 failed suite(s)`, JUnit `tests=1 failures=1`; preserved `CustomGateFailure`; empty JUnit replaced with 1 failure |
| Suite timeout killed only the direct process; grandchild stayed alive (`OLD_CHILD_ALIVE=YES`) and old JUnit had `tests=0 failures=0` | `Stop-DqixProcessTree` uses `taskkill /T /F` with `Kill`/wait fallback; timed-out suite recorded with ExitCode 124 | Single fake suite with grandchild: timeout at 0.03 min, exit 1, child not alive (`CHILD_ALIVE=NO`), JUnit `tests=1 failures=1` |
| 180 s compile-cache mutex timeout could write a cache DLL without owning the lock (old wrote 1 DLL with lock held) | Bounded wait in all four compile-cache sites; only compile-cache while lock is owned; fallback in-memory compile if DLL still absent; destination race handled | Lock held, 50 ms wait: exit 0, `compile ok`, 0 cache DLLs, 0 temp files |
| Cache cleanup swallowed errors and could leave stale state | `Remove-DqixCompileCache` retries 5 times, then prints `GATE-WARNING|compile_cache_cleanup_failed|<path>` and returns false; timeout/finally cleanup use it | Transient 350 ms lock: retry succeeded and directory removed; permanent lock: false + named warning |

No gate check was removed or weakened: 139 gate suites, 14 skip reports, 625
`^PASS` lines and all suite status/exit/skip tuples match the before gate.

### Symbols immutable build fixture cache

`Test-DqixSymbols.ps1` computes a cache key from SHA-256 of the fixture input
files, the helper scripts and all root `.cs` files, then stores the built
synthetic package under `%TEMP%\dqix-symbols-build-fixture` (override
`DQIX_SYMBOLS_FIXTURE_CACHE`). A cache hit validates the stored package and
copies it into the per-run workspace; a miss builds once and atomically stores
it from a staging directory. The negative test is folded into the existing
palette-mutation assertion: it proves the product path rejects the changed
palette, the cache key changes, and the changed-key cache path is absent. The
suite still has 206 checks.

| Measurement | Before | After / warm | Change |
| --- | ---: | ---: | ---: |
| Paired standalone under 100% host load (same worktree/temp, 206 checks each) | 103,257 ms | 86,548 ms | -16,709 ms (-16.2%, 1.19x) |
| Earlier paired standalone, lighter load (instrumented copies, 206 checks each) | 35,545 / 36,718 ms | 34,649 / 33,781 ms | -896 / -2,937 ms |
| Default cold then warm cache (206 checks) | 57,637 ms cold | 44,721 ms warm | -12,916 ms (-22.4%) |
| Second cold/warm sample (206 checks) | 65,551 ms cold | 40,455 ms warm | -25,096 ms (-38.3%) |

Full gate before vs after (same 139 suites and 625 `^PASS` lines): 460,809 ms
before, 821,321 ms after, but the after run had 100% host CPU load from other
agents (median suite ratio 1.742; Symbols suite 83,409 ms before vs 160,558 ms
after, ratio 1.92). Therefore the full-gate wall number is not a valid speedup
claim; the paired Symbols runs above are the speedup evidence. Cache directory
held 2 keys before and after the gate run; no new miss key was created. These
measurements use base `24f2be7`; canonical advanced to `add919b5` after branch
creation, so rerun the gate after updating the branch.

### Time split (v1/18 work, approx., MST)

- Worktree, baseline review, prior docs copy and audit mapping corrections: 10 min
- Gate/pipeline and compile-cache reliability fixes plus Symbols cache code: 16 min
- Baseline full gate run and analysis: 10 min
- After full gate run plus parity/load analysis: 16 min
- Cold/warm and paired A/B measurements, before/after reproductions and 19-check harness: 12 min
- Final doc section 9, docs stage, commit and push: 6 min

Original v1/17 audit time: pipeline mapping 6 min, gate log/JUnit analysis 7 min.

## 9. Addendum: GitLab API observation for `707bc85` and newest canonical (2026-12-16 15:13-15:32 MST)

Recorded on branch `v1/19-acceptance-readiness` from `7b00e53`. The GitLab API
is now readable through the connected GitLab app account
`gitlab_ankoli-review` for project `90268046`, so the earlier mapping limit no
longer blocks pipeline/job reads. Snapshots below were queried at 22:32 UTC
(15:32 MST) and are API reads, not inferred from runner logs.

### 9.1 `707bc85` before round 4: pipeline IID 181, success

| Field | Observed value |
| --- | --- |
| Commit / ref | `707bc85ef8a69cc6f53c13f5e66fba3d82e9c3cc` / `release/v1.0-integration` |
| Pipeline | ID `3210074417`, IID `181`, source push, status **success** |
| Time | created `2026-12-16T22:00:19Z`, updated/finished `22:17:46Z` |
| Jobs | `docs:check` success 36.6 s (job `19057122485`); `smoke:runner` success 24.2 s (`19057122486`); `validate:repository` success 45.6 s (`19057122487`); `build:desktop` success 52.9 s (`19057122488`); `test:rom-free-gate` success 879.0 s (`19057122489`), with `artifacts.zip` 1,407 B and `junit.xml.gz` 3,981 B kept until `2026-12-19T22:17:32Z`; `package:portable` manual (`19057122490`, allow_failure); `build:linux-portable` manual (`19057122491`, allow_failure) |

This is the last green canonical pipeline before the round 4 merge. It has a
real uploaded JUnit artifact and all automatic jobs are green.

### 9.2 Newest canonical commit after round 4: `fcf8ad4`, pipeline IID 185 success

| Field | Observed value |
| --- | --- |
| Commit / ref | `fcf8ad4a701d0d73dc9398ee5868165b2ca02e07` (`Fix hosted staging call, refresh drift baseline and clean routing matrix`, committed `15:24:28 MST`) / `release/v1.0-integration` |
| Pipeline | ID `3210173775`, IID `185`, source push, status **success**; finished `2026-12-16T22:33:13Z`, duration 491 s |
| Time | created `2026-12-16T22:24:40Z`, started `22:24:54Z`; `test:rom-free-gate` started `22:27:25Z` and finished `22:33:11Z` |
| Green jobs | `docs:check` success 21.4 s (`19057860076`); `smoke:runner` success 21.4 s (`19057860077`); `validate:repository` success 42.2 s (`19057860078`); `build:desktop` success 60.8 s (`19057860079`); `test:rom-free-gate` success 346.0 s (`19057860080`), with `artifacts.zip` 1,407 B and `junit.xml.gz` 3,946 B kept until `2026-12-19T22:33:07Z` |
| Optional jobs | `package:portable` created, manual/allow_failure (`19057860081`); `build:linux-portable` manual, allow_failure (`19057860082`) |

`3210173775` is the newest pipeline visible for `release/v1.0-integration` and
is a direct child of `76280f8`; round 4 merges `27bf985`, `8a43b0f`, `b6602d3`,
`76280f8` plus `fcf8ad4` now include `7b00e53`, `f4d2c3f`, `4355eeb`,
`f35dca9`. At the 22:32 UTC snapshot the gate was still running; the 22:34 UTC
re-query showed IID 185 finished **success**.

Related branch observations: `v1/18-ux-audit-and-acceptance-ready` at
`7b00e53` had pipeline ID `3210076858`, IID `183`, status success at
`22:20:27Z` with `docs:check` 31.7 s and `smoke:runner` 29.0 s.

## Time split (approx., MST)

- Pipeline mapping and canonical/branch state: 6 min
- Gate log, JUnit baseline and per-suite analysis: 7 min
- v1/18 work: about 70 min (see section 9 breakdown)
- Parallel gate, cache, CI YAML, artifacts/package review: 6 min
- App/acceptance baseline and source review: 5 min
- Docs write, docs check and branch push: 5 min
- Total: about 29 min (12:03-12:32 MST)
