# Real-ROM validation fixes, follow-up and manifest repair (2026-12-19)

**Status words:** Planned, Implemented, Integrated and Verified below have the meanings used in the
validation directive: planned work was not applied; implemented work is on a branch; integrated work
is on canonical; verified work was run and observed.

- Canonical head at the start of this follow-up: `44a193ddfc8f570946e6110dea0a243dcf3aa890`
  (`release/v1.0-integration`).
- Follow-up branch: `work/a2-validation-followup` (base `44a193dd`).
- Four validation defects from the 2026-12-18/19 clean-build comparison:
  **Implemented** in `64e45ba`, **Integrated** into canonical as `ac4a8916`.
- New `StageManifest.Locate` defect and PowerShell reference-script parity: **Implemented** on
  `work/a2-validation-followup`; **not Integrated** (branch is not merged).
- Real-ROM clean-build equivalence rerun on the new head: **Planned** (not run in this pass).
- Quiet-PC full validation and gate: **Planned** for the Master; not run locally.

Source evidence for the four validation defects:
`docs/workbench/incremental-real-rom-validation-2026-12-18/clean-build-equivalence.md`.

## 1. Four validation defects (Integrated via `ac4a8916`)

### 1.1 Nitro 60 s timeout silently dropped contexts

- **Cause (pre-fix):** `src/DqixDesktop/Preparation/CandidateNitro.cs:398` killed the
  `apicula info` process and threw `InvalidDataException("Nitro metadata inspection timed out.")`
  when `clock.Elapsed.TotalSeconds > 60`. The context-level catch at
  `CandidateNitro.cs:234` turned that exception into a review row and continued, so contexts were
  silently omitted. Under load the baseline had 1,324 timeout review rows and 1,112 fewer
  candidate occurrences than the clean build.
- **Fix:** `CandidateNitro.cs` now has `InfoTimeoutSeconds = 180` (`:375`), `InfoAttempts = 2`
  (`:377`), `NitroTimeoutException` (`:383`) and a retry loop (`:390`). One timed-out attempt is
  retried; a second timeout throws `NitroTimeoutException` (`:424-429`, `:439`). The context-level
  catch rethrows `NitroTimeoutException` (`:236`) instead of emitting review rows. Result: Nitro
  runs `apicula info` up to 180 s twice, then the stage fails; no context is dropped. The timeout
  and attempt values are internal static fields so tests can lower them.
- **Pre-fix failing test:** `Test-DqixStageWiringCandidates.ps1` adds a hanging fake `apicula`
  (with the timeout lowered to 1 s for the test) and checks `A timed-out Nitro context was recorded
  in review rows and the stage continued with its candidates left out.`, `The Nitro timeout error
  is not clear that the stage stopped: ...`, and `The stage wrote candidate rows after a Nitro
  timeout.` On the parent commit the hang was caught as a review row and the stage continued, so
  these checks failed. Measured 2026-12-19 on this follow-up: PASS, 31 checks.

### 1.2 Absolute workspace paths in stage outputs

- **Cause (pre-fix):**
  - `src/DqixDesktop/Preparation/CandidateNitro.cs:154` put `reference.SourcePath` (the absolute
    decoded path parsed from apicula's `Found In:` line) into the missing-texture review reason.
  - `CandidateNitro.cs:188` put the same absolute path into `pair.Bindings`.
  - `src/DqixDesktop/Preparation/TwoDStage.cs:162` set
    `input.GroupKey = "dir:" + directory.ToLowerInvariant()`, and `:483` did the same for staged
    processing; `:1301` emitted `Group` unchanged, so every directory group named the absolute
    workspace path. Report `Path` values used `PreparationPaths.Relative` but `Group` and the
    summary/other outputs still carried path-dependent data.
  - `DqixUniversalInventory.cs:1003` wrote `workspace["Workspace"] =
    c.Workspace.Checked ? c.Workspace.Root : ""`, recording the absolute workspace path in
    `universal-inventory-summary.json`.
- **Fix:**
  - `CandidateNitro.cs:152` computes `storedSource = PreparationPaths.Relative(data,
    reference.SourcePath)`; review text (`:156`) and `Bindings` (`:190`) use it.
  - `TwoDStage.cs:163` and `:484` make `Group` build-relative; `ReportPath` (`:1319-1326`),
    report writers (`:1276`, `:1299`) and the summary writer (`:1376`) emit build-relative paths.
  - `DqixUniversalInventory.cs:1004` writes `WorkspaceCheck.Workspace = "."` when the workspace is
    checked and `""` when it is not. See section 4 for the schema effect.
- **Pre-fix failing tests:**
  - `Test-DqixStageWiringCandidates.ps1`: `Nitro candidate Bindings are not the workspace-relative
    source path.`, `Nitro review text is not the workspace-relative source path.`, and the two
    `Two build folders under different paths give different ... rows.` checks. They failed with
    the absolute path stored by the old code. Measured 2026-12-19: PASS, 31 checks.
  - `Test-DqixStageWiringTwoD.ps1`: `Root row group is not workspace-relative: ...`,
    `Summary output directory is not workspace-relative: ...`, and `2d <report> differs between
    two build folders at different paths.` Measured 2026-12-19: PASS, 46 checks.
  - `Test-DqixUniversalInventory.ps1`: `Workspace check path is not a stable relative form: ...`
    and the equal-summary-bytes check across two workspace paths. Measured 2026-12-19: PASS,
    1016 checks.

### 1.3 Random staging GUID in 2d reports

- **Cause (pre-fix):** `src/DqixDesktop/Preparation/TwoDStage.cs:465` created a temporary
  directory `Path.Combine(Path.GetTempPath(), "dqix-2d-" + Guid.NewGuid().ToString("N"))` for a
  group (and the prepare service creates `.2d.staging-<guid>` folders for staged runs;
  `PrepareService.cs:267`). The report writers at `TwoDStage.cs:1275` and `:1298` only applied
  `PreparationPaths.Relative(context.Data, path)` and did not replace that staging prefix. PAC
  member rows stored `.2d.staging-<guid>\pac\...` (2,006 `files.csv` rows and 926
  `unresolved.csv` rows differed only by the random GUID between baseline and clean).
- **Fix:** `TwoDStage.cs` records `Context.DeclaredOutput` (`:97`, set at `:126` and `:474`) and
  adds `ReportPath` (`:1319-1326`): when a path is the working output folder or under it, the
  working prefix is replaced by the declared output folder before `PreparationPaths.Relative`.
  `failed.csv`/`unresolved.csv` (`:1276`), `files.csv`/`images.csv` (`:1299`) and the summary
  (`:1376`) use the declared folders and build-relative paths. No staging GUID is persisted.
- **Pre-fix failing test:** `Test-DqixStageWiringTwoD.ps1` runs a staged build with a synthetic
  `.2d.staging-deadbeef...` folder and checks for each report `<name> contains the random staging
  folder name.`, `PAC member rows do not name the final output folder.`, and `Summary output
  directory is not workspace-relative: ...`. These failed on the old writer. Measured 2026-12-19:
  PASS, 46 checks.

### 1.4 Timing-bearing receipt pins in checkpoints

- **Cause (pre-fix):** `src/DqixDesktop/Preparation/CheckpointStage.cs:516` and `:526` pinned
  `ReceiptSHA256` and `ExtractionReceiptSHA256` with
  `DqixPreparationFiles.Hash(receiptPath, token)` (whole-file SHA-256), and
  `src/DqixDesktop/Workspace/StartupService.cs:368` compared `Identity(receiptPath).SHA256` with
  the checkpoint pin. `DqixResourcePackages.ps1:16`, `:20`, `:31`, `:46`, `:63`, `:65` used the
  same whole-file hash. Stage receipts contain `ActionMilliseconds` and `TotalMilliseconds`, so
  two identical runs produced different pins; for example `FONT_MASK_LIBRARY` had the same
  `ManifestSHA256` but different `ReceiptSHA256` (`67424B4C...` vs `F7EFE85A...`).
- **Fix:** `DqixPreparationFiles.cs:43` adds `ReceiptTiming`, a regex that replaces the values of
  `ActionMilliseconds`, `TotalMilliseconds` and `InventoryGenerationMilliseconds` with `0`.
  `ReceiptPin` (`:46`) hashes that timing-masked text; `ReceiptPinMatches` (`:56`) first compares
  `ReceiptPin`, then falls back to the whole-file `Hash` (`:63`) so older checkpoint pins remain
  valid. `CheckpointStage.cs` uses `ReceiptPin` for writing (`:516`, `:526`) and
  `ReceiptPinMatches` for verification (`:547`, `:583`, `:627`, `:631`). `StartupService.cs:368`
  uses `ReceiptPinMatches`. `DqixResourcePackages.ps1` uses `ReceiptPin` for binding (`:16`,
  `:20`) and `ReceiptPinMatches` for confirmation (`:31`, `:46`, `:63`, `:65`). Manifest SHAs
  and input hashes remain whole-file SHA-256.
- **Pre-fix failing test:** `Test-DqixResourcePackages.ps1` checks `Timing-only receipt changes
  keep the same checkpoint receipt pins`, `Timing-only extraction receipt changes keep the same
  checkpoint pin`, `A checkpoint bound to timing-different receipts verifies`, and `A checkpoint
  with the whole-file receipt hash (older record) still verifies`. The timing-only checks failed
  with the old whole-file pins. Measured 2026-12-19: PASS, 17 checks.

## 2. New `StageManifest.Locate` defect (Implemented and locally Verified on this branch)

- **Cause:** after the Agent 4 cleanup (`0ec0ec6`) removed the duplicate root C# helpers,
  `src/DqixDesktop/DqixTextureCatalog.cs` is the only copy of the helper that
  `dqix-preparation-stages.json` still declares in stage `Files` under its flat name
  `DqixTextureCatalog.cs`. `StageManifest.Locate` (`src/DqixDesktop/Preparation/StageManifest.cs`
  pre-fix lines 143-154) looked only at `Path.Combine(codeFolder, name)` and beside the
  preparation folder by file name. It returned null, and `StageManifest.Write` threw
  `The preparation manifest cannot be written: stage library depends on a file that is missing.
  Missing file: DqixTextureCatalog.cs.` `-WritePreparationManifest` exited 2; the build logged
  `warning MSB3073` at `src/DqixDesktop/DqixDesktop.csproj:173` and left the build-output
  `dqix-preparation-manifest.json` stale.
- **Pre-fix reproduction:** a Release build on this branch's base `44a193dd` succeeded with 0
  errors and 13 warnings, including `MSB3073` at `DqixDesktop.csproj(173,5)` with the message
  above; the manifest write exited 2 and wrote no manifest. The new step 0 in
  `tests/v1-01/Test-DqixPreparationIdentity.ps1` failed on the parent code with the same message
  and exit 1 before the fix was applied.
- **Fix:**
  - `StageManifest.Locate` (`src/DqixDesktop/Preparation/StageManifest.cs:150-169`) now has the
    same fallback as `PreparationIdentity.SourceFile`: after the flat path, a flat name resolves
    to `codeFolder\src\DqixDesktop\<name>`, then beside the preparation folder.
  - `StageManifest.RecordedName` (`:171-179`) records each file at its true source-root-relative
    path with `/` separators, so `DqixTextureCatalog.cs` is recorded as
    `src/DqixDesktop/DqixTextureCatalog.cs`. Stage implementation hashes still use the stage
    table's declared names (`:132-137`), so prepared-build keys do not move.
  - `PreparationIdentity.DeclaredName` (`src/DqixDesktop/Preparation/PreparationIdentity.cs:311`)
    maps a recorded `src/DqixDesktop/<flat>` path back to the declared flat key in
    `FromShippedManifest` (`:247-289`). Source-tree and shipped-manifest stage keys and data
    fingerprints remain equal.
  - The missing-file error names `Path.GetFileName(name)` (`StageManifest.cs:128-130`).
- **Regression test:** step 0 `the build writes a complete manifest from the sources` in
  `tests/v1-01/Test-DqixPreparationIdentity.ps1` (lines 53-86). It checks exit 0, the manifest
  file exists, all 13 stages are present, no absolute host path (`[A-Za-z]:[\\/]` or the repo
  path), every stage has paired Files/FileHashes and a 64-hex implementation hash, every recorded
  file resolves under the source root (flat or `src\DqixDesktop` fallback) with its recorded
  SHA-256, and `src/DqixDesktop/DqixTextureCatalog.cs` is recorded at that true relative path.
  Post-fix local run: PASS, 48 identity checks, including step 0. (The suite is registered
  `real-checkpoint` with `Gate: false`, not one of the 144 gate suites. It needs no ROM or
  prepared workspace, but does need the Release app present and rebuilds it in steps 2-3, so it
  is not a desktop-build-free suite; see Remaining.)
- **Verified manifest after fix:** `-WritePreparationManifest` exits 0 and writes 13 stages;
  the manifest contains no `[A-Za-z]:` host path; every listed file resolves with its recorded
  SHA-256; stage `library` records `src/DqixDesktop/DqixTextureCatalog.cs` and `stage checkpoint`
  records it too; stage `library` `Files` and `FileHashes` counts match. Post-fix Release build:
  exit 0, 0 errors, 12 warnings, no `MSB3073`; elapsed 27.5 s (worktree build).

## 3. PowerShell reference-script parity (Implemented on this branch; partially Verified)

These scripts stay developer tools only. No wired C# stage was changed or retired in this
follow-up.

- **`Get-DqixTextureCandidates.ps1`**
  - Added local `Get-DqixPreparationRelativePath`, `Resolve-DqixPreparationPath` and
    `ConvertTo-DqixSanitizedText` helpers mirroring `PreparationPaths.Relative/Resolve/SanitizeText`.
    The script still does not compile `PreparationPaths.cs`; it stays runnable as a tool.
  - Prepared input rows from `TEXTURE_EXPORT`/`TEXTURE_EFFECTS` and `TEXTURE_2D` `files.csv`/
    `images.csv` now resolve relative paths against the build root and keep the old absolute
    read fallback (so a moved prepared workspace still reads old absolute paths).
  - Nitro `Bindings` and review reason text use the build-relative `storedSource`; tool logs are
    sanitized of the build root before writing.
  - `candidates.csv` has the full 16-column header (`DecodedSourcePath` and `WrapperChain` were
    present in rows but missing from the empty header) and every path column
    (`ImagePath`, `SourcePath`, `PalettePath`, `DecodedSourcePath`) and `review.csv` `SourcePath`
    is build-relative when under the build (or an anchor-relative path), matching
    `CandidateStage.CandidateLines`/`ReviewLines`.
- **`Export-Dqix2D.ps1`**
  - Added local relative-path helper and a data root: parent of the manifest directory in
    `Manifest` mode, parent of the input directory in `-InputDirectory` mode.
  - Relative manifest paths resolve against the data root for prepared paths (with the existing
    manifest-directory resolution kept for synthetic fixtures).
  - `Group` is `dir:<build-relative directory>`; `Write-Report` projects `Path`/`InputPath`
    columns relative to the data root; `summary.json` `OutputDirectory` is build-relative.
  - The script writes directly to its declared `-OutputDirectory` and never creates a staging
    folder or a staging GUID, so its reports match the C# `ReportPath` declared-output rule.
- **`New-DqixRomCheckpoint.ps1`**
  - Writes `ManifestDirectory` relative to `SourceRoot` and `DataWorkspace` relative to itself
    (`.` when the source root is the build folder), the same relative fields
    `CheckpointStage.cs:161-162` writes. The map-receipt check accepts relative source paths.
  - Timing-masked resource receipt pins come from `DqixResourcePackages.ps1`
    (`New-DqixResourcePackageBinding`), which already uses `DqixPreparationFiles.ReceiptPin` and
    `ReceiptPinMatches`; the checkpoint script has no direct receipt hash to change. Its frozen
    manifest `Inputs` hashes remain whole-file SHA-256 as in the C# checkpoint.
- **Tests updated (not weakened):**
  - `Test-DqixRomCheckpoint.ps1` line 74 previously asserted
    `$mapped.DataWorkspace -eq $run`; it now asserts `DataWorkspace -eq '.'` and
    `ManifestDirectory -eq 'library'` plus the `obg-sources.csv` input binding. Measured
    2026-12-19: PASS, 53 checks.
  - `Test-Dqix2D.ps1` C# parity comparison now masks the relative output folder named by each
    run's `summary.json` (and still accepts an older absolute prepared workspace folder), and the
    old assertion `C# 2d summary names the folder that holds it` (`OutputDirectory -eq
    $csharpOutput`) now asserts the declared folder relative to the build
    (`$csharpOutput` relative to the repo), leaf `csharp-2d`, and no drive-rooted path. The test
    was **not run** on this branch (see Remaining).
- **Smoke checks on this branch (not parity suites):**
  - `Export-Dqix2D.ps1 -InputDirectory <temp>\in -OutputDirectory <temp>\out` with one invalid
    `bad.spr`: exit 0; `summary.json` `OutputDirectory` = `out`; `files.csv` row `Path` =
    `in\bad.spr`, `Group` = `dir:in`; no absolute temp path in either file.
  - `Get-DqixTextureCandidates.ps1` on an empty prepared workspace with a minimal valid
    evidence file: exit 0; `candidates.csv` has all 16 columns; no absolute workspace path in
    candidates/review/summary.
- **Real-checkpoint parity suites:** `Test-DqixTextureCandidates.ps1` printed
  `SKIP: the C# candidates stage needs the desktop build and a prepared workspace.` and
  `Test-DqixCheckpointStage.ps1` printed
  `SKIP: the C# checkpoint stage needs the desktop build and a prepared build with a script
  checkpoint.` Both exited 0 but are **skipped, not passed**.

## 4. Schema and format changes

- `universal-inventory-summary.json`: `WorkspaceCheck.Workspace` is now `.` when the prepared
  workspace was checked and `""` when it was not checked. It is no longer the absolute build or
  workspace path. `WorkspaceCheck` keeps its other fields and the inventory schema hash changes
  accordingly; two workspace folders at different paths produce equal summary bytes.
- Checkpoint receipt pins: `ReceiptSHA256` and `ExtractionReceiptSHA256` stay 64-hex strings, but
  new values are `DqixPreparationFiles.ReceiptPin` over the receipt with `ActionMilliseconds`,
  `TotalMilliseconds` and `InventoryGenerationMilliseconds` values replaced by `0`. Old
  whole-file receipt hashes are accepted by `ReceiptPinMatches` (fallback to
  `DqixPreparationFiles.Hash`), so existing checkpoints remain readable without rewrite.
  `ManifestSHA256` and input file hashes remain whole-file SHA-256.
- Candidate reports: `Bindings` and review reason text name build-relative source paths; the
  candidate CSV path columns and review `SourcePath` are build-relative; tool logs have the
  build root removed; the empty `candidates.csv` header has the same 16 columns as data rows
  (`DecodedSourcePath`, `WrapperChain` added).
- 2d reports: `Group` (`dir:<relative>`), `Path`, `InputPath` and `summary.json`
  `OutputDirectory` are build-relative; the working/staging folder is replaced by the declared
  output folder and no random staging GUID is written.
- Checkpoint paths: `ManifestDirectory` and `DataWorkspace` are build-relative in both the C#
  checkpoint stage and `New-DqixRomCheckpoint.ps1`; readers resolve relative records against the
  build and still accept old absolute paths.
- Nitro timeout: 180 seconds per attempt, 2 attempts, then `NitroTimeoutException` fails the
  candidates stage; no timeout review row is written and no candidates are emitted after it.
- Preparation manifest: `dqix-preparation-manifest.json` lists real source-root-relative files;
  paired helpers moved by the cleanup are recorded at `src/DqixDesktop/<name>`, while stage
  implementation hashes and stage keys stay on the declared stage-table names.

## 5. What was Verified on this branch

Local checks on `work/a2-validation-followup` (no ROM, no prepared workspace, no full gate):

- Pre-fix Release build reproduced `MSB3073` and the missing `DqixTextureCatalog.cs` failure
  (30.4 s, 0 errors, 13 warnings, manifest absent; `-WritePreparationManifest` exit 2).
- Post-fix Release build: exit 0, 0 errors, 12 warnings, no `MSB3073`, 27.5 s; manifest written
  with 13 stages, no absolute host path, all files present with matching SHA-256. Final
  incremental Release build after all edits: exit 0, 0 errors, 2 warnings, 3.43 s, no `MSB3073`;
  `-WritePreparationManifest` exit 0 with 13 stages.
- `tests/v1-01/Test-DqixPreparationIdentity.ps1`: PASS, 48 checks (step 0 manifest regression
  included; pre-fix step 0 failed with the missing-file error).
- `Test-DqixRomCheckpoint.ps1`: PASS, 53 checks.
- `Test-DqixStageWiringCandidates.ps1`: PASS, 31 checks.
- `Test-DqixStageWiringTwoD.ps1`: PASS, 46 checks.
- `Test-DqixUniversalInventory.ps1`: PASS, 1016 checks (34 synthetic entries).
- `Test-DqixResourcePackages.ps1`: PASS, 17 checks.
- `Test-DqixPreparationContracts.ps1`: PASS, 35 checks.
- `Test-DqixPreparationIncremental.ps1`: PASS, 631 checks.
- `Test-DqixTestRegistry.ps1`: PASS, 3146 checks (276 scripts, 13 drivers, 144 gate suites,
  5 unverified); gate suite count remains 144 (`ExpectedSuiteCount = 144` in
  `ci/Run-DqixPipeline.ps1`).
- Synthetic smoke checks for `Export-Dqix2D.ps1` and `Get-DqixTextureCandidates.ps1` described
  in section 3; exit 0 and build-relative output with no absolute paths.
- **Real-checkpoint parity suites skipped:** `Test-DqixTextureCandidates.ps1` (SKIP) and
  `Test-DqixCheckpointStage.ps1` (SKIP). They are not passes.

Recorded CI/Master gate evidence for the integrated validation fixes (provided with the
directive, not rerun locally in this pass):

- Pipeline `3221394732`: gate passed in 416.1 s.
- Pipeline `3221610646`: gate passed in 451.1 s.
- Gate suite count is 144; local full-gate run was deliberately not done to keep the PC quiet for
  the Master's validation.

## 6. What was NOT run / Remaining

- **Planned:** real-ROM clean-build equivalence rerun on the new canonical head (no real-ROM
  preparation or two clean builds were started; this needs the quiet PC and the Master's real-ROM
  validation).
- **Not run:** real-checkpoint suites that need a prepared workspace:
  `Test-DqixTextureCandidates.ps1` (SKIP without a prepared `TEXTURE_2D` workspace under
  `DQIX_DATA`),   `Test-DqixCheckpointStage.ps1` (SKIP without a prepared `TEXTURE_LIBRARY` and
  script checkpoint), and `Test-Dqix2D.ps1` (registered `real-checkpoint`, not run; it needs local
  `UNPACKED\data` samples and the prepared-build C# parity block; its last documented pass was
  154 s / 137 assertions on 2026-12-09). The existing parity assertions in
  `Test-DqixTextureCandidates.ps1` and `Test-DqixCheckpointStage.ps1`, and the updated test in
  `Test-Dqix2D.ps1`, therefore still need a prepared-workspace run on the Master's next
  validation.
- **Not run locally:** the full 144-suite gate.
- **Not Integrated:** the `StageManifest`/PS-parity changes are on `work/a2-validation-followup`
  pending review and merge.
- **Note on the manifest regression suite:** `tests/v1-01/Test-DqixPreparationIdentity.ps1` is
  the existing suite that exercises `-WritePreparationManifest` and identity parity, and it is
  not in the 144-suite gate (`Gate: false`), but it is classified `real-checkpoint` and requires
  the Release application to exist before it starts (and rebuilds it twice). A truly
  desktop-build-free regression would need a new lightweight C# compile harness; none exists in
  the non-gate ROM-free suites today.
