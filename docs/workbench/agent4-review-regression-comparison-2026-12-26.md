# Agent 4 review-regression comparison and automated tests (3ba3821f)

Date: 26 December 2026. Branch: `work/agent4-review-qa-2026-12-26`.
Scope: compare the reviewer's own Change/Regression text (`reviewer-regressions-3ba3821f.md`,
attached this turn) with Agent 4's first regression list
(`tests/agent4/code-review-regressions-2026-12-26.md`, commit `356b67a`) for
`release/v1.0-integration` at `3ba3821f`, close the gaps, and add automated tests.
Only `docs/workbench/agent4-*` and `tests/agent4/**` were written. No production source,
another agent's tests, the registry or `release/v1.0-integration` was changed. Nothing was
pushed.

## Verdict per finding (my first list against the reviewer's regression)

| # | Verdict | Why | What changed in the list |
| --- | --- | --- | --- |
| 1.1 | weaker | Reviewer adds picker start, nested member, hex + raw + converted export, reopen, metadata usable without source, full hash against checkpoint + inventory, and explicit choice beating a stale env; my list had env-clear + Prepare/Start + stale env but no explicit handoff contract or metadata-without-source proof. | Added all reviewer entry points; automated test checks metadata without ROM and the explicit ROM handoff contract. Full picker/CLI path still needs Windows app + real ROM. |
| 1.2 | weaker | Reviewer adds cache truncated at a row boundary, header fields 7 and 8, latch-held scan with a known text member, stale publish discarded by workspace generation, valid cache kept on failure; my list had the startup two-call race, header 7 zero rows and reuse, but no boundary truncation, field 8, latch or failure retention. | Added boundary truncation, field 8 and reuse/refusal checks (automated); latch/scan/workspace-generation steps need a prepared workspace and Windows app. |
| 1.3 | stronger | My list already covered wrong ROM, wrong row SHA, provenance `SourceSHA256` against the row hash, raw/single/batch/texture-member and partial hex; reviewer adds two synthetic resources with the same ID and length one byte different and "reject before publishing" for all three exports. | Kept both; automated test uses the synthetic pair and checks hex, raw, single and batch refuse with no destination files, plus the matching case. Texture-member preview refusal needs a texture-member fixture / real ROM. |
| 1.4 | same | Both require a forced failure after one move and a separate manifest write failure (sync and UI paths), with completed counts kept. Reviewer adds retry, progress counts and unrelated-file retention; my list had sentinel file, no partial folder, retry and both batch paths. | Kept both; automated test forces the second move and the manifest directory failure; sentinel-folder and retry steps remain manual/real workspace. |
| 2.1 | weaker | Reviewer names the exact no-UV triangle followed by a UV triangle (`f 4/4 5/5 6/6` instead of `f 4/1 5/2 6/3`), requires checking referenced coordinates (not just bounds), and a fixture of two identical material names differing in opacity; my list had four part orders but no opacity fixture and only range/own-UV checks. | Extended with the exact two-triangle example, both orders, referenced-index check, and the opacity fixture; automated for the product OBJ/MTL writers. |
| 2.2 | weaker | My list named the mirror rules but missed the `repeat=off, mirror=on` case (current code writes 33648, expected 33071) and independent S/T axes; reviewer also warns a texture sampled inside the first tile hides the error. | Replaced with the reviewer's full four-combination table per axis, expected `!repeat ? 33071 : mirror ? 33648 : 10497`; automated on product `BuildMaterial` for both axes. Visual mirrored-repeat proof still needs Blender with an asymmetric texture and UVs outside the unit square. |
| 2.3 | weaker | Reviewer adds passing the selected phase explicitly from the UI, displaying the exported phase in the success message, a mixed day-only/night-only scene, and moving work off the UI thread after choices are captured; my list had phase 0 vs 2, 3, empty phase and freeze but no success-message phase or day-only/night-only scene. | Added phase-in-success-line and phase-through-action checks (source contract automated); mixed phase scene render in Blender needs a real map workspace. |
| 3.1 | weaker | Reviewer adds preserving original + rollback exceptions together, injecting a failed directory move during rollback, releasing the lock and restarting to see previous output + receipt restored and journal then removed, and rethrowing cancellation from receipt verification/area-manifest; my list had locked rollback and restart but not receipt verification cancellation or preserved dual error text. | Added receipt-cancellation and unconditional-journal-close checks (source contract automated); fault-injected lock/restart needs a real preparation kernel build and workspace. |
| 3.2 | weaker | Reviewer adds a bounded sibling byte cache, reporting unreadable sibling dependencies instead of swallowing every read error, cancellation inside long sibling loops, cold/warm batches of 1/50/500 within and across archives with physical reads/time/memory/cancel latency/output hashes, and first-search keystroke timing; my list covered the 500 x 104,031 cost, empty parent, current-row exclusion and cancel but no bounded cache or measurements. | Added AllFilesPage `ReadSiblingSources` no-full-scan check and probe bounded-cache/exclude-current/no-swallow/cancel checks (source contract automated); measurements need the real inventory/workspace. |
| 3.3 | weaker | Reviewer adds both raw and converted 501-row entry points, shared validation/worker lifetime, cancelling on disposal, worker-owned cleanup and preserved completed-row record; my list had async 501 and dispose but not raw 501 or the worker record. | Added raw 501, sync 501, async 501 and disposal-during-batch record checks (automated with a synthetic multi-file ROM and hidden WinForms host). |
| 4.1 | same | Both require `HasVisibleGeometry` to gate a model preview pass, separate flat-color render and partial BCFG proof from `full_row`, and report counts. Reviewer adds degenerate triangle, known textured model, blank-frame unknown count and an evidence commit beside totals; my list had flat/BCFG and recomputation but no degenerate case. | Kept both; automated renderer test checks degenerate and flat triangles; probe contract test requires `HasVisibleGeometry`. Known textured model, blank-frame count and ledger rebuild need the real inventory + ROM. |
| 4.2 | weaker | Reviewer adds a reason for each unresolved operation, resolution tracking by resource ID, flagging new regressions separately, keeping reviewed source hashes, and proving one legitimate resolution passes, one missing reason fails, and a newly broken row is caught even when another row improves. My list had one fixed row accepted and one lost proof rejected. | Added no failure baseline floor check and reason-required check (source contract automated); full improved-ledger run needs the canonical ledger and manifests. |

## Weak-test warnings from the reviewer (none repeated)

1. **Texture sampled inside the first tile hides the glTF mirror error.** The automated 2.2
   test reads the sampler `wrapS`/`wrapT` fields directly for all four combinations on each
   axis; it does not sample pixels. The pixel/visual proof is listed as a separate manual
   Blender step with an asymmetric texture and UVs outside the unit square.
2. **Cancellation test cancels before conversion starts.** The 1.4 automated test does not
   use cancellation at all; it injects the second-move failure and the manifest-directory
   failure after output is being written. The 3.3 disposal test starts the batch, waits for
   the destination to appear and then disposes the page; it checks the row result count is
   below the total and the record is kept. Mid-batch cancellation via token while converting
   is still a manual/real-workspace step and is not claimed as proven.
3. **Performance harness calls `SetRomPath` and misses the handoff defect.** `SetRomPath` is
   used only to bind a synthetic ROM for 1.3/1.4/3.3 unit paths. The 1.1 automated check is
   an explicit handoff contract on `Program.cs`/`DqixTextureViewer.cs`; the real picker/CLI
   and stale-env proof is listed as needing the Windows app and a real ROM, not as passed.
4. **Existing panel tests load synchronously before indexing.** The 1.2 automated test only
   exercises `DqixMemberIndex.Load/Explain` cache validation (rows/header fields 7 and 8,
   truncation). It does not treat synchronous `LoadInventory` as proof of the startup race;
   the latch-held scan and cache reuse after a real scan need a prepared workspace with
   packages and the Windows app.

## Named second entry points (added to the list and where testable, to the runner)

- Explicit ROM choice against a stale environment variable: list T-1.1 step 4; handoff
  contract in runner; full run needs Windows app + real ROM.
- Cache reuse and cache truncated at a row boundary: list T-1.2 steps 4-5; automated in
  test 1.2 (truncated boundary and consistent cache); real cache reuse after a scan needs
  the prepared workspace.
- Both raw and converted batch entry points with 501 rows: list T-3.3; automated in test
  3.3 (raw `ExtractBatch`, sync `ExportConvertedBatch`, async `StartExportConvertedBatch`).
- Page close during a converted batch: list T-3.3; automated in test 3.3 (dispose while
  the batch runs, worker completion, record kept).
- Mixed day-only and night-only scene: list T-2.3; phase pass-through/success-line source
  contract automated; actual mixed scene export/render needs a real map and Blender.
- Two identical material names that differ in opacity: list T-2.1; automated OBJ MTL key
  check in test 2.1 (two `newmtl` definitions and the `d` opacity line). The glTF material
  key already includes alpha; the OBJ key does not.

## Automated tests

Runner: `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1` (Windows PowerShell 5.1,
`-STA`). It compiles the product helper sources once via `scripts/CompileAll2.ps1`, builds
synthetic NDS ROMs and inventory JSON under `-TestRoot` (default temp folder), and asserts
the FIXED behaviour. On `3ba3821f` every test is expected RED because the defects are still
present. A skipped or missing test is not a pass; the runner exits 1 if any selected test
fails.

| Test | Kind | What it runs | Needs beyond the runner |
| --- | --- | --- | --- |
| 1.1 | Behavioural + source contract | Metadata visible/hex refused without ROM; `InventoryBuilder` not env-only; `Program` passes ROM explicitly to viewer | Full picker/CLI, stale env, reopen, hash-vs-checkpoint: Windows app + real ROM |
| 1.2 | Behavioural | `DqixMemberIndex.Load`: zero rows with promised members refused; truncated row boundary refused; header field 8 mismatch refused; consistent cache accepted | Latch scan, workspace generation, rebuild Text/Gameplay: prepared workspace + Windows app |
| 1.3 | Behavioural | Synthetic NDS pair same ID/length one byte different: hex, raw, single and batch converted refuse; matching ROM passes with `SourceSHA256 == row.SHA256` | Texture-member preview refusal: texture-member row/real ROM |
| 1.4 | Behavioural + injector | Single export second move blocked (no output without provenance, no partial folder); async batch manifest directory failure keeps `Written=1`, row result and reports failure | User-selected empty folder with sentinel; retry: real workspace/Windows app |
| 2.1 | Behavioural | `WriteObj` two-triangle UV case both orders (`f 4/1 5/2 6/3`); `WriteObjMaterials` two same-name parts with alpha 31 vs 15 -> two definitions + `d` line | None (fully automated) |
| 2.2 | Behavioural | `BuildMaterial` sampler `wrapS`/`wrapT` for all four combinations on each axis | Visual mirrored-repeat proof: Blender, asymmetric texture |
| 2.3 | Source contract | `ExportGeometryTo`/`ExportSceneTo` pass `SelectedTimeOfDay`; success lines name the day phase | Mixed day-only/night-only scene: real map workspace + Blender |
| 3.1 | Source contract | No `finally { transaction.Abort(); }`; unguarded `Abort()` journal delete; `ReceiptProblem` rethrows cancellation | Rollback fault injection, lock release, restart, receipts: preparation kernel + workspace |
| 3.2 | Source contract | `ReadSiblingSources` does not scan all `inventory.Entries`; probe sibling loop excludes current row, reports errors, honours cancellation, bounds cache | 104,031-row measurements, cold/warm 1/50/500, search timing: real workspace |
| 3.3 | Behavioural | Raw/sync/async 501 rows refused with no output; dispose during running converted batch cancels and keeps completed-row record | None for the harness; real GUI close behavior still needs Windows app |
| 4.1 | Behavioural + source contract | Renderer: degenerate triangle frame has dimensions and `HasVisibleGeometry=false`; flat triangle `true`; probe references `HasVisibleGeometry` | Known textured model, blank-frame count, ledger rebuild: real inventory + ROM |
| 4.2 | Source contract | `failure` absent from both monotonic baseline floors; unresolved failure still requires a reason | Improved-ledger end-to-end run: canonical ledger + manifests |

### Run on `3ba3821f` (this tree, this turn)

Command (compile cache from the first run reused):

```
DQIX_COMPILE_CACHE=<temp>\dqix-a4-tests-run1\compile-cache \
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1 \
  -TestRoot <temp>\dqix-a4-tests-run9
```

Result: `RESULT total=12 pass=0 fail=12`. `3ba3821f` is unchanged, so all 12 assertions of
fixed behaviour are red as expected; this is not evidence that any fix passes. First cold
compile took 41,232 ms; cached compile took about 1,067 ms. Total run about 30 s (3.3 takes
about 19 s because the buggy page does not cancel its worker on dispose).

Failure messages seen (one per test):

- 1.1: `InventoryBuilder must not be the env-only ROM lookup` (1.1).
- 1.2: zero-row cache that promises 1 member was accepted (Detail empty).
- 1.3: partial hex read on the one-byte-different ROM returned hex bytes instead of refusing.
- 1.4: single export left `member.c` with no `provenance.json`; async manifest failure lost
  `Written=0` and `Rows=0`.
- 2.1: textured face was `f 4/4 5/5 6/6` (expected `f 4/1 5/2 6/3`).
- 2.2: `S off/mirror wrapS` was 33648 (expected 33071).
- 2.3: `ExportGeometryTo` does not pass `SelectedTimeOfDay`.
- 3.1: `PrepareService` still has `finally { transaction.Abort(); }`.
- 3.2: probe sibling loop still swallows read errors (and `ReadSiblingSources` still scans
  every inventory entry, checked before the probe checks).
- 3.3: async 501-row start was accepted and wrote output; disposed page kept no batch record.
- 4.1: preview probe does not reference `HasVisibleGeometry` (renderer degenerate/flat
  assertions passed before this check).
- 4.2: `BaselineMinYesAll` still has a monotonic `failure` floor.

### Not run / not claimed

- No test was run on `release/v1.0-integration` after a fix; no fix exists in this branch.
- Not run: real picker/CLI handoff on Jay's screen, real ROM, prepared workspace, 104,031-row
  inventory, real map scene/Blender, preparation rollback lock fault, full ledger rebuild.
- The 12 red results prove the tests detect the current defects and that the synthetic ROM/
  inventory harness works; they do not prove any repaired behaviour.
- The reviewer's counts for 4.1 (13,605 supplement rows, 11,724 pass, 1,881 refused, 8,665
  flat `native-nsbmd-geometry-render`, 126 `bcfg-clip-name-table-partial`, ledger preview
  yes 94,687, inventory 104,031) match the earlier QA record; they were not recomputed again
  this turn and no blank-frame count is known.

## Defects

All 12 review findings remain open at `3ba3821f`; this turn adds no production fix. New
weak-test issue found in Agent 4's own first list: T-2.2 did not state the
`repeat off/mirror on -> 33071` expectation explicitly and did not require checking S and T
independently; corrected here.

## Integration

- New: `tests/agent4/Invoke-Agent4ReviewRegressionTests.ps1`,
  `docs/workbench/agent4-review-regression-comparison-2026-12-26.md`.
- Updated: `tests/agent4/code-review-regressions-2026-12-26.md`.
- No root `Test-Dqix*.ps1` added, so no registry change.
- Nothing merged into `release/v1.0-integration`; no push.
