# V1.0 source-level UX audit (Agent 4, 2026-12-16)

Status: source review on branch `v1/18-ux-audit-and-acceptance-ready` from
canonical `add919b5bcd68ae4545c72757e74419bd6472402`. The first pass is commit
`086a107`; the second pass `d2c82bc` closes R1, R2, R4 and R5 and records R6
as intended per Jay; the third pass implements the R3 decision (protect the
ROM's parent folder and the exact ROM when the ROM is named by `-RomPath` or
`-Prepare`) and adds permanent regression tests for R1-R5. No exe was built
or packaged, no GUI was opened, no `accept:release` was run, and Jay's
desktop, accepted workspace and ROM were not modified. Line numbers refer to
this branch after the third-pass edits.

Release compile verified with the pinned .NET 10 SDK at
`C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe` (SDK `10.0.405`):
`dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release` succeeded with
0 errors and 11 pre-existing warnings. The first-pass compile-check limit
(local SDK 5.0.301) is resolved.

## 1. Fixed in this branch

| ID | Defect | Files / lines | Fix |
| --- | --- | --- | --- |
| F1 | Opening an All Files row for model/animation/audio/sequence/text copied the row into `%TEMP%\dqix-open\<guid>`, not the workspace Staging folder the code comment promised, and crash leftovers were not swept. | `src/DqixDesktop/DqixTextureViewer.cs:2889-2893` (`StageExternalMember`), callers `:2419, :2527, :2695, :2746, :2791`; `StageMember` `:2343-2357` | Member staging now uses `DqixRuntimeLayout.NewStage("members")` under the configured workspace root (`<workspace>\Staging\members\<guid>`); test hosts without a configured root keep the library's `Staging\members`. The startup `SweepStaging` removes crash leftovers. |
| F2 | Audio/sequence member open added the staging folder to `stagedMembers` only after `AudioBrowser.OpenFile`; a throw leaked the folder for the rest of the session. | `src/DqixDesktop/DqixTextureViewer.cs:2964-2968` (`DispatchMemberFile`) | `AudioBrowser.OpenFile` is wrapped; a failure calls `ReleaseStage(directory)` and rethrows. |
| F3 | The self-test map-export step created `%TEMP%\dqix-selftest-map-export-<8hex>` (or the LocalAppData fallback), recorded its files, and never removed it. | `src/DqixDesktop/DqixTextureViewer.cs:4133-4168` (`MapExportSteps`) | The folder is deleted after the file list is captured; the self-test detail says `cleanup: removed after capture` or names any leftover. |
| F4 | Missing workspace, corrupt checkpoint/JSON or an IO error in shell modes threw out of `Run` and printed a stack trace with exit 1. The first pass missed `System.Text.Json.JsonException`, so malformed checkpoint JSON still fell through to the generic trace path. | `src/DqixDesktop/Program.cs:389-414` (`MainCore` catch), `:35-62` (`RefusalSentence`), `:64-92` (`SayRefusal` / `WriteRefusalFile`) | Headless `Refusal`, privacy refusal, `InvalidOperationException`, `IOException`, `UnauthorizedAccessException`, `InvalidDataException` and `System.Text.Json.JsonException` now print one plain sentence and exit 2. The stack detail goes only to workspace `Diagnostics\refusal.txt` when a workspace is configured. Verified against the compiled Release exe with missing workspace and corrupt JSON checkpoint: exit 2, plain sentence, no stack, `refusal.txt` written. |
| F5 | The no-workspace message claimed the app "never writes to AppData or to the system TEMP folder", while the documented fatal fallback writes `%LOCALAPPDATA%\DQIXAssetExplorer\Diagnostics\startup-error.txt` when no workspace exists. | `src/DqixDesktop/Program.cs:866-880` (`Open`); fallback `:143-172` (`Fatal`) | The sentence now says data stays in the workspace and names the documented `%LOCALAPPDATA%\DQIXAssetExplorer` record/crash-log folder. |
| F6 (R1) | Choosing a workspace through the first-run folder picker wrote `workspace.json` (`Kind: dqix-last-workspace`) beside the exe to remember the choice. | `src/DqixDesktop/Workspace/WorkspaceLocator.cs:64-96` (`UserDataFolder`, `ReadSavedWorkspace`), `:124-146` (`WriteRecord`), `:192` (`Resolve`); `src/DqixDesktop/Program.cs:914-928` (`RecordWorkspace`), `:469` (`RestartInsideWorkspace`), `:880` (message) | The picker now writes `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json`, never beside the exe. `ReadSavedWorkspace` reads the user-data record first and still reads an existing beside-exe `workspace.json` record when no user-data record is present. A read-only app folder no longer loses the choice. If the user-data folder cannot take the record, the app says so once and the workspace still opens. |
| F7 (R2) | `DqixExportBasket` stages `<destination>.partial-<id>` beside the destination; a hard kill could leave it until a later retry of that destination. | `DqixExportRules.cs:153-166` (`Create`), `:177-201` (`Recover`) | `Create` now sweeps stale partial folders for that destination immediately after the containment check, before the existing-destination/file refusal checks. Every next export or retry for that destination removes the stale attempt, even when the destination itself now exists. Other destinations and folders without a matching journal are still left alone. No startup disk scan was added: destination parents are not known at startup, and scanning arbitrary folders would be unsafe. A hard-kill partial still exists until the next attempt for that destination; that is the documented smaller-safe behavior. |
| F8 (R5) | Windowed corrupt-checkpoint startup showed the generic "DQIX Asset Explorer could not start" dialog and exited 1 instead of the plain refusal sentence and exit code 2. | `src/DqixDesktop/Program.cs:389-414` (`MainCore` catch), `:87-92` (`ShowWindowedRefusal`), `:72-82` (`WriteRefusalFile`) | Known startup refusals (the same set as headless, including malformed checkpoint JSON) now show the same plain wrapped sentence in one dialog (`ShowWindowedRefusal`, title `DQIX Asset Explorer`, warning icon) and return exit code 2 after the person clicks OK. The stack detail goes to workspace `Diagnostics\refusal.txt`, not the dialog. Unknown defects still use the generic error dialog and exit 1. Headless corrupt-checkpoint behavior was verified with the compiled Release exe; the windowed dialog was compiled but not visually run because it is modal and no observer/click was allowed. |
| F9 (R4) | Viewer preferences had two stores; `MapAreaAutoSelect` existed only in legacy `viewer-preferences.json`, so an adopted workspace without the legacy file lost it. | `src/DqixDesktop/Workspace/WorkspaceContract.cs:237-304` (`ReadPreferences`, `StorePreferences`, `SetPreferences`, `SetBoolInObject`); `src/DqixDesktop/DqixTextureViewer.cs:8928-8935` (load), `:9012-9035` (`Save`), `:8976` (`Load`), `:9037` (`WriteFile`) | Added an additive optional `MapAreaAutoSelect` field to the existing `workspace.json` `Preferences` section (schema stays 1; old builds ignore the field and existing fields keep their bytes). `DqixViewerPreferences` still reads the legacy file first for upgrades, then overlays any values present in `workspace.json`. `Save(dark)` and `Save(dark, MapAreaAutoSelect)` write both settings once to `workspace.json` when the store succeeds; the legacy file is written only as a fallback when the workspace store is unavailable. Existing preferences stay readable. Root `DqixTextureViewer.cs` (the test helper) has no workspace integration and was not changed; exe behavior is compile-checked plus contract-level tested. |
| F10 (R3) | Only the exact ROM file was protected, and only when `-RomPath` named it; the ROM's containing folder could be an export destination, and `-Prepare` did not register the ROM at all. | `DqixExportRules.cs:40-53` (`ProtectRom`); `src/DqixDesktop/Program.cs:3972-3987` (`ProtectExports`), callers `:592, :1089, :1244, :3577`; `:4059-4064` (`PrepareRom`); `DqixResourceAccess.cs:143-156` | Per Master/Jay decision, `ProtectRom` registers the exact ROM file (`ProtectFile`) and its containing folder (`ProtectFolder`); `ProtectExports` now takes `args` and registers both `-RomPath` and `-Prepare` through `ProtectRom`. Destinations equal to or below the ROM parent folder are refused as protected locations; other folders on the same drive stay allowed; the workspace `Exports` folder keeps its allow precedence. A ROM directly in a drive root protects only the exact file. |

## 2. R3 decision implemented (no open UX defect)

Master/Jay chose the safe option: protect the ROM's parent folder as an export
destination, and only that folder, while keeping exact-ROM protection as it is.

- `DqixExportRules.ProtectRom` (`DqixExportRules.cs:40-53`) registers the exact
  ROM file with `ProtectFile(full)` and its containing folder with
  `ProtectFolder(parent)`. `ProtectFolder` covers that folder and paths below
  it through `Inside`; other folders on the same drive are not protected. A
  ROM placed directly in a drive root protects only the exact file, so the
  whole drive is not blocked.
- `Program.ProtectExports` (`src/DqixDesktop/Program.cs:3972-3987`) now takes
  the startup `args` and calls `ProtectRom` for both `-RomPath` and `-Prepare`
  when present. All four callers (`:592, :1089, :1244, :3577`) pass `args`, so
  both ROM spellings reach the same protection path. The existing protection
  of the workspace, `VIEWER_USER_DATA`, application folder, prepared build and
  exact ROM is unchanged; `<workspace>\Exports` keeps its allowed-folder
  precedence before protected roots.
- Result: with `-RomPath <rom>` or `-Prepare <rom>`, an export to the exact ROM
  file or to any destination equal to or below the ROM's parent folder is
  refused as a protected location naming the guard path; a sibling folder on
  the same drive remains an allowed destination unless it is inside another
  protected root. Without either ROM argument, no ROM folder is registered.
- Permanent regression coverage: `Test-DqixExportDestination.ps1` checks exact
  ROM refusal, parent-folder refusal, nested-folder and basket refusal, an
  allowed sibling folder on the same drive, no folder creation on refusal, and
  that `ProtectExports` wires both `-RomPath` and `-Prepare` through
  `ProtectRom`.

Residual self-test note: when system `%TEMP%` is inside a protected root, the
self-test fallback still uses `%LOCALAPPDATA%\DQIXAssetExplorer\self-test`
(`src/DqixDesktop/DqixTextureViewer.cs:4133-4136`). The created export folder is
now removed after capture, but the fallback path itself remains outside the
workspace and should be recorded as the documented self-test exception in
A4-22/A4-23.

## 2b. Intended behavior (not a defect)

- **R6 — All Files default:** Jay directed that All Files is the default tab
  going forward. `Shown` navigates to All Files on every launch
  (`src/DqixDesktop/DqixTextureViewer.cs:6101`), while `shell-layout.json`
  still records the last section for reference (`CaptureShellLayout` `:6201`,
  `RestoreShellPlace` `:6338`; `Shell/DqixShellLayout.cs:24, 44, 92, 112`).
  No code change. A4-05/A4-06 record the forced All Files default as intended,
  not as a UX defect.

## 3. Cosmetic notes (no behavior change made)

| ID | Note | Files / lines | Why it is left |
| --- | --- | --- | --- |
| C1 | Window title still says `DQIX private library - original images and previews`, not the product name `DQIX Asset Explorer`. | `src/DqixDesktop/DqixTextureViewer.cs:5463` | Existing tests assert the legacy title (`Test-DqixLauncherTimingProbe.ps1:63`, `Test-DqixPortableStartup.ps1:72`); renaming needs a planned test/plan update. |
| C2 | Navigation calls the Symbols family `Battle UI` (`SectionSymbols` label, `SymbolTab`, heading and empty-state text), while `SectionNames` and the plan call it `Symbols`. | `src/DqixDesktop/DqixTextureViewer.cs:1650-1653` (`SectionNames`), `:2288` (tab), `:6543` (nav), `:2304` (empty state), heading in `NavigateSection` | Existing tests expect `Battle UI` (`Test-DqixSymbols.ps1:208-211`, `Test-DqixNavigationDpi.ps1:80`); a terminology pass must update tests and plan together. |
| C3 | Four reachable navigation families (`Gameplay`, `Packages`, `Game fonts`, `Research`) are absent from the 12-name `SectionNames` list and from A4-13's navigation vocabulary list. | `src/DqixDesktop/DqixTextureViewer.cs:1650-1653`, `:6550-6553` (nav), `:6615-6621` (menu) | They are real, working destinations; the plan's vocabulary list should include them, or the product should rename/merge them in a deliberate later change. |
| C4 | Panel/tab names differ slightly from navigation names: `Maps` vs `Maps (derived preview)`, `Fonts` vs `Game fonts` for the package bank, `Packages` and `Research` appear as inspector tabs. | `src/DqixDesktop/DqixTextureViewer.cs:4875, 4888, 4899, 5671` | Readable in context; consistent controls exist. Note for the visual review A4-13/A4-16. |
| C5 | All Files still shows `All Files: open this tab to load universal-inventory.json...` before the first load even though it is the default active section. `Shown` triggers load on first open, and the tests assert the lazy placeholder before load. | `src/DqixDesktop/Shell/AllFilesPage.cs:1084`; `src/DqixDesktop/DqixTextureViewer.cs:6101, 1904`; `Test-DqixAllFilesPage.ps1:668, 752` | The message is replaced by the real catalog/loading status as soon as `EnsureLoaded` runs; changing it would require updating the lazy-load tests for no behavior gain. |
| C6 | Export folder default suggestion falls back to Documents or Desktop when the remembered folder is unusable; the workspace `Exports` folder is not offered as the default. | `src/DqixDesktop/DqixTextureViewer.cs:1415-1450` (`DqixExportFolder`) | It is only a suggested path for the folder dialog; the user still chooses, and protected roots are refused. Consider workspace `Exports` as the future default. |
| C7 | `MoviesPage` and `AnimationsPage` use `SaveFileDialog` (which can prompt to overwrite) before the exporter's own `RequireNewFile` refusal. A confirmed overwrite is still refused by the exporter. | `src/DqixDesktop/Shell/MoviesPage.cs:428-445`; `src/DqixDesktop/Shell/AnimationsPage.cs:465-476`; `DqixModelResources.cs:2573-2578` | No overwrite occurs; the second refusal is safe but the double prompt is a UX polish item. |
| C8 | All Files batch extraction keeps completed files and writes the manifest when cancelled, with no `INCOMPLETE.txt`; the status counts report cancellation. | `src/DqixDesktop/Shell/AllFilesPage.cs:787-790, 856-861, 2060-2067` | Documented and tested (`Test-DqixAllFilesPage.ps1:1023-1064`); the manifest lists only written files, so it stays honest. A4-19/A4-27 should record the observed kept files. |
| C9 | Terminology alternates between "workspace", "prepared workspace", "data workspace" and "Workspace used" across startup, All Files and Diagnostics messages. | `src/DqixDesktop/Program.cs:880`; `src/DqixDesktop/Shell/AllFilesPage.cs:1302` | Messages are individually clear and name the path; no functional issue. Keep consistent in future copy edits. |

## 4. Requirement-area review

| Area | Result | Evidence / findings |
| --- | --- | --- |
| Startup and default All Files | Default All Files works by construction: `Shown` navigates to All Files (`DqixTextureViewer.cs:6101`) and `NavigateSection` calls `AllFilesBrowser.EnsureLoaded()` (`:1904`). Missing workspace is refused before any window (`Program.cs:866-880`). The forced All Files default is intended (R6). | R1, R5 fixed; R6 intended; C5 |
| Viewer navigation consistency (back/close, panel opens, control names) | Non-modal sections keep their state; left navigation and menu route to existing panels (`OpenFamily` and `OpenMember`, `DqixTextureViewer.cs:2405-2427`). All Files unsupported rows return a precise `No panel for this format yet (...)` (`AllFilesPage.cs:1902-1928`); no generic fallback. | C2, C3, C4; F1, F2 |
| Loading and error states | All Files loads on a worker with progress/status and a Cancel button (`AllFilesPage.cs:1396, 1439, 1469, 1976-2067`); window `Guard` shows `ERROR:` status plus an error dialog (`DqixTextureViewer.cs:7061`); Movies/Animations wrap their export handlers (`MoviesPage.cs:110-112`). Startup corrupt-checkpoint/JSON failures now use plain refusal sentences with exit 2 in both headless and windowed paths. | F4, F5, F8; R5 fixed |
| Empty states with useful text | Missing inventory names the exact expected path and workspace and offers `Build inventory...` only with a ROM in the session (`AllFilesPage.cs:1297-1348`); no search matches shows `No entry matches the current scope and filters.` (`:1606`); empty Symbols and attachment failures have explicit reasons (`DqixTextureViewer.cs:2304, 6805-6807`). | C2, C5 |
| Export destination behavior | All exporters use `DqixExportRules`; protected roots are registered at startup (`Program.cs:3972-3987`), destinations must be local with no reparse point, existing files/folders are refused, and user destinations are named in status. Self-test temp export is now cleaned. Basket stale partial folders are swept on the next export attempt for that destination (`DqixExportRules.cs:159-160`). The ROM file and its parent folder are protected when named by `-RomPath` or `-Prepare` (`DqixExportRules.cs:40-53`); other folders on the same drive stay usable. | R2, R3 fixed; C6, C7 |
| Temp file locations and cleanup | Member copies now use workspace `Staging\members` (F1) and are released on success/close/failure (F2); map self-test export is cleaned (F3); startup sweeps `Staging` (`Workspace/RuntimeLayout.cs` `SweepStaging`); Movies stage inside `<workspace>\Staging\movies` (`DqixMovieTools.cs:62-72, 414-440`). Basket sibling partials are swept on the next export attempt (F7). Self-test LocalAppData fallback remains when TEMP is protected. | F1-F3, F7; residual note |
| Settings/state files on first launch | No installer; workspace resolution order is explicit (`WorkspaceLocator.cs:192`, `ReadSavedWorkspace` `:84-96`). Folder-picker selection writes `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json`, never beside the exe; an older beside-exe record is still read if present (F6). Viewer preferences use `workspace.json` `Preferences` for both fields with legacy fallback (F9); crash log fallback is documented. Permanent contract and locator tests cover the record shape, fallback and preferences. | R1, R4 fixed |
| Terminology consistency | Product title, `Battle UI`/`Symbols`, extra sections and workspace wording are readable but inconsistent (C1-C4, C9). Existing tests lock two legacy names, so they are recorded as cosmetic/plan mismatches rather than silently renamed. | C1-C4, C9 |

## 5. Checks run for this task

- Pinned SDK Release compile:
  `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release`
  (SDK `10.0.405`): Build succeeded, 0 errors, 11 pre-existing warnings
  (NU1510, CS0657, CS0108, CS8073, WFO0003). Re-run after the
  `JsonException` refusal fix: succeeded, 0 errors, 11 warnings. Re-run after
  the R3 parent-folder protection and testability changes: succeeded, 0 errors,
  11 warnings.
- First-pass checks: `Test-DqixExportDestination.ps1` PASS (24 checks);
  `Test-DqixAllFilesPage.ps1` PASS (305 synthetic checks); docs stage PASS
  (372 tracked markdown files); PowerShell parser syntax check for
  `tests/workbench/Invoke-DqixAcceptance.ps1` PASS.
- Second-pass focused checks:
  - `Test-DqixExportDestination.ps1`: PASS, 24 checks.
  - `Test-DqixExportSafety.ps1`: PASS, 22 assertions.
  - `tests/v1-01/Test-DqixExportBasket.ps1`: PASS, 90 checks.
  - `Test-DqixAllFilesPage.ps1`: PASS, 305 checks.
  - `Test-DqixDarkMode.ps1`: PASS, 33 assertions.
  - `Test-DqixMapAreaAutoSelect.ps1`: PASS, 25 assertions.
  - Ad-hoc R2 check (compiled helper class, temporary folder): existing-destination
    retry sweeps its stale partial folder while leaving another destination's
    partial and the existing destination file untouched; PASS (4 checks).
  - Ad-hoc R1 check (temporary .NET 10 harness with `WorkspaceLocator.cs`,
    `RuntimeLayout.cs`, `WorkspaceContract.cs`, `AtomicFile.cs` and
    `DqixJsonSerializer.cs`): user-data folder is under LocalAppData, WriteRecord
    to a chosen folder, ReadRecord of the old beside-exe record, ReadSavedWorkspace
    fallback and Resolve use of an existing beside-exe record, empty-folder
    refusal; PASS (7 checks).
  - Ad-hoc R4 check (compiled `WorkspaceContract.cs` + `AtomicFile.cs`, temporary
    workspace): adding/reading/updating both fields in `workspace.json`
    `Preferences`, valid JSON, preserved contract fields, schema-2 and missing
    file refusal; PASS (11 checks).
  - Compiled Release exe headless check: missing workspace -> exit 2, plain
    sentence, no stack; malformed checkpoint JSON -> exit 2, plain sentence, no
    stack, workspace `Diagnostics\refusal.txt` written; PASS (7 checks).
  - `Test-DqixNavigation.ps1`: FAIL before exercising changed code because the
    real checkpoint under `DQIX_DATA/...` is absent on this checkout;
    environment prerequisite failure, not a pass.
- Third-pass R3 and permanent regression checks:
  - `Test-DqixExportDestination.ps1`: PASS, 33 checks (was 24; +9 R3 rules and
    `ProtectExports` wiring).
  - `tests/v1-01/Test-DqixExportBasket.ps1`: PASS, 99 checks (was 90; +9 R2
    retry-sweep checks for existing folder/file destinations, other destinations'
    partials and untouched files).
  - `tests/v1-01/Test-DqixWorkspaceContract.ps1`: PASS, 99 checks (was 73; +26
    checks for R1 user-data record shape/fallback and R4 optional `Preferences`
    fields/legacy fallback; the real workspace section ran read-only).
  - `Test-DqixExportSafety.ps1`: PASS, 22 assertions (unchanged).
  - `Test-DqixAllFilesPage.ps1`: PASS, 305 checks (unchanged).
  - `Test-DqixDarkMode.ps1`: PASS, 33 assertions (unchanged).
  - `Test-DqixMapAreaAutoSelect.ps1`: PASS, 25 assertions (unchanged).
  - `tests/qa/Check-DqixRefusalWording.ps1` against the compiled Release exe
    and synthetic model: PASS, 5 of 5 cases (F-05a, F-05b, F-07, R5a missing
    workspace, R5b corrupt checkpoint); `tests/qa/DqixRefusalCases.ps1` gained
    R5a/R5b and its skipped-case argument bug was fixed.
  - Docs stage: PASS (372 tracked markdown files).
- Permanent coverage now in focused scripts: R2 in
  `Test-DqixExportBasket.ps1`; R3 in `Test-DqixExportDestination.ps1`;
  R1 and R4 contract/locator checks in `Test-DqixWorkspaceContract.ps1`;
  R5 headless refusal checks in `tests/qa/DqixRefusalCases.ps1` (run by
  `Check-DqixRefusalWording.ps1`, with the existing A4-03 runner check); legacy
  viewer preference compatibility remains covered by
  `Test-DqixDarkMode.ps1` and `Test-DqixMapAreaAutoSelect.ps1`.
- Still only ad-hoc or not run: R1 folder-picker UI and the windowed R5 dialog
  need a window click/observer and were not observed; the existing ad-hoc
  Release exe headless proof remains historical evidence. Still needs the
  fresh portable exe and Jay's screen: A4-03 windowed refusal, A4-24 on-screen
  protected-destination attempts (including ROM parent folder), the remaining
  checklist on-screen items, and the full acceptance runner.
- No clean-environment run, no portable-exe package, no GUI run, no
  `accept:release`, no tag move.
