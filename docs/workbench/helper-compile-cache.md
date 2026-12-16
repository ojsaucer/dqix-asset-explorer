# Compiled helper cache and `DQIX_COMPILE_CACHE`

Status: implemented in `5b7d143` (merged at `e14e5ca`, 2026-12-15), gate-verified
with 139 ROM-free suites. This is a test and gate cache. It does not change the
application or the preparation stage cache (`preparation-cache.md`).

## What it does

`CompileAll2.ps1`, `Initialize-DqixSymbolsHelpers.ps1` and
`Initialize-DqixViewerStartup.ps1` each compile the root C# helper sources with
`Add-Type`. Before this change every fresh suite process compiled the same sources
again.

When `DQIX_COMPILE_CACHE` names a folder:

1. The compile code hashes the full path and bytes of every helper source and the
   list of referenced assemblies. It makes a key from that SHA-256.
2. It looks for `dqix-helpers-<key>.dll` in that folder.
3. If the DLL is missing, it takes a named mutex, compiles to a temporary DLL and
   moves it into place, so two suites cannot collide.
4. It loads the cached DLL with `Add-Type -Path` and prints `compile ok`.

When `DQIX_COMPILE_CACHE` is empty or unset, the compile code uses the original
direct `Add-Type -Path` path. A changed helper source or reference list changes
the key, so an old DLL is never loaded for changed sources.

## How the gate uses it

`Test-DqixPublicReadiness.ps1` creates a fresh folder
`%TEMP%\dqix-gate-compile-<guid>`, sets `DQIX_COMPILE_CACHE` for every suite
child process, restores the previous value when the gate ends, and removes the
folder. The default `-Workers` value is up to 4 (half the logical CPUs, capped at 4;
12 logical CPUs -> 4). Focus-sensitive suites (`Test-DqixKeyboardEditing.ps1` and
`Test-DqixResearchGuidance.ps1`) run alone. A caller can also set
`DQIX_COMPILE_CACHE` by hand to keep one cache across separate local suite runs.

The gate prints `GATE-METRIC|workers|<n>` in its output. Source: commit `5b7d143`,
`Test-DqixPublicReadiness.ps1`, `CompileAll2.ps1`. The default worker count and
suite order changed on 2026-12-16; see `pipeline-speed-2026-12-16.md`.

On branch `v1/13-gate-top-suites` (2026-12-16), `Test-DqixKeyboardEditing.ps1`,
`Test-DqixNavigationDpi.ps1`, `Test-DqixDarkMode.ps1`,
`Test-DqixMapAreaAutoSelect.ps1` and `Test-DqixSavedSelections.ps1` stopped
compiling a private `dqix-paths-<key>.dll` and now call `CompileAll2.ps1`.
They share `dqix-helpers-<key>.dll`; `Test-DqixKeyboardEditing.ps1` runs first
(exclusive) and warms that cache. A fresh focused nine-suite cache held 2 DLLs:
`dqix-helpers-...dll` (1.8 MB) and `dqix-symbols-...dll` (1.7 MB).

## Measured effect

Sources and commits:

- Local gate on machine `JAY`, canonical worktree, `Workers = 1`: baseline
  `f59d6d2` took 525,340 ms; after `e14e5ca` took 422,999 ms (-102,341 ms, -19.5%).
  Both runs had 139 suites, 0 failures, 13 skip reports from 12 suites
  (9 suites with status `skipped` plus 3 that ran with an internal skip report;
  source: `docs/workbench/load-metrics-2026-12-15.md`, commits `f59d6d2`,
  `e14e5ca`).
- CI `test:rom-free-gate` job, same runner `dqix-windows-jay-pc`: pipeline
  `3200958429` on `5b7a33b` (job `18985874102`) took 708.852 s. Pipeline
  `3201576581` on `be5faea` (job `18990407518`) took 409.303 s; its gate metric
  total was 396,069 ms. That is 299.549 s less (-42.3%). The CI gate passed all
  139 suites with 0 failures and 14 skip reports from 13 suites (10 suites with
  status `skipped` and 3 suites that ran with an internal skip report; source:
  runner log `C:\Users\johnn\Desktop\dqix-runner\runner.log` and the gate output
  of job `18990407518`).

The local run has 13 skip reports from 12 suites (9 skipped status suites plus 3
ran with internal skip reports) because `Test-DqixPreparationRecovery.ps1` runs
when the desktop Release DLL is present. In the clean CI test job it prints a
reported skip when the DLL is absent, adding one skip report and one skipped
suite. See `load-metrics-2026-12-15.md` for the full tables.

## Limits

- The cache is keyed by helper source bytes and the fixed reference list, not by
  the whole repository.
- It is deleted at the end of a gate run. Only a caller that sets
  `DQIX_COMPILE_CACHE` itself keeps it.
- It does not cache suite results, test fixtures, preparation stages or app
  startup work.
