# Texture library toolbar row and View menu placement (2026-12-23)

Worktree: `work/q1h-library-toolbar` (Agent 1), base `release/v1.0-integration` at `1655da0e93d2`.
Version stays 0.8.0. No "1.0" text was added.

Follow-up from Jay: on the texture library page the Search field, the Mode button and the Details
button move onto the toolbar row that starts with Inspector and Focus preview; Grid layout and
Dark mode leave the toolbar and live only in the View menu, with check marks that show their
current on/off state.

## What changed

All code changes are in `src/DqixDesktop/DqixTextureViewer.cs`.

1. **One toolbar row.** The toolbar is now a wrapping flow row (`MainToolbar`) of painted buttons
   in the same style as the merged model-viewer button work (`DqixModelButton` /
   `DqixModelButtonGroup`). The row order is:
   `Inspector | Focus preview | Export | Refresh | Search [box] | Mode: Explore | Details`.
   - The Search label and box, the Mode button (`Mode: Explore` / `Mode: Research`) and the
     Details button (`Details` / `Hide details`) were moved out of the filter row and the
     inspector heading onto this row.
   - Buttons share one height and one width per group (Inspector + Focus preview; Export +
     Refresh; Mode + Details). Only an active state is filled: Inspector, Focus preview and
     Details fill while on.
   - The filter row below keeps only Category, Subcategory and Source. The inspector heading keeps
     its section title and "Back to All Files".
   - `Export` opens the same five export items as a menu below the button.
   - The row wraps to a second line when the window is too narrow for its content.
2. **Grid layout and Dark theme only in the View menu.** The Grid layout and Dark mode check
   boxes were removed from the page. The View menu keeps `Grid layout` (`ViewGridLayout`) and
   `Dark theme` (`ViewDarkTheme`); each check mark is read from the live state (`gridLayout`,
   `theme.IsDark`). The check mark follows a menu click and a change made outside the menu.
   Details, Focus preview and Inspector panel keep their View menu items too.
3. **Unchanged:** viewer drawing, playback, sorting, filtering, the six-menu structure, the 2D
   hide-images submenu, the single status strip and the helper-port layout.

Tests and records updated with the code:

- New `scripts/Test-DqixLibraryToolbar.ps1` (synthetic fixture, no checkpoint) and its entry in
  `tests/registry.json`.
- `scripts/Test-DqixDarkMode.ps1`, `scripts/Test-DqixNavigationDpi.ps1`,
  `scripts/Test-DqixViewerShellBinding.ps1` and `scripts/Test-DqixResearchNavigationAcceptance.ps1`
  now drive Dark theme / Grid layout through the View menu items instead of the removed check boxes.
- `tests/workbench/helper-port-drift.json` regenerated with `-EmitBaseline` for the new
  `DqixTextureViewer.cs` hash (bytes, lines and SHA256 changed; `HistoricDrift` kept).
- `docs/workbench/DQIX-VIEWER-README.md`: the Dark mode and Grid layout paragraphs now name the
  View menu items.

## Screenshots

`screenshots/` holds the same texture library page, real ws-a2 checkpoint, taken with
`PrintWindow` on the real window:

| File | Window |
| --- | --- |
| `texture-library-100-before.png`, `texture-library-100-after.png` | 1500x900 at 100% |
| `texture-library-150-before.png`, `texture-library-150-after.png` | 1920x1080 at 150% (controls scaled 1.5x) |
| `texture-library-narrow-before.png`, `texture-library-narrow-after.png` | 980x650 at 100% |

`screenshots/` also holds four built-exe self-test shots on the real 1920x1080 desktop:
`selftest-textures-1366x768-after.png`, `selftest-textures-1920x1080-after.png`,
`selftest-textures-1920x1080-dark-after.png` and `selftest-view-menu-dark-after.png`
(the View menu in dark mode, with check marks on Dark theme and Inspector panel).

"Before" is base `1655da0e93d2`; "after" is this branch. In the before shots the toolbar row
holds Inspector, Focus preview, Grid layout, Dark mode, Export and Refresh, the Search box and
Mode button sit on a second row, and Details sits beside the inspector heading. In the after
shots all of them are on one row, the filter row holds only the three catalogue filters, and the
grid follows it directly. At 980x650 the Details button wraps to a second line.

## Test results

Run in a fresh `powershell.exe -NoProfile -STA` process on this branch. Logs are in `logs/`.

On the base, the new suite also fails the Form.Scale 125% narrow check: the old layout left
only 134 px of the texture preview on screen at the minimum window.

| Suite | Result |
| --- | --- |
| Release build (`dotnet build -c Release`) | 0 errors |
| Test-DqixLibraryToolbar (new) | PASS: 25 passed, 0 failed |
| Test-DqixLibraryToolbar on base (copy run in the master worktree) | FAIL: 5 passed, 20 failed (`logs/Test-DqixLibraryToolbar-before-master.txt`) |
| Test-DqixDarkMode | PASS: 35 assertions |
| Test-DqixNavigationDpi | PASS: 33 assertions |
| Test-DqixViewerShellBinding | PASS: 65 checks |
| Test-DqixViewerPolish | PASS: 43 checks |
| Test-DqixResearchNavigationAcceptance | PASS: 69 checks, findings 0 |
| Test-DqixHelperDrift | PASS: 65 checks |
| Test-DqixTestRegistry | PASS: 3187 checks |
| Test-DqixTextureViewer | FAIL: `Category filter uses evidenced alias roles` (script line 44) with the ws-a2 checkpoint; same failure on base `1655da0e93d2` with the same checkpoint, before the UI part runs, so the menu-based assertions I updated were not reached. Not a regression |
| Built exe `-SelfTest` (ws-a2 workspace) | PASS: 50 passed, 0 failed, 1 skipped (Models texture binding, no `-Model`; not a pass) - `logs/selftest-report.txt` |

## Scope notes

- Font-size changes and `Form.Scale` in the suite and in the after screenshots are layout
  simulations, not a physical 125% / 150% monitor run. The 100% / narrow screenshots are at the
  desktop's real DPI.
- The before screenshots were taken by running a scratch script from this worktree against the
  master worktree (`-RepoRoot`), with no file placed in the master worktree. The before run of
  the new suite used a temporary copy of the script in the master worktree `scripts/`; it was
  deleted afterwards and the master worktree is clean again.
- Scratch output stays under the untracked `q1h-work/` folder, and the suite keeps its run
  directory in the system temp folder (removed or left in temp, never in the repository).
