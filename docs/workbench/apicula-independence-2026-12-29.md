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

A fresh attempt to repeat the saved-list run and a second attempt using the harness’s deterministic selection both stopped before conversion with the same harness error: `Only 0 candidate contexts available; requested 200.` No time from either failed attempt is counted. Repeating that harness route is stopped; the candidate batch selector needs repair before another measurement.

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
| Prepared workspace `TEXTURE_CANDIDATES` | No same-run full Apicula baseline retained | 23,529 files, 21,127 PNGs | No full baseline comparison | Current native receipt is not interchangeable with a full Apicula conversion. |
| Prepared workspace `TEXTURE_LIBRARY` | No Apicula implementation | 32,263 files, 32,052 PNGs | Not applicable | Native searchable library and index outputs. |

The batch parity criterion was matching PNG name sets plus decoded-pixel equality. Byte-for-byte PNG equality is not required.

### Native omissions and remaining fidelity gaps

- **Six unproven NSBTX bank textures:** left out because the bank does not contain one uniquely named same-bank `<texture-name>_pl` palette. No name or palette is guessed. Apicula also emitted no PNG for these entries in the five-bank comparison:
  - `C01M00T1.nsbtx`: `t04gds02`, `t04gds04`, `t04grs01`, `t04str02` (indices 8, 9, 12, 19).
  - `F07M02T1.nsbtx`: `f07m02eff02` (index 13).
  - `M02M04T1.nsbtx`: `m02m04wtr01` (index 27).
- **Thumbnail pixel fidelity:** 25/40 models differ between native `GenerateMaster` and Apicula across the accepted 40-model samples. The defect remains open; texture-name/palette selection, alpha mask, missing pixels, and framing were ruled out for the initial mismatch set, but per-part UVs, vertex colours, raster colour arithmetic, and draw state have not been instrumented and diffed.
- **Remaining app dependencies:** Apicula is still used as a candidate fallback and in model preview, map-scene conversion, player/equipment previews, texture conversion/export, and diagnostics. The invocation inventory and individual failure behavior remain in [the dependency audit](apicula-dependency-audit-2026-12-29.md).

## 3. Blockers before distribution removal

1. Fix the 200-context batch selector so an explicit list and deterministic selection both resolve actual candidate contexts. Its two attempts in this pass failed before any conversion with `Only 0 candidate contexts available; requested 200.` No new timing is inferred from them.
2. Add or identify a contract-equivalent Apicula path for the full texture export and library/index stages. Today the product texture stage is native and the library/index stage has no Apicula backend; there is no fair paired full-stage timing for them.
3. Produce repeated, identical-window full candidate-stage timings with the fallback enabled and disabled, then repeat texture export and index timings only if a real alternate path exists. Keep scan/selection separately timed if they are to be part of the total.
4. Resolve the six palette-unproven bank entries with source evidence, and close the known thumbnail pixel defect with instrumented render-input comparison.
5. Migrate remaining app call sites and retain parity/fallback coverage before making a separate distribution decision. Apicula remains bundled for now.

## Decision

The evidence shows a real gain on the bounded 200-context candidate conversion slice: 24.750–25.286 seconds saved per measured sample with exact pixel parity. It does not establish a whole-preparation gain because the full candidate stage, texture stage, library/index stage, scan, and selection do not share repeated paired timing windows. Apicula cannot be removed from the distribution on this evidence.

