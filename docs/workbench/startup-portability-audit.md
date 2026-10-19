# Startup and portable-storage audit (D1)

Status: Wave 0 discovery, static audit only. No runtime code was changed. No startup
failure was executed or claimed fixed. The historical external-launcher "Code 1"
root cause remains unknown.

Repository root: `C:\Users\johnn\Desktop\dqix modding`
Audit date: 2026-10-18

## 1. Scope and method

Inspected launchers, workspace resolution, preparation, checkpoint/receipt formats,
dependency verification, compilation/cache behavior, user-data writes, and release
assembly using the files named in `DQIX-PORTABLE-RESEARCH-WORKBENCH-PLAN.md` D1.
This is a static audit plus conceptual failure reproduction. It does not modify
`DqixAreaScenes.cs` or any other source.

## 2. Launch and startup path

Entry points:

1. `Open-DqixTextureViewer.cmd`
   - Runs `wscript.exe //nologo "%~dp0Open-DqixTextureViewer.vbs"`.
2. `Open-DqixTextureViewer.vbs`
   - Computes `here` from `WScript.ScriptFullName`.
   - Launches hidden (`window style 0`) PowerShell:
     `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "<here>\Start-DqixTextureViewer.ps1"`
     with pinned `-SymbolPackageRelative "SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J"`
     and pinned `-SymbolManifestSHA256 "66FB..."`.
   - Waits for completion; on nonzero exit shows `MsgBox` "exited with code N" and
     points to `VIEWER_USER_DATA\startup-cache`.
3. `Start-DqixTextureViewer.ps1`
   - Requires STA apartment and absence of an already-loaded `DqixTextureViewer` type.
   - Dot-sources `DqixWorkspace.ps1`, which dot-sources `DqixFileSafety.ps1`,
     which `Add-Type`s `DqixPreparationFiles.cs`.
   - Resolves `Workspace`:
     - `-Workspace`, then `DQIX_WORKSPACE`, then `DQIX_VIEWER_WORKSPACE`, then
       `%LOCALAPPDATA%\DqixViewer`.
     - All through `Get-DqixLocalPath`.
   - Optional `-RomPath` computes full SHA256 and reads a prepared workspace receipt.
   - If no checkpoint and no ROM:
     - Historical development fallback only when `!$explicitWorkspace` and
       `TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json`
       exists. This is the "dev checkpoint fallback" and must not be selected by
       public startup.
     - Otherwise `Find-DqixCheckpoint $Workspace`.
   - If still no checkpoint: prompts for a ROM, runs `Prepare-DqixWorkspace.ps1`,
     then reads the prepared receipt.
   - Reads checkpoint JSON. Sets `dataWorkspace` from checkpoint `DataWorkspace`,
     otherwise `$PSScriptRoot`.
   - Defaults:
     - `SavedSelectionDirectory` = `dataWorkspace\VIEWER_USER_DATA\selections`
     - `CacheDirectory` = `dataWorkspace\VIEWER_USER_DATA\startup-cache`
   - Creates UI, compiles helper C# through `Initialize-DqixViewerStartup.ps1`,
     writes `startup-<PID>.json` in `CacheDirectory`.
4. `Initialize-DqixViewerStartup.ps1`
   - Validates checkpoint schema/version/status/artifact/publication.
   - Resolves `ManifestDirectory` and `DataWorkspace` from checkpoint; rejects
     mismatches with caller values.
   - Compiles 27 helper `.cs` files with `Add-Type -Path` (in-memory, per process).
   - Reads sprite-layout evidence.
   - Calls `[DqixViewerStartup]::Load(manifests, cache, schema, inputs, ...)`,
     which verifies authoritative input hashes and builds/reads `catalog.bin`.
   - Creates model options with cache at `dataWorkspace\VIEWER_USER_DATA\model-cache`.
   - Creates saved-selection store at `SavedSelectionDirectory`.

## 3. Dependency and path graph

```text
Open-DqixTextureViewer.cmd
  -> Open-DqixTextureViewer.vbs
       -> powershell.exe -STA
            -> Start-DqixTextureViewer.ps1
                 -> DqixWorkspace.ps1 -> DqixFileSafety.ps1 -> DqixPreparationFiles.cs
                 -> (optional) Prepare-DqixWorkspace.ps1
                      -> Invoke-DqixRomPreparation.ps1
                           -> Verify-DqixDependencies.ps1 + dqix-release-files.json
                           -> DqixRomImport (ROM identity, workspace resolution)
                           -> staged producers under <workspace>/<romhash16>/<build>/
                           -> New-DqixRomCheckpoint.ps1 -> viewer-checkpoint.json
                           -> spawns Start-DqixTextureViewer.ps1 -ValidateOnly
                 -> Initialize-DqixViewerStartup.ps1
                      -> Add-Type *.cs (in-memory)
                      -> DqixViewerStartup.Load -> CacheDirectory\catalog.bin
                      -> DqixViewerLibrary / model cache / saved selections
```

Persistent roots in current design:

- Application/code root: `$PSScriptRoot` (release bundle directory).
- Data root default: `%LOCALAPPDATA%\DqixViewer` (workspace, prepared data, receipts).
- Per-ROM scope: `<data root>\<first 16 hex of ROM SHA256>`.
- Prepared build: `<scope>\b-<12 hex fingerprint>` (plus `-<guid>` when forced).
- Checkpoint: `<build>\checkpoint\viewer-checkpoint.json`.
- Prepared pointer: `<scope>\prepared-workspace.json`.
- ROM identity: `<scope>\rom-identity.json`.
- User data: `<build or code>\VIEWER_USER_DATA\{selections,startup-cache,model-cache}`.
- Startup cache: `catalog.bin`, `build.lock`, `build-*.part`, `startup-<PID>.json`.
- Release allowlist: `dqix-release-files.json`; verifier `Verify-DqixDependencies.ps1`.

## 4. Persistent state and embedded absolute paths

Absolute paths are stored in prepared data and are the main relocation hazard.

- `viewer-checkpoint.json` (`New-DqixRomCheckpoint.ps1`):
  - `ManifestDirectory` = resolved absolute manifest path.
  - `DataWorkspace` = resolved absolute source root.
- `prepared-workspace.json` (`Invoke-DqixRomPreparation.ps1`):
  - `DataWorkspace` = absolute prepared build directory.
  - `Checkpoint` = absolute checkpoint path.
  - `CheckpointSHA256`.
- `rom-identity.json`:
  - only schema/kind/ROM SHA256; no paths.
- Stage receipts `stage-<Name>.json`:
  - `Files[].Path` is relative to the prepared build root (portable within that root).
  - Other fields are identity/hash/timing only.
- `startup-<PID>.json`:
  - written in `CacheDirectory`; content is status/events/fingerprint, not source paths.
- Saved selections:
  - directory is configurable, but the on-disk format was not fully audited here.
  - Treat as potentially path-bearing until verified.

Containment checks currently protect against traversal/reparse:

- `DqixPreparationFiles.LocalPath` rejects UNC (`\\`), drive-letter-after-position-2 paths,
  and reparse points in every ancestor.
- `Test-DqixInside`, `Assert-DqixFreshOutput`, `NoLinks`, and `PrivateDirectory`
  enforce local, non-overlapping, non-reparse, current-user-owned cache directories.
- `Read-DqixPreparedWorkspace` requires data inside scope and checkpoint inside data.
- `Invoke-DqixRomPreparation.ps1` rejects workspace/code overlap.

## 5. Compilation and cache behavior

- Helper compilation:
  - `Initialize-DqixViewerStartup.ps1` uses `Add-Type -Path` for 27 `.cs` files on
    every startup. There is no application-managed compiled-helper cache.
  - .NET Framework may use its own temporary compilation artifacts, but these are not
    part of the supported portable state and are not cleaned by the app.
- Startup catalog cache:
  - Location: `CacheDirectory\catalog.bin` (default `VIEWER_USER_DATA\startup-cache`).
  - Lock: `CacheDirectory\build.lock`.
  - Staged temp: `CacheDirectory\build-<guid>.part`, pruned if older than one hour.
  - Cache key binds root path, schema, projection, input paths/hashes/lengths/CSV flags.
  - Warm read is validated by checksum; corrupt/stale/truncated/encoding failures
    trigger rebuild. Other exceptions propagate.
  - Max cache size constant: 8,589,934,592 bytes (`MaxCache`).
- Model cache:
  - Location: `dataWorkspace\VIEWER_USER_DATA\model-cache`.
  - May contain `pending-*` directories during conversion; cancellation tests expect
    none remain.
- Saved selections and startup diagnostics are separate from the catalog cache and
  are not rebuilt by cache deletion.

## 6. Temporary writes and staging

Preparation writes:

- `INCOMPLETE.txt` in each build directory until all stages and launcher validation pass.
- `rom-identity.json` in the ROM scope.
- Stage output directories: `UNPACKED`, `TEXTURE_EXPORT`, `TEXTURE_2D`,
  `TEXTURE_CANDIDATES`, `TEXTURE_CONTEXT`, `TEXTURE_METADATA`, `TEXTURE_LIBRARY`,
  `checkpoint`.
- Stage receipts: `stage-<Name>.json`.
- `startup-validation.log` in the build directory.
- `prepared-workspace.json` written via a GUID-named `.tmp` and `File.Replace`/`Move`.
- On failure, incomplete stage directories are retained; `-Force` starts a new build
  without deleting prior output.

Release assembly writes:

- `Build-DqixRelease.ps1`:
  - Requires a fresh `OutputPath` (`Assert-DqixFreshOutput`; never deletes existing).
  - Creates a fresh `.staging-<guid>` directory with `INCOMPLETE.txt`.
  - Copies only files listed in `dqix-release-files.json`.
  - Copies Apicula only for non-source-only builds.
  - Writes `release-manifest.json`.
  - Removes `INCOMPLETE.txt`, moves staging to output, optionally zips via `.partial-<guid>`.
- `Verify-DqixDependencies.ps1`:
  - Checks every allowlisted file exists and is nonempty.
  - Checks Apicula path/hash unless `-SourceOnly`.

## 7. Conceptual startup failure matrix

No failures were executed. These are static/controlled-failure expectations.

| # | Trigger | Expected behavior / evidence | Portability impact |
|---|---|---|---|
| 1 | Launch VBS/CMD from moved bundle | VBS resolves `here` relative to script; PowerShell path is relative to bundle. Should work if bundle intact. | None if all files moved together. |
| 2 | Missing runtime file from allowlist | `Verify-DqixDependencies.ps1` throws "Required runtime file missing or empty". | Release incomplete; fatal. |
| 3 | Source-only bundle, no Apicula | Dependency verifier throws unless `-SourceOnly`; preparation cannot run converter. | Must install pinned Apicula. |
| 4 | Non-STA or stale `DqixTextureViewer` type | `Start-DqixTextureViewer.ps1` throws immediately. | Requires fresh process. |
| 5 | No prepared checkpoint and no ROM | Prompts for ROM; if canceled throws "No ROM selected." | First-run UX. |
| 6 | Historical dev checkpoint present without explicit workspace | Fallback selects `TEXTURE_LIBRARY_V2.work\...viewer-checkpoint.json`. | Public builds must not ship this path; remove fallback for portable mode. |
| 7 | Multiple checkpoints in workspace | `Find-DqixCheckpoint` throws "Multiple checkpoints found". | Requires explicit `-CheckpointPath`. |
| 8 | Multiple prepared ROMs | Throws "Multiple prepared ROMs found". | Requires `-RomPath` or checkpoint. |
| 9 | Prepared receipt points outside scope/data | `Read-DqixPreparedWorkspace` throws escape/changed error. | Protects containment; blocks moved data unless migrated. |
| 10 | Checkpoint/data moved to new root | Absolute `DataWorkspace`/`Checkpoint` no longer resolve or escape; startup fails. | Core migration requirement. |
| 11 | `DataWorkspace` differs from checkpoint | `Initialize-DqixViewerStartup.ps1` throws "DataWorkspace differs". | Prevents mismatched roots. |
| 12 | `ManifestDirectory` differs from checkpoint | Throws "ManifestDirectory differs". | Prevents mixed manifests. |
| 13 | Checkpoint count mismatch | Throws "Catalog counts differ from validated checkpoint." | Integrity gate. |
| 14 | Corrupt/truncated startup cache | `DqixViewerStartup.Load` catches specific exceptions and rebuilds. | Recoverable; rebuild cost. |
| 15 | Cache directory inside protected tree or manifest tree | `PrivateDirectory` or `Load` checks throw. | Prevents unsafe cache placement. |
| 16 | Reparse point in ancestor | `LocalPath`/`NoLinks` throws. | Security containment. |
| 17 | UNC or non-normal local path | `LocalPath` throws "normal local drive path is required". | No network paths. |
| 18 | Workspace overlaps code root | `Invoke-DqixRomPreparation.ps1` throws. | Prevents code/data mixing. |
| 19 | ROM identity collision | `rom-identity.json` mismatch throws. | Prevents scope reuse. |
| 20 | Stage incomplete retained | Throws "Incomplete stage ... retained"; `-Force` rebuilds. | Resume semantics. |
| 21 | Stale stage receipt | Throws "Stale stage receipt". | Identity/fingerprint changed. |
| 22 | Application files changed during preparation | Final fingerprint mismatch throws; no activation. | Prevents partial upgrade. |
| 23 | Launcher validation timeout (>10 min) | Kills process and throws. | Gate failure, not success. |
| 24 | Launcher validation nonzero exit | Throws with `startup-validation.log` path. | Gate failure. |
| 25 | Headless `-ValidateOnly` | Skips UI; still needs `CacheDirectory` exists for diagnostic write. | Diagnostic availability depends on cache path. |
| 26 | External Code 1 from VBS | VBS shows generic code; diagnostic may exist under `VIEWER_USER_DATA\startup-cache` only if that directory exists. | Root cause unknown; not diagnosed by this audit. |

## 8. Migration inventory

Embedded absolute paths requiring migration or rebuild:

1. `viewer-checkpoint.json`
   - `ManifestDirectory`
   - `DataWorkspace`
2. `prepared-workspace.json`
   - `DataWorkspace`
   - `Checkpoint`
3. Saved selections (format not fully audited)
   - Potential protected/output paths; verify before migration.
4. Startup diagnostics
   - `startup-<PID>.json` location depends on `CacheDirectory`; content is not path-bearing.
5. Model cache
   - Located under `DataWorkspace`; relative to build root, so moves with data if entire build moves.
6. Environment overrides
   - `DQIX_WORKSPACE`, `DQIX_VIEWER_WORKSPACE` are not persisted.

Migration rules to carry forward:

- Use full ROM SHA256 as identity; never use the 16-character folder name as identity.
- Migrate or safely re-resolve absolute receipt paths; do not bypass `Read-DqixPreparedWorkspace` checks.
- Retain old-format data and require explicit consent before importing LocalAppData or
  development checkpoints.
- Never modify or delete legacy `%LOCALAPPDATA%\DqixViewer` or
  `TEXTURE_LIBRARY_V2.work\...` data implicitly.
- Keep protected-input and containment checks unchanged.
- External drive relocation must handle drive-letter changes; current absolute paths do not.
- Test NTFS and exFAT behavior for staged writes, `File.Replace`, locks, and ACLs
  (`PrivateDirectory` sets owner-only ACLs, which may behave differently on exFAT).

## 9. Migration-sensitive code hot spots

- `Start-DqixTextureViewer.ps1` lines 26-44: workspace default and dev checkpoint fallback.
- `Start-DqixTextureViewer.ps1` lines 67-70: data-derived default selection/cache directories.
- `DqixWorkspace.ps1` lines 6-19: absolute receipt resolution and containment checks.
- `Invoke-DqixRomPreparation.ps1` lines 12-15, 45-46, 114-120: default workspace, build root, pointer write.
- `New-DqixRomCheckpoint.ps1` lines 55-56: absolute manifest/data paths in checkpoint.
- `DqixViewerStartup.cs` lines 198-232: private cache directory ACL and containment.
- `Build-DqixRelease.ps1` and `dqix-release-files.json`: release allowlist and dependency closure.

## 10. Recommended next contracts (for C1/P1)

- Portable root marker/config with mode and version.
- Relative path storage for all durable records, with explicit root resolution.
- Schema-versioned checkpoint/prepared-workspace receipts with migration and backup.
- Diagnostic capture before UI initialization, including a minimal fallback message
  and guaranteed log path independent of cache existence.
- Remove or gate the historical dev checkpoint fallback for public/portable mode.
- Define second-instance locking and read-only behavior for project roots.
- Preserve all existing protected-input and reparse-point checks during migration.
