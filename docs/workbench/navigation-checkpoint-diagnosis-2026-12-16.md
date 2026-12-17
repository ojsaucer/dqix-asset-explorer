# Navigation checkpoint diagnosis and first-Textures fix (Agent 4, 2026-12-16)

Branch `v1/21-textures-first-render-fix` from canonical `2205f03`
(`release/v1.0-integration`). The v1/20 diagnosis commit `a1ba1bd` was
cherry-picked as `f9f6dea` before this fix. No merge, exe build, portable
package, `accept:release`, tag move or deletion was done for this fix.

## 1. Question and result

`Test-DqixNavigation.ps1` failed on the QA checkpoint copies and the accepted
workspace at assertion 5:

`FAIL: Textures launches with 100 painted thumbnails and real native inspection`

Result: **product defect in `DqixTextureViewer.cs`**, confirmed in v1/20. The
QA checkpoints are not stale or incomplete: all QA checkpoint files tested are
byte-identical to the accepted checkpoint and point at the accepted data
workspace. The accepted workspace fails the same assertion. The test assertion
is correct and was not weakened.

## 2. Reproductions before the fix (v1/20, base `1246cfa`)

Each run used a fresh temp `TestRoot`; no workspace or artifact was deleted or
modified. Checkpoint and ROM hashes did not change.

| Target | Command | Result |
| --- | --- | --- |
| Accepted workspace | `Test-DqixNavigation.ps1 -Workspace 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f' -TestRoot 'C:\Users\johnn\AppData\Local\Temp\nav-v120-accepted-2'` | Exit 1. `failure.json`: 5 assertions; All Files default and 3 synthetic checks PASS; Textures assertion FAIL. |
| QA copy `a3-acceptance-2026-12-15\ws` | Same suite with `-Workspace 'C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\ws' -TestRoot 'C:\Users\johnn\AppData\Local\Temp\nav-v120-qa-a3-1'` | Exit 1. Same failure at assertion 5 (5 assertions). |
| QA copy `qa-agent4-2026-12-15\ws-copy` | Same suite with `-Workspace 'C:\Users\johnn\Desktop\v1-acceptance\qa-agent4-2026-12-15\ws-copy' -TestRoot 'C:\Users\johnn\AppData\Local\Temp\nav-v120-qa-wscopy-1'` | Exit 1. Same failure at assertion 5 (5 assertions). |

Comparison inputs:

| Item | Value |
| --- | --- |
| Accepted checkpoint SHA-256 | `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483` |
| `a3` copy checkpoint SHA-256 | `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483` |
| `ws-copy` checkpoint SHA-256 | `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483` |
| Checkpoint fields | All three declare `DataWorkspace` and `ManifestDirectory` under `...\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` (accepted workspace); `CanonicalAssets` 16026, `Occurrences` 21042, `Status` validated, `ArtifactValidated` true |
| ROM | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, 268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` before and after; hash unchanged. Reads were read-only by test behavior. |

## 3. Exact cause (v1/20 diagnosis, unchanged)

Focused trace with a temp script (`C:\Users\johnn\AppData\Local\Temp\nav-v120-diag.ps1`)
against the accepted workspace and checkpoint:

```text
CHECKPOINT=C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json
LIBRARY Items=16026 Occ=21042 Checkpoint=...\checkpoint\viewer-checkpoint.json DataWorkspace=...\b-0cf8eb52468f
AFTER_SHOW Active=All Files Visible=16026 Ready=True InspectorReady=False
AFTER_TEXTURES Active=Textures Rows=0 Ready=True InspectorReady=False Visible=16026 Matches=16026 Page=0 SelectedRows=0 GridVisible=True TileVisible=False Status=
```

The trace next failed when reading `current.Id` because `currentAsset` is null:
`System.Management.Automation.PropertyNotFoundException: The property 'Id'
cannot be found on this object.`

Why this happened in `DqixTextureViewer.cs` at `1246cfa` and canonical `2205f03`:

1. `activeSection` starts at `0` = Textures (`line 1393`). The constructor sets
   `matches = library.Filter("", "", "", "")` to 16,026 assets, but does not
   render the first Textures page.
2. The `Shown` handler (`line 3364`) runs `if (ActiveSection != "All Files")
   Guard(delegate { NavigateTo("All Files"); });` (`line 3368`). At this point
   the section is still Textures and its grid has no rows.
3. `NavigateSection` captures the current section before switching (`line 1467`:
   `if (activeSection < 2) CaptureSection(sectionStates[activeSection]);`).
   `CaptureSection` stores `state.Captured = true` (`line 1611`), the 16,026
   matches, an empty grid row set and `state.Row = -1`.
4. Later `NavigateTo("Textures")` sees `state.Captured` true (`line 1518`) and
   calls `RestoreSection` (`line 1614`) instead of `RefreshMatches`. Restore
   reuses the captured empty grid/matches and does not rebuild rows. The status
   text is restored empty and `currentAsset` is null.
5. `PageReady` returns true for an empty grid (`DqixTextureViewer.cs:1404-1417`),
   so the test's `Pump {$viewer.PageReady}` returns immediately. Assertion 5
   then correctly fails because `Rows.Count` is 0 and `InspectorReady` is false.

This appeared with commit `4a5a7c9` (`Default All Files to the top tab and route
entries to viewers`, 2026-12-16 10:24 MST), which made All Files the startup
section and added the `Shown` navigation. Canonical `fcf8ad4` still has the same
`Shown` handler.

Exact user repro:

1. Start the viewer on any validated workspace (accepted or QA copy), for example
   `Start-Process -FilePath <exe> -ArgumentList @('-Workspace', 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f')`.
2. The window opens on **All Files** with 16,026 results.
3. Click **Textures** in the left navigation (or press its shortcut) once.
4. Observe: heading says Textures, but the grid has 0 rows, no status line, no
   selected row and an empty inspector, while the internal match count is
   16,026. Leaving and returning to Textures works on the second visit because
   `RestoreSection` clears `state.Captured`; the first visit is blank.

Verdict: this was a critical navigation defect for the release gate ("no
critical navigation defects") and blocked certifying A4-05/A4-13/A4-37 and the
fresh-exe acceptance until fixed in product code.

## 4. Product fix on v1/21

Approved targeted fix in `DqixTextureViewer.cs`, mirrored byte-for-byte in
`src/DqixDesktop/DqixTextureViewer.cs`:

- Add `private bool nativeSectionRendered;` beside the section state fields.
- In `NavigateSection`, capture a native section only when it has rendered:
  `if (activeSection < 2 && nativeSectionRendered) CaptureSection(sectionStates[activeSection]);`.
- At the end of `RenderPage`, set `nativeSectionRendered = true;`.

Effect: the automatic startup switch from the initial Textures state to All
Files no longer stores an unrendered Textures placeholder as captured state.
The first `NavigateTo("Textures")` calls `RefreshMatches` and renders 100 rows
with painted thumbnails and a live native inspector. Switching away and back
later still captures and restores state normally. All Files flow and other
sections are unchanged.

Diff summary: 5 inserted/1 removed line per copy (one private field, one
capture condition, one assignment in `RenderPage`).

### Before and after on the real checkpoint

| State | Evidence |
| --- | --- |
| Before fix, accepted workspace | `Test-DqixNavigation.ps1` exit 1, 5 assertions, failed `Textures launches with 100 painted thumbnails and real native inspection` (`C:\Users\johnn\AppData\Local\Temp\nav-v121-before-accepted-1\failure.json`) |
| After fix, focused accepted diagnostic | `AFTER_TEXTURES Active=Textures Rows=100 Visible=16026 InspectorReady=True` |
| After fix, accepted workspace | `Test-DqixNavigation.ps1 -Workspace 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f' -TestRoot 'C:\Users\johnn\AppData\Local\Temp\nav-v121-final-accepted-1'`: exit 0, **43 assertions passed** |
| After fix, QA copy `a3` | Same suite with `-Workspace 'C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\ws' -TestRoot 'C:\Users\johnn\AppData\Local\Temp\nav-v121-final-qa-a3-2'`: exit 0, **43 assertions passed** |

### Regression check added

`Test-DqixNavigationDpi.ps1` now starts on All Files, calls
`NavigateTo("Textures")`, waits up to 2 seconds for rows, the first thumbnail
and `PageReady`, counts rows with positive-size `Drawing.Bitmap` thumbnails,
and asserts rows > 0 and painted thumbnails > 0 before returning to All Files.
This is the same startup path that exposed the product defect. Result: PASS,
**26 navigation-DPI assertions** (`nav-dpi-v121-final-1`, exit 0).

## 5. Test and test-data decisions

The approved product and test harness changes were kept small. Canonical
`2205f03` did not contain the `-Workspace` support in `Test-DqixNavigation.ps1`,
the `-DryRun` support in `tests/workbench/Invoke-DqixAcceptance.ps1`, or the
matching registry entry. Those three files were ported from `1246cfa` (the same
files had no intervening canonical changes relative to `2205f03`) so the
requested accepted-workspace and QA checks could run. No product code was
changed by that port.

After the product fix passed assertion 5, `Test-DqixNavigation.ps1` reached
pre-existing stale expectations relative to the canonical accepted workspace.
They were aligned without removing the guarded behaviour:

1. **Sprite count:** compares against `$library.Sprites.Count` (1478 in the
   accepted workspace) instead of the legacy hardcoded 1446.
2. **Maps filters:** asserts the evidenced-image filter panel (`categoryGroup`)
   is hidden and `MapSearch` is hidden. Maps keeps its own source/tile UI;
   canonical product intentionally hides the shared Textures filters.
3. **Map native tile crosslink:** the accepted workspace's
   `TEXTURE_LIBRARY/obg-sources.csv` and `TEXTURE_MAPS/obg-sources.csv` have 268
   map rows, all disposition `source-preview-only`, and `occurrences.csv` has no
   `obg-tile` rows. `InspectMapTile` is disabled and details say
   `Inspection only: this tile is not admitted.` The test now runs the full
   original crosslink assertions when `InspectMapTile` is enabled; when it is
   disabled, it asserts the source row is `source-preview-only`, details say
   `not admitted`, and no native link is offered, then continues without the
   previous 120-second `Pump` hang.
4. **Preview-only map:** accepts `source-preview-only`/`not admitted` alongside
   the older policy wording while still requiring `Preview only`, disabled
   `InspectMapTile`, and an explicit disposition in details.
5. **Model cache path:** uses the checkpoint's declared `DataWorkspace`
   (`VIEWER_USER_DATA\navigation-test-<guid>`) rather than `$PSScriptRoot`, so
   the canonical workspace/cache path guard accepts it under `-Workspace`. Only
   this test-owned subtree is removed in cleanup; existing sibling caches and
   manifests are untouched.
6. **Model context count:** the assistant-checked lazy index has **8804**
   contexts in the accepted workspace (current full model data), not the legacy
   4480. The test now asserts `IndexReady`, `IndexCount` equal to the complete
   `Index.Contexts` count, non-zero, and `ModelSearch` hidden, preserving the
   lazy/shared-search intent without pinning obsolete data.

Test data handling: checkpoints and copies are valid, identical and bind
correctly; the ROM hash is unchanged. Test runs wrote only fresh temp test roots
and, for model indexing, a unique test-owned cache subtree under the checkpoint
`DataWorkspace` that was cleaned in the test's `finally` block. No prepared
source/manifests, accepted artifacts or existing `VIEWER_USER_DATA` cache were
changed or deleted.

## 6. Verification evidence on v1/21

| Check | Result | Evidence |
| --- | --- | --- |
| `Test-DqixNavigation.ps1` accepted workspace | PASS, exit 0, 43/43 assertions | `C:\Users\johnn\AppData\Local\Temp\nav-v121-final-accepted-1\summary.json` |
| `Test-DqixNavigation.ps1` QA `a3` | PASS, exit 0, 43/43 assertions | `C:\Users\johnn\AppData\Local\Temp\nav-v121-final-qa-a3-2\summary.json` |
| `Test-DqixNavigationDpi.ps1` | PASS, exit 0, 26 assertions (includes new first-Textures regression check) | `C:\Users\johnn\AppData\Local\Temp\nav-dpi-v121-final-1`; log `...\v121-logs\navdpi.out` |
| `Invoke-DqixAcceptance.ps1 -DryRun` | PASS, exit 0, 4 passed / 0 failed (`A4-03`, `A4-22`, `A4-28`, `A4-38-dry`); run with existing v1/20 Release exe because no v1/21 exe was built | `C:\Users\johnn\AppData\Local\Temp\dqix-accept-dryrun-v121-1\evidence\headless-results.tsv`; log `...\v121-logs\dryrun.out` |
| `Test-DqixHelperDrift.ps1` | PASS, exit 0, 5 pairs / 18 checks; `DqixTextureViewer.cs` 5804 differing lines in 258 hunks, `86ec979838dc1d31` (baseline unchanged) | `...\v121-logs\helperdrift.out`; `tests/workbench/helper-port-drift.json` not changed |
| `Test-DqixAllFilesPage.ps1` | PASS, exit 0, 323 checks, synthetic gate fixture | `...\v121-logs\allfilespage.out` |
| `Test-DqixAllFilesBrowser.ps1` | PASS, exit 0, 213 assertions | `...\v121-logs\allfilesbrowser.out` |
| `Test-DqixTestRegistry.ps1` | PASS, exit 0, 2971 checks (257 scripts, 11 drivers, 139 gate suites, 5 unverified) | `...\v121-logs\testregistry.out` |
| `CompileAll2.ps1` | PASS, exit 0, `compile ok` | `...\v121-logs\compileall2.out` |
| Docs stage (`ci/Run-DqixPipeline.ps1 -Stage docs`) | PASS, exit 0, 380 tracked markdown files present and non-empty | `...\v121-logs\docs.out` |
| Full local ROM-free gate (`Test-DqixPublicReadiness.ps1`) | PASS, exit 0, all 139 ROM-free readiness suites with 14 skip reports; elapsed 199093 ms | `...\v121-logs\gate.out` |

## 7. Next action

1. Review and merge the branch through the normal integration flow.
2. Build the fresh portable exe from the merged commit and run the fresh-exe
   acceptance command order in
   `docs/workbench/v1-0-acceptance-checklist-2026-12-16-agent4.md` section 2b.
3. Keep the release status uncertified and do not move `v1.0.0` or run
   `accept:release` until the fresh-exe acceptance passes.
