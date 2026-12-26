# Regression test list for the 3ba3821f code review (Agent 4)

One test per finding. Target: `release/v1.0-integration` at `3ba3821f`.
The full review document was not available to me, so these steps are my list,
not a copy of the reviewer's proposals. Each test names the trap that a weaker
test would miss, so a pass proves the fix and not only the easy path.

Rules for every test: start from a copy of the workspace or a temp folder; do
not use Jay's live data; a refused or skipped step is not a pass.

## T-1.1 ROM survives preparation into All Files

Files: `Program.cs`, `RomPicker.cs`, `DqixTextureViewer.cs`, `Shell/AllFilesPage.cs`.

Steps:
1. Clear `DQIX_ROM` and `DQIX_ROM_PATH` in the process and in the user/machine environment.
2. Fresh workspace. Start the first-run path with `-Prepare <rom> -Workspace <fresh>` (or the RomPicker Prepare button).
3. Let the viewer open. Open All Files. Select a flat, extractable row. Run hex read, extract single, and converted export. Also delete the inventory file and start the viewer again to check the Build inventory button.
4. Repeat with `DQIX_ROM` set to a different ROM path and start an existing prepared workspace through RomPicker Start; the picked/verified ROM must win.

Pass: All Files has the ROM path with no env var; hex/extract/converted export read the ROM and the extracted file SHA-256 equals the row SHA-256; Build inventory is offered when the inventory is missing; stale env does not change the source.
Fail: "The inventory build needs the ROM in this session", "ROM path is required", a hidden Build inventory button, or a read from the stale env ROM.

Trap a weak test misses: setting the env var in the test itself, or testing only the `-Prepare` CLI path. The RomPicker start and the stale-env case must be included.

## T-1.2 Member index matches the catalog

Files: `DqixTextureViewer.cs`, `Shell/DqixAllFilesBrowser.cs`, `Data/DqixGameplayData.cs`.

Steps:
1. Use a prepared workspace. Delete `catalog-members-*.tsv`.
2. Reproduce the startup order exactly: call `LoadFromRootAsync(root)` then `LoadMemberIndex(root)` on the UI thread without waiting.
3. Wait for both. Read `MemberIndexStatus`, `MemberIndexCount`, and the cache header fields 6, 7, 8.
4. Restart and repeat from the cache. Then edit a cache copy so header field 7 says 10,000 members while 0 member rows exist, and repeat.
5. Open Text and Gameplay and check that packaged tables are present.

Pass: index status shows the real package count and member count; cache header package count, member count, and refusal count match the actual rows; a zero-row cache that promises members is refused and rebuilt; Text/Gameplay lists packaged rows.
Fail: "0 member(s) from 0 package(s)", a cache saved with 0 packages, or a cache with a member count that does not match its rows being trusted.

Trap a weak test misses: testing `Save`/`Load` with a ready list in memory. The race must start from the two startup calls, and cache reuse and header counts 7 and 8 must be checked.

## T-1.3 Converted export binds bytes to the selected row hash

Files: `Shell/AllFilesPage.cs`, `Export/DqixCovGapExports.cs`, `Core/DqixResourceAccess.cs`.

Steps:
1. Take a supported row from the prepared inventory.
2. Open the session with the matching ROM. Export converted. Compare `provenance.json` `ResourceId`, `OriginalPath`, `SourceSHA256` with the row's `ResourceId`, `OriginalPath`, `SHA256`, and check the output hash binding.
3. Repeat with a session on a different or byte-changed ROM, and with an inventory row whose `SHA256` is wrong. Do this for single export, batch export, texture-member preview and a partial hex read.

Pass: matching case passes with `SourceSHA256 == row.SHA256`; mismatching case is refused with a message naming the resource and the expected/actual hash, and leaves no destination files.
Fail: export passes, or a provenance file is written, with bytes that do not match the selected row; or the error does not name the resource.

Trap a weak test misses: checking `SourceSHA256` against the hash of the exported source bytes. That value is computed from those same bytes and passes even for the wrong ROM. It must be compared with the inventory row hash.

## T-1.4a Failed conversion move leaves no partial delivery

Files: `Export/DqixCovGapExports.cs`, `Shell/AllFilesPage.cs`.

Steps:
1. Use a converter that writes at least two top-level outputs (for example `nat-table` with `table.csv`, `table.json`, `provenance.json`).
2. Export into a new/empty destination. Force a failure after the first move (test seam or a pre-created conflicting name in the destination after the partial folder is complete).
3. Also export into a user-selected empty folder that already holds one unrelated sentinel file; force the same failure.
4. Inspect the destination and look for `.dqix-partial-*`.

Pass: destination is either absent/empty, or holds the complete set (all converter files and `provenance.json`). The sentinel file is unchanged and no created file remains. No `.dqix-partial-*` folder is left. A retry succeeds or gives the same clean refusal.
Fail: destination holds some output files without the rest or without `provenance.json`; sentinel is removed; partial folder remains.

Trap a weak test misses: a single-file converter or only the success path. The failure must happen after one move has succeeded.

## T-1.4b Failed batch manifest write keeps the completed row count

Files: `Shell/AllFilesPage.cs`, `Export/DqixCovGapExports.cs`.

Steps:
1. Run a batch of at least two passing rows through the sync `ExportConvertedBatch` and through the UI path `StartExportConvertedBatch` / `WaitForConvertedBatch`.
2. Make the manifest write fail after the row loop (destination read-only, or a directory named `converted-export-manifest.txt`).
3. Read the result object and the status text.

Pass: `Written`, `Refused`, `Total`, and the row results keep the completed counts; the manifest failure is reported as its own error; the UI status shows the completed rows and the manifest error; no manifest with a wrong count is written.
Fail: `Written=0` or `Total` only, or the completed row count is replaced by the manifest error.

Trap a weak test misses: only the sync overload. The UI button uses the async `StartExportConvertedBatch`, which is where line 2779 currently replaces the result.

## T-2.1 Map OBJ keeps separate position and texture indices

Files: `Maps/DqixMapGeometryExport.cs` (`WriteObj`, `Index`).

Steps:
1. Build a synthetic scene/parts list with four cases: part A (no UV) then part B (UV); part B then A; both with UV; both without UV.
2. Run `WriteObj` (or export the whole map).
3. Parse the OBJ: count `v` and `vt`; check every `f a/b` has `1 <= a <= vCount` and `1 <= b <= vtCount`; for part B map each `b` to part B's own UV start.

Pass: every face index is in range; part B faces use exactly part B's UVs.
Fail: a `vt` index above `vtCount`, or a `vt` index pointing at another part's UV.

Trap a weak test misses: one part or all-textured parts. The bug needs a non-UV part before a UV part.

## T-2.2 Map glTF sampler priority matches addressing

Files: `Maps/DqixMapGeometryExport.cs` (`BuildMaterial`), `DqixModelResources.cs` (`Addressing.S/T`, `AddressTexel`).

Steps:
1. For each axis (S and T), cover all four combinations: repeat only, mirror only, repeat+mirror, neither.
2. Export a map scene (or call the material builder) and parse the sampler `wrapS`/`wrapT`.
3. Compare with `Addressing.S/T` and the model preview addressing rule.

Pass: neither -> 33071 (CLAMP_TO_EDGE); repeat only -> 10497 (REPEAT); repeat+mirror -> 33648 (MIRRORED_REPEAT); mirror only with no repeat -> 33071. Map glTF and model addressing agree for all four.
Fail: repeat+mirror writes 10497.

Trap a weak test misses: only repeat-only and mirror-only cases. The reversed priority appears when both bits are set.

## T-2.3 Map export uses the selected day phase

Files: `Maps/DqixAreaScenes.cs` (panel), `Maps/DqixMapGeometryExport.cs` (`Export`, `ExportScene`).

Steps:
1. Pick a map where phase 0 and phase 2 draw different geometry, or build a synthetic scene with different parts per phase.
2. Set the panel Day phase selector to 2. Call `ExportGeometryTo` and `ExportSceneTo` (the same handlers the buttons call). Inspect the OBJ vertex count and the report/glTF `TimeOfDay` and `visibleAtTimeOfDay` extras.
3. Repeat with phase 3 and with a phase that draws no geometry.
4. Run the button path on a large map and watch the window for a freeze.

Pass: exported geometry equals `scene.Evaluate(2, 0)` and the report/glTF records `TimeOfDay=2`; the success message names the selected phase; all four phases honour the selection; the click path runs off the UI thread.
Fail: export uses phase 0 or the first visible phase regardless of the selector; the report does not match; the UI blocks during export.

Trap a weak test misses: calling the exporter with a new explicit-phase argument only. The panel must pass `SelectedTimeOfDay` through `GeometryAction` and `SceneAction`.

## T-3.1 Failed rollback keeps the transaction journal

Files: `Preparation/PrepareService.cs`, `Preparation/PreparationTransaction.cs`.

Steps:
1. Create a build with a stage output and an open transaction journal (test helper, temp build).
2. Trigger a stage failure and then make a rollback step fail (lock the target or previous folder, or deny delete/move permission).
3. Inspect the build folder: journal, `.previous-*`, recovery record, stderr/status.
4. Release the lock and run `PreparationTransaction.Recover`. Also test cancellation during a stage with a successful rollback.

Pass: journal still exists after the failed rollback; both the original failure and the rollback failure are reported; after release, `Recover` restores the previous output and deletes the journal only after success; cancellation is rethrown as `OperationCanceledException`.
Fail: journal is gone after the failed rollback, only the rollback error is reported, or `.previous-*` is stranded with no recovery path.

Trap a weak test misses: a stage failure whose rollback succeeds. The bug is in the `finally { Abort(); }` path, so rollback itself must fail.

## T-3.2 ReadSiblingSources scans the inventory once per loaded inventory

Files: `Shell/AllFilesPage.cs` (`ReadSiblingSources`, callers), `tests/coverage/DqixPreviewCompletionProbe.cs` (grouping reference).

Steps:
1. Load the real 104,031-row inventory.
2. Run texture-member preview on one row and a converted batch of 500 texture-member rows.
3. Count parent comparisons (instrumented or via a test hook) and time the calls. Compare returned sibling sets with the old per-row scan for several rows, including a row with an empty parent id and a row whose siblings include the current row.
4. Reload/change the inventory and repeat; cancel inside a long batch.

Pass: one grouping pass over the inventory per inventory generation, then O(1) or O(siblings) per row; 500 rows do about 104,031 parent checks, not 52,015,500; sibling sets match; empty parent is skipped; current row is excluded; cancellation stops between rows; no blanket exception swallow.
Fail: cost grows as rows x inventory, sibling sets differ, or failures are hidden.

Trap a weak test misses: timing one row only, or testing the probe's already grouped path instead of `AllFilesPage.ReadSiblingSources`.

## T-3.3 Converted batch async path has the 500-row cap and cancels on dispose

Files: `Shell/AllFilesPage.cs` (`StartExportConvertedBatch`, `Dispose`, `PromptExportConverted`).

Steps:
1. Select 501 rows (any rows). Call `StartExportConvertedBatch` with a temp destination.
2. Check the return value, status text, and that nothing was written.
3. Select 500 rows, start the batch, and dispose the page while it runs. Wait and inspect the destination folder timestamp/size and worker completion.
4. Run the sync `ExportConvertedBatch` on 501 rows for comparison.

Pass: 501 rows is refused with the same "exceeds the limit of 500" message as the sync overload and writes nothing; 500 proceeds; disposal cancels the token, the worker stops at the next row, and the completed-row record is preserved; no callback throws after dispose.
Fail: the async path starts with 501 rows, or files keep appearing after the page is disposed.

Trap a weak test misses: only calling `ExportConvertedBatch` (sync). The missing check and the missing cancel are in the async start method and `Dispose`.

## T-4.1 Preview proof kind matches the ledger claim

Files: `tests/coverage/DqixPreviewCompletionProbe.cs`, `Models/DqixModelRaster.cs`, `ci/Build-DqixCoverageLedger.ps1`, `tests/coverage/Verify-DqixCoverageLedger.ps1`.

Steps:
1. Run `ProcessOne` on a model row whose geometry renders only background (or a synthetic frame with `HasVisibleGeometry=false`), a normal model row, and a BCFG row that produces a clip-name table.
2. Check the target status/kind and the CSV `scope`.
3. Rebuild/verify the ledger from the supplement and compare `preview` and the proof-type counts with the definitions.

Pass: a model pass requires `frame.HasVisibleGeometry == true`; a flat-shaded geometry render and a partial BCFG table are not recorded as `full_row` preview passes under the current definition unless the ledger definition is changed and the counts are recomputed; count of flat renders (8,665) and BCFG partial (126) is reported in its own column or reason.
Fail: the empty geometry render passes, or partial BCFG/flat renders still appear as full-row preview=yes without the definition change.

Trap a weak test misses: re-counting the existing CSV. That confirms the numbers (8,665 / 126 / 11,724 / 1,881) but does not test `HasVisibleGeometry` or the `full_row` claim.

## T-4.2 Ledger verifier accepts a fixed row

Files: `tests/coverage/Verify-DqixCoverageLedger.ps1`, `ci/Build-DqixCoverageLedger.ps1`.

Steps:
1. Copy the ledger/summary. Pick one non-gap row with `preview=no` and `converted_export=yes`. Change it to `preview=yes` with matching preview evidence and clear its failure reason and `failure` to `not_applicable`; update the summary counts and hashes the same way the builder does (or rebuild from a small improved manifest).
2. Run `Verify-DqixCoverageLedger.ps1`.
3. Negative check: remove a `preview=yes` proof without adding a replacement and confirm the verifier still fails with recomputed-count or evidence errors.

Pass: the improved ledger passes; failure non-gap count 13,527 is accepted and reported; real loss of evidence still fails.
Fail: "BASELINE REGRESSION: failure non-gap yes 13527 is below baseline minimum 13528".

Trap a weak test misses: only testing a lower count in another capability. The failure column has an exact current-count floor (13,528) that rejects any fix of a failing row.
