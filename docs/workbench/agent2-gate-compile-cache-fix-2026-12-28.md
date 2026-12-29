# Gate compile-cache fix — Agent 2 (2026-12-28)

Base: `release/v1.0-integration` `bc083803dcba8c0554f6ac5ce4df27c5371da1cc`.
Branch: `work/agent2-gate-compile-cache-fix-2026-12-28`.
Scope: make `tests/Run-DqixFullGate.ps1` pass with no extra environment variables.

Agent branches at start: Agent 1 fallback branch
`work/agent1-reduce-blank-animation-thumbnails-2026-12-28` (`741bd51`, local, not
touched); Agent 2 this branch; Agent 3 `work/agent3-thumbnail-phase7-2026-12-29`
(`69489de`); Agent 4 QA worktrees (`work/agent4-review-qa-2026-12-26`,
`work/agent4-gui-fixes`). The remote had 69 heads (older branches kept).

## Root cause

`scripts/CompileAll2.ps1` compiled the helper sources to an on-disk DLL only when
`DQIX_COMPILE_CACHE` was set. Without it, `Add-Type -Path` compiled in memory, so
the loaded assembly had no file path (`Assembly.Location` empty).
`scripts/Test-DqixMonsterSemanticViews.ps1`, and other suites that reference the
helper assembly by path, throw "The compiled product assembly was not found."
Earlier gate runs set the variable, so the defect stayed hidden.

## Fix

`scripts/CompileAll2.ps1` only:

- When `DQIX_COMPILE_CACHE` is empty, use
  `<LocalApplicationData>\Temp\dqix-compile-cache`. Suites redirect `TEMP` into
  their run folder, so the default cache must not follow `$env:TEMP`.
- The lock-timeout fallback compiles to a private DLL file in the cache folder
  instead of in memory.
- Removed the unreachable in-memory tail path.

No product code changed. No new dependencies. No suite or check changed.

## Verified

- Before the fix, `tests/Run-DqixFullGate.ps1` on `bc08380` without
  `DQIX_COMPILE_CACHE`: `SLICE SUMMARY suites=156 pass=143 fail=1 skip=12 no-code=0`,
  exit 1. Only failure: `Test-DqixMonsterSemanticViews.ps1` with "The compiled
  product assembly was not found." (19 min 05 s).
- `scripts/Test-DqixMonsterSemanticViews.ps1` alone without the variable: PASS,
  213 checks.
- `scripts/Test-DqixTestOutputHygiene.ps1` alone without the variable: PASS,
  42 checks (twice).
- Full gate on this branch without `DQIX_COMPILE_CACHE`: `SLICE SUMMARY suites=156
  pass=144 fail=0 skip=12 no-code=0`, exit 0 (14 min 09 s).
- Full gate on this branch with `DQIX_COMPILE_CACHE` set: `SLICE SUMMARY suites=156
  pass=144 fail=0 skip=12 no-code=0`, exit 0 (14 min 07 s).
- The 12 skips are the allowlisted missing-ROM/fixture suites, unchanged.

## Remaining

- Merge gate on `release/v1.0-integration` and the CI pipeline result are recorded
  in the Agent 2 handoff report.
- No exe was built. ROM was not read. No Explorer window was opened.

## Measurements

| Run | Result | Wall time |
| --- | --- | --- |
| Gate without variable before fix (`bc08380`) | 156 / 143 pass / 1 fail / 12 skip, exit 1 | 19 min 05 s |
| Gate without variable after fix (branch) | 156 / 144 pass / 0 fail / 12 skip, exit 0 | 14 min 09 s |
| Gate with variable after fix (branch) | 156 / 144 pass / 0 fail / 12 skip, exit 0 | 14 min 07 s |

The default cache folder on Jay's PC is `C:\Users\johnn\AppData\Local\Temp\dqix-compile-cache`.
It keeps one helper DLL per source fingerprint.

## Defects

- None open. The first fix attempt used `GetTempPath()`; the hygiene suite caught
  that `TEMP` redirection and it was changed to LocalApplicationData Temp before
  the passed gates.

## Integration

- Commits on `work/agent2-gate-compile-cache-fix-2026-12-28`: the fix and this
  note. Pushed to `gitlab-dqix` only, then merged into `release/v1.0-integration`
  with a normal merge commit.

## Next action

- Jay: review the merge commit and the green pipeline.

## Blockers

- None.
