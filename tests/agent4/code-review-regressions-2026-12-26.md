# Regression test list for the 3ba3821f code review (Agent 4)

One test per finding. Target: `release/v1.0-integration` at `3ba3821f`.
Updated 26 December 2026: the reviewer's own Change/Regression text
(`reviewer-regressions-3ba3821f.md`) was compared with the first version of this list
(commit `356b67a`). Per-finding verdicts, weak-test warnings and automated-test results
are in `docs/workbench/agent4-review-regression-comparison-2026-12-26.md`.
This list now includes the reviewer's stronger steps and named second entry points.

Rules for every test: start from a copy of the workspace or a temp folder; do not use
Jay's live data; a refused or skipped step is not a pass; partial scans are samples.

Automated runner: `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1` (Windows
PowerShell 5.1 `-STA`). It builds synthetic NDS ROMs and small inventory JSON under
`-TestRoot`, needs no private ROM and no real app, and asserts the FIXED behaviour, so on
`3ba3821f` each test is expected RED. What still needs the real ROM, real workspace or
Windows app is stated per test and in the comparison doc.

## T-1.1 ROM survives preparation into All Files

Files: `Program.cs`, `RomPicker.cs`, `DqixTextureViewer.cs`, `Shell/AllFilesPage.cs`.
Reviewer additions: resolve one session ROM, pass picker/CLI path through startup, validate
full hash against checkpoint + inventory, use the same verified source for page and
inventory builder, metadata usable without source, explicit choice beats stale env.

Steps:
1. Clear `DQIX_ROM` and `DQIX_ROM_PATH` in process and user/machine environment.
2. Fresh workspace. Start with `-Prepare <rom> -Workspace <fresh>` and through RomPicker
   Prepare; let the viewer open. Open All Files, select a flat extractable row; run hex,
   raw extract, converted export; open a nested member; reopen the workspace.
3. Repeat with `DQIX_ROM` set to a different ROM path, starting the existing prepared
   workspace through RomPicker Start; the picked ROM must win or the mismatch must be
   explained. Also check that inventory metadata is readable with no ROM source and that
   Build inventory is offered when the inventory is missing.

Pass: no env var needed; hex/extract/converted export read the ROM and SHA-256 equals the
row SHA-256; Build inventory offered; stale env does not change the source; metadata works
without a ROM.
Fail: "The inventory build needs the ROM in this session", "ROM path is required", hidden
Build inventory, or reading the stale env ROM.

Traps a weak test misses: setting the env var inside the test; testing only `-Prepare`;
calling `SetRomPath` in a harness and claiming this proves the startup handoff.

Automated: `1.1` checks metadata-without-ROM behaviour and that `InventoryBuilder` is not
the env-only lookup and `Program` passes the ROM explicitly. Needs Windows app + real ROM
for the picker/CLI, nested member, reopen and hash-vs-checkpoint steps.

## T-1.2 Member index matches the catalog

Files: `DqixTextureViewer.cs`, `Shell/DqixAllFilesBrowser.cs`, `Data/DqixGameplayData.cs`.
Reviewer additions: one catalog snapshot on the worker, fingerprint + member index derived
from it, publish through the UI thread, discard stale by workspace generation, keep a
valid cache on failure, validate header fields 7 and 8; loader must reject a valid header
followed by zero rows when it promises members; cache truncated at a row boundary; cache
reuse.

Steps:
1. Prepared workspace. Delete `catalog-members-*.tsv`.
2. Reproduce startup order: `LoadFromRootAsync(root)` then `LoadMemberIndex(root)` without
   waiting. Hold the scan behind a test latch with a package that has one known text
   member; check no empty cache is written; release; Text/Gameplay get the member.
3. Restart and repeat from the cache. Edit a cache copy so header field 7 says 10,000
   members with 0 rows, so header field 8 disagrees with R rows, and truncate the cache at
   a row boundary (header 2 but one full row); each must be refused and rebuilt.
4. Trigger a scan failure while a valid old cache exists; the old cache must stay usable.
   Publish a stale scan and confirm it does not overwrite a newer workspace generation.

Pass: real package/member/refusal counts; fields 7 and 8 match rows; zero-row, truncated
and mismatch caches refused; valid cache kept on failure; Text/Gameplay lists packaged
rows after indexing completes.
Fail: "0 member(s) from 0 package(s)", an empty cache saved, or a bad cache trusted.

Traps: testing `Save`/`Load` with a ready list in memory; existing panel tests that load
synchronously before indexing; cancelling the scan before it starts.

Automated: `1.2` is behavioural for `DqixMemberIndex.Load` (zero rows with promised
members, truncated row boundary, field 8 mismatch, consistent cache accepted). In-memory
`Save`/`Load` is not treated as proof of the startup race; latch, scan failure, generation
discard and Text/Gameplay proof need a prepared workspace + Windows app.

## T-1.3 Converted export binds bytes to the selected row hash

Files: `Shell/AllFilesPage.cs`, `Export/DqixCovGapExports.cs`, `Core/DqixResourceAccess.cs`.
Reviewer additions: two synthetic resources with the same ID and length but one byte
different; raw, single converted and batch converted exports all reject before publishing;
partial hex reads bind to a verified session; compare expected size before allocation;
verify digest on full reads; surface mismatched resource.

Steps:
1. Matching ROM: single and batch converted export pass; `provenance.json` `ResourceId`,
   `OriginalPath`, `SourceSHA256` equal the row's values; output hash binding matches.
2. Same ID and length, one byte different (and wrong row SHA): single converted, batch
   converted, raw extract, texture-member preview/sibling read and a partial hex read must
   all refuse with a message naming the resource and expected/actual mismatch, leaving no
   destination files or provenance.
3. Repeat with an inventory row whose `SHA256` is wrong but the ROM matches.

Pass: matching case passes with `SourceSHA256 == row.SHA256`; mismatch refused with a
message naming the resource, with no published output.
Fail: export passes or provenance is written from mismatched bytes; error does not name
the resource.

Traps: checking `SourceSHA256` against the hash of the exported bytes (always equal); only
testing the full-row export and not partial hex or sibling reads.

Automated: `1.3` uses a synthetic NDS pair (same ID/length, one byte different) for hex,
raw, single and batch converted export, plus the matching provenance check. Texture-member
preview refusal needs a texture-member fixture / real ROM.

## T-1.4 Failed conversion move and manifest write

Files: `Export/DqixCovGapExports.cs`, `Shell/AllFilesPage.cs`.
Reviewer additions: for a new destination stage beside it and publish with one rename
(existing basket pattern); for a user-selected empty directory track created files, roll
back only those, publish the completion record last; preserve completed batch rows; report
manifest failure separately; fail the second move, fail just the batch-manifest write,
retry, progress counts, unrelated-file retention.

Steps:
1. T-1.4a: converter with at least two top-level outputs. Force failure after the first
   move (blocked second name) for a new destination and for an empty folder holding one
   unrelated sentinel file. Inspect destination, `.dqix-partial-*`, sentinel, retry.
2. T-1.4b: batch of at least two passing rows through sync `ExportConvertedBatch` and the
   UI path `StartExportConvertedBatch` / `WaitForConvertedBatch`. Make the manifest write
   fail after the row loop (directory named `converted-export-manifest.txt`). Check result
   `Written`/`Refused`/`Total`/`Rows`, status text, progress counts, and manifest content.
3. Cancellation testing must cancel during or after conversion has begun, not before it.

Pass: single destination absent/empty or complete (all converter files + provenance), no
partial output, sentinel unchanged, no `.dqix-partial-*`; batch keeps completed row counts
and row records, reports the manifest failure separately, no wrong-count manifest.
Fail: files without provenance, sentinel removed, partial folder left, `Written=0` or
`Total` only on the UI path.

Traps: single-file converter or success path only; sync overload only (line 2779 replaces
the async result); cancelling before conversion starts.

Automated: `1.4` forces the second move and the async manifest-directory failure. The
user-selected sentinel folder, progress counts and retry need the Windows app/real
workspace.

## T-2.1 Map OBJ keeps separate position and texture indices

Files: `Maps/DqixMapGeometryExport.cs` (`WriteObj`, `Index`, `WriteObjMaterials`).
Reviewer additions: triangle 1 no UVs vertices 1-3 `f 1 2 3`; triangle 2 with UVs vertices
4-6 should be `f 4/1 5/2 6/3` but code emits `f 4/4 5/5 6/6`; use separate vertex/UV
counters; check referenced coordinates as well as bounds; fixture with two identical
material names and textures that differ in opacity (OBJ material key omits opacity it
writes).

Steps:
1. Parts A (no UV) then B (UV); B then A; both UV; neither. Run `WriteObj` (or full map
   export).
2. Parse OBJ: count `v` and `vt`; every `f a/b` must satisfy bounds and map `b` to that
   part's own UV coordinate.
3. Two parts with the same model/material name and same texture, one opaque and one
   translucent; inspect `newmtl` definitions and `d` line; both materials must survive.

Pass: every face index in range and pointing at the right part's UV; both MTL definitions
written with opacity.
Fail: `vt` above `vtCount`, wrong part's UV, or one merged material dropping opacity.

Automated: `2.1` covers both triangle orders and the opacity fixture on the product
writers (fails at the UV face first on `3ba3821f`).

## T-2.2 Map glTF sampler priority matches addressing

Files: `Maps/DqixMapGeometryExport.cs` (`BuildMaterial`), `DqixModelResources.cs`
(`Addressing.S/T`).

Table for each axis (S and T independently):

| repeat | mirror | preview | current | expected |
| --- | --- | --- | --- | --- |
| off | off | clamp | 33071 | 33071 |
| off | on | clamp | 33648 (bug) | 33071 |
| on | off | repeat | 10497 | 10497 |
| on | on | mirrored repeat | 10497 (bug) | 33648 |

Shared mapping: `!repeat ? 33071 : mirror ? 33648 : 10497`.
Steps: call/exercise the material builder or export a scene with one material per
combination; parse `wrapS`/`wrapT`; compare with `Addressing.S/T` and preview addressing.
Visual check: use an asymmetric texture and UVs outside the unit square; a texture sampled
only inside the first tile hides the mirror error.

Pass: sampler equals expected for all four combinations on both axes; map glTF and model
addressing agree.
Fail: `repeat off/mirror on` writes 33648, or `repeat on/mirror on` writes 10497.

Automated: `2.2` checks `wrapS`/`wrapT` for all eight cases on the product material
builder. The visual pixel proof needs Blender with an asymmetric texture and is not
claimed as passed.

## T-2.3 Map export uses the selected day phase

Files: `Maps/DqixAreaScenes.cs` (panel), `Maps/DqixMapGeometryExport.cs`, `DqixTextureViewer.cs`.
Reviewer additions: pass the selected phase explicitly from the UI; deterministic headless
default; display the exported phase in the success message; test a scene with distinct
day-only and night-only placements; click path calls both exporters with
`CancellationToken.None`; move work off the UI thread after capturing phase, map, texture
choices and collision setting.

Steps:
1. Pick/build a mixed scene where phase 0 and phase 2 (and a day-only vs night-only
   placement) draw different geometry; set the panel Day phase selector to 2, 3 and a
   phase with no geometry; call `ExportGeometryTo` and `ExportSceneTo`.
2. Inspect OBJ vertex/material data and report/glTF `TimeOfDay`/`visibleAtTimeOfDay`.
3. Check the on-screen success message names the exported day phase. Run the button path
   on a large map and watch the window for a freeze; choices captured before going off the
   UI thread must not change mid-export.

Pass: exported geometry equals `scene.Evaluate(selectedPhase, 0)`; report/glTF records the
selected phase; success message names it; all phases honour selection; click path does not
block the window.
Fail: export uses phase 0 or first visible phase; message omits phase; UI freezes.

Automated: `2.3` source contract checks that `ExportGeometryTo`/`ExportSceneTo` pass
`SelectedTimeOfDay` and the success lines name the phase. Mixed day/night scene proof in
Blender needs a real map workspace + Blender.

## T-3.1 Failed rollback keeps the transaction journal

Files: `Preparation/PrepareService.cs`, `Preparation/PreparationTransaction.cs`.
Reviewer additions: close journal only after rollback succeeds; preserve original and
cleanup exceptions together; inject a failed directory move during rollback, release lock
and restart; previous output and receipt restored and journal then removed; rethrow
cancellation from receipt verification and area-manifest before activation.

Steps:
1. Temp build with a stage output and open journal. Trigger stage failure, then make a
   rollback step fail (lock target/previous folder or deny delete/move).
2. Inspect build: journal, `.previous-*`, recovery record, status/errors. Both original and
   rollback failures must be visible.
3. Release the lock, run `PreparationTransaction.Recover`; previous output and its receipt
   must be restored, journal removed only after restoration.
4. Cancel during receipt verification/area-manifest verification before activation; an
   `OperationCanceledException` must escape, not be converted into a kept/dropped result.

Pass: journal remains after failed rollback; both errors reported; restart restores
output/receipt and then removes journal; cancellation rethrown.
Fail: journal deleted by `finally { Abort(); }`, `.previous-*` stranded with no recovery,
rollback error hides original error, or cancellation swallowed.

Automated: `3.1` source contract checks no `finally { transaction.Abort(); }`, no
unguarded `Abort()` journal delete, and `OperationCanceledException` handling in
`ReceiptProblem`. Lock/rollback fault injection and restart need the preparation kernel
and a real workspace.

## T-3.2 Sibling lookup does not scan the inventory per row

Files: `Shell/AllFilesPage.cs` (`ReadSiblingSources`, callers),
`tests/coverage/DqixPreviewCompletionProbe.cs` (grouping reference).
Reviewer additions: preview probe already groups by parent; use a similar index per loaded
inventory; skip empty parent IDs; exclude the current row; bound the batch byte cache; do
not swallow every sibling read error; report unreadable dependency; add cancellation inside
long reads/sibling loops. Measure cold/warm batches of 1, 50 and 500 members within one
archive and across archives: physical reads, elapsed time, peak memory, cancellation
latency, output hashes; measure first search keystroke separately.

Steps:
1. Load the real 104,031-row inventory. Run texture-member preview on one row and a
   converted batch of 500 texture-member rows (within one archive and across archives).
2. Cost check: grouping pass per loaded inventory generation, then O(1)/O(siblings) per
   row; 500 rows ~104,031 parent checks, not 500 x 104,031 (52,015,500).
3. Check sibling sets against the old per-row scan for rows with empty parent, current row
   among siblings, and unreadable sibling; cancellation between/inside long reads; cache
   byte bound.
4. Timing: cold/warm 1/50/500 batches, physical reads, elapsed, peak memory, cancellation
   latency, output hashes; first search separately.

Pass: no per-row full inventory scan; sibling sets match; current row excluded; cache
bounded; unreadable sibling reported (not hidden); cancellation honoured.
Fail: cost grows as rows x inventory, or errors are swallowed.

Automated: `3.2` source contract checks `ReadSiblingSources` has no full `inventory.Entries`
loop and uses an index, and the probe loop excludes the current row, reports errors,
honours cancellation and bounds its cache. Real 104,031-row timing/cold-warm/1/50/500 and
search timing need the real workspace and are not run here.

## T-3.3 Converted batch validation and worker lifetime

Files: `Shell/AllFilesPage.cs` (`StartExportConvertedBatch`, `Dispose`, `PromptExportConverted`).
Reviewer additions: share validation and worker lifetime between raw and converted
batches; cancel on disposal; worker owns final cleanup; preserve completed-row record; test
closing the page midway and both entry points with 501 rows.

Steps:
1. 501 rows: call raw `ExtractBatch`, sync `ExportConvertedBatch` and UI
   `StartExportConvertedBatch`; all must refuse with the 500-row limit and write nothing.
2. 500 rows: start the converted batch, close/dispose the page while it runs; wait for the
   worker and inspect destination, cancellation state, completed-row record and callbacks.
3. Check the worker performs final cleanup and no callback throws after dispose.

Pass: all three entry points refuse 501 rows; disposal cancels, worker stops at the next
row, completed-row record kept, no post-dispose callback error.
Fail: async path starts 501 rows, or files keep appearing after the page closes, or record
is dropped.

Traps: only testing the sync path; cancelling before conversion starts; waiting for all
rows instead of checking the batch stopped early.

Automated: `3.3` runs raw/sync/async 501 checks and disposes during a running batch using a
synthetic multi-file ROM and hidden WinForms host. Real GUI close/window behavior still
needs the Windows app.

## T-4.1 Preview proof kind matches the ledger claim

Files: `tests/coverage/DqixPreviewCompletionProbe.cs`, `Models/DqixModelRaster.cs`,
`ci/Build-DqixCoverageLedger.ps1`, `tests/coverage/Verify-DqixCoverageLedger.ps1`.
Reviewer additions: renderer exposes `HasVisibleGeometry` which can be false; count how
many blank frames are unknown; retain reader evidence; track visible geometry, verified
material binding, animation playback and actual GUI opening separately; require visible
pixels for a geometry pass with a named result for intentionally invisible content; test a
degenerate triangle, flat-colour model and known textured model; display evidence commit
alongside totals.

Steps:
1. Run/render a degenerate triangle, flat-colour geometry, a known textured model and a
   BCFG clip-name table; check `HasVisibleGeometry`, target status/kind and CSV `scope`.
2. Rebuild/verify ledger from the supplement; compare `preview` and proof-type counts with
   definitions; check evidence commit is recorded beside totals.
3. Recompute counts (13,605 supplement rows, 11,724 pass, 1,881 refused, 8,665 flat
   `native-nsbmd-geometry-render`, 126 `bcfg-clip-name-table-partial`, ledger preview yes
   94,687) and report blank-frame count as unknown unless measured.

Pass: model pass requires `HasVisibleGeometry == true`; flat render and partial BCFG table
are not `full_row` preview passes unless the definition is changed and counts recomputed;
intentionally invisible content gets a named result; counts and evidence commit shown.
Fail: empty geometry render passes, or partial/flat renders appear as full-row `preview=yes`
without a definition change.

Automated: `4.1` checks renderer `HasVisibleGeometry` on degenerate and flat triangles and
that the probe references `HasVisibleGeometry`. Known textured model, blank-frame count and
ledger rebuild need the real inventory + ROM.

## T-4.2 Ledger verifier accepts a fixed row and catches a new break

Files: `tests/coverage/Verify-DqixCoverageLedger.ps1`, `ci/Build-DqixCoverageLedger.ps1`.
Reviewer additions: require a reason for each unresolved operation; track resolutions by
resource ID; flag new regressions separately; keep reviewed source hashes; prove one
legitimate resolution passes, one missing reason fails, a newly broken row is caught even
when a different row improves.

Steps:
1. Copy ledger/summary. Pick a non-gap row with `preview=no`, `converted_export=yes`; change
   it to `preview=yes` with matching evidence, clear its reason and set `failure` to
   `not_applicable`; update counts/hashes as the builder does (or rebuild from a small
   improved manifest).
2. Run `Verify-DqixCoverageLedger.ps1`: the improved ledger must pass; non-gap failure count
   13,527 must be accepted and reported.
3. Negative A: remove one `preview=yes` proof while another row improves; verifier must
   still fail and flag the newly broken row separately.
4. Negative B: leave an unresolved row with `failure=yes` and empty reason; verifier must
   fail. Check reviewed source hashes are kept.

Pass: legitimate resolution passes; missing reason fails; new break is caught even when a
different row improves; no "BASELINE REGRESSION: failure non-gap yes 13527 is below
baseline minimum 13528".
Fail: the exact failure floor (13,528 non-gap; 20,991 all-row) rejects any improvement.

Automated: `4.2` source contract checks that `failure` is absent from both monotonic
baseline floors and that unresolved rows still require a reason. The end-to-end improved/
broken-ledger runs need the canonical ledger and manifests.

## Automated test summary for this turn

Run on `3ba3821f`: `RESULT total=12 pass=0 fail=12` (all red as expected for the defects;
details and measurements in
`docs/workbench/agent4-review-regression-comparison-2026-12-26.md`). Tests that are
source-contract checks (2.3, 3.1, 3.2, 4.2, and the handoff part of 1.1) are labelled so;
they are not manual GUI verification and do not cover the real-application steps listed
above.
