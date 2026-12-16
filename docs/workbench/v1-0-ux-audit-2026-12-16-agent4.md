# V1.0 source-level UX audit (Agent 4, 2026-12-16)

Status: source review on branch `v1/18-ux-audit-and-acceptance-ready` from
canonical `add919b5bcd68ae4545c72757e74419bd6472402`. No exe was built, no
GUI was opened, no `accept:release` was run, and Jay's desktop, accepted
workspace and ROM were not touched. Line numbers refer to this branch after
the small fixes in section 1.

## 1. Fixed in this branch

| ID | Defect | Files / lines | Fix |
| --- | --- | --- | --- |
| F1 | Opening an All Files row for model/animation/audio/sequence/text copied the row into `%TEMP%\dqix-open\<guid>`, not the workspace Staging folder the code comment promised, and crash leftovers were not swept. | `src/DqixDesktop/DqixTextureViewer.cs:2889-2893` (`StageExternalMember`), callers `:2419, :2527, :2695, :2746, :2791`; `StageMember` `:2343-2357` | Member staging now uses `DqixRuntimeLayout.NewStage("members")` under the configured workspace root (`<workspace>\Staging\members\<guid>`); test hosts without a configured root keep the library's `Staging\members`. The startup `SweepStaging` removes crash leftovers. |
| F2 | Audio/sequence member open added the staging folder to `stagedMembers` only after `AudioBrowser.OpenFile`; a throw leaked the folder for the rest of the session. | `src/DqixDesktop/DqixTextureViewer.cs:2964-2968` (`DispatchMemberFile`) | `AudioBrowser.OpenFile` is wrapped; a failure calls `ReleaseStage(directory)` and rethrows. |
| F3 | The self-test map-export step created `%TEMP%\dqix-selftest-map-export-<8hex>` (or the LocalAppData fallback), recorded its files, and never removed it. | `src/DqixDesktop/DqixTextureViewer.cs:4133-4168` (`MapExportSteps`) | The folder is deleted after the file list is captured; the self-test detail says `cleanup: removed after capture` or names any leftover. |
| F4 | In shell/headless modes a corrupt checkpoint or missing workspace threw out of `Run`, printed a stack trace and returned 1 instead of the documented plain refusal with exit 2. | `src/DqixDesktop/Program.cs:365-380` (`MainCore` catch) | Headless `IOException`/`UnauthorizedAccessException`/`InvalidDataException` go through `Refuse` (plain sentence, exit 2, stack only in workspace `Diagnostics\refusal.txt`); `InvalidOperationException` and `Refusal` are printed without a stack. Windowed behavior is unchanged. |
| F5 | The no-workspace message claimed the app "never writes to AppData or to the system TEMP folder", while the documented fatal fallback writes `%LOCALAPPDATA%\DQIXAssetExplorer\Diagnostics\startup-error.txt` when no workspace exists. | `src/DqixDesktop/Program.cs:835-849` (`Open`); fallback `:119-140` (`Fatal`) | The sentence now says data stays in the workspace and names the no-workspace crash-log fallback. |

## 2. Real defects still open

These are real behavior/containment defects or release-plan conflicts. They
need an owner decision or a larger change than this low-risk pass.

| ID | Defect | Files / lines | Acceptance impact | Suggested next step |
| --- | --- | --- | --- | --- |
| R1 | Choosing a workspace through the first-run folder picker writes `workspace.json` (`Kind: dqix-last-workspace`) **beside the exe** to remember the choice. This conflicts with "no settings or state files beside the executable" and with A4-02/A4-38 if the folder picker is used. Launching with `-Workspace` (or `DQIX_WORKSPACE`) does not write this file. | `src/DqixDesktop/Program.cs:883-895` (`RecordWorkspace`); `src/DqixDesktop/Workspace/WorkspaceLocator.cs:37-60, 64-111` | A4-02, A4-38, directive | Prefer `-Workspace` in acceptance and the launcher shortcut; document the picker record in the install doc. Decide whether to remove the beside-exe record (and ask every launch) or keep it as an explicit, signed-off exception. |
| R2 | `DqixExportBasket` stages a basket in `<destination>.partial-<id>` beside the selected folder, outside the user-chosen folder. A successful commit removes it, but a hard kill leaves it until the next export to the same destination calls `Recover`. | `DqixExportRules.cs:125-199` (`Create` `:152-167`, `Commit` `:203`, `Recover` `:176-199`); only caller `DqixGameplayData.cs:525` | A4-23, A4-27 | Stage in `<workspace>\Staging`, then move into the chosen folder (same-volume check), or document the sibling temporary folder and add startup cleanup. |
| R3 | Only the exact ROM file is protected. The ROM's parent folder is not a protected root, so an export into the folder that holds the ROM can succeed when the ROM sits outside the workspace, app folder and build folder. | `src/DqixDesktop/Program.cs:3941-3952` (`ProtectExports`, `ProtectFile(romPath)` `:3951`); `DqixExportRules.cs:65-78`; `DqixResourceAccess.cs:143-156` | A4-24 ("exports into the ROM folder ... refused") | Decide whether to protect `Path.GetDirectoryName(romPath)` as well. That would also block choosing Desktop/Documents as an export folder when the ROM is stored there, so it needs an explicit rule and tests. |
| R4 | Viewer preferences have two stores. `Save(bool dark, bool mapAreaAutoSelect)` writes theme to `workspace.json` when present and then **always** writes the legacy `viewer-preferences.json`; `Load` reads the legacy file first and overrides only `DarkMode` from `workspace.json`. `MapAreaAutoSelect` is not in `workspace.json`, so an adopted workspace without the legacy file loses that preference. | `src/DqixDesktop/DqixTextureViewer.cs:8905-9045` (`Load`, `Save` `:9010` and `:9029`, `WriteFile` `:9045`); `src/DqixDesktop/Workspace/WorkspaceContract.cs:208-230` (`ReadDarkMode`, `StoreDarkMode`) | A4-28, A4-32, settings consistency | Extend `workspace.json` preferences to hold `MapAreaAutoSelect` and stop writing the legacy file when the workspace contract store succeeds; or keep one documented store. |
| R5 | Windowed corrupt-checkpoint startup still shows the generic "DQIX Asset Explorer could not start" dialog and exits 1, not the plain refusal sentence/exit 2 that the headless path now gives. | `src/DqixDesktop/Program.cs:365-387` (non-headless branch) | A4-03 on-screen wording/exit code | Route the same known refusal types to a plain windowed message and exit 2, or narrow A4-03's wording to accept the plain error dialog. Do not claim A4-03 windowed pass without observing it. |
| R6 | The saved shell `Section` is stored in `shell-layout.json` but every launch forces **All Files** in `Shown`; `RestoreShellPlace` keeps the saved section for reference only. | `src/DqixDesktop/DqixTextureViewer.cs:6101` (`Shown`), `:6201` (`CaptureShellLayout`), `:6338` (`RestoreShellPlace`); `src/DqixDesktop/Shell/DqixShellLayout.cs:24, 44, 92, 112` | A4-06 (record behavior, or mismatch if restore is expected) | Confirm with Jay whether All Files on every launch is the intended default. If yes, document it in the plan; if no, restore the saved section only when it is still valid. |

Residual self-test note: when system `%TEMP%` is inside a protected root, the
self-test fallback still uses `%LOCALAPPDATA%\DQIXAssetExplorer\self-test`
(`src/DqixDesktop/DqixTextureViewer.cs:4133-4136`). The created export folder is
now removed after capture, but the fallback path itself remains outside the
workspace and should be recorded as the documented self-test exception in
A4-22/A4-23.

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
| C9 | Terminology alternates between "workspace", "prepared workspace", "data workspace" and "Workspace used" across startup, All Files and Diagnostics messages. | `src/DqixDesktop/Program.cs:229, 849`; `src/DqixDesktop/Shell/AllFilesPage.cs:1302` | Messages are individually clear and name the path; no functional issue. Keep consistent in future copy edits. |

## 4. Requirement-area review

| Area | Result | Evidence / findings |
| --- | --- | --- |
| Startup and default All Files | Default All Files works by construction: `Shown` navigates to All Files (`DqixTextureViewer.cs:6101`) and `NavigateSection` calls `AllFilesBrowser.EnsureLoaded()` (`:1904`). Missing workspace is refused before any window (`Program.cs:227-233`). | R1, R5, R6, C5 |
| Viewer navigation consistency (back/close, panel opens, control names) | Non-modal sections keep their state; left navigation and menu route to existing panels (`OpenFamily` and `OpenMember`, `DqixTextureViewer.cs:2405-2427`). All Files unsupported rows return a precise `No panel for this format yet (...)` (`AllFilesPage.cs:1902-1928`); no generic fallback. | C2, C3, C4; F1, F2 |
| Loading and error states | All Files loads on a worker with progress/status and a Cancel button (`AllFilesPage.cs:1396, 1439, 1469, 1976-2067`); window `Guard` shows `ERROR:` status plus an error dialog (`DqixTextureViewer.cs:7061`); Movies/Animations wrap their export handlers (`MoviesPage.cs:110-112`). | F4, F5, R5 |
| Empty states with useful text | Missing inventory names the exact expected path and workspace and offers `Build inventory...` only with a ROM in the session (`AllFilesPage.cs:1297-1348`); no search matches shows `No entry matches the current scope and filters.` (`:1606`); empty Symbols and attachment failures have explicit reasons (`DqixTextureViewer.cs:2304, 6805-6807`). | C2, C5 |
| Export destination behavior | All exporters use `DqixExportRules`; protected roots are registered at startup (`Program.cs:3941-3952`), destinations must be local with no reparse point, existing files/folders are refused, and user destinations are named in status. Self-test temp export is now cleaned. | R2, R3, C6, C7 |
| Temp file locations and cleanup | Member copies now use workspace `Staging\members` (F1) and are released on success/close/failure (F2); map self-test export is cleaned (F3); startup sweeps `Staging` (`Workspace/RuntimeLayout.cs` `SweepStaging`); Movies stage inside `<workspace>\Staging\movies` (`DqixMovieTools.cs:62-72, 414-440`). Self-test LocalAppData fallback remains when TEMP is protected. | F1-F3, R2, residual note |
| Settings/state files on first launch | No installer; workspace resolution order is explicit (`WorkspaceLocator.cs:113-159`). With `-Workspace` no file is written beside the exe. Folder-picker selection writes `workspace.json` beside the exe (R1). Runtime writes go inside the workspace; crash log fallback is documented. | R1, R4 |
| Terminology consistency | Product title, `Battle UI`/`Symbols`, extra sections and workspace wording are readable but inconsistent (C1-C4, C9). Existing tests lock two legacy names, so they are recorded as cosmetic/plan mismatches rather than silently renamed. | C1-C4, C9 |

## 5. Checks run for this task

- `Test-DqixExportDestination.ps1`: PASS (24 export destination checks).
- `Test-DqixNavigation.ps1`: FAIL on the local checkout because the script
  expects a real checkpoint under `DQIX_DATA/...` that is absent; this is an
  environment/data prerequisite failure, not a code failure. Not counted as a
  pass.
- `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -p:TargetFramework=net5.0-windows`:
  attempted as a compile check with the only local SDK (5.0.301). The build
  reached compilation of the changed files and failed only on two pre-existing
  `Environment.ProcessPath` references (`WorkspaceLocator.cs:40`,
  `Program.cs:2637`), which net5 does not have. The pinned SDK for this repo is
  10.0.405 (`ci/Run-DqixPipeline.ps1:42`), not installed here. No compile pass
  is claimed for the full WinForms exe in this environment; the fixed files
  need the pinned SDK build/check before handoff.
- The PowerShell test suite compiles root `DqixTextureViewer.cs`, while the
  WinForms exe compiles `src/DqixDesktop/DqixTextureViewer.cs`; the local
  viewer fixes F1-F3 are therefore compile-checked only through the attempted
  real project build above, not by the root-source test scripts.
