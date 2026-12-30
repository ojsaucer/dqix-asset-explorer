# Apicula independence: measurement and blockers (2026-12-29)

## Scope

This report evaluates whether Apicula can leave the distribution. It does not remove or change Apicula. The accepted worktree retains the app fallback. The prepared USA workspace used for receipt and coverage inspection was `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` (ROM extraction already present; no new extraction or whole-ROM preparation was run).

The measured outputs below distinguish paired native/Apicula work from existing single-path receipts. Pixel equality is the asset parity bar; PNG byte serialization differences are not treated as asset differences.

## 1. Measurable gains

### Paired candidate conversion and write slice

Two accepted 200-context runs on prepared USA inputs measured the same bounded operation: native or Apicula processes the selected Nitro model/bank/pattern context, resolves texture/palette references, decodes, and writes its PNG candidates. Each run reported 566 Apicula PNGs and 566 native PNGs, with 566/566 decoded-pixel comparisons equal and no missing names. These are conversion-slice measurements, not total preparation timings.

| Accepted sample | Contexts | Apicula | Native | Difference (native minus Apicula) | Output parity |
|---|---:|---:|---:|---:|---|
| A | 200 | 34,506 ms (60.965 ms/PNG) | 9,220 ms (16.290 ms/PNG) | -25,286 ms | 566/566 pixel-equal |
| B | 200 | 39,119 ms (69.114 ms/PNG) | 14,369 ms (25.387 ms/PNG) | -24,750 ms | 566/566 pixel-equal |
| Range | 200 each | 34,506–39,119 ms | 9,220–14,369 ms | savings 24,750–25,286 ms | both samples exact |

Both samples are bounded samples from the prepared workspace. They do not include scan, selection, input copying, pixel comparison, full 2D candidate generation, texture stage, or index/library stage. The two accepted reports each establish a paired run on the same real inputs within that run and the same output counts; the retained machine-readable receipt in this checkout is sample A. Sample B is carried forward from the accepted measurement report, and its exact context list is not retained here. This is not a whole-workspace or whole-ROM speed claim.

The selector failure was caused by joining manifest paths that were already absolute beneath the workspace to the workspace a second time. The fix resolves absolute paths directly and relative paths beneath the workspace, selects an explicit context list exactly, and throws a diagnostic error if a request for N contexts produces zero. Its focused regression passed 4 checks. The fix is commit `469ba5d`.

The exact list for this repeated bounded sample is retained at [`artifacts/apicula-independence-2026-12-29/candidate-contexts-200.json`](../../artifacts/apicula-independence-2026-12-29/candidate-contexts-200.json). Three fresh paired runs used those same 200 contexts in the same order, including 20 pattern-animation contexts. Each pair wrote 566 PNGs on both sides; every name set matched and all 566 decoded pixel buffers were equal. Timings were Apicula 29,031 / 30,562 / 29,039 ms (median 29,039 ms, range 29,031–30,562, spread 1,531 ms) and native 5,179 / 5,048 / 4,489 ms (median 5,048 ms, range 4,489–5,179, spread 690 ms). This remains a bounded conversion sample, not a whole candidate-stage measurement.

Separately, three paired `CandidateStage.RunFull` runs used the same complete prepared-workspace candidate inputs: 3,216 product Nitro context groups plus prepared 2D inputs. The exact input list is retained at [`artifacts/apicula-independence-2026-12-29/candidate-stage-contexts-all.json`](../../artifacts/apicula-independence-2026-12-29/candidate-stage-contexts-all.json), with per-run inputs and output comparison summaries at [`candidate-stage-paired-summary.json`](../../artifacts/apicula-independence-2026-12-29/candidate-stage-paired-summary.json). Native times were 99,786.4 / 102,415.7 / 87,550.5 ms (median 99,786.4 ms, range 87,550.5–102,415.7, spread 14,865.2 ms). Apicula times were 180,956.6 / 260,026.0 / 225,106.1 ms (median 225,106.1 ms, range 180,956.6–260,026.0, spread 79,069.3 ms). These are measurements of the same stage and same input set, but they do **not** establish an acceptable native win because output parity failed: each native run wrote 21,136 PNGs and each Apicula run wrote 21,127; the name sets had 0 missing-from-native, 9 native-only, and 21,127 matched names. Of those matched names, 7,226 were pixel-equal and 13,901 were pixel-different, totaling 9,287,702 differing pixels. Timings are reported as observations only, not as a speed claim. The 9 native-only names are `images/i0021128.png` through `images/i0021136.png`.

### Prepared-workspace stage receipts (native pipeline only)

These are the already-existing stage receipts for the prepared workspace, not paired native-versus-Apicula timings. They include each stage’s action and receipt-write window. There is no alternate Apicula implementation for the texture indexing/extraction stage or for library/index generation, so they cannot honestly be paired with an Apicula timing under the current product stage contract.

| Product stage | Existing native receipt: action | Receipt total | Output count | Interpretation |
|---|---:|---:|---:|---|
| Candidate stage (`candidates`) | 505,020.323 ms | 505,022.004 ms | 23,529 files, including 21,127 PNGs | Full candidate stage; not comparable to the 200-context conversion slice and no same-window Apicula full-stage receipt is available. |
| Texture export/indexing (`textures`) | 467,066.669 ms | 467,068.063 ms | 77,036 files | Native `TextureStage`; it inventories/extracts/indexes source resources and does not invoke Apicula. |
| Library/index write (`library`) | 271,571.996 ms | 271,573.192 ms | 32,263 files, including 32,052 PNGs | Native `LibraryStage`; writes the searchable asset/index/library outputs. No Apicula alternate exists. |

A paired total across these three product stages is **unmeasured**. Adding the candidate slice to full-stage receipts would combine different work windows. Scan and selection are also **unmeasured as separate boundaries**: the current preparation stage registry has no separately timed scan or selection stage, and the two-context-list reruns did not start.

### Why the required twice-per-path paired full-stage result is still open

The current product stage path is `PrepareService` → `CandidateStage.RunFull`, `TextureStage.Run`, and `LibraryStage.Run`. `DQIX_CANDIDATE_APICULA_FALLBACK=1` switches only the candidate Nitro reference-reading fallback. It does not switch the texture or library/index stages to Apicula. `Invoke-DqixRomPreparation.ps1` would reuse verified receipts unless forced, and forcing it would create a fresh full preparation, which was excluded for disk/time reasons. The existing 200-context pair is the honest matched timing currently available; it does not satisfy a repeated full-stage comparison.

## 2. Coverage against Apicula on this workspace

### Counts and parity

| Scope | Apicula output | Native output | Pixel result | Limit |
|---|---:|---:|---|---|
| Accepted 200-context conversion sample A | 566 PNGs | 566 PNGs | 566/566 equal | Bounded context sample. |
| Accepted 200-context conversion sample B | 566 PNGs | 566 PNGs | 566/566 equal | Bounded context sample. |
| Prepared workspace `TEXTURE_EXPORT` | 77,036 stage files; no PNGs in this manifest | 77,036 native stage files; no PNGs in this manifest | No full Apicula output-set comparison exists | This is the product resource inventory/extraction stage, not the converter’s `--more-textures` output. |
| Prepared workspace full candidate stage (`CandidateStage.RunFull`) | 21,127 PNGs in each of 3 runs | 21,136 PNGs in each of 3 runs | 7,226/21,127 matched names pixel-equal; 13,901 pixel-different; 9 native-only; none missing from native | Paired full candidate-stage sample; output parity failed, so no speed claim. |
| Prepared workspace `TEXTURE_LIBRARY` | No Apicula implementation | 32,263 files, 32,052 PNGs | Not applicable | Native searchable library and index outputs. |

The batch parity criterion was matching PNG name sets plus decoded-pixel equality. Byte-for-byte PNG equality is not required.

### Native omissions and remaining fidelity gaps

- **Six unproven NSBTX bank textures:** left out because the bank does not contain one uniquely named same-bank `<texture-name>_pl` palette. No name or palette is guessed. Apicula also emitted no PNG for these entries in the five-bank comparison:
  - `C01M00T1.nsbtx`: `t04gds02`, `t04gds04`, `t04grs01`, `t04str02` (indices 8, 9, 12, 19).
  - `F07M02T1.nsbtx`: `f07m02eff02` (index 13).
  - `M02M04T1.nsbtx`: `m02m04wtr01` (index 27).
- **Thumbnail pixel fidelity:** 25/40 models differ between native `GenerateMaster` and Apicula across the accepted 40-model samples. The defect remains open; texture-name/palette selection, alpha mask, missing pixels, and framing were ruled out for the initial mismatch set, but per-part UVs, vertex colours, raster colour arithmetic, and draw state have not been instrumented and diffed.
- **Proven thumbnail path split:** source inspection proves both `GenerateMaster` paths use the shared pose rule, but receive different model interpretations before rasterization. The native branch in [`DqixThumbnailGenerator.cs`](../../src/DqixDesktop/Models/DqixThumbnailGenerator.cs#L301) verifies bytes, calls `DqixNsbmd.ReadGeometry`, builds `NativeInterpretation` with `ResolveExportBindings`, then renders through `DqixModelRasterizer`. The fallback branch at [the converter path](../../src/DqixDesktop/Models/DqixThumbnailGenerator.cs#L980) calls `Load`/`LoadThumbnail`; Apicula emits one or more DAE files and the resource loader parses them with `DqixModelGeometry.Read` ([conversion and parse boundary](../../src/DqixDesktop/DqixModelResources.cs#L3218)). Both adapters then enter the same `RunPoseRule` and rasterizer. This proves the first split is native NSBMD plus verified-binding interpretation versus Apicula DAE mesh/material interpretation; it does **not** prove which per-part value causes the pixels to differ. No binding rule or render rule was changed. To close the cause, capture both paths’ per-part UVs, vertex colours, raster colour arithmetic inputs, and draw state for one differing model, then diff those values against its pixel diff.
- **Remaining app dependencies:** Apicula is still used as a candidate fallback and in model preview, map-scene conversion, player/equipment previews, texture conversion/export, and diagnostics. The invocation inventory and individual failure behavior remain in [the dependency audit](apicula-dependency-audit-2026-12-29.md).

## 3. Blockers before distribution removal

1. Explain and resolve the full-stage candidate output discrepancy: 9 native-only names and 13,901 pixel-different matched PNGs. Keep the passing 200-context parity sample distinct from this failed full-stage parity result.
2. Add or identify a contract-equivalent Apicula path for the full texture export and library/index stages. Today the product texture stage is native and the library/index stage has no Apicula backend; there is no fair paired full-stage timing for them.
3. Produce repeated, identical-window full candidate-stage timings with the fallback enabled and disabled, then repeat texture export and index timings only if a real alternate path exists. Keep scan/selection separately timed if they are to be part of the total.
4. Resolve the six palette-unproven bank entries with source evidence, and close the known thumbnail pixel defect with instrumented per-part render-input comparison at the proven native/DAE interpretation split.
5. Migrate remaining app call sites and retain parity/fallback coverage before making a separate distribution decision. Apicula remains bundled for now.

## Decision

The evidence shows exact parity on the bounded 200-context candidate conversion sample and repeated same-window timings for the full candidate stage. The full-stage output parity failed substantially (13,901 pixel-different files and 9 native-only files), so its timings do not establish a speed win. Texture stage, library/index stage, scan, and selection still lack contract-equivalent paired timing windows. Apicula cannot be removed from the distribution on this evidence.

