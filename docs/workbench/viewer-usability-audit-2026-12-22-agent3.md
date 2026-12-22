# Existing Viewer Usability Audit — v1.0 (Agent 3)

Date: 2026-12-22
Branch: `work/q3-viewer-usability` from `release/v1.0-integration` at `d740c2c` (version 0.8.0)
Scope: existing asset viewers only (All Files, Text, Gameplay/typed rows, Package, Game font,
Movies, Audio, Symbols, Animations, export and navigation shared by them).

## Method and evidence limits

- Findings come from **code review** of the sources named in the table and from **headless test
  runs** (Windows PowerShell 5.1 `-STA`, compiled through `CompileAll2.ps1`).
- **No real-screen look was available to this agent.** Every item marked "needs Jay's screen" was
  not watched in the running desktop app. No timing was measured inside the window; the only
  wall-clock numbers are headless test-suite run times in the Measurements section.
- The stock 145-suite gate was not run. Relevant gate suites were run; a few need the real
  prepared workspace or ROM and are named below.

## Prioritized audit

Levels: Critical = broken functionality, incorrect output or data loss; High = major usability or
performance problem; Medium = noticeable inconvenience or inconsistency; Low = cosmetic.

| ID | Level | Viewer / category | Evidence | User impact | Status |
|----|-------|-------------------|----------|-------------|--------|
| C-1 | Critical | Text / export | `DqixTextBrowser.ExportTableTo` at `d740c2c` passed `SelectedTablePath` to `DqixTextActions.Export`; for a packaged table that value is the key `package!member`, not a file (`src/DqixDesktop/DqixTextureViewer.cs` ~11478-11499; `src/DqixDesktop/DqixModelResources.cs` `Export` ~8944). `Export` calls `File.ReadAllBytes(path)` → `FileNotFoundException`; the button click was not guarded. | "Export UTF-8 + JSON..." fails for every packaged text table (All Files → Text). CSV export worked because it used the parsed table. | **Fixed** |
| C-2 | Critical | Package, Game font / tests (gate) | `aa79e18` made `DqixPackagePanel.ShowSelected` load on a `BackgroundWorker` (`src/DqixDesktop/DqixTextureViewer.cs` ~12518-12555) but the suites assert synchronously. Baseline `d740c2c` (`master` worktree) fails `Test-DqixViewerPolish.ps1`: "Package panel lists the synthetic NARC" (`PackageCount=1`, `MemberCount=0`, status "Loading - reading pack.narc..."); `Test-DqixPackageFontViews.ps1` fails at line 35 (`SelectedPackage.Signature` on null under StrictMode). | Two gate suites cannot pass on canonical release; package/font-panel regression coverage is not running. | **Fixed in tests** (pump window messages); font section of `Test-DqixPackageFontViews` not verified locally (see Limitations) |
| H-1 | High | Gameplay / typed rows / export | `DqixGameplayGrid.ExportAsync` exported all `loaded` rows although the comment said "Writes the rows that are shown" (`DqixGameplayData.cs` ~224 at `d740c2c`); the family filter and search in `ApplyView` were ignored. The export button called `ExportAsync` without `try/catch`, and an empty shown set or busy worker threw `InvalidOperationException` out of the click handler. | Users export rows they filtered out; an export click can fail with no in-panel message. | **Fixed** |
| H-2 | High | Text / navigation and controls | `ProcessCmdKey` handled Ctrl+F only for All Files (index 8) and otherwise focused the shared `search` box (`src/DqixDesktop/DqixTextureViewer.cs` ~2686 at `d740c2c`), which is hidden for sections after index 6; Text (index 9) has its own `TextSearch` box. | Ctrl+F does nothing visible on Text (and other sections with no search box). | **Fixed** |
| M-1 | Medium | Text / empty state | `ScanSummary` (used by `LoadFromDirectory` and `LoadFromDirectoryAsync`) printed "Text: 0 table(s), 0 menu-order string(s), 0 in file order..." with no folder and no mention of what was looked for; a scan that found only unparseable candidates buried the refused count in that row of zeros. | An empty or refused Text scan does not tell the user where it looked or why nothing is listed. | **Fixed** |
| M-2 | Medium | Movies / export | `MoviesPage.ExportSelected` (`src/DqixDesktop/Shell/MoviesPage.cs` ~475-493) uses `SaveFileDialog` with the default `OverwritePrompt = true`, then `DqixMovieTools.ExportMp4` calls `DqixExportRules.RequireNewFile` (`DqixMovieTools.cs` ~419-420), which refuses an existing file. | The user confirms overwriting a file, then the export is refused. Needs Jay's screen to confirm the dialog flow. | Open |
| M-3 | Medium | All Files / responsiveness | `searchBox.TextChanged` calls `ApplyFilters()` directly with no debounce (`src/DqixDesktop/Shell/AllFilesPage.cs` 1156); `ApplyFilters` loops every `inventory.Entries` row on the UI thread (1659-1700). The default section is All Files and the inventory is large (104,031 entries on the reference inventory). | Typing in the main search filters the whole inventory on every keystroke; possible typing lag. Not timed in the app; needs Jay's screen/timing. | Open |
| M-4 | Medium | All Files / navigation | `ResetFilters` (1354-1371) clears filters but not the separate `AllFilesSortOrder` choice (control listed at 1218); `RenderPage` (1747-1768) resets `currentRow`, details text and hex preview on every page change or filter change. | "Reset filters" leaves a non-default sort; paging or filtering loses the inspected row and its details. Needs Jay's screen to judge. | Open |
| M-5 | Medium | Text / search and selection | Loose tables are keyed and labelled by file name only (`TableItem(Path.GetFileName(path), path)` in `LoadFromDirectory` / `OpenFile`); `SelectTable` matches the first item with that label (11353-11362). Two `str_*.bin` with the same name in different folders are indistinguishable by name. | Selecting a table by name can open the other file's table; users cannot tell duplicates apart in the list. | Open |
| M-6 | Medium | Export folder / destination | `DqixExportFolder.Start` / `Usable` (`src/DqixDesktop/DqixTextureViewer.cs` 1582-1600) rejects paths under the workspace, so the export folder picker never offers the workspace `Exports` area (prior finding C6). | Users must pick a folder outside the workspace for every export. | Open (path rule; not changed) |
| L-1 | Low | Gameplay / status | Load reports `refused + " table file(s) refused."` (`DqixGameplayData.cs` 153, 217) and then `ShowRows` overwrites `summary.Text` (322-323). | The refused-table count disappears immediately; a partial load looks complete. | Open |
| L-2 | Low | Preview export (shared) / feedback | `src/DqixDesktop/DqixTextureViewer.cs` 10197 and 10210 show "Preview export is not wired for Scripts yet." / "...for this section yet." | A visible button leads to a placeholder message. | Open |
| L-3 | Low | Sections without a search box / controls | After H-2 the Ctrl+F key is still consumed (returns true) when no visible search box exists; nothing happens visibly. | Cosmetic; no feedback for an unavailable shortcut. | Open |

Related test-environment notes (not product defects): `Test-DqixTextMenuOrder.ps1` and
`Test-DqixPackageFontViews.ps1` expect a prepared `DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f`
folder beside the test; `Test-DqixDialogueText.ps1` defaults to `%TEMP%\v1-acceptance\ws4` and was
run with `-Workspace` against the accepted read-only workspace; `Test-DqixContainerNavigation.ps1`
needs real inventory, workspace and ROM and was not run.

## Fixes implemented in this branch

1. **Packaged text export (C-1)** — `src/DqixDesktop/DqixModelResources.cs`: new
   `DqixTextActions.ExportTable(DqixTextTable table, string stem, string destination)` validates
   table, stem and destination with the same rules as `Export`, then shares one `WriteTable`
   writer. `Export(path, destination)` now validates destination, reads the file and calls
   `WriteTable`. `src/DqixDesktop/DqixTextureViewer.cs`: `DqixTextBrowser.ExportTableTo` uses the
   already parsed `SelectedTable()` when the selected path is not a file (package member); the
   output stem is the member file name without its extension (`TableExportStem`, fallback
   `table`). Both Text export button clicks are wrapped by `GuardedExport`, which writes
   `"Text export refused: " + message` to the status line. The existing "Select a text table
   first." refusal is unchanged.
2. **Gameplay export follows shown rows (H-1)** — `DqixGameplayData.cs`: new public
   `DqixGameplayGrid.ShownRows()` applies the family filter, the search box and the row cap;
   `ApplyView` and `ExportAsync` both use it. `ExportAsync` still refuses when nothing is loaded
   and now refuses with a clear message when the filter/search leave no shown rows; the export
   button catches refusal and writes `"Gameplay export refused: " + message` to the summary.
3. **Text empty state (M-1)** — `ScanSummary` takes the scanned root; with zero tables it says
   `Text: no str_*.bin or *.mes text tables were found under "<root>".` or, when candidates were
   refused, `Text: no readable text table under "<root>"; N candidate file(s) were refused (they
   do not parse as a text table).`
4. **Ctrl+F target (H-2)** — `DqixTextureViewer.FocusSearchForActiveSection()` focuses
   `AllFilesSearch` on All Files, `TextBrowser.FocusSearch()` (`TextSearch`) on Text, the shared
   search box when it is visible, and returns false when no visible search box exists.
   `ProcessCmdKey` calls it for Ctrl+F. `DqixTextBrowser.FocusSearch()` focuses and selects the
   Text search box text.
5. **Gate test repair (C-2)** — `Test-DqixViewerPolish.ps1` and `Test-DqixPackageFontViews.ps1`
   pump window messages (`Application.DoEvents`) until the package panel worker has listed the
   chosen package, as the real message loop does. No product code changed for this item.

## Tests

Modified suites (no new test scripts; `tests/registry.json` counts unchanged):

- `Test-DqixViewerPolish.ps1`: package pump; loose text export writes `.txt/.json/.csv` with the
  readable string; a synthetic NARC member `str_member.bin` is parsed through the real
  `DqixArchiveMemberActions.Members` reader on the worker, selected and exported through
  `ExportTableTo` (three files, member text present); empty Text scan message; refused-only Text
  scan message; Ctrl+F (`ProcessCmdKey` through a small test helper, and
  `FocusSearchForActiveSection`) on Text, Audio (none) and Textures (shared box). 43 checks.
- `Test-DqixGameplayData.ps1`: grid `ShowRows` row count with no filter; family filter limits
  `ShownRows()` and `RowCount`; search narrows it to one row; `ExportAsync` CSV has only the
  header plus the filtered row; export with no shown rows is refused with the new message.
  45 checks.
- `Test-DqixPackageFontViews.ps1`: pumps after `SelectPackage('font_lv5.gp2')` and
  `SelectPackage('path.gp2')`.
- `tests/workbench/helper-port-drift.json`: regenerated with
  `Test-DqixHelperDrift.ps1 -EmitBaseline` for the two changed single-source helpers
  (`DqixTextureViewer.cs`, `DqixModelResources.cs`).

Executed (Windows PowerShell 5.1 `-STA`, shared PC with other agents and Agent 4 coverage run
active; wall-clock, `DQIX_COMPILE_CACHE` warm; not a quiet-machine measurement):

| Suite | Result | Time |
|-------|--------|------|
| `Test-DqixViewerPolish.ps1` | PASS, 43 checks | 14 s |
| `Test-DqixGameplayData.ps1` | PASS, 45 checks | 3 s |
| `Test-DqixHelperDrift.ps1` | PASS, 65 checks | 8 s |
| `Test-DqixExportSafety.ps1` | PASS, 22 assertions | 2 s |
| `Test-DqixExportDestination.ps1` | PASS, 33 checks | 2 s |
| `Test-DqixModelAutoLoad.ps1` | PASS, 262 checks | 15 s |
| `Test-DqixNavigationDpi.ps1` | PASS | 36 s |
| `Test-DqixTestRegistry.ps1` | PASS, 3175 checks | 6 s |
| `Test-DqixTextMenuOrder.ps1` (with local `DQIX_DATA` present) | PASS, 33 assertions | 2 s |
| `Test-DqixDialogueText.ps1 -Workspace <accepted ws-a2 build>` | PASS, 80 assertions | ~2 min (background) |
| `Test-DqixPackageFontViews.ps1` | FAIL in section 3 (font panel) locally: `DqixGameFont.ReadBank` rejects a reparse-point path; the only `DQIX_DATA` here lives in another checkout and was reached through a temporary junction. Package section passed. | 6 s |

Baseline evidence: `Test-DqixViewerPolish.ps1` run in the untouched `dqix-wt/master` worktree
(`d740c2c`) fails at "Package panel lists the synthetic NARC" before the pump fix.

## Known limitations and remaining work

- No real-screen/GUI observation: empty state, Ctrl+F focus, status-line refusals and the
  Gameplay grid were verified headlessly only. The visible layout/behaviour needs Jay's screen.
- `Test-DqixPackageFontViews.ps1` section 3 and `Test-DqixContainerNavigation.ps1` were not
  verified locally (see notes above).
- Open audit items M-2 to M-6 and L-1 to L-3 remain unfixed.
- No exe was built (build only on Jay's request).
