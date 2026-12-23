# R4 occurrence ImagePath containment closeout

## Scope and change

- Reviewed the existing working-tree changes in both owned scripts before editing; retained them. No other implementation files were changed.
- `New-DqixViewerCheckpoint.ps1`: replaced occurrence `ImagePath` normalization via `Path.GetFullPath` with the existing `Get-DqixLocalPath` helper, before the approved-image cache lookup and pixel read. The helper in `DqixFileSafety.ps1` delegates to `DqixPreparationFiles.LocalPath`, which normalizes the path and rejects reparse points on the file and every ancestor. The existing source-root containment check remains in place.
- Relative occurrence paths retain their existing process-current-directory resolution. No manifest path or source identity is rewritten. This does not broaden the canonical-image path contract or the additive producer's validation contract.
- `Test-DqixViewerCheckpoint.ps1`: added an ordinary relative occurrence-image positive case, manifest hash/source identity preservation assertions, and an existing lexically contained junction image targeting an image outside the supplied source root. Both baseline and current rows use that junction spelling, and the target has matching pixels, so refusal must specifically report reparse ancestry rather than pixel or baseline mismatch. Junction creation permission failures are explicitly recorded as `NotRun` with `passed-with-not-run`, not counted as a successful refusal.

## Validation

Executed in a fresh Windows PowerShell process:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixViewerCheckpoint.ps1 -OutputDirectory C:\Users\johnn\AppData\Local\Temp\opencode\r4-ce56a6
```

- Exit code: **0**.
- Report: `C:\Users\johnn\AppData\Local\Temp\opencode\r4-ce56a6\test-report.json`.
- Status: `passed`; assertions: **60**; `NotRun`: **[]**. The occurrence junction test actually ran.
- `git diff --check -- New-DqixViewerCheckpoint.ps1 Test-DqixViewerCheckpoint.ps1`: **1**, solely the existing line-45 trailing-whitespace warning (`$mapIndexAtStart=Test-Path -LiteralPath $mapIndex`). That line was present in the pre-edit user diff and was deliberately left unchanged; no broad whitespace normalization performed.

SHA-256 after implementation and test:

| File | SHA-256 |
| --- | --- |
| `New-DqixViewerCheckpoint.ps1` | `9DB3DB886AC562182E7BC3EC09D883000BCF98F317C5A3C32DBA056CD12A50F5` |
| `Test-DqixViewerCheckpoint.ps1` | `0A898D6F817C61CF1D3764E8CB321C931B73B50F2E7AC476A469C02C2553054D` |

## Remaining risk / limits

- This is a pre-read ancestry check, not an atomic handle-based filesystem traversal. A concurrent actor able to replace directories or files between validation and use remains a time-of-check/time-of-use risk; frozen trusted inputs are still required.
- Junction ancestry is exercised on this Windows host; a separate file-symlink fixture was not run. Both use the helper's shared reparse-point attribute rejection.
- Only the targeted viewer-checkpoint suite ran. No preparation, cleanroom, publication, commit, or broader acceptance run was performed.
