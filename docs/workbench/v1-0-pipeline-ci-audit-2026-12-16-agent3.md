# V1.0 consolidation - Agent 3 pipeline, gate and CI/CD audit (2026-12-16)

Status: audit and report only. Branch `v1/17-a3-a4-consolidation` starts from
canonical `gitlab-dqix/release/v1.0-integration` at
`24f2be72621ce216193cf418fb0ffd3b264826c4` (12:21 MST refetch; unchanged).
No product code, test script, CI file, registry entry or tag was changed.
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

GitLab pipeline refs were observed with
`git ls-remote gitlab-dqix 'refs/pipelines/*'` around 12:06 MST, while those
pipelines were active. GitLab removed the pipeline refs after completion, so
the IDs below are the captured observation:

| Jay's label | Candidate GitLab pipeline ID | Commit and ref | Evidence |
| --- | --- | --- | --- |
| #147 | `3209369039` (inferred) | `24f2be72621ce216193cf418fb0ffd3b264826c4`, `release/v1.0-integration` | Newest integration pipeline; runner workspace and gate log observed below |
| #148 | `3209369448` (inferred) | `7227bf9dfc3d7237e051d91ea4c1a935e7670cc9`, `v1/14-viewer-gap-closeout` | Pipeline ref observed |
| #149 | `3209383020` (inferred) | `662b05c511470f2058e5981281202397d6efb0d5`, `v1/16-qa-realdata-viewer-proof` | Pipeline ref observed |
| #150 | `3209410299` (inferred) | `7f1181c21b92acd0ed670729917e17663a1c43e3`, `v1/16-event-script-viewer` | Pipeline ref observed; light branch pipeline |

Mapping limit: the GitLab project is private. `/api/v4/projects/90268046` and
`/api/v4/projects/ojsauce-group2%2Fdqix-asset-explorer%2Fpipelines` return HTTP
404 `{"message":"404 Project Not Found"}`; `/-/pipelines.json` returns HTTP 302
to `/users/sign_in`. No API token or `glab` is present on this PC. The four IDs
above are the active pipeline refs observed in chronological order (commits
11:54:39, 11:54:49, 11:58:39 and 12:05:21). The candidate mapping
`#147 -> 3209369039` through `#150 -> 3209410299` is therefore an inference,
not a GitLab API read. If #147 refers to an earlier push between 11:48 and
11:52, the labels can shift. Confirm with the GitLab UI or a read-only token
before recording the mapping as verified.

### 1.2 Keyboard-editing regression in the newest integration pipeline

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

This is the GitLab runner job, not a local rerun. Limit: the job status,
pipeline metadata and uploaded JUnit count could not be fetched from the
private GitLab API; the runner gate log is the direct evidence.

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
- Edge risks (not observed in the latest run): `Mutex.WaitOne(180000)` returns
  false after 180 seconds but compilation still continues, so a very slow
  compile could race another process and fail on the final `Move`; timeout
  handling calls `Process.Kill()` on the direct PowerShell child only, not a
  descendant process tree; the final cache cleanup uses `Remove-Item` without
  `-ErrorAction SilentlyContinue`; forced child kill waits at most 5 seconds
  per active process.

### 1.4 Recent Windows runner failures and retries

Existing gate logs in `%TEMP%` show these recent non-passing runs before the
latest fix chain:

| Local time | Result | Cause |
| --- | --- | --- |
| 10:29:17 | Failed after 2 suites | `Test-DqixHelperDrift.ps1` failed because `DqixTextureViewer.cs` drift was 4,367 differing lines in 206 hunks versus reviewed 4,298 in 196; fixed by refreshing the drift baseline at `beac37f` |
| 10:42:05, 10:47:09, 10:55:25 | Failed in first suite | `Test-DqixKeyboardEditing.ps1` exit 1, `Owned UI readiness timed out.`; deterministic test-harness mismatch after All Files became the default section hid the shared Search control; fixed by `1f3f823` (navigate to Textures in the tests) and exclusive suite scheduling |
| 11:51:16 | No `GATE-END`; stopped at 38 suites | Runner job/work was interrupted or replaced; not a gate PASS/FAIL result |
| 11:20, 11:31, 11:42, 12:03 | PASS all 139 suites | Four consecutive complete gate passes after the fix chain; 12:03 is the integration pipeline above |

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

Added on branch `v1/17-a3-a4-consolidation` (docs only):

- `docs/workbench/v1-0-pipeline-ci-audit-2026-12-16-agent3.md` (this file)
- `docs/workbench/v1-0-windows-standalone-acceptance-plan-2026-12-16-agent4.md`

No product source, test script, CI YAML, `tests/registry.json`, tag or release
artifact was changed by this task. No new `Test-Dqix*.ps1` was added, so no
registry entry is required. Existing evidence read but not modified:
`C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-10f44e81748c4f8e811254919b480e01.log`,
`dqix-gate-baseline.xml`, `dqix-gate-after.xml`, `dqix-gate-v12.xml`,
`dqix-gate-v13.xml`, and `C:\ci\toolcache\pins.txt`.

## 3. Functionality improved

No product behavior was changed (feature freeze). The audit confirms the
existing integration pipeline improvements work together: the gate runs 139
suites with 4 workers, exclusive keyboard focus suites are isolated, shared
compile cache is used, 14 skip reports stay visible, and the newest
integration gate passed. `package:portable` is now manual on branch pushes and
automatic on tags as approved. New pipeline/accepted-product behavior was not
added.

## 4. Tests executed

Commands and results for this task:

- `git ls-remote gitlab-dqix 'refs/pipelines/*'` (12:06 MST): 4 pipeline refs
  observed, listed in section 1.1; later refs removed by GitLab, so current
  query returns 0.
- Read-only Python analysis of the GitLab runner gate log and baseline JUnit
  XMLs: 139 suites, 0 failures, 14 skip reports from 13 suites, 10 identical
  skipped suite names, 624 PASS check lines + 1 summary line; top suite and
  metric table above.
- `Test-DqixPublicReadiness.ps1` code review and `CompileAll2.ps1` cache/race
  review: no run by this task; reviewed the 12:03 CI run.
- Local docs check after committing the two docs:
  `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Run-DqixPipeline.ps1 -Stage docs`
  expected PASS on 362 tracked markdown files; `git diff --check` expected clean.
  No full gate, build, package, clean-room or `accept:release` run was made by
  this task.

Known limits: no GitLab API/job status, no job durations for `docs:check`,
`smoke:runner`, `validate:repository`, `build:desktop`, no package duration
(latest branch did not package), no exact `TOOLCHAIN: cache hit` line, and no
independent uploaded JUnit artifact read.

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

Metrics not available for this pipeline: total pipeline duration, `docs:check`,
`smoke:runner`, `validate:repository`, `build:desktop` and package durations,
and cache hit/miss status. For reference, documented pipeline `3205438347`
timings were docs 11.795 s, smoke 9.443 s, validate 16.725 s, build 27.494 s,
gate 447.555 s and package 91.453 s; the new packaging rule removes automatic
package cost from ordinary branch pushes (prior package 75.947-91.453 s on
three samples). Latest pipeline did not run package.

## 6. Remaining defects

- Exact GitLab pipeline IID mapping (`#147`/`#150`) is unverified because the
  private project API returns 404 and no token/`glab` exists on this PC. IDs
  and candidate mapping are recorded with that limit.
- No GitLab UI confirmation of job statuses, durations, uploaded artifacts or
  JUnit test count for the newest integration pipeline.
- Gate timeout kill does not terminate descendant process trees; cache mutex
  timeout has an edge race; cache cleanup is not error-silenced. These are
  latent and were not triggered in the latest run.
- `Run-DqixPipeline.ps1` writes `gate-summary.txt` only after a passing gate;
  failed gates rely on JUnit if written, so a failure artifact summary is not
  guaranteed.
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

- Agent 1 may merge more branches while this audit is reviewed; canonical can
  advance from `24f2be7` and pipeline IDs/mapping can change. Re-fetch and map
  the new head before relying on these numbers.
- Merging `v1/16-qa-realdata-viewer-proof` (`662b05c`) was not done here; it
  remains for Master. This docs branch only adds two files and does not modify
  tests or CI.
- Do not treat the candidate IID mapping as verified without GitLab UI/token
  access; report the observed pipeline IDs as the hard evidence.
- Raising worker count or optimizing suites without a quiet-run comparison can
  increase flaky UI/test timing failures; keep exclusive suites serialized.
- Tag/manual package jobs can run on the shared runner and overwrite
  `C:\ci\artifacts` files by commit name; no package run was triggered here.

## 8. Exact next action

1. Provide a read-only GitLab token or confirm in GitLab UI the pipeline IDs
   for Jay's `#147` and `#150` (candidate IDs above) and record the verified
   mapping; fetch job durations/status and uploaded JUnit for pipeline
   `3209369039`.
2. Keep `release/v1.0-integration` at `24f2be7` or, after Agent 1's next merge,
   map the new head and rerun this measurement without changing product code.
3. Master reviews and merges this docs branch (`v1/17-a3-a4-consolidation`) if
   the records are accepted; do not merge `v1/16` yourself.
4. For Agent 4, authorize Master/Jay to produce a fresh self-contained exe from
   the chosen canonical/tag commit and then run the acceptance plan in
   `docs/workbench/v1-0-windows-standalone-acceptance-plan-2026-12-16-agent4.md`.
   Do not run `accept:release` or move `v1.0.0` until that evidence exists.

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
- Parallel gate, cache, CI YAML, artifacts/package review: 6 min
- App/acceptance baseline and source review: 5 min
- Docs write, docs check and branch push: 5 min
- Total: about 29 min (12:03-12:32 MST)
