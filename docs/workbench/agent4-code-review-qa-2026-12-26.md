# Agent 4 independent QA of the 3ba3821f code review (2026-12-26)

Follow-up (same day): the reviewer's own Change/Regression text was supplied and compared
with the regression list; see `docs/workbench/agent4-review-regression-comparison-2026-12-26.md`
and the updated `tests/agent4/code-review-regressions-2026-12-26.md`. Automated tests:
`tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1` (12 tests, all red on 3ba3821f as
expected for the open defects).

Target: `release/v1.0-integration` at `3ba3821f67fbb8a1b100a1aa30d0c082abb29946`.
QA branch: `work/agent4-review-qa-2026-12-26` (read-only checkout of the target).
Method: read the source at `3ba3821f`; recomputed the count claims from the real
files in the tree and the pinned inventory. No source, test or registry file was
changed. No executable was run this turn; no GUI check was made. Headless or
static proof is not manual GUI verification.

Review document limit: the full document `DQIX-Code-Review-3ba3821f.md` (27,185
bytes) was not in the workspace or in the attachments I could read. I had the
finding list from Jay and the handoff note `329c862a...` (finding line
references and fix notes). The regression list is therefore mine. I could not
compare it with the reviewer's proposed test text.

## Completed

- Read all 12 findings against `3ba3821f` source.
- Recomputed the preview supplement split, the flat-render/BCFG counts, the
  inventory row count, the batch-visit product and the ledger failure count.
- Wrote the QA record and the regression list (`tests/agent4/code-review-regressions-2026-12-26.md`).

## Verified

One line per finding. All 12 are confirmed by source at `3ba3821f`. No finding
is disputed.

| # | Verdict | File and lines checked | Exact trigger |
| --- | --- | --- | --- |
| 1.1 | confirmed | `DqixTextureViewer.cs:7651-7657, 7670-7672`; `Program.cs:1097-1118, 1190-1206, 1244-1252, 3879-3912`; `RomPicker.cs:33-35, 212-280`; `AllFilesPage.cs:1381-1390, 1659-1670, 3125-3128`; `DqixResourceAccess.cs:81-88` | Prepare from the first-run picker or `-Prepare <rom>` with `DQIX_ROM` and `DQIX_ROM_PATH` unset: the viewer opens, but `AllFilesBrowser` never gets a ROM path (only the env var sets it at 7670-7672; `SetRomPath` is not called from `Program.cs`). Hex, raw extract, texture preview and converted export hit `EnsureSession()` -> `Open("")` and fail. The Build inventory button stays hidden (1667-1670). RomPicker exposes no ROM path (33-35). No code sets either env var in-process. |
| 1.2 | confirmed | `DqixTextureViewer.cs:7664-7668, 7701-7707, 9158, 9175-9189`; `DqixAllFilesBrowser.cs:1296-1330, 1480-1545, 3490-3512, 3712-3770` | `LoadFromRootAsync` and `LoadMemberIndex` are called back-to-back (7665, 7668). The catalog load runs on a worker and applies entries through `Invoke` (1300-1330), so `allEntries` is empty when `LoadMemberIndex` reads it on the UI thread. `packages=0`, the fingerprint is the hash of empty text (3490-3505), snapshot is empty, 0 members are built and saved at 1542. Every later start repeats the same order and reuses the 0-package cache. `Explain` (3712-3730) checks header fields 0-6 only; header fields 7 (members) and 8 (failures) are never compared, and `Load` does not reject 0 rows when a nonzero member count is promised. Text and Gameplay consume that snapshot. |
| 1.3 | confirmed | `AllFilesPage.cs:2560-2575, 2593-2601, 2680-2685, 2499-2520, 2540-2547`; `DqixCovGapExports.cs:1364-1377, 1398-1417` | `ReadConvertedResourceBytes` reads by `row.ResourceId` from the session and never compares `session.Size` to `row.Size` or the bytes to `row.SHA256`. `ExportConvertedRow` has no expected-hash argument; `SourceSHA256` is computed from the read bytes and written next to the row's `ResourceId`/`OriginalPath`. If `DQIX_ROM` points to a different or changed ROM than the one the inventory was built from, the export passes and provenance pairs the row's path with another source's bytes. `ExtractOne` does check `row.SHA256` (841-846), which shows the missing check. Texture-member preview has the same unverified read. |
| 1.4 | confirmed | `DqixCovGapExports.cs:1420-1446`; `AllFilesPage.cs:2649-2653, 2718, 2775-2780, 2832-2833`; `DqixExportRules.cs:272-292` | Single export moves top-level files one by one (1420-1424) and folders one by one (1426-1430). If any move throws after an earlier move succeeded, the catch (1437-1445) deletes only the remaining `.dqix-partial-*` folder and deletes the destination only when empty. Already moved files stay, with or without `provenance.json`. Batch manifest: `File.WriteAllText` (2718) runs after the row loop. On the UI batch path (`PromptExportConverted` -> `StartExportConvertedBatch`) the worker catch (2779) replaces the result with a new object holding only `Total` and `Failed=1`, so `Written`/`Refused`/`Rows` are lost. The sync overload keeps the counts on the same object (2651) but no manifest exists on disk. |
| 2.1 | confirmed | `Maps/DqixMapGeometryExport.cs:816-861, 1016-1020` | `WriteObj` keeps one counter `offset` for positions and texture coordinates. A part without UVs followed by a part with UVs writes faces that use `offset+a` for both `v` and `vt`, but the `vt` lines start at 1 for the second part. The `vt` index is then out of range or points to the wrong UV. If every part has UVs, or none has UVs, the output is consistent. |
| 2.2 | confirmed | `Maps/DqixMapGeometryExport.cs:523-531, 568-569`; `DqixModelResources.cs:378-383, 2106-2110` | Map glTF builds `wrapS` as `RepeatS ? 10497 : (MirrorS ? 33648 : 33071)`, so repeat wins. The native `Addressing.S/T` property and `AddressTexel` give mirror priority when both bits are set (`!Repeat -> clamp`, `Mirror -> mirror`, else `repeat`). When bits 16 and 18 are both set (S), or 17 and 19 (T), the map glTF writes REPEAT 10497 where the model path says mirror 33648. |
| 2.3 | confirmed | `Maps/DqixMapGeometryExport.cs:56-64, 102-112, 140-152, 179-189`; `Maps/DqixAreaScenes.cs:3053, 3957, 3993`; `DqixTextureViewer.cs:6696-6697` | `Export` and `ExportScene` take no phase argument. Both loop phases 0..3 and take the first that draws geometry (103-110, 180-187). The panel has `SelectedTimeOfDay` (3053) and its preview uses it (2740, 2779, 2844), but `GeometryAction(area, folder)` (3957) and `SceneAction(area, folder)` (3993) never pass it. Picking Day phase 2 and exporting still writes phase 0 or the first visible phase. The export also runs synchronously on the UI thread in the panel handlers. |
| 3.1 | confirmed | `Preparation/PrepareService.cs:392-403`; `Preparation/PreparationTransaction.cs:142-158, 189-197, 232-239, 268` | The stage catch rollback runs inside `try` and calls `transaction.Abort()` in `finally` (402). `Abort` deletes the journal unconditionally (155-158). If a rollback step throws (locked or denied delete/move), the journal is deleted anyway, the rollback exception replaces the original one, and the next `Recover` sees no journal (190-195) and cannot restore the `.previous-*` folder or reach the ambiguity guard. |
| 3.2 | confirmed | `Shell/AllFilesPage.cs:2519-2535, 2545, 2598-2599, 2682-2683, 727, 2630-2634` | `ReadSiblingSources` loops over every `inventory.Entries` row for each call. It is called for each texture-member preview (2545), each single converted export (2599) and each batch row (2683). Inventory has 104,031 rows and the batch cap is 500 (727, 2630-2634). 500 x 104,031 = 52,015,500 parent comparisons in one capped batch, before reads for matched siblings. A single row costs 104,031. |
| 3.3 | confirmed | `Shell/AllFilesPage.cs:2722-2747, 2753-2770, 2775-2781, 3141-3170` | `StartExportConvertedBatch` checks only for an empty list (2727-2732). It has no `MaxBatchFiles` check, unlike the sync overload (2630-2634). Its `convertCancellation` (2737) is not cancelled or disposed by `Dispose` (3141-3170), which cancels only `extractCancellation` and `loadCancellation`. Closing the page leaves the worker reading and writing; `FinishConvertedBatch` then drops the result (2788, 2793). |
| 4.1 | confirmed | `tests/coverage/DqixPreviewCompletionProbe.cs:225-238, 400-433, 623`; `Models/DqixModelRaster.cs:490, 1097-1107` | Any BCFG row that renders a clip-name table is set to pass with kind `bcfg-clip-name-table-partial` (225-238). Model rows pass with synthetic flat colors, `DrawTextured=false` and a 96x96 frame (426-427); the term `HasVisibleGeometry` never appears in the probe, so a render that shows only background still passes. Every row is written with `scope=full_row` (623), pass or refused. The ledger builder applies every supplement pass row to `preview=yes`. |
| 4.2 | confirmed | `tests/coverage/Verify-DqixCoverageLedger.ps1:103-132, 432-434, 519-520`; `ci/Build-DqixCoverageLedger.ps1:1399` | The verifier requires non-gap `failure=yes` count >= 13,528 (and all-row >= 20,991) and fails with `BASELINE REGRESSION` below that. The real ledger has exactly 13,528 non-gap `failure=yes` rows (all 104,031 rows: 20,991). `failure=yes` is set when `failure_reason` is non-empty; it is required when preview, converted export or raw export is `no`. If any such row is fixed and its last failure reason disappears, the count falls to 13,527 and the verifier rejects the improvement. |

## Measurements

All numbers below are recomputed from files in the `3ba3821f` tree plus the
pinned inventory. No partial scan.

| Claim | Recomputed | Holds |
| --- | ---: | --- |
| Preview supplement rows | 13,605 (SHA-256 `88ced38fbd051b890d2601522bd2e312ee03eb3f8a034f31d6f45eeb17606b58`, matches report) | yes |
| Preview supplement pass / refused | 11,724 / 1,881 (sum 13,605; unique resource ids 13,605; all pass rows have 64-hex output SHA) | yes |
| Flat-shaded geometry renders counted as pass | 8,665 rows, kind `native-nsbmd-geometry-render`, all pass, all `scope=full_row` | yes |
| BCFG partial clip-name tables counted as pass | 126 rows, kind `bcfg-clip-name-table-partial`, all pass, all `scope=full_row` | yes |
| Ledger preview split | preview=yes 94,687 = 82,963 previous + 11,724 supplement; preview=no 1,881 | yes |
| Inventory rows | 104,031 (SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`; 27 families) | yes |
| Batch visit figure | 500 x 104,031 = 52,015,500 | yes |
| Texture-member rows in inventory | 5,609 (so a >500 selector exists; with the uncapped async path the same product over all 5,609 rows is 583,509,879) | sample fact |
| Ledger non-gap failure=yes | 13,528 (all-row 20,991; not_applicable 83,040) | yes (equals the minimum exactly) |
| Ledger rows / SHA-256 | 104,031 / `fff77bd685fc8593550d42ae8867df0665b25ebfec2bf88419aca39c95aaf4e3` | yes |

## Defects

No defect in the review findings themselves: all 12 findings reproduce in the
static reading. The QA-side limits are:

- The full review document was not available, so the comparison with the
  reviewer's proposed regression steps could not be made.
- No executable, build, or GUI run was made this turn. Every check is static
  source reading or file-count recomputation.
- No test in `tests/agent4/` was executed; the regression list is a plan.

## Integration

- New files only: this record and `tests/agent4/code-review-regressions-2026-12-26.md`.
- Branch: `work/agent4-review-qa-2026-12-26`, based on `3ba3821f`.
- No production source, other agent's test, registry, or release branch was touched.
- No merge to `release/v1.0-integration`. No push.

## Next action

- The fixing agents should implement the regressions in the list, in the
  entry points named there (including the second entry points: RomPicker start,
  stale env var, cache reuse, async batch, panel export handlers).
- After fixes land, Agent 4 should re-read the diffs and run the ROM-free
  regressions, then hand the GUI/real-ROM list to Jay.

## Blockers

- None for this static QA pass.

## Checks that need Jay's screen or a real ROM

1. **1.1 First launch through RomPicker:** choose ROM and workspace, press
   Prepare, wait for the viewer, then open All Files and read hex / extract a
   row / build a missing inventory with no `DQIX_ROM*` variable set. Also start
   an existing prepared workspace and confirm a stale env ROM does not override
   the chosen ROM.
2. **1.2 Real startup with the member cache removed:** open Text and Gameplay
   and confirm the index status shows the real package/member counts, not 0.
3. **1.3 Converted export row binding:** export a converted row, inspect
   `provenance.json` against the selected row; then repeat with a different ROM
   in the session and confirm a named refusal.
4. **1.4 Batch failure on screen:** run a multi-row converted batch, force a
   mid-move failure and a manifest write failure, and confirm no partial folder
   and that the status keeps the completed row count.
5. **2.1/2.2/2.3 Map export:** export OBJ and glTF scene for a map with mixed
   UV/non-UV parts, a repeat+mirror material, and a non-default Day phase; open
   both in Blender and confirm UV indices, sampler wrap modes and the selected
   phase geometry. Check the export does not freeze the window.
6. **3.1 Preparation rollback failure:** force a rollback failure (locked file
   or denied permission) during a real preparation and confirm the journal is
   retained and the next start recovers the previous stage output.
7. **3.2/3.3 UI timing and disposal:** time the first search keystroke and a
   500-row texture converted batch on the real window; select more than 500
   rows and confirm the refusal; close the window during a batch and confirm
   no further files are written.
8. **4.1/4.2 Ledger meaning and verifier:** Jay decides what proof counts as a
   row preview (flat geometry render and partial BCFG table) and confirms the
   ledger builder plus verifier on the real evidence root after the fix; a
   single improved row must pass the verifier.
