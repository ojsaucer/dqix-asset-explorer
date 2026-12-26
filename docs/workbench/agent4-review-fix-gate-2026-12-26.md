# Agent 4 gate run of Agent 1 review fixes (0c188f1)

Date: 26 December 2026. Branch: `work/agent4-review-qa-2026-12-26`.
Scope: merge Agent 1's fix commit `0c188f1` (`work/agent1-review-fixes-2026-12-26`, based on
`3ba3821f`), run the 12 regression tests from
`tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1`, run Agent 1's two new proof scripts,
and check the new preview counts by arithmetic. Only `tests/agent4/**` and this
`docs/workbench/agent4-*` file were written. No production source, probe, verifier, ledger
builder, registry or `release/v1.0-integration` was changed. Nothing was pushed.

## Merge

`git merge --no-ff 0c188f1` made `d4b6dce` with no conflicts. Agent 1's 11 files and Agent
4's docs and tests are both kept. Branch stayed `work/agent4-review-qa-2026-12-26`.

## Regression result (12 tests, one per finding)

Command (Windows PowerShell 5.1, `-STA`, compile cache reused):

```
DQIX_COMPILE_CACHE=<temp>\dqix-a4-merge-0c188f1\compile-cache \
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 \
  -TestRoot <temp>\dqix-a4-merge-0c188f1
```

Result: `RESULT total=12 pass=4 fail=8`, exit 1.

| Test | 3ba3821f | 0c188f1 | Detail on 0c188f1 |
| --- | --- | --- | --- |
| 1.1 | FAIL | FAIL | `InventoryBuilder` is still the env-only ROM lookup |
| 1.2 | FAIL | FAIL | zero-row cache that promises 1 member is accepted |
| 1.3 | FAIL | FAIL | mismatched-byte hex read returns bytes; no SHA refusal |
| 1.4 | FAIL | FAIL | `member.c` left without `provenance.json`; manifest failure loses `Written=0`, `Rows=0` |
| 2.1 | FAIL | PASS | `f 4/1 5/2 6/3`, reverse order, two same-name materials -> 2 `newmtl` + `d` line |
| 2.2 | FAIL | PASS | all 8 axis/flag wrap cases give 33071/10497/33648 as expected |
| 2.3 | FAIL | FAIL | `ExportGeometryTo` does not pass `SelectedTimeOfDay` |
| 3.1 | FAIL | FAIL | `PrepareService` still has `finally { transaction.Abort(); }` |
| 3.2 | FAIL | FAIL | `ReadSiblingSources` still scans all `inventory.Entries` |
| 3.3 | FAIL | FAIL | async 501 accepted and writes; disposed page signals done but keeps no record |
| 4.1 | FAIL | PASS | degenerate triangle `HasVisibleGeometry=false`, flat `true`, probe uses it |
| 4.2 | FAIL | PASS | no `failure` floor in either baseline table; reason check present |

First run this turn was `pass=3 fail=9`. Test 2.1 failed there on
`Object of type 'PSObject' cannot be converted to type 'String'` at the
`WriteObjMaterials` reflection call. Cause was in Agent 4's own test:
`$margs = @(...)` builds a PowerShell array whose elements stay PSObject-wrapped, and
`MethodInfo.Invoke` rejects them (the same quirk the comparison doc noted for Test-2_2).
The test now builds an explicit `object[]` with `BaseObject` values. After that change the
2.1 assertion passes on 0c188f1 (`TEST 2.1 PASS (625 ms)`). 2.1's green depends on this test
correction, not on any production change by Agent 4.

## Cause of each remaining failure (file and line on 0c188f1)

None of the 8 failing tests is a bug in Agent 4's test after the 2.1 fix. None of these
files was changed by `0c188f1`.

| Test | Cause | File:line | Owner group |
| --- | --- | --- | --- |
| 1.1 | `InventoryBuilder` reads `DQIX_ROM`/`DQIX_ROM_PATH` from the environment; no explicit ROM is passed in | `src/DqixDesktop/DqixTextureViewer.cs:7653-7655` | Agent 2/3 file (named) |
| 1.2 | `Explain` checks header fields 1..6 only; no check of field 7 (failure count) against `R` rows, no check of promised member count against actual rows (zero-row cache passes) | `src/DqixDesktop/Shell/DqixAllFilesBrowser.cs:3710-3722`, `Load` at 3723 | unchanged from 3ba3821f; not in Agent 1's fix list |
| 1.3 | `ShowBytes` compares size only and reads bytes; `ExportConverted` passes bytes to the exporter without comparing to `row.SHA256` | `src/DqixDesktop/Shell/AllFilesPage.cs:2395-2399`, `2580-2600`; `src/DqixDesktop/Export/DqixCovGapExports.cs:1364-1374` | unchanged from 3ba3821f |
| 1.4 | second `File.Move` fails after `member.c` already moved (no rollback of moved files); batch `catch` builds a fresh result with `Written=0` on manifest failure | `src/DqixDesktop/Export/DqixCovGapExports.cs:1420-1426`; `src/DqixDesktop/Shell/AllFilesPage.cs:2779-2785` | unchanged from 3ba3821f |
| 2.3 | `GeometryAction`/`SceneAction` still call the 5-argument `Export`/`ExportScene` with no day phase; the panel has no selected phase to pass | `src/DqixDesktop/DqixTextureViewer.cs:6696-6697`; panel methods `src/DqixDesktop/Maps/DqixAreaScenes.cs:3952`, `3989` | Agent 2/3 file (named) for the wiring; panel in Agent 1's map file was not given a phase |
| 3.1 | rollback still closes the journal in `finally` | `src/DqixDesktop/Preparation/PrepareService.cs:402` | unchanged from 3ba3821f |
| 3.2 | `ReadSiblingSources` loops every `inventory.Entries`; probe sibling loop still `catch { }` | `src/DqixDesktop/Shell/AllFilesPage.cs:2523`; `tests/coverage/DqixPreviewCompletionProbe.cs:454-459` | unchanged from 3ba3821f (Agent 1 changed other probe parts for 4.1 only) |
| 3.3 | `StartExportConvertedBatch` has no 500-row cap (sync path does); when the page is disposed `FinishConvertedBatch` returns before storing `lastConvertedBatch` | `src/DqixDesktop/Shell/AllFilesPage.cs:2722-2733`; `2781-2788` | unchanged from 3ba3821f |

Agent 1's claimed fixes that the tests confirm: 2.1 (`WriteObj` `Index(baseVertex, baseVt, ...)`
and opacity in the material key at `src/DqixDesktop/Maps/DqixMapGeometryExport.cs:1028,1055`);
2.2 (`DqixModelRasterizer.WrapMode` at `src/DqixDesktop/Models/DqixModelRaster.cs:1170` and
sampler use in `DqixMapGeometryExport`; `DqixModelResources.Addressing` at
`src/DqixDesktop/DqixModelResources.cs:382-385`); 4.1 (`ClassifyModelGeometry`,
`ProbeModelGeometry` in `tests/coverage/DqixPreviewCompletionProbe.cs:31-120`); 4.2 (failure
floor removed, reason required, resolution/new-failure tracking by resource ID in
`tests/coverage/Verify-DqixCoverageLedger.ps1`). 2.3 is a partial fix: overloads,
empty-phase refusal and `Result.TimeOfDay` exist in `src/DqixDesktop/Maps/DqixMapGeometryExport.cs:67-79`,
and the success lines name the day phase (`DqixAreaScenes.cs:3977-3987`), but no UI passes a phase.

## Agent 1's proof scripts run by Agent 4

Both ran on the merged tree with Windows PowerShell 5.1 `-STA`; nothing was skipped.

1. `tests/coverage/Invoke-DqixPreviewProofPolicy.ps1`: exit 0.
   `compile ok`, `PASS: 10 preview proof-policy checks.` It also prints its own named
   NOT RUN line: `NOT RUN: full 13,605-row probe rerun and Agent 2 manifest/ledger integration.`
   The 10 checks cover: background-only frame not visible (2 checks), background-only PNG not
   a pass (1), degenerate triangle no `HasVisibleGeometry` (1), degenerate refusal (1),
   flat-color unit.nsbmd passes and has scope `visible_geometry` (2), flat-color kind does
   not claim material/animation/GUI (1), known textured model visible pixels (1), textured
   proof is geometry-only (1). This proof is headless, not GUI verification.
2. `tests/coverage/Invoke-DqixLedgerFailurePolicyProof.ps1`: exit 0.
   `PASS: 3 ledger failure-policy checks (rows: resolved=fat:35, missing_reason=fat:0,
   new_break=fat:1).` Each check runs `Verify-DqixCoverageLedger.ps1` over a 44.7 MB derived
   ledger copy and took about 3-4 minutes (total about 11 minutes; the first 295 s foreground
   attempt timed out and was rerun in background). The three checks: resolution passes
   (`resolved=1 new=0`), missing reason fails (`failure=yes but failure_reason is empty`),
   new break fails with `NEW REGRESSION ... first=fat:1` even with one resolution.

## Preview counts claimed by Agent 1 (arithmetic only)

Agent 1 reports: 13,605 rows; pass 11,721 (was 11,724); refused 1,884 (was 1,881); scope
`full_row` 4,657 rows (2,933 pass); `visible_geometry` 8,662; `partial` 126; `none` 160
(157 zero-geometry, 3 non-visible renders).

- Scope totals: 4,657 + 8,662 + 126 + 160 = 13,605. Adds up.
- Pass: full_row pass 2,933 + visible_geometry pass 8,662 + partial pass 126 = 11,721.
  Adds up (the code counts `partial` as pass; see `DqixPreviewCompletionProbe.cs:336,697-701`).
- Refused: full_row refused (4,657 - 2,933 = 1,724) + none 160 = 1,884. Adds up.
- `none`: 157 + 3 = 160. Adds up.
- Earlier QA: 11,724 = 8,665 (`native-nsbmd-geometry-render`) + 2,933 + 126. New
  `visible_geometry` is 8,662, which is 3 fewer. Refused rose by 3 (1,881 -> 1,884).
  So the 3 lost passes are exactly the 3 non-visible renders now refused under `none`,
  as Agent 1 names. Refused before unchanged at 1,881 and now 1,884 (+3).

These are internal consistency checks on Agent 1's numbers and on its probe code. They were
not recomputed: the full 13,605-row probe rerun needs the real ROM and inventory, and no
probe output artifact exists on `0c188f1`. The manifest verifier
(`tests/coverage/Verify-DqixPreviewCompletionManifest.py`, Agent 2/3 file) and the ledger
builder (`ci/Build-DqixCoverageLedger.ps1`) were not changed by `0c188f1`, so the new
`scope` values (`visible_geometry`, `partial`, `none`) are not yet verified against the
manifest or the ledger; that check needs the real inputs.

## Defects

- 8 of 12 findings remain open on 0c188f1: 1.1, 1.2, 1.3, 1.4, 2.3 (UI part), 3.1, 3.2, 3.3.
- 2.3 is half fixed: exporters take an explicit phase, but `DqixTextureViewer.cs:6696-6697`
  does not pass one and the panel has no phase selection.
- Agent 4 test bug fixed this turn (Test-2_1 reflection argument array); no other test changed.

## Integration

- Merge commit `d4b6dce` on `work/agent4-review-qa-2026-12-26` (0c188f1 merged).
- Updated: `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1` (Test-2_1 arg array only).
- New: this file. No root `Test-Dqix*.ps1` added, so no registry change.

## Next action

1. Agent 2/3: wire the selected day phase through `DqixTextureViewer.cs:6696-6697` and the
   panel (`DqixAreaScenes.cs:3952,3989`) to the new explicit-phase `Export`/`ExportScene`.
2. Owners of 1.x and 3.x: fix `DqixTextureViewer.cs` (1.1), `Shell/DqixAllFilesBrowser.cs`
   (1.2), `Shell/AllFilesPage.cs` + `Export/DqixCovGapExports.cs` (1.3, 1.4, 3.2, 3.3) and
   `Preparation/PrepareService.cs` (3.1).
3. Agent 2/3: teach `Verify-DqixPreviewCompletionManifest.py` and the ledger builder the new
   `scope` values; rerun the full 13,605-row probe and manifest verification with the real ROM.
4. Rerun the 12 tests after the next fix commit; require all 12 green.

## Not run / limits

- No real ROM, no prepared workspace, no Windows app on Jay's screen, no 13,605-row probe
  rerun, no manifest or ledger rebuild. Headless checks are not GUI verification.
