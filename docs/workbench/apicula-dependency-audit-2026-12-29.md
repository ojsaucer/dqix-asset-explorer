# Apicula dependency audit — 2026-12-29

## Scope and evidence

This is an inventory and measurement report. Apicula remains bundled and packaging is unchanged. Source tracing was performed at base b244752e51c4ced8ca4ec985c31119f732d3844b. Runtime measurements below come from the real USA ROM and existing prepared workspace at agent3-real-rom-2026-12-19\ws-real\a5bbe96f69256d97\b-251d452f2153. No fresh preparation or large conversion sweep was run for this audit.

The table lists repository call sites that actually start Apicula. Frequencies distinguish source-defined frequency from an observed receipt; where a receipt does not record child-process counts or per-child clocks, those values are explicitly unmeasured.

## Invocation inventory

| Call site | Purpose / inputs | Frequency in one preparation or run | Timing evidence | Missing / failure behavior | Native replacement candidate |
|---|---|---|---|---|---|
| src/DqixDesktop/Preparation/CandidateNitro.cs:380 | apicula info on up to 64 paths in a Nitro context; extracts model/material texture and palette reference names for candidate generation. | For each eligible context with texture entries, ceil(pathCount/64) child runs. Real receipt: 3,216 contexts inspected, but exact eligible-context and child-process counts are not retained. | Candidates-stage action 389,809 ms; total 408,934.2106 ms. Per-process elapsed and Apicula-only sum unmeasured. | Resolves and SHA-256 verifies pinned tool. Missing/unstartable becomes canonical missing-tool failure/review for context; nonzero exit or [ERROR] fails context and writes log; 180 s timeout, two attempts, then stage stops. | Existing native Nitro model/material/texture/palette parsers in DqixModelResources.cs and Graphics/DqixTextureEvidence.cs; extract references from parsed material/pattern structures. |
| src/DqixDesktop/DqixModelResources.cs:2597, callers :3071 and :3214 | Converts one verified NSBMD, optionally with attached NSBCA inputs and --all-animations, into intermediate DAE/clip outputs for model preview. | Cold preview: one conversion; thumbnail may start one early conversion while bindings resolve. Cache hits avoid conversion. Rebuild/full preview can convert once per load. No fixed preparation-wide count. | Runtime conversion.json records elapsed ms, but no matching runtime conversion receipts were present in audited workspace; unmeasured here. | 20 s timeout, 64 KiB log cap, 16 MiB output cap, output shape/link validation; cancellation kills child; nonzero exit rejects conversion. | DqixNsbmd.ReadGeometry already parses native geometry; native animation readers and pose/export code consume clips. |
| src/DqixDesktop/Maps/DqixAreaScenes.cs:1228 | Converts staged map model plus extra resources for map-scene geometry/material inputs. | One conversion for each needed uncached map-scene load; depends on selected area and cache state. No receipt count. | Per-call timing not retained by caller; unmeasured. | Inherits ConvertBounded timeout, output/log bounds, cancellation and validation. Failure withholds scene conversion. | Native map readers in Maps/ and DqixMapGeometryExport.cs; exact scene parity remains to validate. |
| src/DqixDesktop/Player/DqixPlayerStage0Panel.cs:702 | Converts selected player/equipment model member to DAE for stage-0 preview cache. | One per uncached selected member; memoized by manifest/stamp. Not preparation. | No per-member receipt; unmeasured. | Shared bounded conversion; failure recorded as member failure and preview unavailable. | Native NSBMD geometry and model-preview pipeline; player-specific parity remains to validate. |
| src/DqixDesktop/Program.cs:851 (-ApiculaProbe) | Explicit diagnostic: copies a supplied model into staging, converts it once, prints output count/bytes. | Exactly one per command invocation. | Not run for this audit; unmeasured. | Missing tool exit 3; missing source exit 2; bounded-converter exception; empty output exit 4. | Native model reader as read-only diagnostic, Apicula retained as comparison oracle. |
| scripts/Export-DqixTextures.ps1:482 | Converts each eligible unresolved Nitro group containing BMD0 or BTX0 using --more-textures; outputs PNGs/logs. | One child per eligible group not skipped by -SkipConversions; input/filter dependent. | Existing real texture-stage action 2,517,777 ms; total 2,626,143.2848 ms. No child-process timing split. | 120 s timeout, cancellation kills; nonzero/timeout recorded as failure; warnings/errors or too few PNGs become needs-review. Missing dependency fails preflight. | Graphics/DqixTextureEvidence.cs native TEX0/PLTT0 decoder. |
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
| Individual Apicula runtimes | Unmeasured | Receipts omit per-child timers. Model conversion.json is written by runtime but no matching record was present. |
| Full native-vs-Apicula parity at requested scope | Unmeasured | No new 8,804-model-context or 669-map-area comparison was run. |

Stage totals are actual elapsed values, not estimates, but are not Apicula-only time and do not prove a speedup. The 3,216 candidate contexts plus 64-path batching do not determine exact child count because eligible path details were not retained.

## Ranked plan — phases 2 to 6

| Rank / phase | Work | Files likely touched | Risk |
|---|---|---|---|
| 1 — Phase 2: optionalize native preparation | Produce candidates from native parsing/texture decode without requiring apicula info; retain verified fallback and preserve counts/provenance. | src/DqixDesktop/Preparation/CandidateNitro.cs; CandidateStage.cs; StageResources.cs; scripts/DqixPreparationStages.ps1; focused tests | High: candidate coverage, binding and palette correctness. |
| 2 — Phase 3: native model preview first | Use native model/texture/animation readers for supported previews; invoke Apicula only for fallback/parity. | src/DqixDesktop/DqixModelResources.cs; Graphics/DqixTextureEvidence.cs; Models/DqixModelPreview.cs; model tests | High: geometry/material/skeleton parity and cache identity. |
| 3 — Phase 4: native map scene path | Replace conversion where native map/model readers provide equivalent geometry and textures. | src/DqixDesktop/Maps/DqixAreaScenes.cs; Maps/; DqixMapGeometryExport.cs; map tests | High: shared banks and area variants affect many scenes. |
| 4 — Phase 5: direct native exports | Feed native texture/model/animation decoders into export pipelines where fidelity matches. | src/DqixDesktop/DqixTextureExport.cs; DqixModelResources.cs; Graphics/DqixTextureEvidence.cs; export tests | Medium-high: export fidelity/compatibility. |
| 5 — Phase 6: prove independence and separately decide distribution | Compare all 8,804 model contexts and 669 areas, measure cold/warm time, investigate discrepancies; propose packaging separately. | Focused validation scripts/tests; docs/workbench; packaging only after later approval | High: broad coverage regressions; do not remove Apicula during this audit. |

No rendering, shell, coverage-ledger, melonDS-research, or packaging files were changed. Later phases may need coordination with those owners for shared native rendering or UI surfaces.
