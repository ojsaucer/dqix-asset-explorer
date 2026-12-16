# Navigation checkpoint diagnosis (Agent 4, 2026-12-16)

Branch `v1/20-navigation-checkpoint-diag` from `1246cfa`. Product code was not
edited. No exe build, no portable package, no `accept:release`, no tag move, no
merge and no deletions were done for this diagnosis.

## 1. Question and result

`Test-DqixNavigation.ps1` failed on the QA checkpoint copies at assertion 5:

`FAIL: Textures launches with 100 painted thumbnails and real native inspection`

Result: **product defect in `DqixTextureViewer.cs`**. The QA checkpoints are not
stale or incomplete: all QA checkpoint files tested are byte-identical to the
accepted checkpoint and point at the accepted data workspace. The accepted
workspace also fails the same assertion. The test assertion is correct and was
not weakened.

## 2. Reproductions (all on `1246cfa`)

Each run used a fresh temp `TestRoot`; no workspace or artifact was deleted or
modified. Checkpoint and ROM hashes did not change.

| Target | Command | Result |
| --- | --- | --- |
| Accepted workspace | `Test-DqixNavigation.ps1 -Workspace 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f' -TestRoot 'C:\Users\johnn\AppData\Local\Temp\nav-v120-accepted-2'` | Exit 1. `failure.json`: 5 assertions; All Files default and 3 synthetic checks PASS; Textures assertion FAIL. |
| QA copy `a3-acceptance-2026-12-15\ws` | Same suite with `-Workspace 'C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\ws' -TestRoot 'C:\Users\johnn\AppData\Local\Temp\nav-v120-qa-a3-1'` | Exit 1. Same failure at assertion 5 (5 assertions). |
| QA copy `qa-agent4-2026-12-15\ws-copy` | Same suite with `-Workspace 'C:\Users\johnn\Desktop\v1-acceptance\qa-agent4-2026-12-15\ws-copy' -TestRoot 'C:\Users\johnn\AppData\Local\Temp\nav-v120-qa-wscopy-1'` | Exit 1. Same failure at assertion 5 (5 assertions). |

Evidence files:
`C:\Users\johnn\AppData\Local\Temp\nav-v120-accepted-2\failure.json`,
`...\nav-v120-qa-a3-1\failure.json`,
`...\nav-v120-qa-wscopy-1\failure.json`.

Comparison inputs:

| Item | Value |
| --- | --- |
| Accepted checkpoint SHA-256 | `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483` |
| `a3` copy checkpoint SHA-256 | `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483` |
| `ws-copy` checkpoint SHA-256 | `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483` |
| Checkpoint fields | All three declare `DataWorkspace` and `ManifestDirectory` under `...\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` (accepted workspace); `CanonicalAssets` 16026, `Occurrences` 21042, `Status` validated, `ArtifactValidated` true |
| ROM | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, 268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` before and after; hash unchanged. The file has no read-only attribute (`-rw-r--r--`), so reads were read-only by test behavior only. |

The three checkpoints are the same bytes. The QA failures are therefore not
caused by a stale or incomplete QA checkpoint. The accepted workspace fails the
same way, so the common cause is in the viewer or its startup flow.

## 3. Exact cause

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

Why this happens in `DqixTextureViewer.cs` at `1246cfa`:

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

Verdict: this is a critical navigation defect for the release gate ("no
critical navigation defects") and blocks certifying A4-05/A4-13/A4-37 and the
fresh-exe acceptance until fixed in product code. A product fix would make the
initial switch to All Files skip capturing unrendered Textures state, or have
`RestoreSection` rebuild rows when the captured grid is empty. Per instructions,
`DqixTextureViewer.cs` was not edited here.

## 4. Test and test-data decision

- `Test-DqixNavigation.ps1`: **not changed**. Its expected result is correct:
  Textures should show 100 rows and a native inspector after the first click.
  Weakening or skipping the assertion would hide a real defect.
- Test data handling: **not changed**. Checkpoint files and copies are valid,
  identical and bind correctly; the ROM hash is unchanged. No prepared
  workspace or cache was modified.
- `Test-DqixNavigationDpi.ps1`: untouched; PASS, 25 assertions.

## 5. Other checks on this branch

- Pinned SDK Release compile (`C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe
  build src\DqixDesktop\DqixDesktop.csproj -c Release`): Build succeeded,
  0 errors, 11 pre-existing warnings. Exe:
  `src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe`,
  162,816 bytes, SHA-256
  `16f0bb3e3d74c821ad0c723969aefbad4cc6bb0a26aa1364b63d2672a70b6b60`,
  version `1.0.0+uncommitted.1246cfa5098679736755680ba7ba6fb0335bdcee`.
- `Invoke-DqixAcceptance.ps1 -DryRun` on a fresh temp root
  (`C:\Users\johnn\AppData\Local\Temp\dqix-accept-dryrun-v120-1`): **4 passed,
  0 failed** (`A4-03`, `A4-22`, `A4-28`, `A4-38-dry`); `-Version` format, path
  and SHA-256 matched.
- `Test-DqixNavigationDpi.ps1`: PASS, 25 assertions.
- Full local ROM-free gate (`Test-DqixPublicReadiness.ps1` on this branch,
  docs-only changes): **FAIL**, stopped at `Test-DqixHelperDrift.ps1` (exit 1).
  Message: `DqixTextureViewer.cs drifted: the difference between the shipped
  and the compiled copy is not the reviewed difference (now 5186 differing
  line(s) in 235 hunk(s), reviewed 4848 in 227)`. Before the stop, 41 suites
  reported: 38 ran and passed, 1 ran and failed, 2 skipped; 3 skip reports
  (`Test-DqixPreviewBackground`, `Test-DqixNativeCertificate`, and
  `Test-DqixOptionalFonts`). 407 PASS lines were written. This is inherited
  from base `1246cfa`: canonical round 4 synced
  `src/DqixDesktop/DqixTextureViewer.cs` and refreshed
  `tests/workbench/helper-port-drift.json` via `f4d2c3f`, `f35dca9` and
  `fcf8ad4`, which are not in this branch. The suite fails alone on the same
  base. Docs-only changes cannot affect this comparison. No product code or
  drift baseline was changed here.
- Branch pipeline IID 192 (`0a73e7c`, push): **success** at
  `2026-12-16T23:14:51Z` (52 s run, 204 s queued behind other runner jobs).
  Jobs: `docs:check` success 29.5 s (`19059016999`); `smoke:runner` success
  23.0 s (`19059017000`). The branch pipeline has no `test:rom-free-gate` job:
  `.gitlab-ci.yml` runs that job only for tags, `release/v1.0-integration`, the
  default branch and merge requests. The local full gate above was therefore
  run instead; a docs-only follow-up commit after this evidence inherits the
  same light branch pipeline.

## 6. Next action

1. Product owner fixes the empty first Textures visit in `DqixTextureViewer.cs`
   (keep All Files as the default startup section and do not capture an
   unrendered Textures section), then reruns `Test-DqixNavigation.ps1` on the
   accepted workspace and QA copies to get a real PASS.
2. Rerun the ROM-free gate after the product fix; keep the release status
   uncertified and do not build/move `v1.0.0`/run `accept:release` while this
   critical navigation defect is open.
3. Use the fresh-exe command order in
   `docs/workbench/v1-0-acceptance-checklist-2026-12-16-agent4.md` section 2b
   only after the product fix passes.
