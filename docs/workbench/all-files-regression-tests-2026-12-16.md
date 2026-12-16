# All Files regression test results, 2026-12-16

Branch `v1/17-allfiles-routing-audit` (base `2e1ce88` + merged `v1/16-viewer-wiring` `eb4d652` as `a46bcb1`).
All commands run from `C:\Users\johnn\Desktop\dqix-wt\v1-07` on Windows with Windows PowerShell 5.1 `-STA`.

## Results

| Check | Command | Result |
| --- | --- | --- |
| Release build | `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release --nologo` | exit 0; 0 errors, 11 warnings (existing warnings) |
| All Files browser | `powershell -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixAllFilesBrowser.ps1` | exit 0; **213 assertions passed** |
| All Files page (synthetic) | `powershell -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixAllFilesPage.ps1` | exit 0; **PASS: 316 checks** |
| Navigation DPI | `powershell -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixNavigationDpi.ps1` | exit 0; **25 navigation-DPI assertions passed** |
| Test registry | `powershell -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixTestRegistry.ps1` | exit 0; **PASS: 2973 checks** (257 scripts, 11 drivers, 139 gate suites, 5 unverified) |
| All Files page (real data) | `Test-DqixAllFilesPage.ps1 -Inventory <real> -Workspace <ref> -Rom <rom>` | **not passed**; see note below |
| Navigation (checkpoint) | `Test-DqixNavigation.ps1` | **not run**; needs external `TEXTURE_LIBRARY_V2.work/.../viewer-checkpoint.json` not in this worktree |

## New checks added in this branch

### `Test-DqixAllFilesBrowser.ps1` (213 assertions)

- Fresh-build `MemberIndexReady` exactly-once test: creates a new temp workspace with `pack.gp2`, no cache, subscribes to `MemberIndexReady`, calls `LoadMemberIndex`, pumps the UI thread, and asserts the event count is exactly 1 and `MemberIndexBuilding` is false. This test proves the duplicate call removed from `DqixAllFilesBrowser.cs` was a real duplicate event.
- Existing cached/stale/cancel member-index tests still pass.

### `Test-DqixAllFilesPage.ps1` (316 checks synthetic)

- Sort control present in `ControlReport()` and `RequiredControls`; default `SortValue` is `Inventory order`.
- `Name A-Z`: visible count unchanged; page rows ordered by `OriginalFilename` (case-insensitive ordinal).
- Filter + sort: category `model` filter keeps `VisibleCount == CategoryModel` and rows remain name-ordered.
- `ResetFilters()` keeps the chosen sort order and restores all rows.
- `Path A-Z`: page rows ordered by `OriginalPath`.
- `Size large to small` and `Size small to large`: page rows ordered by `Size`.
- `Inventory order`: restores original entry order (`CurrentPageRows()[0].ResourceId == Inventory.Entries[0].ResourceId`).
- Keyboard: `Enter` in `AllFilesList.OnKeyDown` invokes the shell `OpenHandler` for the selected row and marks the key handled.
- Selection: `SelectedIndex = 0` + `SetSelected(1, true)` returns both rows from `SelectedRows()` in page order.
- Routing coverage gate: `Test-CoverageRoute` checked **53 matrix rows across 27 families and 28 inventory families** through `DqixAllFilesRoute`; all passed. The gate proves routing only, not viewer loading.

## Real-data page test note

The real-data run loaded the real inventory (104,031 entries; independent scan: unknown 8,574, wrapper-only 504, refused 309, CountOffset containers 5 with 85 children) and then stopped at the existing startup-check assertion:

`FAIL: Valid workspace keeps the lazy placeholder at startup check`

Cause: the test creates a fresh `AllFilesPage`, calls `SetWorkspace($Workspace)` and `SetRomPath($Rom)` but not `SetInventoryPath($Inventory)`, then calls `CheckInventoryAtStartup()`. The reference workspace does not contain the default `UNIVERSAL_INVENTORY\universal-inventory.json` (the real inventory is supplied externally from `v1-acceptance\...\inv-run1`), so the page correctly reports the missing default inventory instead of the lazy placeholder. This is a test-harness assumption for the external-inventory real mode, not a product regression; the synthetic mode passes all 316 checks. No workspace or ROM files were changed.

## Not run

- `accept:release` (forbidden by role instructions).
- Exe build/package (not requested).
- GUI clicks/screenshots (headless tests only).
- `Test-DqixNavigation.ps1` (needs external checkpoint file not present in worktree).
- `Test-DqixGameplayData.ps1` (no changes to `DqixGameplayData.cs` in this branch).
- External font probe (needs private `FONT_MASK_LIBRARY`).
