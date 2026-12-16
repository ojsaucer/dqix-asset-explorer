# Pipeline and dev-cycle speed (2026-12-16)

Status: implemented on branch `v1/09-pipeline-speed` from canonical head
`300922a95bf6c06fef98cc9d18eb8633ba53775c`, merged into
`release/v1.0-integration` at `d18dddc`; extended on branch
`v1/12-gate-suite-speed` from `b8f317a` and merged into
`release/v1.0-integration`. A follow-up packaging rule change approved by Jay on
2026-12-16 is recorded below. No product behavior changed. No build or package
was run for this work.

## Changes

- `Test-DqixPublicReadiness.ps1`
  - Default `-Workers` is now `max(1, min(4, floor(logical CPUs / 2)))`: 4 on
    the 12-logical-CPU development machine. `-Workers 1` still gives the old
    serial order.
  - `Test-DqixKeyboardEditing.ps1` and `Test-DqixResearchGuidance.ps1` are
    exclusive: the gate runs each one alone because they assert that their own
    window owns keyboard focus.
  - The suite list is ordered slowest-first (exclusive suites first) so the
    worker pool has no long tail. All 139 suites are still listed once.
  - After a timeout kill, the gate waits up to 5 s for the child to exit before
    disposing it.
- `.gitlab-ci.yml`
  - `test:rom-free-gate` now needs `validate:repository`, not `build:desktop`.
    The gate does not use the desktop build output; a clean CI checkout has no
    Release DLL, so `Test-DqixPreparationRecovery.ps1` reports its existing
    skip. `build:desktop` can now run beside the gate on a runner with more
    than one slot.
  - `package:portable` now needs both `test:rom-free-gate` and `build:desktop`,
    so it still waits for both before packaging.
- `.gitlab-ci.yml` packaging rules (Jay approved, 2026-12-16): `package:portable`
  is now automatic only on tags (`$CI_COMMIT_TAG`, `when: on_success`). On
  `release/v1.0-integration` and the default branch it is an optional manual job
  (`when: manual`, rule-level `allow_failure: true`), so a normal branch push does not
  package the exe and the branch pipeline can still be green without pressing Play.
  A failed tag package still fails the tag pipeline. `accept:release` is unchanged
  (tag only, manual, `allow_failure: false`), and no other job or rule changed.
- `docs/workbench/helper-compile-cache.md` updated for the new default worker
  count and exclusive suites.

## Gate before and after

Machine `JAY`, same clean worktree
`C:/Users/johnn/Desktop/dqix-wt/v1-09-pipeline-speed`, same checkout. Baseline
was `300922a` with `-Workers 1`; after was the branch with the default worker
count (4). Logs and JUnit XML are in the system temp folder:
`dqix-gate-baseline.log`, `dqix-gate-baseline.xml`, `dqix-gate-after.log`,
`dqix-gate-after.xml`.

| Gate result | Baseline (`-Workers 1`) | After (default, 4 workers) |
| --- | ---: | ---: |
| Start (local) | 2026-12-16 09:51:15 | 2026-12-16 10:14:20 |
| End (local) | 2026-12-16 10:12:38 | 2026-12-16 10:25:17 |
| Total wall | 1,283,022 ms (21m 23s) | 657,069 ms (10m 57s) |
| Change | | -625,953 ms (-48.8%, 1.95x faster) |
| Suites | 139 | 139 |
| Ran / skipped suites | 129 / 10 | 129 / 10 |
| Failed suites | 0 | 0 |
| Skip reports / suites | 14 / 13 | 14 / 13 |
| Exit code | 0 | 0 |
| Suite PASS lines | 624 (+1 summary line) | 624 (+1 summary line) |
| JUnit tests / failures / errors / skipped | 139 / 0 / 0 / 10 | 139 / 0 / 0 / 10 |

Per-suite comparison found 0 differences in status, exit code, skip count,
PASS-line count or non-empty output-line count. The same checks ran and passed.

| Gate driver stage | Baseline (ms) | After (ms) |
| --- | ---: | ---: |
| `setup` | 177 | 164 |
| `process_wait` | 1,274,772 | 2,521,936 |
| `output_scan` | 1,419 | 9,503 |
| `suite_run` (sum of suite wall) | 1,280,116 | 2,528,648 |
| `summary` | 37 | 50 |
| `total` | 1,283,022 | 657,069 |

The suite wall sum rose 1.98x because four suites share the machine at once.
The median per-suite ratio was 2.17x (125 of 129 ran suites were slower, 3 were
faster, 1 was within 5%). The machine was shared with other agents and CI
work, so both runs are slower than the historical quiet-machine numbers in
`load-metrics-2026-12-15.md` (serial gate 423-525 s). The wall time still fell
by 48.8% because four workers overlap the inflated suite times.

| Top suite (baseline order) | Baseline (ms) | After (ms) | Ratio |
| --- | ---: | ---: | ---: |
| `Test-DqixPreparationCleanup.ps1` | 63,605 | 117,833 | 1.85x |
| `Test-DqixRomCheckpoint.ps1` | 62,106 | 81,114 | 1.31x |
| `Test-DqixSymbols.ps1` | 51,645 | 135,274 | 2.62x |
| `Test-DqixExportThroughput.ps1` | 51,128 | 57,086 | 1.12x |
| `Test-DqixBundleReadiness.ps1` | 44,750 | 47,337 | 1.06x |
| `Test-DqixViewerCheckpoint.ps1` | 41,967 | 78,833 | 1.88x |
| `Test-DqixNavigationDpi.ps1` | 36,479 | 49,712 | 1.36x |
| `Test-DqixAllFilesBrowser.ps1` | 35,569 | 78,626 | 2.21x |
| `Test-DqixModelViewportResize.ps1` | 34,814 | 37,597 | 1.08x |
| `Test-DqixMapAreaAutoSelect.ps1` | 30,618 | 67,430 | 2.20x |
| `Test-DqixModelAutoLoad.ps1` | 30,282 | 70,615 | 2.33x |
| `Test-DqixReleaseSafety.ps1` | 27,643 | 34,403 | 1.24x |
| `Test-DqixEndToEndWorkflow.ps1` | 22,603 | 27,474 | 1.22x |
| `Test-DqixModelThumbnails.ps1` | 22,506 | 41,035 | 1.82x |
| `Test-DqixPreviewBackground.ps1` | 20,237 | 39,330 | 1.94x |

## Where the gate time goes

- **Fresh process per suite.** The gate starts 139 fresh PowerShell processes.
  The helper compile cache already removes repeated helper compilation; the
  remaining cost is process startup, WinForms/assembly load and suite work.
- **Child processes inside suites.** `Test-DqixPreparationCleanup.ps1` starts
  `Clear-DqixPreparationBuilds.ps1` in a fresh `powershell.exe` 21 times (13
  refusal cases plus 8 other calls). `Test-DqixBundleReadiness.ps1` starts one
  `powershell.exe` per readiness step across its good, bad, missing and bundle
  runs. These nested starts are a large part of those suites' baseline time.
- **Polling sleeps.** 43 gate suites use `Start-Sleep`; the top suites use
  10-250 ms polling loops. These are bounded and are not the main cost.
- **Skipped suites still do work.** 10 skipped suites cost 44,659 ms in the
  baseline; `Test-DqixPreviewBackground.ps1` runs 88 checks before its skip
  report. Early exit would lose checks, so no change was made.
- **CI graph.** The gate waited for `build:desktop` even though it does not use
  the build output. Historical CI timings from the v1.0.0 tag pipeline
  `3208493497`: gate 494.371 s, package 75.947 s, build 23.302 s, validate
  19.549 s, smoke 12.639 s; earlier gates 447.555 s and 510.546 s, package
  91.453 s. The new graph removes build from the gate's critical path when the
  runner has a second slot. This was not exercised on GitLab here.
- **Packaging on branch pushes.** `package:portable` previously ran automatically on
  tags, `release/v1.0-integration` and the default branch, costing about 76-91 s per
  push. On 2026-12-16 Jay approved running it on tags and by hand only; branch pushes
  now expose it as an optional manual job only.

## Verification

- `Test-DqixTestRegistry.ps1`: PASS, 2973 checks (257 scripts, 11 drivers, 139
  gate suites, 5 unverified).
- PowerShell parser check on `Test-DqixPublicReadiness.ps1`: OK.
- YAML parse of `.gitlab-ci.yml`: OK; `test:rom-free-gate` needs
  `validate:repository`; `package:portable` needs `test:rom-free-gate` and
  `build:desktop`.
- YAML parse after Jay's 2026-12-16 packaging-rule change: OK. Resolved
  `package:portable` rules: normal push to `release/v1.0-integration` -> `manual`,
  `allow_failure: true`; tag push -> `on_success` (automatic); web run on
  `release/v1.0-integration` or the default branch -> `manual`, `allow_failure: true`.
  Other jobs' rules unchanged.
- Full gate after the change: exit 0, 139 suites, 0 failures, 14 skip reports
  from 13 suites, 0 per-suite differences from baseline.
- Not run: build, package, GitLab CI pipeline, or a second full gate run.

## Suite refactors (v1/12, 2026-12-16)

Branch `v1/12-gate-suite-speed` starts at `b8f317a` because Agent 1's merge of
`b8f317a` had not landed on `release/v1.0-integration` yet. Canonical
`release/v1.0-integration` at `62e5463` was read for the v1/06 metric names.

- `Test-DqixPreparationCleanup.ps1` now calls `Clear-DqixPreparationBuilds.ps1`
  in this process with a parameter table instead of starting 21 fresh
  `powershell.exe` children. All 13 refusal cases and all 71 checks remain.
- `Test-DqixBundleReadiness.ps1` now runs each readiness step in this process
  and captures all streams, instead of starting one `powershell.exe` per step.
  The good, bad, missing and bundle cases and all 17 assertions remain.
- `Test-DqixPerformance.ps1` now requires `load.all_files_selection` and
`load.all_files_open_in_viewer`, matching `Program.cs` at `62e5463`.
- `Test-DqixPublicReadiness.ps1` writes JUnit `<properties>` `suite_sum_ms` and
`gate_wall_ms` beside the existing `time` attribute (the suite wall sum).
- `docs/workbench/load-metrics-2026-12-15.md` lists the two new metric names.

Full default gate on `JAY`, branch `v1/12-gate-suite-speed`, 4 workers:

| Gate result | v1/09 4-worker run | v1/12 run |
| --- | ---: | ---: |
| Start (local) | 2026-12-16 10:14:20 | 2026-12-16 10:32:54 |
| End (local) | 2026-12-16 10:25:17 | 2026-12-16 10:41:04 |
| Total wall | 657,069 ms (10m 57s) | 490,176 ms (8m 10s) |
| Change | | -166,893 ms (-25.4%, 1.34x faster) |
| Suites | 139 | 139 |
| Ran / skipped suites | 129 / 10 | 129 / 10 |
| Failed suites | 0 | 0 |
| Skip reports / suites | 14 / 13 | 14 / 13 |
| Exit code | 0 | 0 |
| Suite PASS lines | 624 (+1 summary line) | 624 (+1 summary line) |
| JUnit tests / failures / errors / skipped | 139 / 0 / 0 / 10 | 139 / 0 / 0 / 10 |
| `suite_run` sum | 2,528,648 ms | 1,868,014 ms |

Per-suite status, exit code, skip count and PASS-line count are identical to
the 657,069 ms run. The only non-empty output-line difference is
`Test-DqixSymbols.ps1` (5 lines vs 3): its table wraps differently with the
shorter workspace path; it still reports 206 checks passed.

| Suite | Serial baseline | v1/09 4-worker | v1/12 4-worker |
| --- | ---: | ---: | ---: |
| `Test-DqixPreparationCleanup.ps1` | 63,605 ms | 117,833 ms | 25,239 ms |
| `Test-DqixBundleReadiness.ps1` | 44,750 ms | 47,337 ms | 19,956 ms |

Focused standalone runs on the same machine: PreparationCleanup 18,961 ms
(71 checks), BundleReadiness 5,911 ms (17 assertions). The machine was shared
with other agents and CI work, so these are samples, not quiet-machine limits.
JUnit properties from the v1/12 run: `suite_sum_ms=1868014`,
`gate_wall_ms=489826` (taken just before the summary step; final
`GATE-METRIC|total` is 490176). `Test-DqixPerformance.ps1` was not run because
it needs a built app and prepared workspace; only its parser check and the
registry check ran.

## Keyboard and shell-binding harness fix (2026-12-16)

After the v1/07 merge made All Files the default section, the shared filters are
hidden on startup (`sharedFilters.Visible = index < 6`, and All Files is index 8).
`Test-DqixKeyboardEditing.ps1` waited on focus for the hidden shared `Search`
control and timed out; `Test-DqixViewerShellBinding.ps1` then failed because the
hidden shared `ShellMode` control is not visible. This is a deterministic test
harness mismatch, not a timing fault under 4 workers and not a product defect in
the All Files page, which has its own search control. Both tests now navigate to
`Textures` before testing the shared filters and keep every existing check.

Evidence on canonical `3685d08` (CI runner `JAY`: 12 logical CPUs, 6 cores):

- Before fix: `Test-DqixKeyboardEditing.ps1` alone exit 1 twice (45,924 ms and
  55,257 ms); gate with default 4 workers exit 1 in 32,037 ms with
  `Owned UI readiness timed out.` on the first focus wait.
- Before fix, after the keyboard test navigated to Textures: gate exited 1 at
  `Test-DqixViewerShellBinding.ps1` (`mode control is visible and enabled on the
  real form`) after 233,882 ms.
- After fix: KeyboardEditing exit 0, 22 assertions, 9,431 ms;
  ViewerShellBinding exit 0, 65 checks, 21,766 ms; full default-worker gate exit
  0, 139 suites, 14 skip reports, 668,723 ms.

## Next actions (not done here)

1. Done 2026-12-16 (Jay approved): `package:portable` is restricted to tags and manual
   Play on branch pipelines; expected saving about 76-91 s per release/default push.
2. Done in v1/12: `Test-DqixPreparationCleanup.ps1` and `Test-DqixBundleReadiness.ps1`
   run their steps in-process; see the suite refactors section above.
3. Review `Publish-DqixSingleFile.ps1`, which runs `dotnet build` then
   `dotnet publish`; a single publish or `--no-build` may remove a repeated
   build. Measure only on Jay's request; no build was run here.
4. Keep the CI gate on the default 4 workers and measure one GitLab pipeline
   on a quiet runner before changing the worker cap.
