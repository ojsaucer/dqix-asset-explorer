# Models tab render and animation audit (2026-12-22)

Read-only audit for Jay's report: "many models listed within the 3d models tab still do not render correctly, or anything at all. Let's figure out why we can't display every model correctly, along with their corresponding animations."

- Branch: `work/q4b-model-audit`, started from `release/v1.0-integration` at `c8c43fe` (A1, A2, A3 merged).
- Scope: documents and report files only. No product source code changed, no build, no GUI window opened on Jay's desktop. The audit did not fix code and did not merge.
- Full list of all 8,804 listed models: [`docs/workbench/models-tab-render-audit-2026-12-22-list.md`](models-tab-render-audit-2026-12-22-list.md) (one row per model: list thumbnail result, full preview result, cause, clip counts).
- Audit date: 2026-12-22.

## 1. What was run

- Workspace: a complete copy of the accepted workspace `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` on `J:` (`J:\q4-coverage\ws-copy\b-0cf8eb52468f`; 155,655 files, 1.971 GB, 0 copy failures). Manifest paths and checkpoint SHA-256 pins were relocated on the copy only. The accepted workspace and the ROM were read-only and were not changed.
- Path: the production headless preview path of the desktop viewer, started through the legacy PowerShell host (`Initialize-DqixViewerStartup.ps1` plus the viewer helper DLL). No window was opened.
  - **List thumbnail** = `DqixModelResources.LoadThumbnail`: rest pose, no clips, 44x44 list recipe (yaw 0.5, pitch 0.15, fit 1, background 28/32/42, texture hash verified and skipped on mismatch).
  - **Full preview** = `DqixModelResources.Load` with animations staged, 256x192 recipe (fit 256/192, background 28/32/42, texture conversion as in `PartTexture`).
  - Both rendered with the production software rasterizer (`DqixModelRasterizer` and `DqixModelTexture`). "Non-blank" means at least one pixel differs from the background. "Pink" means an exact fallback pixel `(230,65,175)`.
  - Every model was rendered twice: once through the list thumbnail path and once through the full preview path. The two results are recorded and reported separately.
- Animations: for each loaded full preview, every `mesh.Clips` clip was posed with `DqixModelSkin.Pose(mesh, clip, 0)` and at mid duration. Each pose was rendered and the posed vertices were compared with the rest vertices. `ApplyMaterialAnimation(mesh, 0)` and `ApplyMaterialAnimation(mesh, 7)` were run. Textures and material names were never guessed; all binding came from the production loader.
- Coverage: all 8,804 model contexts listed by the Models tab on this workspace were processed. 0 rows missing, 8,804 unique contexts, 3,906 clip rows. Index rebuild on the copy: 18,335 ms, 8,804 contexts, 0 index errors.
- **Timings below are under load**: 10 worker processes in parallel on the `J:` HDD copy, CPU at about 100%, with `DQIXAssetExplorer.exe` running on the desktop. Wall time was about 44 minutes; each worker took 2,523,304 to 2,662,237 ms. Startup cold on the copy: 25,377 ms.

## 2. Result for all 8,804 listed models

### Full preview (rest pose, 256x192)

| Result | Models | Share |
| --- | ---: | ---: |
| Renders clean (non-blank, no pink fallback) | 7,859 | 89.3% |
| Renders with defect (visible pink/untextured parts) | 646 | 7.3% |
| Renders nothing: load refused (error) | 260 | 3.0% |
| Renders nothing: loaded, blank pixels | 39 | 0.4% |
| **Total** | **8,804** | **100%** |

"Renders nothing" is 299 models (3.4%): 260 load refusals plus 39 blank renders.

### List thumbnail (44x44) versus full preview (256x192)

| List 44x44 \ Full 256x192 | Clean | Pink defect | Blank | Error | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| Clean (`ok`) | 7,825 | 0 | 31 | 6 | 7,831 |
| Pink defect | 0 | 646 | 0 | 0 | 646 |
| Blank (0 non-background pixels) | 31 | 0 | 39 | 79 | 149 |
| Error | 3 | 0 | 0 | 175 | 178 |
| **Total** | **7,859** | **646** | **39** | **260** | **8,804** |

Plain reading:

- All 646 pink-defect models are pink in both list and full preview. No preview-only pink defect was measured.
- 31 models have a blank 44x44 list thumbnail but a good full preview (see Group T1).
- 3 models had a list thumbnail converter timeout (20 s) under the 10-worker load while their full preview rendered (see Group T2). These are load-sensitive measurements, not a normal idle-machine result.
- For the 260 full-preview load refusals, the list thumbnail is also an error for 175. The other 85 are the animation-attach-mismatch models (their thumbnail path does not stage animations): 6 render a thumbnail and 79 have a blank thumbnail (see Group E2).

### By catalog group (full preview)

| Group | Total | Clean | Pink defect | Blank | Error |
| --- | ---: | ---: | ---: | ---: | ---: |
| Maps / environments | 4,351 | 3,719 | 576 | 27 | 29 |
| Items & equipment | 1,397 | 1,397 | 0 | 0 | 0 |
| Effects | 1,425 | 1,255 | 15 | 8 | 147 |
| Characters | 949 | 851 | 54 | 1 | 43 |
| Monsters | 613 | 603 | 0 | 1 | 9 |
| Event | 55 | 22 | 1 | 0 | 32 |
| UI | 9 | 7 | 0 | 2 | 0 |
| Unclassified | 5 | 5 | 0 | 0 | 0 |
| **Total** | **8,804** | **7,859** | **646** | **39** | **260** |

### Checks that stayed clean (rule out candidate causes)

- **Parse failures outside the two named paths**: 0 unclassified load exceptions and 0 render exceptions. All 260 full-preview refusals are explained by the six groups in section 3.
- **Missing or unresolved texture files**: 0 models. `texErr = 0` for every loaded model; no file read errors and no hash mismatches in the full preview.
- **Skeleton / node binding**: 0 bind failures. Maximum bind residual 0. All 3,906 loaded clips posed with 0 pose errors and 0 unsupported poses.
- **Unsupported polygon / vertex format**: not observed as skipped parts. The only polygon refusal is the explicit self-intersecting concave-quad refusal (12 models, Group E4). Non-planar quads are accepted and rendered as a static approximation for 4,112 models (72,935 quads); this is a known approximation, not a new failure. Double-sided parts occur in 4,262 models; flat-color parts in 111 models (129 parts); `HasAlpha` parts in 6,680 models (46,811 parts). None of those traits by itself caused a refusal or a blank preview.
- **183 pink materials rule**: the documented exception is intact. Exactly 183 pink parts in 117 models come from the proved-chain binding refusals (missing same-source admitted native binding, game-rule binding refused); see Group P3. No new binding was guessed and no new name was bound.

## 3. Failure groups, with evidence and fix feasibility

### Rendering failures: 260 load refusals + 39 blank renders = 299 models

#### E1. Empty geometry: converter exported no mesh — 155 models

- Result: full preview refused with `Empty geometry: the converter exported no mesh. This resource has no standalone 3D surface to display.` List thumbnail also refused.
- Counts: 155 models; all 155 are inventory-only (admitted = 0). Groups: Effects 56, Characters 41, Event 32, Maps 21, Monsters 5. Families: effects 56, chara 37, event_lv5 32, map 21, enemy 5, pack_lv5 3, chara_sub 1.
- Animations: 150 of the 155 carry 151 attached BCA members (and 2 attached BMA) that can never be shown because the preview stops at the empty mesh.
- Named examples: idx 36 `ms00_moon_c.nsbmd`, idx 37 `ms01_gbreak_c.nsbmd`, idx 38 `ms01_gslash_c.nsbmd`, idx 45 `ms07_shinra_ew.nsbmd`.
- Evidence: direct apicula probe of `ms00_moon_c.nsbmd`: `Got 1 model, 0 textures, 0 palettes... Wrote 1 DAE, 0 PNGs`; the DAE has no geometry. The converter accepts the model and emits a meshless COLLADA document.
- Fix feasibility: **no small product fix**. The converter or apicula must produce a mesh for these resources, or the tab must classify them separately as "no 3D surface". Weakening the non-empty geometry rule would only show a blank view.

#### E2. Animation attach mismatch: apicula drops single-frame/zero-length BCA — 85 models

- Result: full preview refused with `Unavailable: converter did not attach the staged same-container animations (N of M).` List thumbnail renders for 6 of the 85; blank for 79.
- Counts: 85 models:
  - 83 effects with `(0 of 1)`: 1 staged BCA, 0 clips emitted (79 blank thumbnails, 4 non-blank thumbnails).
  - 2 characters with partial clips: idx 81 `s000.nsbmd` `(3 of 4)`, thumbnail non-blank 269 px; idx 315 `s129.nsbmd` `(1 of 2)`, thumbnail non-blank 114 px.
- Animations: 89 BCA members staged, 4 clips emitted, **85 clips lost** (1 per model). All 85 are admitted. Among the 85 models, 2 BTA and 2 BMA members are also attached.
- Named examples: idx 481 `b006010.nsbmd` `(0 of 1)`, idx 315 `s129.nsbmd` `(1 of 2)`, idx 81 `s000.nsbmd` `(3 of 4)`.
- Evidence: direct apicula probes:
  - `b006010.nsbca` (148 bytes) → `[ERROR] error on animation <name>: expected: start_frame < end_frame`, 0 clips; apicula exits 0.
  - `s129` `stand.nsbca` (232 bytes) fails the same way; `fall.nsbca` produces 1 clip.
  - The product then enforces exact equality between staged BCA inputs and emitted clips and refuses the whole full preview. The game data contains single-frame/static clips that apicula cannot represent.
- Fix feasibility: **small**, two options:
  1. Product side: when the converter emits fewer clips than staged, load the produced clips and show the missing ones as unavailable, instead of refusing the full preview. No name or binding is guessed: every emitted clip stays bound through the proved staging chain.
  2. Converter side: emit a one-frame clip for single-frame BCA.
  - Recovered at rest: 6 models get a full preview immediately (2 characters with 3+1 clips and 4 effects whose thumbnails render). The other 79 effects are "empty at rest" and would load with clips but still need animation/scale handling to show pixels. Up to 85 clips return.

#### E3. Converter produced no output directory: apicula opcode error — 4 models

- Result: full preview refused with `Converter produced no output directory.` List thumbnail also refused.
- Counts: 4 monsters: idx 8519 `z038a.nsbmd`, 8520 `z038a_f.nsbmd`, 8523 `z038c.nsbmd`, 8524 `z038c_f.nsbmd`, all in `data/pack_lv5/enemy.gp2`; all inventory-only (admitted = 0). 16 BCA and 16 BMA members attached across the 4.
- Evidence: apicula probe of `z038a`: `[ERROR] error on model z038a: unknown render command opcode: 0x48`, `Got 0 models`, no DAE and no output directory.
- Fix feasibility: **no small product fix**; converter/apicula needs render command opcode `0x48`. All 16 clips and 16 material animations are blocked with the model.

#### E4. Parse refused: self-intersecting concave quad — 12 models

- Result: both paths refused with `Self-intersecting concave quad is unsupported.`
- Counts: 12 models: 8 maps (inventory-only) and 4 effects (admitted). 4 attached BCA, 4 BMA, 1 BTA, 1 BTP in total.
- Named examples: idx 1114 `ev040100100.nsbmd` (effect), idx 1499 `kadai1_okayama.nsbmd` (map), idx 2618 `decoded.nsbmd` (map).
- Evidence: the converter output contains a bow-tie quad; the production COLLADA parser refuses it rather than guess a triangulation.
- Fix feasibility: **small code change, but needs geometry proof**. Splitting a self-intersecting quad along the other diagonal is a local triangulation rule, not a name/binding guess, but it is unverified for these 12 meshes. Not done in this read-only audit.

#### E5. Parse refused: invalid finite COLLADA number — 3 models

- Result: `Invalid finite COLLADA number.` in both paths.
- Counts: 3 effects: idx 939 `et1031.nsbmd`, idx 1139 `ev055000900.nsbmd`, idx 1347 `ev180001700.nsbmd`. 3 BCA, 3 BMA, 1 BTA attached.
- Evidence: converter output contains a non-finite number; the parser refuses it.
- Fix feasibility: converter-side output fix; **not a product-side small fix**.

#### E6. Derived cache file/byte limit — 1 model

- Result: `Derived cache file/byte limit.` in both paths.
- Counts: idx 970 `et1350.nsbmd` (effect, admitted). 1 BCA, 1 BTA, 1 BMA, 1 BTP attached.
- Evidence: the derived cache guard rejects this model's converter output size/file count.
- Fix feasibility: **small** (raise the guard or reduce derived files for this model) but it recovers only 1 model and its clips.

#### B1. Blank full preview: zero/tiny-extent geometry — 7 models

- Result: load succeeds, full render has 0 non-background pixels; list thumbnail also blank. All 7 have 1 attached BCA each (7 clips blocked from view).
- Counts: 4 effects (`b010011`, `ev010000020`, `ev013700000`, `ev999990300`), 2 UI/bin (`ev999990300` two contexts), 1 character (`s097.nsbmd`). Bounds maximum is below 0.01 units (four have 0,0,0 bounds).
- Named examples: idx 26/33 `ev999990300.nsbmd`, idx 264 `s097.nsbmd`, idx 508 `b010011.nsbmd`.
- Evidence: the mesh has 2–154 triangles within a sub-0.01-unit box; the camera fit and rasterization cannot produce a pixel. These effects likely rely on a node scale/billboard animation applied at runtime, not on static rest geometry.
- Fix feasibility: **not small**; needs handling for zero-extent effect meshes or animation-driven transforms.

#### B2. Blank full preview: transparent (alpha 0) or sub-pixel parts — 31 models

- Result: load succeeds, 0 non-background pixels; list thumbnail also blank.
- Counts: 27 maps (all inventory-only) + 4 effects (`ev145000000`, `ev155200900`, `ev175100100`, `z052120`). All 31 have only `HasAlpha` parts (1–22 parts, 2–623 triangles), no pink, no texture errors. Four of the four effect models in this group carry loaded clips; their mid poses are blank too (section 4).
- Evidence:
  - Direct probe of idx 6067 `X05M00L3` (`decoded.nsbmd`, map): 8 triangles, one part `Mat_x01m00sky01_`, texture 34x34 with `alphaMin=0, alphaMax=0, sampledAlpha0=1156/1156`. The software rasterizer discards every texel with `a <= 0`, so the whole model is discarded. The material name is a sky layer.
  - The map sky/backdrop quads and some effect layers therefore legitimately sample only fully transparent texels. Other blanks are likely the same alpha-key pattern.
- Named examples: idx 6067/6068/6069 `X05M00L3` (`decoded.nsbmd`, bounds 450x330x195), idx 5796–5798 `decoded.nsbmd`, idx 6188/6227/6246 `decoded.nsbmd` (2 triangles, bounds 8.02x0x8.02), idx 1284 `ev155200900.nsbmd`.
- Fix feasibility: **no safe small fix**. Rendering an opaque fallback would show geometry the DS never shows; a "show transparent/helper parts" toggle is a UX option, not a correctness fix. The renderer matches the texture alpha today.

#### B3. Blank full preview: bounds inflated to 65,201 units — 1 model

- Result: idx 8399 `z017b.nsbmd` (monster, `enemy.gp2`, inventory-only): load succeeds, full and list renders are blank. 4 BCA members withheld (section 4).
- Evidence: 151 triangles in 3 parts; bounds `692.45 x 11,565.95 x 65,201.41`. A few outlier vertices span -68..5 in X, -11,554..11 in Y, -65,191..9 in Z. Camera fit uses these bounds, so ordinary polygons shrink below one pixel and the point-sampled rasterizer draws nothing. Probe confirmed bounds span ≈65,201 units, with one part's vertices spanning -65,191..9.
- Fix feasibility: **not small**; needs a robust camera/bounds policy (for example percentile bounds or clip-plane policy) and a regression check that it does not crop normal models.

### Rendering defects: 646 pink models, 942 parts

Every pink model renders with at least one untextured pink part in both the list thumbnail and the full preview. No hidden pink-only-in-full or pink-only-in-list cases exist. The 646 models split into these causes:

#### P1. Native sampling atlas dimension limit — 716 parts in 517 models (Group A)

- Result: pink parts appear where the preview texture is full pink, even though a native texture was found. All have a resolved texture file (no texture errors). The pink pixel count over all 646 pink models is 980,715.
- Counts: 716 parts in 517 models. Families: maps 505, effects 10, chara_sub 1, event 1. Admitted: 12 of the 517 models (all 12 non-map models); 505 are inventory-only. Animations: 11 of the 517 models carry attached BCA, 10 of those also carry BTA and BMA.
- Named examples: idx 240 `s073.nsbmd` (2 of 4 parts pink), idx 942 `et1060.nsbmd`, idx 1154 `ev055200210.nsbmd`.
- Evidence: in `SamplingAtlas`, a used UV span is expanded into a bounded native-addressing atlas: `width = (highU - lowU) * image.Width + 2` must stay at or below 1024 (and the span at or below 32). Repeat-wrapped UVs such as s073's part 2 (U -6.67..15.64, V -9..1) request an atlas wider than 1024 px and are refused. Probe output on s073: untextured parts have repeat UV spans of 23 tiles in U and 10 tiles in V; two parts could expand, two could not. The software rasterizer `DqixModelTexture` already implements wrap/clamp/mirror addressing (`RepeatS/T`, `MirrorS/T`, `Address()`), but `FromFile` never sets those flags because the atlas expansion bakes addressing into pixels.
- Animations affected: 11 models (attached BCA 11, BTA 10, BMA 10) show pink parts while clips still load and pose.
- Fix feasibility: **small to medium, safe for accuracy**. Sample the original native texture with the existing wrap/mirror/clamp flags and use the native UVs directly, instead of refusing to build an expanded atlas over 1024 px. Binding proof and the 183-pink rule do not change. This recovers the largest group.

#### P2. UV domain exceeds the bounded native-addressing atlas — 43 parts in 34 models (Group B)

- Result and evidence: same pink mechanism, but the UV domain is larger than the 32-tile bounded expansion limit (for example `et2550` part 8 has V from -46 to 1), so no bounded atlas can hold it.
- Counts: 43 parts in 34 models. 12 models are in both A and B.
- Named examples: idx 1001 `et2550.nsbmd` (1 of 14 parts pink), idx 1005 `et2554.nsbmd`, idx 1171 `ev065000100.nsbmd`.
- Animations affected: 5 group-B pink models (for example `et2550`, idx 1001) carry 1 clip each with BTA and BMA attached.
- Fix feasibility: **same fix as P1** (native wrapping in the software rasterizer). A and B together are 539 models and 759 parts (A or B, including the 12 overlaps).

#### P3. Documented binding-rule refusal (the 183 pink materials rule) — 183 parts in 117 models (Group C)

- Result: pink parts where the proved same-source native binding chain is missing or the game rule refuses the binding. This is the known exception recorded in `docs/workbench/model-viewer-pink-textures-2026-12-18.md`.
- Counts: **exactly 183 parts in 117 models**, all inventory-only (admitted 0). Families: map 64, pack_lv5 53. Of these 117 models, 107 have only group C parts; 10 also have A or B parts (11 C parts). The audit keeps the rule intact: no names were guessed and no binding was made outside the proved chain.
- Named examples: idx 2026 `d0ffd6bd` (`decoded.nsbmd`), idx 2066 `b53c29b9`, idx 2254 `e92c4e1d`, idx 3103 `3b2a62c0`.
- Animations: no group-C pink model carries an animation. The 16 pink models with animation are all in group A (11) or B (5).
- Fix feasibility: **no fix by design**. The 117 models stay pink unless new proved evidence outside the current chain is found.

#### Pink totals and overlap

- 646 pink models = 539 models with group A or B parts (759 parts) ∪ 117 models with group C parts (183 parts); 10 models have both.
- 107 models are C-only; 529 models are A/B-only; 10 are mixed.
- 16 pink models carry attached animations, all in group A or B: 11 group A (10 with BCA + BTA + BMA, 1 (`ev15520s080`) with BCA only) and 5 group B (all with BCA + BTA + BMA). None are group C.

### List-thumbnail-only defects (full preview is good)

#### T1. List 44x44 thumbnail blank, full preview renders — 31 models

- Counts: 31 models: 24 maps, 6 effects, 1 character (`s218b`). All have 1–336 triangles and thin or large extents: idx 421 `s218b.nsbmd` bounds 2.63 x 152.86 x 0.80 (full 255 non-bg pixels); idx 1193 `ev094100000` bounds 12.55 x 5.50 x 0; idx 1314 `ev175000400` bounds 1515 x 1559 x 30. The 44x44 nearest-sampled render misses the thin geometry; the 256x192 full render shows it.
- Animations affected: none (thumbnail path has no clips).
- Fix feasibility: **small**. Render the thumbnail at a higher resolution (for example 256) and downsample, or supersample 2x2. No accuracy rule is touched. Recovers 31 list thumbnails.

#### T2. List 44x44 converter timeout — 3 models (measured under load)

- Counts: idx 6239 `decoded.nsbmd` (map, full 9,175 non-bg pixels), idx 6972 `p_w313.nsbmd` (full 4,343), idx 7251 `d_a628.nsbmd` (full 402). The 20-second thumbnail converter guard fired while the full preview converted and rendered.
- Evidence: measured with 10 workers on CPU at about 100% and the desktop application running. Not reproduced on an idle machine.
- Fix feasibility: **no code change proven**; re-check these 3 under a single idle worker before treating them as a defect. The other 175 list "error" rows are real refusals (all 155 E1, 12 E4, 4 E3, 3 E5, 1 E6) that also fail in the full preview.

## 4. Animations

### What the index carries

| Animation member type | Contexts | Member occurrences |
| --- | ---: | ---: |
| BCA (skeletal clips) | 2,358 | 4,170 |
| BTA (texture/UV) | 702 | 744 |
| BMA (material/colour) | 1,315 | 1,387 |
| BTP (texture pattern) | 45 | 45 |

Every context with any animation carries at least one BCA member. There are 0 material-only or pattern-only contexts.

### Loaded clips on the bind pose

- **Loaded full previews with clips: 2,111 contexts, 3,906 clips.** For all 2,111 contexts, the loaded clip count equals the attached BCA count (mismatches 0).
- **All 3,906 clips (100%) load and pose on the bind pose**: posed with `DqixModelSkin.Pose` at frame 0 and at mid duration with 0 pose errors, 0 unsupported skeletons, max bind residual 0. 3,903 pass the Play guard; 3 single-frame clips do not (below).
- **3,711 clips move at least one vertex**; **195 clips in 194 contexts are still** (a valid pose, but no vertex displacement). 180 contexts have no moving clip at all. Named examples: idx 3 `eb0320` (1 clip, 2 tracks, 16 frames, 0 moved), idx 5 `eb0400` (1 clip, 1 track, 100 frames, 0 moved), idx 79 `e001`, and `stand` clips (27 occurrences). Context families of the 194: effect 146, chara_sub 33, bin 12, pack_lv5 2, event_lv5 1.
- **3 clips cannot start Play at all**: `start_frame`/`frames = 1, rate = 0`:
  - idx 156 `s028.nsbmd`, clip `stand` (1 frame, 0 moved);
  - idx 318 `s132.nsbmd`, clips `close` and `op_lp` (1 frame, rate 0, 42 moved vertices).
  - They pose correctly when selected as static poses, but the Play guard refuses clips with `frames <= 1 || rate == 0`.
- **Mid-pose render**: 3,854 clips render non-blank at mid duration; **52 clips in 51 contexts render blank at mid pose**:
  - 32 contexts where every clip is blank at mid pose: 26 effects, 4 characters, 2 bin. 10 of them are also blank at rest; 22 render at rest but go blank during the clip (the clip moves/collapses the mesh out of view).
  - 19 contexts where some clips are blank: 11 characters, 8 monsters (for example idx 146 `s020` 2 of 4 clips blank, idx 319 `s133` 1 of 2, idx 8300 `z000a` 1 of 2).
- Clip count per loaded context: 1 clip in 1,422 contexts, 2 in 133, 3 in 15, 4 in 536, 5 in 3, 6 in 1, 8 in 1.
- **Visible moving clips: 3,660** (move vertices and non-blank at mid pose).

### Why the other attached BCA clips do not show

- **Full preview refused before clips load: 247 contexts, 264 attached BCA members.**
  - empty geometry: 150 contexts / 151 members (E1)
  - animation attach mismatch: 85 / 89 (E2; 85 clips dropped by apicula single-frame BCA rejection)
  - converter no output: 4 / 16 (E3)
  - concave quad: 4 / 4 (E4)
  - invalid finite number: 3 / 3 (E5)
  - cache limit: 1 / 1 (E6)
  - These 247 plus the 2,111 loaded equal the 2,358 BCA contexts; 2,111 + 247 = 2,358. The 2 BCA contexts with E2 partial clips are inside the 85.
- **Same-container attachments withheld: 1,121 contexts, 30,169 BCA member references.**
  - 1,117 contexts in `data/pack_lv5/chara_pd.gp2`: that container holds 1,117 BMD0 models and 27 BCA members per model (30,159 withheld references). Items & equipment 774, Characters 345. These models render normally otherwise (they are the bulk of Items & equipment).
  - 2 contexts from `data/chara_sub/s205.chr` (container holds 2 models; 1 BCA + 1 BMA each): `get.nsbmd`, `s205.nsbmd`.
  - 2 contexts from `data/pack_lv5/enemy.gp2` (`z017b.nsbmd`, `z017b_f.nsbmd`; 4 BCA each; 8 references).
  - Withheld BMA: 2 contexts / 2 members (the s205 pair). Withheld BTA/BTP: 0.
  - `AnimationDisposition` records `withheld: container holds 1117 models` (1,117) and `withheld: container holds 2 models` (4). The rule refuses to guess which clips belong to which model when a container holds more than one BMD0. 997 of the 1,121 models are admitted, 124 inventory-only.
  - Fix feasibility: **not small and blocked by accuracy rules**. Any recovery needs proved per-model clip assignment evidence (for example BCFG scripts or clip naming rules), not a container-wide attach. Only animations are affected; these 1,121 models already load: 1,083 render clean, 37 render pink and 1 is blank (`z017b`).
- **Pure animation libraries (cross-container, opt-in only): 1,508 containers, 6,116 BCA members.** These containers hold 0 models and are not attached by default; the Models tab offers "Cross-container (tentative)" opt-in. They do not belong to any listed model row, so they cannot be counted as a model failure, but clips in them never appear without that opt-in.

### Material, colour and pattern animations

- Loaded contexts with material tracks or pattern clips: **1,319**.
  - 17,867 material tracks: 3,391 UV/SRT tracks and 14,476 colour tracks; 17,844 bound to a part/material name, **23 unbound** across 9 contexts.
  - 43 pattern clips, 4,044 pattern keys, all 4,044 resolved.
  - `ApplyMaterialAnimation(mesh, 0)` and `(mesh, 7)` succeeded for all 1,319 contexts, 0 errors.
- **Unbound material tracks (9 contexts, 23 tracks):** idx 101 `s011` 12/14 unbound, idx 419 `s217` 3/7, idx 898 `et0540` 13/15, idx 918 `et0821` 11/16, idx 1480 `ex2200` 25/26, idx 1486 `ex2201` 17/18, idx 1710 `z053220` 13/15, idx 8365 `z011b_f` 28/33, idx 8542 `z041c_f` 0/1. These tracks target a material name absent from the loaded mesh, so those channel animations never show. Fix feasibility: **small to medium**; match by stable material index where the converter preserves it, or surface the unbound tracks in the UI. No guessing.
- **Attached material/colour animations but the loaded mesh has no tracks: 4 contexts, 8 members (7 BMA + 1 BTA):** idx 837 `em1501` (1 BMA), idx 1355 `ev180002410` (1 BMA), idx 1502 `test_alpha` (1 BTA + 1 BMA), idx 8708 `z069a` (4 BMA). The full preview loads and plays skeletal clips, but there is no colour material animation to apply. Fix feasibility: converter/track-decoder side; **not a small product fix**.
- **Material animation hidden by a full-preview refusal: 16 contexts, 35 members (BTA 5, BMA 28, BTP 2):** concave quad 4, no converter output 4, invalid finite number 3, attach mismatch 2, empty geometry 2, cache limit 1.
- **Playback behaviour:** on load, the Models tab resets to the Rest clip (index -1) and does not auto-play. The "Material animation" checkbox is turned on automatically when material tracks or pattern clips exist, but material animation time follows the selected skeletal clip's playback. A skeletal clip must be selected and Play pressed; otherwise the user sees the rest pose and material key frame 0. Every context with material animation also has BCA clips, so no model has material animation without a skeletal clip to drive it.

### Summary: why "animations do not show"

1. **Default rest pose and no auto-play.** Selecting a model shows the bind/rest pose; a clip must be selected and Play pressed. There is no visible motion at first sight. Material animation also stays at frame 0 until playback. This is behaviour, not a data failure.
2. **1,121 models have their animations withheld** by the multi-model container rule (`chara_pd.gp2` 1,117, `s205.chr` 2, `enemy.gp2` 2). This is the largest single animation gap.
3. **247 BCA contexts are blocked by a refused full preview**: 150 are empty geometry (inside the 155 meshless models), 85 are animation-attach-mismatch models (85 clips dropped because apicula refuses single-frame BCA), and 12 are in the other four refusal groups.
4. **Some clips that do load show no motion or no pixels**: 195 still clips in 194 contexts (180 contexts with no moving clip), 52 clips blank at mid pose in 51 contexts (22 models go from visible at rest to blank during the clip), and 3 clips with 1 frame and rate 0 are refused by Play.
5. **Material/colour/pattern gaps**: 9 contexts with 23 unbound tracks, 4 contexts with attached material animations but no tracks on the loaded mesh, and 16 contexts whose material animations are hidden by a refused full preview.
6. **1,508 pure clip libraries (6,116 BCA members)** are available only through the tentative cross-container opt-in.

## 5. Ranking by models recovered

### Render defects and failures (small fix without weakening accuracy rules)

| Rank | Group | Models affected | Models recovered | Animations affected | Small fix? |
| ---: | --- | ---: | ---: | --- | --- |
| 1 | P1+P2 Sampling atlas 1024 px limit / UV domain > 32 tiles (A+B pink) | 539 (759 parts) | **539** fully textured | 16 pink models: 1 clip each; 15 also carry BTA+BMA | Yes: use existing wrap/mirror/clamp sampling on the native texture in the preview rasterizer; binding proof and 183 rule unchanged |
| 2 | T1 List 44x44 thumbnail blank (full preview good) | 31 | **31** list thumbnails | 0 | Yes: supersample or render 256 and downsample |
| 3 | E2 Animation attach mismatch (apicula single-frame BCA) | 85 | **6** full previews visible at rest (s000, s129 + 4 effects); 85 load with clips if tolerated | 85 clips (89 staged, 4 emitted); 2 BTA + 2 BMA attached among the 85 | Yes: tolerate partial emitted clips with "unavailable" labels, and/or emit one-frame clips in apicula |
| 4 | E6 Derived cache limit | 1 | **1** | 4 members (1 each BCA/BTA/BMA/BTP) | Yes: raise guard or reduce derived files |
| 5 | E4 Self-intersecting concave quad | 12 | 12 if triangulation is proven safe | 4 BCA (+4 BMA, 1 BTA, 1 BTP) | Code-local but needs geometry verification; not done |
| 6 | P3 Documented 183-pink rule (C) | 117 (183 parts) | 0 by design | 0 | No: keep rule; needs new proved evidence |
| 7 | E1 Empty geometry (converter exported no mesh) | 155 | 0 | 151 BCA (+2 BMA) blocked | No product fix; converter/apicula or separate classification |
| 8 | B1+B2+B3 Blank renders (tiny extent, alpha-0/sky quads, z017b bounds) | 39 | 0 | 7 BCA in B1; clips in B2 mid-blank; 4 BCA withheld in B3 | No safe small fix; optional transparent/helper parts toggle |
| 9 | E3 Converter no output (opcode 0x48) | 4 | 0 | 16 BCA + 16 BMA blocked | No product fix; converter opcode support |
| 10 | E5 Invalid finite COLLADA number | 3 | 0 | 3 BCA (+3 BMA, 1 BTA) blocked | No product fix; converter output |

With the small product-side fixes in ranks 1–4 (P1+P2, T1, E2, E6), up to 539 + 31 + 6 + 1 = **577 models** improve visibly without changing any accuracy rule; 85 clips return with the E2 tolerance fix.

### Animation gaps (models affected and feasibility)

| Rank | Animation gap | Models / contexts | Clips or members affected | Small fix? |
| ---: | --- | ---: | --- | --- |
| 1 | Same-container withheld (multi-model containers) | 1,121 models | 30,169 BCA refs (incl. 2 withheld colour) | No: needs proved per-model clip assignment; accuracy rule blocks guessing |
| 2 | Full preview refused with BCA attached | 247 models | 264 BCA members | Partly: E2 tolerance recovers 85 models' load and 85 clips; E6 1; rest converter-side |
| 3 | Still clips (load/pose OK, no vertex movement) | 194 models (180 with no moving clip) | 195 clips | Not small: needs evidence whether static/pose clips or missing joint bindings; UI should mark "no motion" |
| 4 | Clips blank at mid pose | 51 models (32 all clips, 19 some) | 52 clips | Not small: some are vanish/effect clips; UI should keep the last visible pose or show "blank at this frame" |
| 5 | Material/colour animation gaps | 13 models (9 unbound, 4 no tracks) | 23 unbound tracks; 8 attached members without tracks | Small–medium: index-based matching or UI reporting for unbound; converter fix for no tracks |
| 6 | Single-frame clip cannot Play | 2 models (3 clips) | 3 clips (s028, s132 close/op_lp) | Yes: let Play show a static one-frame clip, or disable with an explanation |
| 7 | Pure cross-container libraries | 1,508 containers (no model rows) | 6,116 BCA members | Opt-in only (tentative); not attached by default |
| 8 | Hidden material animation behind refused full preview | 16 models | 35 members (BTA 5, BMA 28, BTP 2) | Follows the model fix for each refusal group |

## 6. Measurements

- Models processed: 8,804; rows missing: 0; unique contexts: 8,804; clip records: 3,906.
- Copy: 155,655 files, 1.971 GB, 0 failed.
- Startup cold on the copy: 25,377 ms. Index rebuild on the copy: 18,335 ms (8,804 contexts, 0 errors). Model index file: `Cache/ModelIndex/46c85e3d...idx`.
- Full audit: 10 parallel workers on a `J:` HDD copy, CPU about 100%, `DQIXAssetExplorer.exe` running. Wall time about 44 minutes; per-worker elapsed 2,523,304–2,662,237 ms. **All timings are under load** and are not idle-machine figures.
- Renders: full preview 8,804 (7,859 clean / 646 pink defect / 260 error / 39 blank); list thumbnail 8,804 (7,831 clean / 646 pink / 149 blank / 178 error). Pink pixels: 980,715 across 942 parts in 646 models.
- Animations: 2,358 BCA contexts (4,170 members), 702 BTA (744), 1,315 BMA (1,387), 45 BTP (45); 1,121 withheld contexts (30,169 BCA refs); 2,111 loaded/3,906 posed; 3,711 moved; 195 still; 3,660 visible moving and non-blank at mid; 52 mid-blank; 3 unplayable single-frame; 1,319 material/pattern contexts with 17,867 tracks, 43 pattern clips, 4,044 keys; 23 unbound tracks in 9 contexts; 4 contexts with attached material animations and no tracks.
- Raw per-model and per-clip TSVs and the probe logs are in the audit scratch area `J:\q4b-model-audit\results\` and `J:\q4b-model-audit\logs\` (not part of this repository). The full per-model list is committed in `docs/workbench/models-tab-render-audit-2026-12-22-list.md`.

## 7. Defects found (for follow-up; none fixed here)

1. **Sampling atlas limit paints 539 models pink** (A+B: 759 parts). The preview rasterizer already supports wrap/mirror/clamp addressing, but the atlas path refuses UV spans that need more than 1024 px or more than 32 tiles. This is the largest recoverable rendering defect.
2. **Single-frame BCA clips break the 85-model full preview** (E2, 85 clips lost). apicula rejects single-frame/zero-length BCA (`expected: start_frame < end_frame`) and exits 0; the product's exact clip-count check then refuses the entire model. Six of the 85 have a working thumbnail; 79 also lack rest pixels.
3. **44x44 list thumbnails blank for 31 thin/large models** (T1) because of point sampling at 44x44; 3 more hit the 20 s thumbnail converter timeout under 10-worker load (T2, load-sensitive).
4. **Withheld animations affect 1,121 models** (30,169 references; mostly `chara_pd.gp2`) by the multi-model container rule; no guessed assignment is allowed.
5. **Models that load and then show nothing: 39** — 7 tiny-extent effect/UI/character meshes, 31 alpha-0/sky-quad or sub-pixel parts, 1 monster (`z017b`) with bounds inflated to 65,201 units. All parts are `HasAlpha`; at least one map probe shows a 34x34 texture with alpha 0 at every texel.
6. **Loader lists 155 meshless resources** (empty geometry) and **247 model contexts carry BCA clips that can never be shown**; plus converter-side refusals: 4 no-output (opcode 0x48, 16 BCA), 3 invalid finite numbers, 12 concave quads, 1 derived cache limit.
7. **Animation presentation gaps**: 195 still clips (180 models with no moving clip), 52 clips blank at mid pose (22 models visible at rest then blank), 3 single-frame clips that Play refuses, 23 unbound material tracks in 9 contexts, 4 contexts with attached material animations but no tracks; 16 contexts' material animations hidden by refused full previews.
8. **Models tab starts on the rest pose and does not auto-play**; material animation is tied to skeletal clip time. This makes animations look absent unless the user selects a clip and presses Play.

## 8. Limits of this audit

- No GUI was opened. All results come from the production headless loader, software rasterizer and pose/material animation code; the WPF/UI layer (button state, checkbox, clip selector) was not exercised.
- The list thumbnail result is the 44x44 list recipe, not a screenshot of the grid tile; tiles use the same thumbnail loader and recipe.
- Per-model results under 10-worker load can be pessimistic for timing-based guards; only the 3 thumbnail converter timeouts (T2) were load-dependent in the measured set.
- Blank-render causes B1/B2 are based on mesh/bounds evidence and direct probes of one map (`X05M00L3`) and of z017b; not every one of the 31 alpha-flagged blanks was probed individually. They share the trait of rendering 0 pixels with only `HasAlpha` parts and no load error.
- Still clips and mid-pose blank clips are reported as measured; this audit did not diagnose each clip's animation intent.
- The accepted workspace and ROM were not modified. All temporary copies and caches are outside the repository.

## 9. Integration state

- Branch `work/q4b-model-audit` from `c8c43fe`; this audit adds only:
  - `docs/workbench/models-tab-render-audit-2026-12-22.md` (this report)
  - `docs/workbench/models-tab-render-audit-2026-12-22-list.md` (all 8,804 rows)
- No product source code changed, no merge, no force-push. The author's own `work/q4-coverage-acceptance` branch stays unmerged and untouched.
