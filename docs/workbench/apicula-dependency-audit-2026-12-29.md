# Apicula dependency audit â€” 2026-12-29

## Scope and evidence

This is an inventory and measurement report. Apicula remains bundled and packaging is unchanged. Source tracing was performed at base b244752e51c4ced8ca4ec985c31119f732d3844b. Runtime measurements below come from the real USA ROM and existing prepared workspace at agent3-real-rom-2026-12-19\ws-real\a5bbe96f69256d97\b-251d452f2153. No fresh full preparation was run; the later native-first measurements are a bounded 200-context conversion slice.

The table lists repository call sites that actually start Apicula. Frequencies distinguish source-defined frequency from an observed receipt; where a receipt does not record child-process counts or per-child clocks, those values are explicitly unmeasured.

## Invocation inventory

| Call site | Purpose / inputs | Frequency in one preparation or run | Timing evidence | Missing / failure behavior | Native replacement candidate |
|---|---|---|---|---|---|
| src/DqixDesktop/Preparation/CandidateNitro.cs:380 | Fallback: apicula info on up to 64 paths in a Nitro context; extracts model/material texture and palette reference names for candidate generation. | Native static common-material bindings plus BTP0 pattern references run by default. Set DQIX_CANDIDATE_APICULA_FALLBACK=1 to use the previous Apicula info path for the whole stage. Fallback frequency is ceil(pathCount/64) per eligible context. Prior receipt: 3,216 contexts inspected; exact eligible count remains unrecorded. | Focused real sample T00GDS01.nsbmd: Apicula info 1,045 ms, exit 0, zero files emitted; native lookup 29 ms. Corrected 200-context conversion slice below: Apicula 34,506 ms; native parse/bind/decode/write 9,220 ms. | Fallback resolves and SHA-256 verifies pinned tool. Missing/unstartable becomes canonical missing-tool failure/review; nonzero/[ERROR] fails context; 180 s timeout, two attempts, then stage stops. | Native DqixTextureEvidence.ReadStaticMaterialBindings plus DqixNativeNitroPatternReader.Read. References resolve against model-local texture/palette entries; unresolved references are reported. |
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
| Bounded candidate conversion slice | 200 contexts; Apicula 34,506 ms; native 9,220 ms; difference -25,286 ms | Same 200 saved context IDs and same real USA inputs. Timers include Apicula conversion and native read/bind/decode/PNG write; exclude scan/selection, input copies, pixel comparison, and full preparation work. |
| Batch name/count parity | 200/200 contexts exact; 566 Apicula PNGs and 566 native PNGs | `a001449` resolves with source-model scoping and per-resource deduplication; no contexts skipped. |
| Batch decoded pixels | 566/566 shared PNGs equal; 0 differing pixels | Pixel comparison used decoded 32-bit ARGB rows, not PNG hashes. |
| Pattern-animation coverage | 20/200 contexts, 1,764 references | Native BTP0 reader regression parsed 10 real contexts / 933 references. |
| Batch temp budget | 249,200-byte observed peak, under the 500 MiB guard | Space checked before copies and while Apicula runs; each context directory removed after compare. |

Stage totals are actual elapsed values, not estimates, but are not Apicula-only time. The focused sample has identical output PNG filenames and count, and both PNGs decode to identical dimensions and pixels. Their encoded PNG byte hashes differ; the measured gain is limited to this one sample and includes native read/binding/decode/write versus Apicula convert, which also emits DAE geometry. The 3,216 candidate contexts plus 64-path batching do not determine historical child count because eligible path details were not retained.

## Native-first candidate path and focused sample parity

CandidateNitro now uses DqixTextureEvidence.ReadStaticMaterialBindings and DqixNativeNitroPatternReader.Read by default for BMD0/BTP0 contexts. Set DQIX_CANDIDATE_APICULA_FALLBACK=1 to restore the previous Apicula info path. The fallback remains pinned/hash-verified. BTP0 references are read from 10 real pattern contexts in the focused regression; all 933 references decoded. The former `a001449` repeated-name gap is resolved by model-local source identity and texture/palette resource identity; see the five-row ownership proof below.

The sample was copied from the existing prepared USA workspace into a temporary folder; neither that workspace nor the ROM was modified. Sample: T00GDS01.nsbmd, 2,388 bytes. Apicula info and native binding extraction both found two pairs: T00GDS03/T00GDS03_pl and T00GDS01/T00GDS01_pl.

| PNG | Apicula SHA-256 | Native SHA-256 | Dimensions / pixel comparison | Result |
|---|---|---|---|---|
| T00GDS01.png | c4b6a881a0577a2e86382a26a679bf4877995052687ed09b5df31c9219b03789 | e0c52586beae9b0a94a84d43a898e3a4b3a2998b5d241b5feaf9eb4f3015e655 | 32x32; 0 differing pixels | Different encoded bytes, explained by PNG encoding/compression; decoded pixels equal. |
| T00GDS03.png | dee7ce11fb914b3c3db57db4a988d5184c24b84b464f946406c3200c691376bb | bd1c2515c7d222a6dd5e4a464de1b4e3de6f2804dc24a1a8a59c574756c3edb9 | 32x16; 0 differing pixels | Different encoded bytes, explained by PNG encoding/compression; decoded pixels equal. |

Names and PNG count match exactly (2/2). Apicula also emitted T00GDS01.dae; the native texture path intentionally emits no DAE because this comparison covers the texture export stage only.

## Corrected 200-context batch and native model-thumbnail stage

The rerun reused the same 200 saved context IDs from the real USA prepared workspace. It kept one copied context at a time under a 500 MiB budget, checked free space before copying, and deleted each context output after comparison.

| Batch result | Measurement |
|---|---:|
| Contexts run / compared / skipped | 200 / 200 / 0 |
| Contexts with exact PNG names and counts | 200 / 200 |
| Total Apicula / native PNGs | 566 / 566 |
| Shared PNG names decoded and pixel-compared | 566; 566 equal; 0 differing pixels |
| Pattern-animation contexts / references | 20 / 1,764 |
| Feature sample | 180 textured; 20 untextured; 47 shared-palette; 94 multi-material |
| Apicula conversion slice | 34,506 ms |
| Native parse/bind/decode/write slice | 9,220 ms |
| Difference on this bounded slice | -25,286 ms native |
| Observed temp-root peak / configured limit | 249,200 bytes / 500 MiB |

The Apicula timer covers `apicula convert <context> --more-textures`; the native timer starts before BMD/BTX/BTP parsing and ends after binding, decoding, and PNG writes. Both exclude shared scan/selection, input copies, pixel comparisons, and workspace-wide stage orchestration. This is a conversion slice, not full preparation. The redirected process completed but did not expose an exit code on this host; exact output-name/count and decoded-pixel comparisons are the parity evidence. No context was skipped or differed.

### a001449 resource ownership

The ambiguity is resolved by scoping each material reference to its source model file, then deduplicating repeated uses by texture/palette resource identity. Distinct resources with the same display name remain separate and receive Apicula-compatible numeric suffixes. Each listed model has one local texture entry whose name matches its own material reference; its named palette is also resolved inside that model resource.

| Source model | Material reference | Local texture entry / data offset | Output |
|---|---|---:|---|
| `kanoke.nsbmd` | `kanoke / kanoke_pl` | 0 / 1096 | `kanoke.png` |
| `T00GDS01.nsbmd` | `T00GDS01 / T00GDS01_pl` | 0 / 768 | `T00GDS01.png` |
| `T00GDS02.nsbmd` | `T00GDS01 / T00GDS01_pl` | 0 / 828 | `T00GDS011.png` |
| `T00GDS03.nsbmd` | `T00GDS02 / T00GDS02_pl` | 0 / 768 | `T00GDS02.png` |
| `T00GDS04.nsbmd` | `T00GDS02 / T00GDS02_pl` | 0 / 824 | `T00GDS021.png` |

For `a001449`, Apicula and native output the same five names; all five PNGs were pixel-equal and there were zero unresolved references. The duplicate pairs are separate source-local texture entries, despite equal PNG hashes within each pair. This supports per-model ownership for these references; it does not claim a universal bank-selection rule beyond the observed source-local evidence.

### Phase 3 bounded native-first stage: canonical model thumbnail

`DqixThumbnailGenerator.GenerateMaster` already chooses the native `DqixNsbmd.ReadGeometry` and native raster path by default. The existing `DqixThumbnailGenerator.DisableNative = true` switch forces the Apicula-backed converter fallback for comparison. No rendering source was changed in this piece.

| Same-input sample | Native | Apicula fallback | Difference | Pixel parity |
|---|---:|---:|---:|---|
| USA `kanoke.nsbmd`, 1,640 bytes, SHA-256 `6ddb0b61c774af5b4023e8d365d7dedb8063c17de96d9022ec5d1dea85f6581a` | 769.168 ms | 1,176.649 ms | -407.481 ms | 256×256; 0 differing pixels |

This timing includes one full `GenerateMaster` call: native parse/verification/material binding/pose/raster, or converter fallback/load/pose/raster. It excludes viewer startup, index construction, and broader interactive preview work such as animation browsing or cache orchestration. A temporary checkpoint copy omitted the optional symbol package because startup rejected its proof with `Symbol evidence does not bind the exact source/palette/layout/context/pixels.` The validator checks proof schema, kind, synthetic-fixture flag, entry ID, context ID and binding SHA-256, but throws one generic error, so the specific mismatching property is not identified. The original checkpoint was not changed. Package omission occurs during startup outside the timed `GenerateMaster` calls, so it changes no timed measurement input or number; a valid-package A/B cannot be measured because startup rejects before reaching the stage. This run replaced the prior one-run timing with 769.168 ms native and 1,176.649 ms fallback; both runs used the same omission and returned exact pixels.

The focused regression passed with 10 real BTP0 contexts / 933 references and the 200-context batch JSON. It asserts all batch names/counts/references/pixels, plus the five `a001449` outputs and their pixel equality.

## 20-model native-thumbnail sample

A bounded `GenerateMaster` batch ran on 20 real textured BMD0 models, with one startup and one model context at a time. The model cache and copied input were removed after each comparison. Native output was compared against `DqixThumbnailGenerator.DisableNative = true` output at 256×256. Average timings are over all 20 comparable calls, including the first-call warm-up. This remains a thumbnail-stage measurement, not the interactive preview or full preparation.

| Context | Model | Native | Apicula fallback | Different pixels |
|---|---|---:|---:|---:|
| a002180 | `s224a.nsbmd` | 363.666 ms | 1113.959 ms | 0 |
| a002181 | `s224b.nsbmd` | 35.178 ms | 708.258 ms | 0 |
| a002182 | `s224c.nsbmd` | 37.438 ms | 853.547 ms | 0 |
| a002183 | `s224d.nsbmd` | 40.265 ms | 755.551 ms | 0 |
| a002306 | `b018010.nsbmd` | 30.599 ms | 686.893 ms | 2440 |
| a002535 | `eb3030.nsbmd` | 34.903 ms | 655.595 ms | 0 |
| a002540 | `effcnv_data.nsbmd` | 10.158 ms | 429.052 ms | 0 |
| a002541 | `em0000.nsbmd` | 23.911 ms | 569.258 ms | 0 |
| a002542 | `em0001.nsbmd` | 13.515 ms | 415.299 ms | 0 |
| a002543 | `em0010.nsbmd` | 36.384 ms | 651.695 ms | 10572 |
| a002545 | `em0012.nsbmd` | 12.794 ms | 488.67 ms | 0 |
| a002546 | `em0020.nsbmd` | 31.403 ms | 738.011 ms | 0 |
| a002549 | `em0031.nsbmd` | 32.239 ms | 724.645 ms | 1350 |
| a002567 | `em0600.nsbmd` | 33.985 ms | 692.57 ms | 3062 |
| a002568 | `em0610.nsbmd` | 17.232 ms | 496.591 ms | 0 |
| a002569 | `em0710.nsbmd` | 13.194 ms | 520.489 ms | 533 |
| a002570 | `em0720.nsbmd` | 31.263 ms | 871.536 ms | 3289 |
| a002572 | `em0810.nsbmd` | 29.471 ms | 602.982 ms | 2974 |
| a002589 | `em1230.nsbmd` | 15.216 ms | 492.019 ms | 1945 |
| a002597 | `em1520.nsbmd` | 19.079 ms | 498.727 ms | 257 |
Results: 20/20 models returned both images; 11/20 were pixel-equal and 9/20 differed, with 26,422 differing pixels summed across those nine comparisons. Average native time was 43.095 ms/model; average fallback time was 648.267 ms/model. Do not call this batch parity: the pixels differ for the contexts listed below. The bounded temp peak was 126,752,852 bytes (<500 MiB), and each per-model folder was deleted after comparison.

| Differing context | Model | Different pixels |
|---|---|---:|
| `a002306` | `b018010.nsbmd` | 2,440 |
| `a002543` | `em0010.nsbmd` | 10,572 |
| `a002549` | `em0031.nsbmd` | 1,350 |
| `a002567` | `em0600.nsbmd` | 3,062 |
| `a002569` | `em0710.nsbmd` | 533 |
| `a002570` | `em0720.nsbmd` | 3,289 |
| `a002572` | `em0810.nsbmd` | 2,974 |
| `a002589` | `em1230.nsbmd` | 1,945 |
| `a002597` | `em1520.nsbmd` | 257 |

Two additional real no-texture model probes were not comparable: `a001569/ms_dancer_c1.nsbmd` has no render-script shape draws and Apicula reports empty geometry; `a029597/decoded.nsbmd` has no verified texture or flat colour for material 2. The native thumbnail was refused in both cases, so they have no native-versus-fallback pixel result. This leaves the requested textured/untextured coverage attempted, but no successful untextured parity sample.

## Thumbnail mismatch diagnosis and fresh samples

`GenerateMaster` is the canonical thumbnail stage, not the interactive preview. It produces the 256x256 master image; the interactive preview has additional model browsing, pose/animation controls, and cache orchestration.

### Diagnosis of the original nine differences

I compared each saved native/Apicula pair side by side and measured the two bitmaps. All nine pairs have the same 256x256 output size, zero alpha-channel differences, and no pixels present on only one image's foreground mask. Native material bindings and Apicula `info` select the same texture and palette names for every material that both report. The prior candidate batch also established equal decoded PNG pixels for 566/566 shared texture outputs. These observations rule out a missing part, camera/framing, transparency-mask/alpha-test, and a material texture/palette-name selection error for these nine captures. They do not prove equal UV sampling, vertex-color interpolation, or raster color arithmetic.

| Group | Context / model | Different pixels | Evidence and classification |
|---|---|---:|---|
| A | `a002306` / `b018010.nsbmd` | 2,440 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |
| A | `a002543` / `em0010.nsbmd` | 10,572 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |
| A | `a002549` / `em0031.nsbmd` | 1,350 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |
| A | `a002567` / `em0600.nsbmd` | 3,062 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |
| A | `a002569` / `em0710.nsbmd` | 533 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |
| A | `a002570` / `em0720.nsbmd` | 3,289 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |
| A | `a002572` / `em0810.nsbmd` | 2,974 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |
| A | `a002589` / `em1230.nsbmd` | 1,945 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |
| A | `a002597` / `em1520.nsbmd` | 257 | Same foreground mask and alpha; material texture/palette names match. Cause remains unclassified below binding/raster input. |

Group A cannot honestly be assigned to wrong texture/palette, missing transparency, draw-script choice, culling, framing, or missing parts from this evidence. The remaining distinction is the raster's per-pixel color path (including UV/sample and vertex-color behavior), which needs instrumented render inputs or owner review. No rendering code was changed. The agreed thumbnail rules remain in effect: ignore alpha only after zero visible pixels, use single-sided culling, and use the halfway frame when the start frame is empty.

Rerunning those same 20 models reproduced the same equality split: 11/20 equal and 9/20 different, with 26,422 differing pixels in total. Average `GenerateMaster` time was 54.427 ms native and 820.334 ms forced Apicula fallback. Per-context results are unchanged from the table above; per-run timings are not used to infer parity.

### Twenty additional textured models

I selected 20 different USA BMD0 inputs from contexts `a002600` through `a002619`; each source contains a `TEX0` section. Each context was copied to a temporary folder, compared at 256x256, and removed immediately after comparison. All 20 produced both images; no contexts were skipped. Four were pixel-equal and 16 differed, totaling 17,544 differing pixels. Average `GenerateMaster` time was 60.108 ms native and 875.382 ms fallback. This remains thumbnail-only timing, not the whole preparation or interactive preview.

| Context | Model | Different pixels |
|---|---|---:|
| `a002600` | `em1610.nsbmd` | 0 |
| `a002601` | `em1620.nsbmd` | 8 |
| `a002602` | `em1630.nsbmd` | 89 |
| `a002603` | `em1631.nsbmd` | 183 |
| `a002604` | `em1640.nsbmd` | 82 |
| `a002605` | `em1650.nsbmd` | 1,765 |
| `a002606` | `em1800.nsbmd` | 49 |
| `a002607` | `em1810.nsbmd` | 600 |
| `a002608` | `em1830.nsbmd` | 0 |
| `a002609` | `encounter.nsbmd` | 0 |
| `a002610` | `et0000.nsbmd` | 111 |
| `a002611` | `et0010.nsbmd` | 5,866 |
| `a002612` | `et0020.nsbmd` | 3,162 |
| `a002613` | `et0030.nsbmd` | 0 |
| `a002614` | `et0040.nsbmd` | 1,322 |
| `a002615` | `et0041.nsbmd` | 13 |
| `a002616` | `et0042.nsbmd` | 3,883 |
| `a002617` | `et0050.nsbmd` | 8 |
| `a002618` | `et0051.nsbmd` | 133 |
| `a002619` | `et0052.nsbmd` | 270 |

### Untextured model search

There is still no successful untextured native thumbnail parity result. The two original probes remain as documented above. Two more USA files without an embedded `TEX0` marker were checked with Apicula `info`; both failed before a model could be rendered with the same exact parser text, `[ERROR] couldn't parse as a Nitro file: ...: ran out of data`: `a004955/B01M0500.nsbmd` (10,921 bytes) and `a004957/B01M0600.nsbmd` (11,434 bytes). I stopped this no-`TEX0` candidate route after the repeated parser failure. These are not parity comparisons and are not evidence that native rendering is correct for an untextured mesh.

### Known open defect: native thumbnail pixels

Across the same 20-model rerun and 20 additional textured models, 25/40 thumbnails differ, totaling 43,966 differing pixels; the per-model counts are in the sample tables above. To isolate this defect, instrument both paths for one model to dump per-part UVs, vertex colours, raster colour arithmetic, and draw state, then diff those records. No cause is assigned here.

## Texture export comparison and requested preparation measurement

PNG acceptance is decoded-pixel equality; PNG byte differences do not matter.

The available valid larger run is a real-USA sample of 200 resource contexts and 566 PNGs. All items ran, output names/counts matched, and all 566 PNGs were pixel-equal. Apicula took 39,119 ms total (69.115 ms/PNG); native took 14,369 ms (25.387 ms/PNG), a measured sample gain of 24,750 ms (43.728 ms/PNG). Peak temporary output was 249,200 bytes, and each context folder was removed after comparison. This is not an area-stratified sample and is not extrapolated to the whole ROM.

The attempted 40-area run is discarded: a pool-selection bug treated the 1,023-name candidate pool as the requested batch and expanded execution to 966 contexts, most with empty texture outputs. I fixed the selection loop in `scripts/Measure-DqixNativeCandidateBatch.ps1` so it honors `ContextCount`. The discarded run is not parity evidence. The requested sample of at least 40 items / 400 PNGs across areas remains unmeasured; an area-grouped input set is needed because individual map model contexts omit their separate texture-bank members.

The requested full-preparation timing on 20 areas also remains unmeasured. `scripts/Invoke-DqixRomPreparation.ps1` exposes no area allowlist: it performs whole-ROM extraction and runs the registered stages. Its texture stage explicitly uses `Export-DqixTextures.ps1 -SkipConversions`, while the candidate fallback switch is consumed by the C# preparation path. Running that entry point would therefore neither create the requested apples-to-apples 20-area pair nor measure the same path safely. Existing historical full-preparation and stage action times above are not substituted for this requested run. Scan, selection, candidates, texture export, and index-write timings for a 20-area preparation are unmeasured.

### Correction: the 20-area parity timing is not comparable

The previous area-grouped harness put every extracted Nitro resource with the same three-character prefix into one context. That is broader than the product candidate join: `CandidateNitro` joins only the exact `ambl`/`amdj` root; `.mse` sources do not join that regex. The 18,773 ms Apicula and 279,783 ms native figures measured different work and unequal output sets. They are discarded, and imply no speed result. Scan, selection, candidate, texture-export, index-write, and total times on identical inputs remain unmeasured as a pair.

On the saved invalidly-grouped output sets, the 18 non-exact groups are **missing-name differences only**: there are 2,068 Apicula PNG names absent from native; all 1,764 same-named PNGs were pixel-equal, with zero pixel-different PNGs. The missing names were checked against the ROM-derived manifest and native-readable texture records. “Member/count” below names the texture-bank member that owns the greatest number of the group’s missing names; it is a representative, not a claim that every missing PNG came from that one member. Counts in the unresolved column are native unresolved reference occurrences from the overly broad combined area context.

| Area | Missing PNGs | Representative member and missing names mapped there | Unresolved refs | Classification |
|---|---:|---|---:|---|
| C01 | 418 | `C01M03T1.nsbtx` — 45 | 773 | Broad-context ambiguous bindings; 2 non-ASCII parse rejections; remaining missing names are unreferenced/extra exports in this comparison. |
| C02 | 465 | `C02M00T1.nsbtx` — 43 | 825 | Broad-context ambiguous texture/palette bindings plus unreferenced/extra exports. |
| C04 | 327 | `C04M08T1.nsbtx` — 44 | 667 | Broad-context ambiguous bindings plus unreferenced/extra exports. |
| D04 | 47 | `D04M02T1.nsbtx` — 20 | 166 | Broad-context ambiguous bindings plus unreferenced/extra exports. |
| D17 | 231 | `D17M06T1.nsbtx` — 41 | 755 | Broad-context ambiguous bindings plus unreferenced/extra exports. |
| F01 | 62 | `F01M00T1.nsbtx` — 24 | 315 | Broad-context ambiguous bindings plus unreferenced/extra exports. |
| F02 | 2 | `F02M00T1.nsbtx` — 2 | 0 | Names exist in the bank but are unreferenced by the gathered native bindings; Apicula `--more-textures` emits them. |
| F04 | 1 | `F04M00T1.nsbtx` — 1 | 0 | Same: unreferenced bank texture emitted by `--more-textures`. |
| F06 | 3 | `F06M00T1.nsbtx` — 3 | 1 | One unresolved reference and three missing names; the grouped run does not prove which root owns the reference. |
| F07 | 18 | `F07M02T1.nsbtx` — 9 | 106 | Broad-context ambiguous bindings plus unreferenced/extra exports. |
| F10 | 18 | `F10M00T1.nsbtx` — 9 | 81 | Broad-context ambiguous bindings plus unreferenced/extra exports. |
| F12 | 4 | `F12M00T1.nsbtx` — 4 | 0 | Names exist in the bank but are unreferenced by gathered bindings; `--more-textures` emits them. |
| F16 | 3 | `F16M00T1.nsbtx` — 3 | 0 | Same: unreferenced bank textures emitted by `--more-textures`. |
| F26 | 1 | `F26M00T1.nsbtx` — 1 | 0 | Same: unreferenced bank texture emitted by `--more-textures`. |
| F32 | 2 | `F32M00T1.nsbtx` — 2 | 0 | Names exist in gathered banks but are unreferenced by gathered bindings; the `f33` name is a name-to-source scope warning. |
| F33 | 2 | `F33M00T1.nsbtx` — 2 | 0 | Names exist in the bank but are unreferenced by gathered bindings; `--more-textures` emits them. |
| M01 | 374 | `M01M12T1.nsbtx` — 47 | 479 | Broad-context ambiguous bindings plus unreferenced/extra exports. |
| M02 | 90 | `M02M04T1.nsbtx` — 23 | 128 | Broad-context ambiguous bindings plus unreferenced/extra exports. |

This is a **scope/binding coverage discrepancy in the area-grouped harness**, not evidence of a pixel-fidelity defect in the equal named outputs. The ambiguous cases are not declared harmless: their exact per-root binding must be measured after the harness reproduces `CandidateNitro`’s root grouping. The regression script `scripts/Inspect-DqixAreaParity.ps1` now emits a structured result and a concise table from a JSON file; it is the supported inspection path, avoiding long inline PowerShell JSON expressions.

### Named NSBTX bank emission follow-up

The scoped-area harness is stopped. The bank probe below operates on five individual decoded NSBTX members; it does not group by area. Apicula was invoked once per bank with `convert <bank> --more-textures -o <output>`. Native emission is an opt-in API, `DqixNativeTextureBankExporter.Export(bankPath, outputDirectory, moreTextures)`, and returns no outputs when `moreTextures` is false. The existing default preparation path does not call it.

Native output names come from the embedded texture-name bytes at the recorded texture dictionary entry index; no fallback text is synthesized. A paletted texture is emitted only if the same NSBTX bank contains exactly one palette whose embedded name is the exact texture name plus `_pl`. The test compares the resulting decoded pixels to Apicula's PNG, so palette selection is accepted only where the observed output matches. No unreferenced texture with an absent or ambiguous palette was emitted.

| Bank member | Textures in bank | Apicula PNGs | Native PNGs | Matched names | Pixel-equal | Pixel-different | Missing / extra | Unproven bank entries |
|---|---:|---:|---:|---:|---:|---:|---|---|
| `C01M00T1.nsbtx` | 26 | 22 | 22 | 22 | 22 | 0 | 0 / 0 | indices 8 `t04gds02`, 9 `t04gds04`, 12 `t04grs01`, 19 `t04str02`: no same-bank `<name>_pl` palette |
| `C02M00T1.nsbtx` | 78 | 78 | 78 | 78 | 78 | 0 | 0 / 0 | none |
| `F07M02T1.nsbtx` | 62 | 61 | 61 | 61 | 61 | 0 | 0 / 0 | index 13 `f07m02eff02`: no same-bank `f07m02eff02_pl` palette |
| `M02M04T1.nsbtx` | 28 | 27 | 27 | 27 | 27 | 0 | 0 / 0 | index 27 `m02m04wtr01`: no same-bank `m02m04wtr01_pl` palette |
| `D04M02T1.nsbtx` | 61 | 61 | 61 | 61 | 61 | 0 | 0 / 0 | none |
| **Total** | **255** | **249** | **249** | **249** | **249** | **0** | **0 / 0** | **6 left out** |

The native API is implemented in `src/DqixDesktop/Graphics/DqixTextureEvidence.cs`; the focused comparison is `scripts/Compare-DqixNativeTextureBanks.ps1` and its JSON inspection is `scripts/Inspect-DqixTextureBankComparison.ps1`. The five-bank run wrote 249 PNGs per path and all names and decoded pixels matched. The default-disabled native call returned zero rows and created no output directory for each bank. The output and index provenance are recorded in the comparison JSON. This does not supply six-stage preparation timings: `Invoke-DqixRomPreparation.ps1` consumes the ROM/workspace, not an individual bank list, and this bank-level run did not invoke scan, selection, candidate, or index-writing stages. No timing claim is made.

The two earlier probe folders remain, as requested, after the shell refused removal: `C:\Users\johnn\AppData\Local\Temp\dqix-bank-probe-0a4a64c3ab49418e98ac37ea9de82f65` (0 bytes) and `C:\Users\johnn\AppData\Local\Temp\dqix-bank-probe-dc9e13eae0dd48b2bdfd395ac867a3b4` (118,583 bytes, 22 PNGs). No further cleanup attempt was made.

The three bank comparison roots are also retained, each 1,698,165 bytes (498 PNGs): `C:\Users\johnn\AppData\Local\Temp\dqix-native-texture-banks-62c433e972094328a4eab263393a9384`, `C:\Users\johnn\AppData\Local\Temp\dqix-native-texture-banks-76820a99fbe44c1c9423553b7ee761d7`, and `C:\Users\johnn\AppData\Local\Temp\dqix-native-texture-banks-fdb742d014d74cb1a490858df0e4b9df`.
## Ranked plan â€” phases 2 to 6

| Rank / phase | Work | Files likely touched | Risk |
|---|---|---|---|
| 1 â€” Phase 2: optionalize native preparation | Produce candidates from native parsing/texture decode without requiring apicula info; retain verified fallback and preserve counts/provenance. | src/DqixDesktop/Preparation/CandidateNitro.cs; CandidateStage.cs; StageResources.cs; scripts/DqixPreparationStages.ps1; focused tests | High: candidate coverage, binding and palette correctness. |
| 2 â€” Phase 3: native model preview first | Use native model/texture/animation readers for supported previews; invoke Apicula only for fallback/parity. | src/DqixDesktop/DqixModelResources.cs; Graphics/DqixTextureEvidence.cs; Models/DqixModelPreview.cs; model tests | High: 256×256 thumbnail exact on one real sample; broader geometry/material/skeleton parity and cache identity remain unmeasured. |
| 3 â€” Phase 4: native map scene path | Replace conversion where native map/model readers provide equivalent geometry and textures. | src/DqixDesktop/Maps/DqixAreaScenes.cs; Maps/; DqixMapGeometryExport.cs; map tests | High: shared banks and area variants affect many scenes. |
| 4 â€” Phase 5: direct native exports | Feed native texture/model/animation decoders into export pipelines where fidelity matches. | src/DqixDesktop/DqixTextureExport.cs; DqixModelResources.cs; Graphics/DqixTextureEvidence.cs; export tests | Medium-high: export fidelity/compatibility. |
| 5 â€” Phase 6: prove independence and separately decide distribution | Compare all 8,804 model contexts and 669 areas, measure cold/warm time, investigate discrepancies; propose packaging separately. | Focused validation scripts/tests; docs/workbench; packaging only after later approval | High: broad coverage regressions; do not remove Apicula during this audit. |

No rendering, shell, coverage-ledger, melonDS-research, or packaging files were changed. Later phases may need coordination with those owners for shared native rendering or UI surfaces.
