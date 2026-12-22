# Models tab render audit on the merged regression fix `6ef64e2` (2026-12-22)

Read-only re-check of the two `950b96a` regressions after the merged fix: [`docs/workbench/models-tab-render-audit-2026-12-22-q1b.md`](models-tab-render-audit-2026-12-22-q1b.md) and the first audit [`docs/workbench/models-tab-render-audit-2026-12-22.md`](models-tab-render-audit-2026-12-22.md).

- Audited commit: `6ef64e2` (merge of `release/v1.0-integration`, includes Agent 1's `561b032`: `NativeAlpha=0` means opaque and rest views fall back to two-sided when culling leaves zero geometry).
- Audit branch: `work/q4b-model-audit`. This commit adds this document only, on top of merge `9a86d71` (`6ef64e2` + 4 docs).
- Scope: documents and report files only. No product source code changed, no exe built, no GUI window opened, no merge of `release/v1.0-integration`, no force-push.
- Workspace: read-only copy of the accepted workspace `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` at `J:\q4-coverage\ws-copy\b-0cf8eb52468f`.
- Raw results and tables: `J:\q1b-model-audit\6ef64e2\` (`results\`, `tables\`, `logs\`, `scripts\`, `tables-6ef.md`, `compare-6ef.json`). The first-audit baseline (`J:\q4b-model-audit\`) and the `950b96a` baseline (`J:\q1b-model-audit\results\`) were not changed.
- **`7d4646a` repeat data was not available.** It was searched for on `J:\q1b-model-audit`, `J:\q4b-model-audit`, `J:\q4-coverage`, `TEXTURE_LIBRARY_V2.work`, `v1-acceptance` and the git refs, and is not mentioned in the chat history. Comparison is therefore against `950b96a` and the first audit `c8c43fe`. The `7d4646a` camera change is measured directly with a camera-bridge probe instead (see Verified, "Camera change").

## Completed

- Merged `release/v1.0-integration` (`6ef64e2`) into `work/q4b-model-audit` as merge commit `9a86d71` (tree = `6ef64e2` + 4 docs). The full audit ran on that worktree at `9a86d71`, which has the same product source as `6ef64e2`.
- Updated the audit helper to the **production recipes at `6ef64e2`**:
  - **Full rest preview**: camera `DqixModelCameraBounds.Fit(mesh, out center, out radius)`, yaw 0.5, pitch 0.15, `Fit(256/192)`; raster `Nearest, TwoSided=false, HonorDoubleSided=true, FallbackTwoSidedWhenBlank=true, Supersample=1`; textures `DqixModelTexture.FromFile` + `ApplyAddressing(part)`.
  - **List thumbnail** (unchanged recipe): `LoadThumbnail` mesh; `DqixModelThumbnailFraming.Frame(mesh, 0.5, 0.15, 44, 44)`; `DqixModelBrowser.ThumbnailRasterOptions(44, 44)` (Nearest, `TwoSided=false`, `HonorDoubleSided=true`, `Supersample=6`); texture SHA-256 verified, mismatches skipped, textures by `MaterialIndex` + `ApplyAddressing(part)`.
  - **Clips**: every loaded clip posed at frame 0 and mid duration with `DqixModelSkin.Pose`; posed vertices compared with rest; mid pose rendered with the same full recipe.
- Verified the helper against the production recipes by probe before the full run (for example `idx 0` 361 px, `2` 6,501, `5054` pink 4,395, `6608` 1,350, `4628` 5,060, `8399` 4,212, `765` full 460 / thumb 0, `1333` 1,697, `78` 4,555, `474` 8,622, `81` 4,982).
- Ran the full 8,804-context audit with 2 workers (the maximum allowed): 0 rows missing, 8,804 unique contexts, 3,910 clip rows. Same 82-column per-model and 14-column per-clip TSVs and the same definitions (clean / pink / blank / error) as both earlier audits.
- Compared with `950b96a` and `c8c43fe`: overall full and list counts, transitions, the full-vs-list matrix, the four owned groups (998 rule-regressed, 1,117 blanks, 976 affected, 31 sky/alpha-0) plus tiny B1, `z017b` and the attach-85 group, animations, named models, pink, errors.
- Cause probes (headless, same rasterizer):
  - `probe-6ef.ps1` on 226 models: the 31 full blanks, the 95 list-only blanks, the 8 camera recoveries, the camera-recovered attach models and named models. Tests: production, fallback off, `950b96a` camera with fallback off, `NativeAlpha=31`, legacy two-sided + `NativeAlpha=31`, 44x44 thumbnail.
  - `thumb-probe-6ef.ps1` on the 95 list-only blanks: current thumbnail, `TwoSided=true`, `NativeAlpha=31`, old `950b96a` framing camera, old framing + two-sided.
  - `frame-trace-6ef.ps1` (framing fit loop trace) and a standalone re-run of the `950b96a` source on `idx 5344` (fresh and warm `950b96a` worker cache).
  - `pink-reasons-6ef.ps1` on the 117 pink models.

## Verified

### Full rest preview (256x192): counts and comparison

| State | First `c8c43fe` | `950b96a` | New `6ef64e2` | Change vs `950b96a` |
| --- | ---: | ---: | ---: | ---: |
| Clean | 7,859 (89.3%) | 7,396 (84.0%) | **8,481 (96.3%)** | +1,085 |
| Pink defect | 646 (7.3%) | 116 (1.3%) | **117 (1.3%)** | +1 |
| Blank (0 px) | 39 (0.4%) | 1,117 (12.7%) | **31 (0.4%)** | −1,086 |
| Error (refused) | 260 (3.0%) | 175 (2.0%) | **175 (2.0%)** | 0 |
| **Total** | **8,804** | **8,804** | **8,804** | 0 |

List thumbnail (44x44):

| State | First `c8c43fe` | `950b96a` | New `6ef64e2` | Change vs `950b96a` |
| --- | ---: | ---: | ---: | ---: |
| Clean | 7,831 | 7,417 | **8,388** | +971 |
| Pink defect | 646 | 116 | **116** | 0 |
| Blank | 149 | 1,096 | **125** | −971 |
| Error | 178 | 175 | **175** | 0 |
| **Total** | **8,804** | **8,804** | **8,804** | 0 |

**The regression is gone.** From `950b96a`: clean 7,396 → all 7,396 stay clean; blank 1,117 → 1,085 clean, 1 pink (`idx 5054`, the documented C-rule model returns), 31 stay blank; pink 116 → 116 stay pink; error 175 → 175 stay error. There is no clean→blank, clean→pink, clean→error, pink→blank or error→other move. From the first audit's clean set (7,859): 0 became blank, pink or error.

| `950b96a` \ `6ef64e2` (full) | clean | pink | blank | error |
| --- | ---: | ---: | ---: | ---: |
| clean | 7,396 | 0 | 0 | 0 |
| pink | 0 | 116 | 0 | 0 |
| blank | 1,085 | 1 | 31 | 0 |
| error | 0 | 0 | 0 | 175 |

List thumbnail transitions `950b96a` → `6ef64e2`: clean→clean 7,411; clean→blank 6; blank→clean 977; blank→blank 119; pink→pink 116; error→error 175. The 6 clean→blank thumbnails are discussed under Defects (7).

### Full preview versus list thumbnail at `6ef64e2`

| Full \ List | clean | pink | blank | error | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| clean | 8,386 | 0 | 95 | 0 | 8,481 |
| pink | 0 | 116 | 1 | 0 | 117 |
| blank | 2 | 0 | 29 | 0 | 31 |
| error | 0 | 0 | 0 | 175 | 175 |
| **Total** | **8,388** | **116** | **125** | **175** | **8,804** |

- List-blank but full-clean: **95**. List-error but full-clean: 0. The one full-pink/list-blank model is `idx 5054`.
- Full-blank but list-clean: 2 (`idx 3598` 6 px and `idx 4406` 1 px in the list thumbnail; both are in the 31 sky group).

### Own groups (full preview: clean / pink / blank / error)

| Group | n | First `c8c43fe` | `950b96a` | New `6ef64e2` |
| --- | ---: | --- | --- | --- |
| Rule 998 (970 NativeAlpha + 28 culling) | 998 | 989/7/0/2 | 0/0/998/0 | **997/1/0/0** |
| - NativeAlpha 970 | 970 | 962/6/0/2 | 0/0/970/0 | **970/0/0/0** |
| - culling 28 | 28 | 27/1/0/0 | 0/0/28/0 | **27/1/0/0** |
| - both 1 (`idx 1333`) | 1 | 1/0/0/0 | 0/0/1/0 | **1/0/0/0** |
| `950b96a` blanks 1,117 | 1,117 | 990/7/39/81 | 0/0/1,117/0 | **1,085/1/31/0** |
| Affected 976 | 976 | 31/646/39/260 | 555/116/130/175 | **653/117/31/175** |
| Sky/alpha-0 31 (B2) | 31 | 0/0/31/0 | 0/0/31/0 | **0/0/31/0** |
| Tiny B1 | 7 | 0/0/7/0 | 0/0/7/0 | **7/0/0/0** |
| `z017b` 8399 | 1 | 0/0/1/0 | 0/0/1/0 | **1/0/0/0** |

- The only non-clean model in the 998 rule group is `idx 5054` (pink 4,395 px, the documented C-rule refusal), as in the first audit. All 970 NativeAlpha models are clean; the 28 culling models are 27 clean + `idx 5054` pink; `idx 1333` is clean 1,697 px.
- The 976 affected set at `950b96a` measured 555/116/130/175 in the full run and 555/117/129/175 in the recheck (difference `idx 5054`). At `6ef64e2`: 653 clean, 117 pink, 31 blank, 175 error.
- List thumbnail for the groups: Rule 998 = 969 clean / 29 blank (the 28 culling models + `idx 765`); 1,117 = 1,058 clean / 0 pink / 59 blank; affected 976 = 653 clean / 116 pink / 32 blank / 175 error; sky 31 = 2 clean / 29 blank.

### The only 31 full blanks at `6ef64e2` (known alpha-0/sky sub-pixel group)

- Full blank = **only the 31 known sky/alpha-0 models** (B2 of the first audit): all 31 were blank at `c8c43fe` and at `950b96a`, and all 31 are blank in every rest test at `6ef64e2` (production 0 px, fallback off 0 px, `950b96a` camera 0 px, `NativeAlpha=31` 0 px, legacy two-sided 0 px). Their data is invisible at this rest view by design. Not a new defect.
- Effects: `1237 ev145000000`, `1284 ev155200900`, `1317 ev175100100`, `1702 z052120`. Maps: 27 `decoded.nsbmd` models (`3568, 3569, 3598, 4406, 4500, 4501, 4504, 4505, 4790, 5413, 5626, 5627, 5658, 5659, 5660, 5796, 5797, 5798, 5869, 5870, 5872, 6067, 6068, 6069, 6188, 6227, 6246`).
- Parts: 5 of the 31 have `NativeAlpha=0` parts (`1237, 1317, 1702, 3598, 4406`); the other 26 have none (their textures/geometry are transparent or sub-pixel). Full table with bounds, part counts and all probe values: `J:\q1b-model-audit\6ef64e2\tables\still-blank-6ef.md`.
- List thumbnails: 29 of the 31 are blank; `3598` (6 px) and `4406` (1 px) have non-zero thumbnails (same as `950b96a`).

### Camera change (`7d4646a` camera bounds) as measured with the bridge probe

- 8 models that were blank at both `c8c43fe` and `950b96a` are clean at `6ef64e2`: the 7 tiny B1 models (`idx 26` 2,299 px, `33` 2,299, `264` 2,330, `508` 1,914, `1059` 11, `1086` 5,814, `1406` 2,330) and `z017b` (`idx 8399` 4,212 px). With the `950b96a` camera recipe on the same `6ef64e2` rasterizer all 8 give 0 px; with the new `Fit` camera they are clean. This is the camera-bounds change, measured without the missing `7d4646a` repeat.
- The 85 attach-mismatch models (refused at `c8c43fe`, loaded but 81 blank at `950b96a`) are now **85 clean full and 85 clean list**. 79 of them have tiny bounds (<0.01 on all axes) and render 0 px with the old camera and non-zero with the new camera (for example `idx 481` 9,649 px). `idx 1859` and `1863` (bounds 0.01) went from 3,911 to 7,872 px with the new camera. The 4 already-clean attach models (`81, 315, 1859, 1863`) are unchanged or doubled.

### Animations

| Measure | First `c8c43fe` | `950b96a` | New `6ef64e2` |
| --- | ---: | ---: | ---: |
| Loaded clip contexts / clips | 2,111 / 3,906 | 2,113 / 3,910 | 2,113 / 3,910 |
| Clips posing OK / pose errors | 3,906 / 0 | 3,910 / 0 | 3,910 / 0 |
| Clips moved / still | 3,711 / 195 | 3,715 / 195 | 3,715 / 195 |
| Clips non-blank mid / blank mid | 3,854 / 52 | 2,881 / 1,029 | **3,906 / 4** |
| Mid-blank on rest-blank | 10 | 982 | **3** |
| Mid-blank on rest-visible | 42 | 47 | **1** |
| Visible moving clips | 3,660 | 2,807 | **3,712** |
| Loaded previews blank at rest | 39 | 1,117 | 31 |
| Loaded clip previews blank at rest | 11 | 985 | 4 |
| BCA contexts / members behind refused preview | 247 / 264 | 162 / 175 | 162 / 175 |
| Unavailable clips (contexts) | 0 | 85 (85) | 85 (85) |
| Withheld BCA contexts / refs | 1,121 / 30,169 | 1,121 / 30,169 | 1,121 / 30,169 |
| Material/pattern contexts / tracks | 1,319 / 17,867 | 1,321 / 17,891 | 1,321 / 17,891 |
| Unbound material tracks (contexts) | 23 (9) | 23 (9) | 23 (9) |
| Pattern clips / keys resolved | 43 / 4,044 | 43 / 4,044 | 43 / 4,044 |
| Material hidden by refusal (contexts) | 16 | 14 | 14 |

- The 4 mid-pose blank clips (from 1,029): `idx 1284 ev155200900` (46 frames, moved 0), `1317 ev175100100` (71 frames, moved 270), `1702 z052120` (16 frames, moved 66) — all three are in the 31 sky group and blank at rest too; and `idx 508 b010011` (21 frames, moved 214, rest 1,914 px, mid 0 px) — one of the tiny attach-85 effects now rendered by the new camera. Its mid pose moves vertices up to 15.5 units while the rest mesh bounds are 0.0002 units; the mid-pose render is 0 px even with the fallback and `NativeAlpha` retry. Cause not diagnosed further; it is not a `950b96a` regression (the model was refused at `c8c43fe` and blank at `950b96a`).
- Group animations at `6ef64e2`: rule 998 = 973 clips, all pose OK, 973 non-blank mid, 854 visible moving; sky 31 = 4 clips, 1 non-blank mid (`idx 1237`, 3,797 px), 3 blank mid; affected 976 = 36 contexts / 38 clips, 34 non-blank mid, 4 blank mid; 1,117 = 985 clips, 981 non-blank mid.
- 3 clips still have 1 frame and rate 0 (`idx 156` stand, `idx 318` close and `op_lp`); the GUI was not run.

### Pink and errors

- **Pink: 117 models / 183 parts / 316,518 px** (950b96a: 116 / 182 / 312,106). The 117th is `idx 5054` (1 part, 4,395 px), the documented C-rule model that the culling fallback makes visible again. Categories (parts / models): proved area chain lacks the name 114 / 56; other game-rule identical-copies refusal 61 / 54; non-printable texture name 7 / 6; native rotation 1 / 1. Sum = 183 / 117. These are the documented binding-rule refusals (Group C); no Group A/B atlas or UV-domain pink remains; no new binding was guessed. List: 116 pink + `idx 5054` blank.
- **Errors: 175 models, unchanged**: E1 empty geometry 155, E4 self-intersecting concave quad 12, E3 converter produced no output 4, E5 invalid finite number 3, E6 cache limit 1. Same 175 in the list thumbnail.
- Loads: 8,804 rows, 0 missing, 8,804 unique contexts; 2 worker TSVs = header + 4,402 rows each; 3,910 clip rows (1,978 + 1,932). 0 unclassified load or render exceptions; 0 texture errors in full and list; 0 pose errors; max bind residual 0.

## Remaining

- **Full rest blanks: 31**, all the known alpha-0/sky sub-pixel group (list above). Expected, not new.
- **List thumbnail blanks: 125** = 29 sky + 1 full-pink (`idx 5054`) + 95 full-clean ("list-only" blanks). The 95 list-only blanks, by measured cause (`J:\q1b-model-audit\6ef64e2\tables\list-only-blank-6ef.md`):
  - **27 single-sided culling in the thumbnail** (`1074, 1118, 1119, 1120, 1214, 1219, 1333, 1402, 1430, 2511, 4491, 4628, 4647, 5223, 5253, 5268, 5308, 5350, 5541, 5542, 5556, 5645, 5834, 5951, 6011, 6553, 6608`): a fake two-sided 44x44 render restores pixels. This is the expected behaviour (thumbnails keep single-sided culling by Jay's decision). The 28th classified culling model (`idx 5054`) is full-pink, not full-clean; `idx 2837` is classified culling at the full view but its 44x44 thumbnail stays blank with two-sided (see next point).
  - **68 thumbnail framing**: 0 px in all five thumbnail tests (current, two-sided, `NativeAlpha=31`, old `950b96a` framing, old framing + two-sided). Of these: 60 were already list-only blank at `950b96a` (26 Maps, 34 Items & equipment), 1 is `idx 765` (`eb1500`, known, cause of its thumbnail blank still not found: 0 px in every test), 1 is `idx 2837`, and 6 are models that were clean in the 44x44 list at `950b96a` (next point).
  - Cause of the 68: the thumbnail framing fit loop can enter a 2-cycle. Trace on `idx 5344`: radius 3.90, fit distance 11.21 → after the first recenter the projected extent is 0.219, the next distance clamps to `minDistance` 4.096 → at 4.096 the nearest vertex depth is 0.30 and the extent jumps to 150 → next distance 616 → extent 0.002 → next distance clamps to 4.096 again. After 20 iterations the camera distance is 1,125 (radius 3.90) for `idx 5344` and 2,966 (radius 15.19) for `idx 7003`. At 44x44 (264 px high supersample frame) the mesh is sub-pixel and downsampling gives 0 px. A plain bounds-fit camera at 44x44 renders these meshes (10–73 px for the six Maps models, 23 px `idx 7003`, 19 px `idx 2236`, 6 px `idx 3484`). The same probe against the `950b96a` framing camera (no outlier filter) also gives 0 px, so the outlier filter in `7d4646a` is not the cause. This framing instability exists at both heads and was already the reason the 60 old list-only blanks were blank at `950b96a`.
- **Animation gaps that remain**: 1,121 withheld contexts / 30,169 BCA refs; 195 still clips in 194 contexts; 3 mid-blank sky clips + 1 rest-visible mid-blank clip (`idx 508`); 3 one-frame rate-0 clips; 23 unbound material tracks in 9 contexts; 1,508 pure clip libraries (6,116 BCA members) opt-in only; 85 unavailable clips in 85 attach-mismatch contexts.
- **Not measured**: no GUI window was opened (Play button, clip selector, tile paint and material checkbox not exercised); the list result is the production 44x44 recipe, not a screenshot. `7d4646a` repeat data was not found.

## Measurements

- Run: start `2026-12-22T13:39:29Z`, `ALLDONE 2026-12-22T14:30:06Z`; wall **50 min 37 s**. 2 workers, 4,402 contexts each, skipped 0; worker 0 elapsed 3,013,344 ms, worker 1 3,015,220 ms. Index 8,804 contexts from cache, 0 errors.
- Outputs: `J:\q1b-model-audit\6ef64e2\results\models-q1cfull-w0.tsv`, `-w1.tsv` (8,804 rows), `clips-q1cfull-w0.tsv`, `-w1.tsv` (3,910 rows), `clips-q1cfull-all.tsv`, `summary-6ef.json`; `compare-6ef.json`, `tables-6ef.md`; tables `still-blank-6ef.tsv/.md`, `list-only-blank-6ef.tsv/.md`, `groups-6ef.tsv`, `affected976-6ef.tsv`, `sky31-6ef.tsv`, `pink-6ef.tsv`, `transitions-6ef.tsv`, `probe-6ef.tsv`, `thumb-probe-6ef.tsv`, `pink-reasons-6ef.tsv`, `frame-trace-6ef.txt`, `mini-probe-6ef.tsv`, `final-meta-6ef.json`; logs in `J:\q1b-model-audit\6ef64e2\logs\`.
- Probes: `probe-6ef.ps1` on 226 models (31 still blank, 95 list-only blank, 8 camera recoveries, 85 attach, named); `thumb-probe-6ef.ps1` on 95 list-only blanks; `pink-reasons-6ef.ps1` on 117 pink models (958 part rows); `frame-trace-6ef.ps1` on `5344, 7003, 1074`; `mini-probe-6ef.ps1` on 11 models; standalone `950b96a` source check on `5344, 7003, 1074` (fresh cache) and `5344, 1074` (warm `q1b-full-q1bfull-w0` cache).
- Examples (full px at `6ef64e2`): `idx 0` 361, `2` 6,501, `78` 4,555, `474` 8,622, `5054` 4,395 pink, `765` 460 / thumb 0, `1333` 1,697 / thumb 0, `1097` 10,588 / thumb 787, `3484` 17 / thumb 0, `8399` 4,212 / thumb 835, `81` 4,982 / thumb 568, `315` 2,113 / thumb 157, `1859` 7,872 / thumb 742, `1863` 7,872 / thumb 747.
- Framing trace (pixels): `idx 5344` radius 3.903, frame distance 1,125.3, near 0.039, far 390.3; `idx 7003` radius 15.19, distance 2,966.4; `idx 1074` radius 327.4, distance 702.5 (converges, but its thumbnail is blank from single-sided culling: two-sided 222 px).
- Standalone `950b96a` source re-run: `idx 5344` thumb mesh 16 points, bounds 5.1655 x 0.8049 x 5.7917, framing distance 1,125.3, production 44x44 supersample 6 = 0 px (supersample 1 = 0 px, bounds-fit camera = 40 px); same result with the fresh `q1b-probe-950fresh` cache and the warm `q1b-full-q1bfull-w0` cache. `idx 7003`: distance 2,966.4, 0 px (bounds-fit 23 px).

## Defects

1. **`NativeAlpha=0` regression — FIXED at `6ef64e2`.** All 970 affected models are clean again; the 6 formerly A/B-pink models are clean; the 2 attach-85 models are clean; 0 of the 990 `950b96a` clean regressions are blank.
2. **Single-sided culling regression (full view) — FIXED at `6ef64e2`.** The 27 clean culling models are clean again, `idx 1333` is clean (1,697 px), and `idx 5054` is visible pink again (4,395 px, the documented C-rule refusal). Thumbnails keep single-sided culling by Jay's decision: 27 single-sided thumbnails stay blank (expected).
3. **Animation visibility — recovered.** Visible moving clips 2,807 → 3,712 (first audit 3,660); mid-blank clips 1,029 → 4; blank previews at rest 1,117 → 31.
4. **Thumbnail framing fit loop is unstable for thin/wide meshes (pre-existing, affects the 44x44 list thumbnail).** 68 list-only blanks (60 already blank at `950b96a`: 26 Maps, 34 Items & equipment; `idx 765`; `idx 2837`; and 6 Maps that were clean at `950b96a` in the full run). Probe shows the framing camera can end 100–300x too far away, so the mesh is sub-pixel at 44x44 while the 256x192 full view (which uses `Fit`, not the thumbnail framing) is clean. This is not caused by the outlier filter or by `NativeAlpha`: old framing, two-sided and `NativeAlpha=31` all give 0 px. Not fixed (read-only audit).
5. **6 thumbnail clean→blank moves versus the `950b96a` full run: `2835, 3013, 3381, 3449, 5344, 5385` (Maps, 8–16 triangles, 2 parts).** Full preview pixel counts are identical at both heads (49–1,216 px); the 44x44 list thumbnail was 196–773 px at `950b96a` and 0 px at `6ef64e2`. Standalone re-runs of the `950b96a` source and helper on `idx 5344` also give 0 px (distance 1,125.3), with both a fresh cache and the warm `950b96a` worker cache. So the `6ef64e2` value is not a code regression from the fix; it is the same framing instability (defect 4), and the `950b96a` non-zero value was not reproducible outside that run (worker/cache state). Not diagnosed further.
6. **Pre-existing and expected at `6ef64e2`:** 31 full blanks (alpha-0/sky, invisible by design); 117 C-rule pink models / 183 parts; 175 refusals (E1 155, E4 12, E3 4, E5 3, E6 1); 85 attach-mismatch models with 1 unavailable clip each; 195 still clips; 3 one-frame rate-0 clips; 1,121 withheld contexts / 30,169 refs; 23 unbound material tracks in 9 contexts; 1,508 pure clip libraries opt-in only.
7. **Open thumbnail items:** 28 culling-classified models keep blank thumbnails (27 restore with two-sided; `idx 2837` also has the framing issue) — expected by Jay's decision; `idx 765` renders full 460 px and blank list thumbnail in all tests (cause not yet found); `idx 508` renders at rest (1,914 px) but its single clip is blank at mid pose (tight tiny-mesh bounds 0.0002 units, moved vertices up to 15.5 units); cause not diagnosed.

## Integration

- Audited commit: `6ef64e2` (merged head of `release/v1.0-integration`). Audit branch `work/q4b-model-audit` is now at a docs-only commit on top of merge `9a86d71`. This commit adds only `docs/workbench/models-tab-render-audit-2026-12-22-6ef64e2.md`.
- No product source code changed, no exe built, no GUI window opened, no merge of `release/v1.0-integration`, no force-push. The branch is pushed to `origin` and `gitlab-dqix`; heads are verified in the final message.

## Next action

1. Treat the `950b96a` regression as closed: full clean 8,481 / blank 31 (only the known sky group) / pink 117 (only the documented C-rule set) / error 175.
2. Fix the thumbnail framing fit loop (defect 4): when the next distance falls below the current one or the extent jumps, clamp/keep the best distance instead of letting the loop oscillate; then re-run the 95 list-only blanks (expect the 68 framing ones and `idx 765` to be re-checked). Also consider using the same framing for the full view or a bounding-sphere fit as a fallback.
3. Re-check `idx 765` (`eb1500`) thumbnail separately, and `idx 508` mid-pose clip after the framing fix.
4. Optional: add a regression test for `NativeAlpha=0`, the rest-view two-sided fallback, and a thin-mesh thumbnail framing case, so these cannot silently regress again.
5. GUI check of the Models tab (tile paint, Play button, thumbnails) after any further change; not done in this audit.

## Blockers

- None for this read-only audit; it is complete.
- Accuracy rules still block the 1,121 withheld-animation contexts and the C-rule pink models until new proved evidence exists.
- The `7d4646a` repeat dataset is missing, so the comparison uses the `950b96a` baseline, the first audit and the camera-bridge probe.
- The thumbnail framing instability (defect 4) needs a product code change outside this read-only task.
