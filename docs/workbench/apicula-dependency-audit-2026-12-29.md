# Apicula dependency audit — 2026-12-29

## Scope and evidence

This is an inventory and measurement report. Apicula remains bundled and packaging is unchanged. Source tracing was performed at base b244752e51c4ced8ca4ec985c31119f732d3844b. Runtime measurements below come from the real USA ROM and existing prepared workspace at agent3-real-rom-2026-12-19\ws-real\a5bbe96f69256d97\b-251d452f2153. No fresh full preparation was run; the later native-first measurements are a bounded 200-context conversion slice.

The table lists repository call sites that actually start Apicula. Frequencies distinguish source-defined frequency from an observed receipt; where a receipt does not record child-process counts or per-child clocks, those values are explicitly unmeasured.

## Invocation inventory

| Call site | Purpose / inputs | Frequency in one preparation or run | Timing evidence | Missing / failure behavior | Native replacement candidate |
|---|---|---|---|---|---|
| src/DqixDesktop/Preparation/CandidateNitro.cs:380 | Fallback: apicula info on up to 64 paths in a Nitro context; extracts model/material texture and palette reference names for candidate generation. | Native static common-material bindings plus BTP0 pattern references run by default. Set DQIX_CANDIDATE_APICULA_FALLBACK=1 to use the previous Apicula info path for the whole stage. Fallback frequency is ceil(pathCount/64) per eligible context. Prior receipt: 3,216 contexts inspected; exact eligible count remains unrecorded. | Focused real sample T00GDS01.nsbmd: Apicula info 1,045 ms, exit 0, zero files emitted; native lookup 29 ms. Bounded 200-context conversion slice below: Apicula 35,503 ms; native parse/bind/decode/write 9,106 ms. | Fallback resolves and SHA-256 verifies pinned tool. Missing/unstartable becomes canonical missing-tool failure/review; nonzero/[ERROR] fails context; 180 s timeout, two attempts, then stage stops. | Native DqixTextureEvidence.ReadStaticMaterialBindings plus DqixNativeNitroPatternReader.Read. Static and BTP0 names are resolved against resources; ambiguous duplicate names remain unresolved and are reported. |
| src/DqixDesktop/DqixModelResources.cs:2597, callers :3071 and :3214 | Converts one verified NSBMD, optionally with attached NSBCA inputs and --all-animations, into intermediate DAE/clip outputs for model preview. | Cold preview: one conversion; thumbnail may start one early conversion while bindings resolve. Cache hits avoid conversion. Rebuild/full preview can convert once per load. No fixed preparation-wide count. | Runtime conversion.json records elapsed ms, but no matching runtime conversion receipts were present in audited workspace; unmeasured here. | 20 s timeout, 64 KiB log cap, 16 MiB output cap, output shape/link validation; cancellation kills child; nonzero exit rejects conversion. | DqixNsbmd.ReadGeometry already parses native geometry; native animation readers and pose/export code consume clips. |
| src/DqixDesktop/Maps/DqixAreaScenes.cs:1228 | Converts staged map model plus extra resources for map-scene geometry/material inputs. | One conversion for each needed uncached map-scene load; depends on selected area and cache state. No receipt count. | Per-call timing not retained by caller; unmeasured. | Inherits ConvertBounded timeout, output/log bounds, cancellation and validation. Failure withholds scene conversion. | Native map readers in Maps/ and DqixMapGeometryExport.cs; exact scene parity remains to validate. |
| src/DqixDesktop/Player/DqixPlayerStage0Panel.cs:702 | Converts selected player/equipment model member to DAE for stage-0 preview cache. | One per uncached selected member; memoized by manifest/stamp. Not preparation. | No per-member receipt; unmeasured. | Shared bounded conversion; failure recorded as member failure and preview unavailable. | Native NSBMD geometry and model-preview pipeline; player-specific parity remains to validate. |
| src/DqixDesktop/Program.cs:851 (-ApiculaProbe) | Explicit diagnostic: copies a supplied model into staging, converts it once, prints output count/bytes. | Exactly one per command invocation. | Not run for this audit; unmeasured. | Missing tool exit 3; missing source exit 2; bounded-converter exception; empty output exit 4. | Native model reader as read-only diagnostic, Apicula retained as comparison oracle. |
| scripts/Export-DqixTextures.ps1:482 | Converts each eligible unresolved Nitro group containing BMD0 or BTX0 using --more-textures; outputs PNGs/logs. | One child per eligible group not skipped by -SkipConversions; input/filter dependent. | Existing real texture-stage action 2,517,777 ms; total 2,626,143.2848 ms. Focused single BMD sample: Apicula convert 1,054 ms; native texture decode and PNG write 333 ms. | 120 s timeout, cancellation kills; nonzero/timeout recorded as failure; warnings/errors or too few PNGs become needs-review. Missing dependency fails preflight. | Graphics/DqixTextureEvidence.cs native TEX0/PLTT0 decoder. |
| scripts/Export-KnownCompressed.ps1:87 | Converts unfinished standard-LZ-decoded BMD0/BTX0/BTP0/BTA0 groups for a bounded research/export batch. | One child per unfinished group until -MaxSeconds budget; resumes from report. Not normal preparation. | Script stores batch seconds only; no audited run receipt. | Per-item limit up to 30 s or remaining budget; errors recorded in CSV and loop continues. | DqixModelResources.cs and Graphics/DqixTextureEvidence.cs native model/texture/animation parsers. |
| scripts/Build-DqixPlayerEquipmentModelSamples.ps1:25 | Research converter pass over equipment model members. | One per uncached extracted BMD member in selected archives. | Manifest has no elapsed time; unmeasured. | Missing tool throws before iteration; failed exit/no DAE recorded per member; continues. | Native NSBMD geometry/skeleton readers and export path. |
| scripts/Inspect-DqixNativePlayerModels.ps1:11 | Runs apicula info once per supplied model path and saves text report. | Exactly one per supplied path. | Not run; unmeasured. | Missing tool throws; output redirected; no explicit exit-code gate. | Native NSBMD structural/model/material readers. |

Test scripts that compare native results against existing Apicula outputs do not launch Apicula. Dependency verification and runtime layout code locate/hash the executable but do not invoke it. Historical docs and packaging references are not process call sites.

## Existing native decoding

- Models: src/DqixDesktop/DqixModelResources.cs parses Nitro containers, inventories BMD0 and animation members, reads native NSBMD geometry, bindings/materials, clips and poses. Some preview paths still invoke Apicula for geometry conversion and validated cache/fallback output; this is not proof every preview is fully native.
- Textures: src/DqixDesktop/Graphics/DqixTextureEvidence.cs decodes native TEX0/PLTT0 and DS texture formats. DqixModelResources.cs binds decoded textures to materials. Graphics/DqixGraphics.cs is the GPU-facing bridge in the viewer pipeline. Broad texture export still invokes Apicula.
- Maps: src/DqixDesktop/Maps/ contains native map/resource readers; DqixMapGeometryExport.cs exports parsed map geometry; Maps/DqixAreaScenes.cs builds scenes. Some scene paths still call ConvertBounded, so map decoding is partial by resource/path.
- Animations: DqixModelResources.cs inventories/parses native BCA0/BTA0/BMA0/BTP0 members and exposes clip/pose/export operations. Apicula remains in preview conversion paths. A parsed clip does not mean every display/export path is independent.

## Measurements

| Measurement | Value | Evidence / limitation |
|---|---:|---|
| Real ROM | USA dqix.nds; SHA-256 a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32 | Existing prepared-workspace receipt. |
| Candidate stage | 389,809 ms action; 408,934.2106 ms total | stage-candidates.json; includes native work and Apicula info; candidate log says 3,216 contexts. |
| Texture export stage | 2,517,777 ms action; 2,626,143.2848 ms total | stage-textures.json; includes staging, conversion, logging and validation. |
| Full existing clean-room preparation | 3,304,893 ms (55.08 min) | docs/release/BUILD-RECEIPT.md, prior accepted exe/head; not this branch. |
| Focused Apicula info call | 1,045 ms | T00GDS01.nsbmd, real prepared USA workspace sample copied into temporary output folder; start 2026-12-29T14:50:23.1312396Z, end 14:50:24.1820749Z, exit 0, 0 files emitted by Apicula. stdout and stderr were captured as two harness logs. |
| Focused Apicula texture conversion | 1,054 ms | Same copied 2,388-byte BMD0; start 2026-12-29T14:50:54.6523436Z, end 14:50:55.7140901Z, exit 0, 3 files (1 DAE and 2 PNG). |
| Focused native texture output | 333 ms | Same BMD0, native binding lookup + native texture decode + PNG write, 2 PNGs. Compared with Apicula conversion, 721 ms shorter on this single sample. Not a full-stage speed claim. |
| Focused native binding lookup | 29 ms | Same BMD0, native Read + ReadStaticMaterialBindings, two valid bindings. |
| Full native-vs-Apicula parity at requested scope | Unmeasured | No new 8,804-model-context or 669-map-area comparison was run. |
| Bounded candidate conversion slice | 200 contexts; Apicula 35,503 ms; native 9,106 ms; difference -26,397 ms | Same 200 prior-selected contexts, same source inputs. Timers include Apicula conversion and native read/bind/decode/PNG write; exclude scan/selection, input copies, pixel comparison, and full preparation work. Per-context median: 176 ms Apicula / 21 ms native; min/max 138/261 ms and 3/760 ms. |
| Batch name/count parity | 199/200 contexts exact; 566 Apicula PNGs, 562 native PNGs, 562 shared names compared | One exception is a001449: four duplicate-name textures unresolved by the native combined-context binder. 0 skipped contexts. |
| Batch decoded pixels | 562/562 shared PNGs equal; 0 differing pixels | Pixel comparison used decoded 32-bit ARGB rows, not PNG hashes. The one unmatched set has only kanoke.png in common, which is pixel-equal. |
| Pattern-animation coverage | 20/200 contexts, 1,764 references | Native BTP0 reader regression parsed 10 real contexts / 933 references. |
| Batch temp budget | 249,200-byte observed peak, under the 500 MiB guard | Space checked before copies and while Apicula runs; each context directory removed after compare. |

Stage totals are actual elapsed values, not estimates, but are not Apicula-only time. The focused sample has identical output PNG filenames and count, and both PNGs decode to identical dimensions and pixels. Their encoded PNG byte hashes differ; the measured gain is limited to this one sample and includes native read/binding/decode/write versus Apicula convert, which also emits DAE geometry. The 3,216 candidate contexts plus 64-path batching do not determine historical child count because eligible path details were not retained.

## Native-first candidate path and focused sample parity

CandidateNitro now uses DqixTextureEvidence.ReadStaticMaterialBindings and DqixNativeNitroPatternReader.Read by default for BMD0/BTP0 contexts. Set DQIX_CANDIDATE_APICULA_FALLBACK=1 to restore the previous Apicula info path. The fallback remains pinned/hash-verified. BTP0 references are read from 10 real pattern contexts in the focused regression; all 933 references decoded. Ambiguous repeated texture names in a multi-model group remain an unresolved case.

The sample was copied from the existing prepared USA workspace into a temporary folder; neither that workspace nor the ROM was modified. Sample: T00GDS01.nsbmd, 2,388 bytes. Apicula info and native binding extraction both found two pairs: T00GDS03/T00GDS03_pl and T00GDS01/T00GDS01_pl.

| PNG | Apicula SHA-256 | Native SHA-256 | Dimensions / pixel comparison | Result |
|---|---|---|---|---|
| T00GDS01.png | c4b6a881a0577a2e86382a26a679bf4877995052687ed09b5df31c9219b03789 | e0c52586beae9b0a94a84d43a898e3a4b3a2998b5d241b5feaf9eb4f3015e655 | 32x32; 0 differing pixels | Different encoded bytes, explained by PNG encoding/compression; decoded pixels equal. |
| T00GDS03.png | dee7ce11fb914b3c3db57db4a988d5184c24b84b464f946406c3200c691376bb | bd1c2515c7d222a6dd5e4a464de1b4e3de6f2804dc24a1a8a59c574756c3edb9 | 32x16; 0 differing pixels | Different encoded bytes, explained by PNG encoding/compression; decoded pixels equal. |

Names and PNG count match exactly (2/2). Apicula also emitted T00GDS01.dae; the native texture path intentionally emits no DAE because this comparison covers the texture export stage only.

## Corrected 200-context batch and bounded candidate-stage timing

The clean batch reused the same 200 prior-selected context IDs from the real USA prepared workspace. The manifest filter requires Nitro-input status, matching BMD0/BTX0/BTP0 signature, matching declared extension, and matching on-disk extension; this excludes SVN metadata carrying coincidental Nitro signatures. The batch used at most one context's copied inputs and outputs at a time, checked free C: space before copies, enforced a 500 MiB temp-root budget during writes/conversion, and removed each context folder after its comparison.

| Batch result | Measurement |
|---|---:|
| Contexts run / compared / skipped | 200 / 200 / 0 |
| Pattern-animation contexts / refs | 20 / 1,764 |
| Feature sample | 180 textured; 20 untextured; 47 shared-palette; 94 multi-material |
| Contexts with exact PNG names and counts | 199 / 200 |
| Total Apicula / native PNGs | 566 / 562 |
| Shared PNG names pixel-compared | 562; 562 equal; 0 different pixels |
| Apicula total / per-context min, median, max | 35,503 ms / 138, 176, 261 ms |
| Native total / per-context min, median, max | 9,106 ms / 3, 21, 760 ms |
| Difference on this slice | -26,397 ms native |
| Observed temp-root peak / configured limit | 249,200 bytes / 500 MiB |

Only `a001449` differs: Apicula wrote `kanoke.png`, `T00GDS01.png`, `T00GDS011.png`, `T00GDS02.png`, and `T00GDS021.png`; native wrote `kanoke.png`. The four other names each have two matching texture resources in the combined context, so native records four ambiguous references and cannot safely choose a palette/texture pair. The common `kanoke.png` pixels are equal. No other context differs or was skipped. This is a known coverage gap, not parity.

The native stage timer begins before `Read-Context`, so it covers native BMD/BTX/BTP parse, static/pattern binding resolution, texture decode, and PNG writes. Apicula timing covers the child conversion and its output. Both exclude the shared scan/selection, temp copies, PNG comparison, and workspace-wide candidate-stage orchestration; this is a bounded candidate conversion slice rather than a full preparation timing. Redirected `Start-Process` did not expose an exit code on this host; the report records process completion and judges outputs by exact file sets and decoded pixels.

## Ranked plan — phases 2 to 6

| Rank / phase | Work | Files likely touched | Risk |
|---|---|---|---|
| 1 — Phase 2: optionalize native preparation | Produce candidates from native parsing/texture decode without requiring apicula info; retain verified fallback and preserve counts/provenance. | src/DqixDesktop/Preparation/CandidateNitro.cs; CandidateStage.cs; StageResources.cs; scripts/DqixPreparationStages.ps1; focused tests | High: candidate coverage, binding and palette correctness. |
| 2 — Phase 3: native model preview first | Use native model/texture/animation readers for supported previews; invoke Apicula only for fallback/parity. | src/DqixDesktop/DqixModelResources.cs; Graphics/DqixTextureEvidence.cs; Models/DqixModelPreview.cs; model tests | High: geometry/material/skeleton parity and cache identity. |
| 3 — Phase 4: native map scene path | Replace conversion where native map/model readers provide equivalent geometry and textures. | src/DqixDesktop/Maps/DqixAreaScenes.cs; Maps/; DqixMapGeometryExport.cs; map tests | High: shared banks and area variants affect many scenes. |
| 4 — Phase 5: direct native exports | Feed native texture/model/animation decoders into export pipelines where fidelity matches. | src/DqixDesktop/DqixTextureExport.cs; DqixModelResources.cs; Graphics/DqixTextureEvidence.cs; export tests | Medium-high: export fidelity/compatibility. |
| 5 — Phase 6: prove independence and separately decide distribution | Compare all 8,804 model contexts and 669 areas, measure cold/warm time, investigate discrepancies; propose packaging separately. | Focused validation scripts/tests; docs/workbench; packaging only after later approval | High: broad coverage regressions; do not remove Apicula during this audit. |

No rendering, shell, coverage-ledger, melonDS-research, or packaging files were changed. Later phases may need coordination with those owners for shared native rendering or UI surfaces.
