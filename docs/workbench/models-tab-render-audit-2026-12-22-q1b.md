# Models tab render and animation audit after the q1b fixes (2026-12-22)

Read-only follow-up to the first audit: [`docs/workbench/models-tab-render-audit-2026-12-22.md`](models-tab-render-audit-2026-12-22.md).

- Audited commit: `950b96af08fa6831a1177cce9ae6c347a2e7e74f` (branch `work/q1b-model-viewer-2`; merged to `release/v1.0-integration` as `e075a87`).
- Audit branch: `work/q4b-model-audit`, new commit on top of `fbf15db`. That commit adds these two documents only.
- Scope: documents and report files only. No product source code changed, no build, no GUI window opened, no merge.
- Companion list of all 8,804 models: [`docs/workbench/models-tab-render-audit-2026-12-22-q1b-list.md`](models-tab-render-audit-2026-12-22-q1b-list.md). Same columns as the first list for line-by-line comparison.
- Workspace: relocated copy of the accepted workspace `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` at `J:\q4-coverage\ws-copy\b-0cf8eb52468f`. The accepted workspace and the ROM were not changed.

## Completed

- Re-ran the full 8,804-context audit on `950b96a` with 2 workers (the maximum allowed). All 8,804 contexts were processed: 0 rows missing, 8,804 unique contexts, 3,910 clip records.
- Used the same definitions and the same 82-column per-model TSV and 14-column per-clip TSV as the first audit. The first audit's files in `J:\q4b-model-audit\results\` were not changed and are the baseline.
- Updated the audit helper to follow the **production recipes at `950b96a`**, because the production path changed since the first audit (`aac2374`, `18d0d2a`, `bb4e865`):
  - **Full preview**: `DqixModelResources.Load(context, false, token, null)`; bounds centre/radius, yaw 0.5, pitch 0.15, `Fit(256/192)`; raster options `Sampling=Nearest, TwoSided=false, HonorDoubleSided=true, Supersample=1`; textures `DqixModelTexture.FromFile` + `ApplyAddressing(part)` (native wrap/mirror flags). The helper does not verify the texture hash in the full preview; production `PartTexture` checks it and refreshes the part hash on mismatch. No hash mismatch or texture error was measured.
  - **List thumbnail**: `DqixModelResources.LoadThumbnail(context, token, null)`; camera `DqixModelThumbnailFraming.Frame(mesh, CanonicalYaw 0.5, CanonicalPitch 0.15, 44, 44)`; options `DqixModelBrowser.ThumbnailRasterOptions(44,44)` (Nearest, `TwoSided=false`, `HonorDoubleSided=true`, `Supersample=6`, background 28/32/42); texture SHA-256 verified and mismatches skipped; textures assigned by `part.MaterialIndex`; `ApplyAddressing(part)`.
  - **Clips**: same as the first audit: every loaded `mesh.Clips` clip is posed at frame 0 and mid duration with `DqixModelSkin.Pose`; posed vertices compared with rest vertices; `ApplyMaterialAnimation(mesh, 0)` and `(7)` run.
- Probed individual models directly where needed (for example `idx 0`, `2`, `3`, `10`, `78`, `400`, `468`, `474`, `1248`, `2270`, `4628`, `5054`, `6608`). Then classified **all 1,117 new blank full previews** with a restore test in the same headless path:
  - production render (`TwoSided=false, HonorDoubleSided=true`, current `NativeAlpha`),
  - production render with every part's `NativeAlpha` forced to 31,
  - legacy two-sided render (`TwoSided=true, HonorDoubleSided=false`, current `NativeAlpha`),
  - two-sided render with `NativeAlpha` forced to 31.
- Checked the three confirmations requested, the before/after totals, the per-group tables, the animation totals, and the list-vs-full matrix.

## Verified

### Full preview totals before and after (all 8,804 models)

Definitions (same in both audits): **clean** = loads and renders with at least 1 non-background pixel and no pink fallback pixel; **pink defect** = renders and shows at least 1 visible pink/untextured part (pixel `(230,65,175)`); **blank** = loads and renders 0 non-background pixels; **error** = load or render refused. A model with pink parts but 0 rendered pixels is counted blank, not pink (one case after: `idx 5054`).

| Full preview (256x192, rest pose) | Before (`c8c43fe` first audit) | After (`950b96a`, this run) | Change |
| --- | ---: | ---: | ---: |
| Clean | 7,859 (89.3%) | 7,396 (84.0%) | −463 |
| Pink defect | 646 (7.3%) | 116 (1.3%) | −530 |
| Blank (0 non-background pixels) | 39 (0.4%) | 1,117 (12.7%) | +1,078 |
| Error (load or render refused) | 260 (3.0%) | 175 (2.0%) | −85 |
| **Total** | **8,804** | **8,804** | 0 |

List thumbnail totals (44x44, rest pose):

| List thumbnail | Before | After | Change |
| --- | ---: | ---: | ---: |
| Clean | 7,831 | 7,417 | −414 |
| Pink defect | 646 | 116 | −530 |
| Blank | 149 | 1,096 | +947 |
| Error | 178 | 175 | −3 |
| **Total** | **8,804** | **8,804** | 0 |

**These full totals are not the same as the affected-set recheck.** The recheck covered the 976 contexts affected in the first audit. In this full run, those 976 contexts give: clean 555, pink 116, blank 130, error 175. The recheck reported clean 555, pink 117, blank 129, error 175; the one difference is `idx 5054` (it now renders blank, not pink; see Confirmation 1). The rest of the full-total difference comes from the 7,828 models that were clean in the first audit outside the affected set: **990 baseline-clean models became blank in the full preview** (987 of those 7,828 plus 3 of the 31 list-blank models); 6,841 stay clean. Those 990 regressions are the new defect in this report.

### Full preview: before → after transitions (8,804 models)

| Before | After clean | After pink | After blank | After error |
| --- | ---: | ---: | ---: | ---: |
| Clean (7,859) | 6,869 | 0 | **990** | 0 |
| Pink defect (646) | 523 | 116 | 7 | 0 |
| Blank (39) | 0 | 0 | 39 | 0 |
| Error (260) | 4 | 0 | 81 | 175 |
| **After total** | **7,396** | **116** | **1,117** | **175** |

List thumbnail before → after transitions: clean→clean 6,778; clean→blank 1,053; blank→clean 114; blank→blank 35; pink→clean 522; pink→blank 8; pink→pink 116; error→clean 3; error→error 175.

### List thumbnail (44x44) versus full preview (256x192), after

| List 44x44 \ Full 256x192 | Clean | Pink defect | Blank | Error | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| Clean (`ok`) | 7,330 | 0 | 87 | 0 | 7,417 |
| Pink defect | 0 | 116 | 0 | 0 | 116 |
| Blank (0 pixels) | 66 | 0 | 1,030 | 0 | 1,096 |
| Error | 0 | 0 | 0 | 175 | 175 |
| **Total** | **7,396** | **116** | **1,117** | **175** | **8,804** |

- All 116 remaining pink models are pink in both list and full preview.
- List-blank but full-clean: **66** models (Maps 27, Items & equipment 34, Effects 5). This is up from 31 because 64 models with a clean full preview lost their list thumbnail (34 Items & equipment, 25 Maps, 5 Effects) and 1 remains from the old 31 (`idx 3484`), plus 1 old pink model whose texture is now fixed but whose list thumbnail is blank.
- List-error but full-clean: 0.

### By catalog group (full preview, before → after)

| Group | Total | Clean | Pink defect | Blank | Error |
| --- | ---: | ---: | ---: | ---: | ---: |
| Maps / environments | 4,351 | 3,719 → 4,212 | 576 → 63 | 27 → 47 | 29 → 29 |
| Items & equipment | 1,397 | 1,397 → 1,397 | 0 → 0 | 0 → 0 | 0 → 0 |
| Effects | 1,425 | 1,255 → 309 | 15 → 0 | 8 → 1,052 | 147 → 64 |
| Characters | 949 | 851 → 850 | 54 → 53 | 1 → 5 | 43 → 41 |
| Monsters | 613 | 603 → 603 | 0 → 0 | 1 → 1 | 9 → 9 |
| Event | 55 | 22 → 13 | 1 → 0 | 0 → 10 | 32 → 32 |
| UI | 9 | 7 → 7 | 0 → 0 | 2 → 2 | 0 → 0 |
| Unclassified | 5 | 5 → 5 | 0 → 0 | 0 → 0 | 0 → 0 |
| **Total** | **8,804** | **7,859 → 7,396** | **646 → 116** | **39 → 1,117** | **260 → 175** |

### Confirmation 1: the remaining pink parts

- **After: 116 pink models, 182 pink parts, 312,106 pink pixels** (before: 646 models, 942 parts, 980,715 pink pixels).
- **All 116 visible pink models are the documented binding-rule cases (Group C); none are the atlas/UV-domain groups.**
  - Proved area chain does not carry the name: 114 parts in 56 models.
  - Other game-rule refusal with identical copies in no bank / more than one archive: 60 parts in 53 models.
  - Texture name is not printable ASCII: 7 parts in 6 models.
  - Native texture rotation is not enabled in the bounded SRT proof: 1 part in 1 model.
  - These four model counts sum to 116 (disjoint by primary reason).
- **Group A (native sampling atlas dimension limit) = 0 parts / 0 models** (was 716 parts in 517 models).
- **Group B (UV domain exceeds the bounded atlas) = 0 parts / 0 models** (was 43 parts in 34 models).
- **Missing texture files / texture errors: 0 models** in both full preview and list thumbnail. No texture file is missing or unreadable.
- Groups: Maps / environments 63, Characters 53 (source families `data/map` 63, `data/pack_lv5` 53). All 116 are inventory-only (admitted 0). 69 are all-pink, 47 have some pink parts. 0 carry animations.
- **One documented rule model is no longer visible pink:** `idx 5054 decoded.nsbmd` (map, `M12M0303.nsbmd`; bank carries no palette named `m01m01fir10_pl`). Its single untextured pink part has `NativeAlpha=31`, is single-sided and faces away from the canonical camera. New production culling removes it: production render 0 pixels, legacy two-sided render 4,395 pink pixels, production with `NativeAlpha=31` forced 0 pixels. So of the documented 183 parts in 117 models, 182 parts in 116 models are visible pink and 1 part in 1 model is now blank, not pink.
- The A/B fix works: of the 529 A/B-only pink models, 523 now render clean and 6 render blank because their remaining textured parts have `NativeAlpha=0` (`idx 1248`, `1580`, `1001`, `1171`, `1351`, `1353`). The 10 mixed A/B+C models remain pink on their C parts.

### Confirmation 2: the 85 single-frame (attach-mismatch) models

- **All 85 now load** in the full preview (`fullOk=1`, 0 refused; the baseline refused all 85 with `Unavailable: converter did not attach the staged same-container animations`).
- **4 of the 85 show pixels at rest in the full preview**:
  - `idx 81 s000.nsbmd`: 4,982 px (3 clips: sit 8 frames, stand 10, walk 9; all moved 465 vertices; mid pixels 4,212 / 4,867 / 5,153).
  - `idx 315 s129.nsbmd`: 2,113 px (1 clip: fall 25 frames, moved 48 vertices; mid pixels 0).
  - `idx 1859 z080120.nsbmd`: 3,911 px (0 clips loaded; 1 attached unavailable).
  - `idx 1863 z080230.nsbmd`: 3,911 px (0 clips loaded; 1 attached unavailable).
- **81 of the 85 load with 0 pixels at rest** in the full preview: 79 are not restored by any test render (effects that are empty/tiny at rest), and 2 are restored by forcing `NativeAlpha=31` (so they belong to the new NativeAlpha defect).
- **List thumbnails: 83 of the 85 show pixels**; 2 are blank (up from 6 non-blank at baseline).
- **Clips:** 4 clips loaded (s000 3, s129 1); all 4 pose OK and move vertices. 89 clips attached in total across the 85; **85 clips are unavailable** (one per model; `UnavailableAnimations=85`), with no guessed name, pose, or binding. 2 contexts have fewer loaded clips than attached (81: 3 of 4; 315: 1 of 2); 83 have 0 loaded clips.

### Confirmation 3: the 31 list-thumbnail blanks

- **Full run: 27 of the 31 now show pixels in the 44x44 list thumbnail.** **Cold single-model re-runs: 26 of the 31** (two fresh re-runs of `idx 4895` give 0 px; the full run gives 104 px; the earlier affected-set recheck also gave 0 px). The other 30 agree on zero versus non-zero, though small pixel counts differ for `idx 1336` (2 cold vs 4 in the full run) and `idx 6166` (3 cold vs 11 in the full run). So the "26" figure is confirmed for a cold cache; the warm full run measures 27. The cache-state difference is listed under Defects/limits.
- **4 list blanks remain:** `idx 1097 ev028200000.nsbmd`, `idx 1314 ev175000400.nsbmd`, `idx 1365 ev180003200.nsbmd`, `idx 3484 decoded.nsbmd` (map).
- In the full preview, 28 of the 31 still show pixels. Three of the four remaining list blanks (`idx 1097`, `1314`, `1365`) are now also blank in the full preview: all their parts have `NativeAlpha=0` (forcing 31 restores 4, 4, and 23 px). `idx 3484` still renders 17 px in the full preview; its list thumbnail remains blank.

### Animations before and after

| Animation measure | Before | After |
| --- | ---: | ---: |
| BCA contexts / members in index | 2,358 / 4,170 | 2,358 / 4,170 |
| BTA / BMA / BTP contexts | 702 / 1,315 / 45 | 702 / 1,315 / 45 |
| Loaded full previews with clips | 2,111 | **2,113** |
| Loaded clips | 3,906 | **3,910** |
| Clips posing OK / pose errors | 3,906 / 0 | 3,910 / 0 |
| Clips that move at least one vertex | 3,711 | 3,715 |
| Still clips (in contexts) | 195 (194) | 195 (194) |
| Clips non-blank at mid pose | 3,854 | 2,881 |
| Clips blank at mid pose (in contexts) | 52 (51) | **1,029 (1,026)** |
| Visible moving clips (moved and mid non-blank) | 3,660 | 2,807 |
| Loaded previews blank at rest | 11 | 985 |
| BCA contexts / members behind a refused full preview | 247 / 264 | **162 / 175** |
| Loaded previews with clips unavailable | 0 | 85 (85 clips) |
| Withheld BCA contexts / member refs | 1,121 / 30,169 | 1,121 / 30,169 |
| Material/pattern contexts | 1,319 | 1,321 |
| Material tracks (bound / unbound) | 17,867 (17,844 / 23) | 17,891 (17,868 / 23) |
| Pattern clips / keys resolved | 43 / 4,044 | 43 / 4,044 |
| Material animation hidden by refusal (contexts / members) | 16 / 35 | 14 / 31 |

- The 4 new clips come from `idx 81` (sit, stand, walk) and `idx 315` (fall); all pose OK and move vertices.
- Of the 1,029 mid-blank clips, 982 belong to models that are blank at rest (new) and 47 belong to models that are visible at rest (was 42 at baseline).
- 2,196 contexts with attached BCA loaded = 2,113 with clips + 83 with 0 clips loaded (converter emitted no clip; 1 unavailable clip each). 162 contexts / 175 BCA members remain behind refused full previews: empty geometry 150 / 151, concave quad 4 / 4, no converter output 4 / 16, invalid finite number 3 / 3, cache limit 1 / 1.
- Withheld animations are unchanged: `chara_pd.gp2` 1,117 contexts, `s205.chr` 2, `enemy.gp2` 2; 30,169 BCA refs plus 2 BMA refs. 1,508 pure clip libraries (6,116 BCA members) remain cross-container opt-in only.
- Material/pattern: 9 contexts still have 23 unbound tracks; 4 contexts still have attached material animations but no tracks on the loaded mesh; `ApplyMaterialAnimation` succeeded for all 1,321 contexts. 2 more contexts now have material tracks because 2 attach-mismatch models load.
- 3 clips still have 1 frame and rate 0 (`idx 156` stand; `idx 318` close and `op_lp`). The new commit says Play holds single-frame or still clips at frame 0; the Play button/UI was not run in this audit.

### Checks that stayed clean

- 8,804 rows, 0 missing, 8,804 unique contexts; 2 worker model TSVs = header + 4,402 rows each; 3,910 clip rows (1,978 + 1,932).
- 0 unclassified load exceptions and 0 render exceptions. All 175 refusals are the five known groups below.
- 0 missing/unresolved texture files and 0 texture errors in both full preview and list thumbnail (`fullTextureErrors=0`, `thumbTextureErrors=0` for all loaded models).
- 0 pose errors, 0 unsupported skeletons, max bind residual 0 for all 3,910 clips.
- No new binding guessed; the documented binding-rule refusal stays intact. Group A/B pink is gone; 183-rule parts are 182 visible + 1 culled.

## Remaining

- **Refusals: 175 models** (same as baseline except the 85 E2 models now load):
  - E1 Empty geometry (converter exported no mesh): 155.
  - E4 Self-intersecting concave quad: 12.
  - E3 Converter produced no output directory (opcode 0x48): 4.
  - E5 Invalid finite COLLADA number: 3.
  - E6 Derived cache file/byte limit: 1.
- **Blank full previews: 1,117 models**, split by origin and cause:

  | Cause (restore test) | Baseline clean (regression) | Baseline pink | Baseline attach-85 | Baseline blank | Total |
  | --- | ---: | ---: | ---: | ---: | ---: |
  | NativeAlpha 0 parts (forcing 31 restores pixels) | 962 | 6 | 2 | 0 | **970** |
  | Single-sided parts culled (legacy two-sided restores; forced 31 does not) | 27 | 1 | 0 | 0 | **28** |
  | Both (needs two-sided and `NativeAlpha=31`) | 1 | 0 | 0 | 0 | **1** |
  | Neither (pre-existing blank / loadable but empty at rest) | 0 | 0 | 79 | 39 | **118** |
  | **Total** | **990** | **7** | **81** | **39** | **1,117** |

  - The 118 "neither" models are the 39 first-audit blanks (B1 tiny extent 7, B2 alpha-0/sub-pixel 31, B3 `z017b` 1) plus 79 attach-85 effects that now load but show no pixels at rest.
  - Of the 990 regressions, 963 have at least one `NativeAlpha=0` part and 943 have every part `NativeAlpha=0`.
- **Remaining pink: 116 models / 182 parts**, all documented binding-rule cases (Group C). No safe fix by design without new proved evidence.
- **List thumbnail blanks: 1,096 models** = 1,030 with a blank full preview + 66 with a clean full preview (27 Maps, 34 Items & equipment, 5 Effects). Baseline list-clean models that are now blank: 1,053 (989 now full blank + 64 still full clean: 34 Items & equipment, 25 Maps, 5 Effects).
- **Animation gaps that remain:**
  - 1,121 models / 30,169 BCA refs withheld by the multi-model container rule.
  - 195 still clips in 194 contexts (180 contexts have no moving clip).
  - 1,029 clips blank at mid pose in 1,026 contexts (982 on blank-at-rest models; 47 on rest-visible models).
  - 3 one-frame rate-0 clips (`idx 156`, `idx 318` two clips); the new commit states Play holds them at frame 0, not GUI-verified here.
  - 23 unbound material tracks in 9 contexts; 4 contexts with attached material animations but no tracks on the loaded mesh.
  - 1,508 pure clip libraries (6,116 BCA members) available only through the cross-container opt-in.
- **What could not be measured:**
  - No GUI window was opened. Button state, the actual Play button, clip selector, material animation checkbox, and tile paint of the grid were not exercised. The list result is the production 44x44 thumbnail recipe, not a screenshot.
  - All full-run timings are under load (a full gate ran on the same machine during the run); they are not idle-machine figures.
  - Blank causes come from the restore test (helper-level raster options and `NativeAlpha` forcing) on the audit build, not from the GUI.
  - List-thumbnail pixel counts for 3 of the 31 list-blank models differ between the warm full run and cold single-model re-runs (`idx 4895`: 104 vs 0, `idx 1336`: 4 vs 2, `idx 6166`: 11 vs 3). Only `idx 4895` changes the 26/27 count.
  - Still clips and mid-blank clips are measured, not diagnosed for animation intent.
  - The 64 list-only-blank models with a clean full preview were not probed individually; they share the new thumbnail recipe (culling/framing) and are listed follow-up, not a diagnosed cause.

## Measurements

- Run: start `2026-12-22T11:15:19Z`, `ALLDONE 2026-12-22T12:22:35Z`; wall time **67 min 16 s under load**. 2 workers: each processed 4,402 contexts, skipped 0; worker 0 elapsed 3,998,335 ms, worker 1 elapsed 3,995,233 ms. Startup index: 8,804 contexts from cache (`fromCache=True`), 0 errors; worker startup 1.2–1.4 s from the warm startup cache.
- Outputs: `J:\q1b-model-audit\results\models-q1bfull-w0.tsv` and `-w1.tsv` (8,804 rows), `clips-q1bfull-w0.tsv` and `-w1.tsv` (3,910 rows), `summary-q1b.json`, `full-list-q1b.md`; blank classification `classify-blanks-w0.tsv` + `-w1.tsv` (1,117 rows, 559 + 558, elapsed 548,332 ms and 570,475 ms, 0 load errors); pink reason pull `pink-reasons-w0.tsv` + `-w1.tsv` (116 models, 957 part rows, 182 pink parts).
- Comparison outputs: `J:\q1b-model-audit\compare.json`, `J:\q1b-model-audit\logs\compare.log`, `logs\analyze-classify.log`, `logs\queries-q1b.log`, `logs\probe-isolation-q1b.log`; earlier probes in `J:\q4b-model-audit\logs\probe-isolation.log`. All raw outputs are outside the repository.
- Blank restore-test examples (pixels: production → forced `NativeAlpha=31` → legacy two-sided → legacy+forced 31):
  - `idx 0 eb0000.nsbmd` (Event, 3/3 parts `NativeAlpha=0`): 0 → 361 → 0 → 361 (baseline 361).
  - `idx 2 eb0280.nsbmd` (Event, 6/6 `NativeAlpha=0`): 0 → 6,501 → 0 → 6,501 (baseline 6,501).
  - `idx 78 ev031600300.nsbmd` (Character, 14/14 `NativeAlpha=0`): 0 → 4,555 → 0 → 4,727 (baseline 4,727).
  - `idx 474 b004120.nsbmd` (Effect, 5/5 `NativeAlpha=0`): 0 → 8,622 → 0 → 8,622 (baseline 8,622).
  - `idx 468 b003010.nsbmd` (Effect, 34/34 `NativeAlpha=0`): 0 → 1,101 → 0 → 1,101 (baseline 1,113).
  - `idx 2270 decoded.nsbmd` (Map, 9/9 `NativeAlpha=0`): 0 → 1,527 → 0 → 1,527 (baseline 3,450).
  - `idx 1001 et2550.nsbmd` (Effect, baseline pink B, 14/14 `NativeAlpha=0`): 0 → 7,491 → 0 → 7,491 (baseline 7,642 pink pixels).
  - `idx 5054 decoded.nsbmd` (Map, C rule, `NativeAlpha=31`, single-sided): 0 → 0 → 4,395 → 4,395 (baseline 4,395 pink pixels).
  - `idx 6608 p_h200e.nsbmd` (Character, single-sided): 0 → 0 → 1,350 → 1,350 (baseline 1,350).
  - `idx 4628 decoded.nsbmd` (Map, single-sided): 0 → 0 → 5,060 → 5,060 (baseline 5,060).
  - `idx 1333 ev180000610.nsbmd` (Effect, both): 0 → 0 → 0 → 1,697 (baseline 1,697).
- Regression causes by group (990 baseline-clean models that became blank): Event 10 NativeAlpha; Characters 2 NativeAlpha + 2 culling; Effects 948 NativeAlpha + 8 culling + 1 both; Maps 2 NativeAlpha + 17 culling. Total 962 NativeAlpha + 27 culling + 1 both.
- Pink after: 182 parts / 116 models / 312,106 px. Category parts: chain lacks name 114 (56 models), other game-rule identical-copies refusal 60 (53 models), non-printable name 7 (6 models), rotation 1 (1 model).
- Top-level counts: full clean 7,396 / pink 116 / blank 1,117 / error 175; list clean 7,417 / pink 116 / blank 1,096 / error 175; 66 list-blank full-clean; 0 list-error full-clean; 0 texture errors; 0 pose errors.
- Animations: 2,113 loaded clip contexts / 3,910 clips; 3,715 moved; 195 still; 2,881 non-blank mid; 1,029 mid-blank (982 rest-blank + 47 rest-visible); 2,807 visible moving; 985 clip contexts blank at rest; 162 BCA contexts / 175 members refused; 85 unavailable clips in 85 contexts; 1,121 withheld contexts / 30,169 refs; 1,321 material contexts; 17,891 tracks; 23 unbound in 9 contexts; 43 pattern clips / 4,044 keys; 14 contexts / 31 members hidden by refusal.

## Defects

1. **NEW — `NativeAlpha=0` preview opacity hides 970 models (962 of them were clean at baseline).**
   - At `950b96a`, `DqixModelRaster.NativeOpacityEvidence` treats `NativeAlpha` values 0..30 as opacity evidence; `a * NativeAlpha / 31` with `NativeAlpha=0` makes every pixel of every textured or flat-color part fully transparent. The part draws in the alpha pass and writes nothing. If all visible parts have `NativeAlpha=0`, the full preview and list thumbnail are blank.
   - Measured: 970 of the 1,117 new blanks are restored by forcing `NativeAlpha=31` (962 baseline-clean + 6 baseline A/B pink whose texture fix now works + 2 attach-85 effects). 963 of the 990 clean regressions have at least one `NativeAlpha=0` part; 943 have every part `NativeAlpha=0`.
   - Examples: `idx 0` (3/3 parts, 361 px → 0; forced 31 → 361), `idx 2` (6/6 parts, 6,501 → 0; forced → 6,501), `idx 3` (1/1, 847 → 0), `idx 400 get.nsbmd` (2 parts, 4,757 → 0), `idx 474` (5/5, 8,622 → 0), `idx 468` (34/34, 1,113 → 0), `idx 78` (14/14, 4,727 → 0), `idx 2270` (9/9, 3,450 → 0). Regression groups: Effects 948, Maps 2, Event 10, Characters 2.
   - Probable fix (not done; read-only audit): in `DqixModelRaster.NativeOpacityEvidence`, treat `NativeAlpha=0` as "no opacity evidence" (keep the part opaque, as before) or restrict the opacity rule to values 1..30; product owner should decide whether 0 is a real fully transparent material or a missing/unknown attribute. Re-run the 990 regression contexts and the 6 formerly pink models after a fix.
2. **NEW — single-sided face culling hides 28 models (+1 that needs both rules).**
   - `aac2374` changed the main preview and list thumbnail from `TwoSided=true` to `TwoSided=false, HonorDoubleSided=true`. Single-sided parts whose visible side faces away from the canonical camera at rest now draw 0 pixels. A legacy two-sided render restores them without changing `NativeAlpha`.
   - Measured: 27 baseline-clean regressions (`idx 1074`, `1118`, `1120`, `1214`, `1402`, `1430`, `4628`, `6608`, `6553`, and others; Effects 8, Maps 17, Characters 2), plus the documented C rule model `idx 5054` (4,395 pink px → 0). One more regression, `idx 1333`, needs both two-sided rendering and `NativeAlpha=31` (1,697 px). Total 28 culling-only + 1 both = 29 models hidden by the culling rule (28 of them baseline clean).
   - Probable fix (not done): decide whether single-sided parts should fall back to two-sided when no front face is visible at the canonical rest view, or keep culling and accept the loss. Recovering culling would also return `idx 5054` to pink and may recover many of the 64 list-only-blank clean-full models (34 Items & equipment, 25 Maps, 5 Effects).
3. **NEW — animation visibility regression caused by defects 1 and 2.** Loaded previews blank at rest rose from 11 to 985; mid-blank clips rose from 52 to 1,029 in 1,026 contexts; visible moving clips fell from 3,660 to 2,807. This follows the same 990+ blank regressions, not a separate animation code fault.
4. **Thumbnail measurements vary with cache state for a few models.** `idx 4895` measured 104 px in the warm full run and 0 px in two cold single-model re-runs; `idx 1336` 4 vs 2; `idx 6166` 11 vs 3. Not diagnosed; it changes the 31-list-blank result from 27 (warm) to 26 (cold). Treat the 26 figure as the cold-cache result.
5. **Pre-existing defects still open (not changed by this task):** E1 155 meshless models; E4 12 concave quads; E3 4 opcode-0x48 refusals; E5 3 invalid-number refusals; E6 1 cache-limit model; 39 old blanks (B1/B2/B3); 116 C-rule pink models / 182 parts; 79 attach-85 effects that load but are empty at rest; 195 still clips; 1,121 withheld contexts / 30,169 BCA refs; 23 unbound material tracks in 9 contexts; 4 contexts with material animations but no tracks; 66 list-only-blank models (64 new at 950b96a, 1 old, 1 from a fixed pink model); 1,508 pure clip libraries opt-in only.

## Integration

- Audited commit: `950b96af08fa6831a1177cce9ae6c347a2e7e74f` (branch `work/q1b-model-viewer-2`; merged to `release/v1.0-integration` as `e075a87`; this audit did not merge or change it).
- Audit branch `work/q4b-model-audit` is now one docs-only commit on top of `fbf15db`. This commit adds:
  - `docs/workbench/models-tab-render-audit-2026-12-22-q1b.md` (this report)
  - `docs/workbench/models-tab-render-audit-2026-12-22-q1b-list.md` (all 8,804 rows, updated columns and notes)
- No product source code changed, no build, no GUI window opened, no force-push, no merge of `release/v1.0-integration`. Both new files are pushed to `origin` and `gitlab-dqix` on `work/q4b-model-audit`; the first audit commit `fbf15db` and its files are unchanged.

## Next action

1. **Fix the two new regressions before treating `950b96a` as final for the Models tab**, in this order:
   - `NativeAlpha=0` handling in `DqixModelRaster.NativeOpacityEvidence` (970 models, 962 previously clean). Small code change; re-run the 990 regression contexts first.
   - Single-sided culling fallback for the canonical rest view (27 clean models + 1 C model; possibly the 64 list-only clean models). Decide the rule, then re-measure.
2. Re-run at least the 1,117 blank models plus the 976 affected contexts after the fixes, then a full 8,804-model run to publish final totals. The expected clean total if both fixes restore their models is at least 8,383 (the recheck's affected-set clean 555 + the 7,828 baseline-clean models); the pink total should return to 117 models / 183 parts once `idx 5054` is visible again.
3. Keep the C binding-rule pink exception (116 visible now, 117 when `idx 5054` returns); no new binding should be guessed.
4. Review the 66 list-only-blank clean-full models after the culling fix; if some remain, probe the 34 Items & equipment thumbnails separately.
5. Optionally add a tiny regression test for `NativeAlpha=0` and single-sided back-facing single-part models, so the next preview change cannot silently blank 990 models.

## Blockers

- None for this read-only audit; it is complete.
- Product decisions are needed before the new regressions can be fixed: (a) the meaning of `NativeAlpha=0` (fully transparent or missing attribute/opaque); (b) whether single-sided parts with no visible front face should fall back to two-sided in the preview.
- Accuracy rules block the 1,121 withheld-animation models and the C-rule pink models until new proved evidence exists.
- GUI verification was not done (no window opened); the Play button, tile paint, and control state still need a GUI check after any fix.
