# Models tab render audit on the release head `5cd920e8` (2026-12-22)

Read-only re-check of the thumbnail framing fix on top of the previous audited head `6ef64e2`: [`docs/workbench/models-tab-render-audit-2026-12-22-6ef64e2.md`](models-tab-render-audit-2026-12-22-6ef64e2.md).

- Audited commit: `5cd920e8` = `6ef64e2` + Agent 1 commit `117879d`. The code diff `6ef64e2..5cd920e8` is `DqixModelRaster.cs` (`DqixModelThumbnailFraming.Frame`: no clamp back to `minDistance`, keep the best distance, bounds-fit fallback when the fit loop does not converge) plus `Test-DqixModelThumbnails.ps1` (32 test lines). No other product change.
- Audit branch: `work/q4b-model-audit`. This commit adds this document only, on top of merge `092dfcc` (`5cd920e8` + 5 earlier docs). The audited worktree tree is `5cd920e8` plus docs only.
- Scope: documents and report files only. No product source code changed, no exe built, no GUI window opened, no merge of `release/v1.0-integration`, no force-push.
- Workspace: read-only copy of the accepted workspace at `J:\q4-coverage\ws-copy\b-0cf8eb52468f`.
- Raw results and tables: `J:\q1b-model-audit\5cd920e8\` (`results\`, `tables\`, `logs\`, `scripts\`, `tables-5cd.md`, `compare-5cd.json`). Earlier result folders were not changed.

## Completed

- Merged `release/v1.0-integration` (`5cd920e8`) into `work/q4b-model-audit` as merge commit `092dfcc`.
- Used the same audit helper and recipes as the `6ef64e2` audit (helper source unchanged; only paths and tags changed). The helper calls the production `DqixModelThumbnailFraming.Frame` for the 44x44 list thumbnail, so it automatically uses the new framing code. Full rest view and clips use the same `DqixModelCameraBounds.Fit` recipe as before.
- Ran the full audit on the merged worktree with 2 workers: all 8,804 model contexts and 3,910 clips, full 256x192 rest view (with the production retries), every clip posed at frame 0 and mid duration and rendered at mid pose, and 44x44 list thumbnails. 0 rows missing, 0 skipped.
- Compared every `6ef64e2` row with the `5cd920e8` row: full state, list state, pixel counts, named models, the 95 list-only blanks, `idx 765`, the six clean-to-blank moves `2835, 3013, 3381, 3449, 5344, 5385`, pink, errors and animations.

## Verified

### Answer: the framing fix changed only thumbnails

- **Full rest view: no change at all.** 0 of 8,804 models changed full state. The full pixel count is identical for every model (sum of non-background pixels 30,290,268 at both heads; 0 models differ). Pink stays 117 models / 183 parts / 316,518 px; full blanks stay 31; errors stay 175. Clips are identical: 3,910 clip rows, 0 added, 0 lost, 0 changed (pose, moved vertices, mid pixels).
- **List thumbnail: state changed for 68 models, all `blank` -> `clean`.** No other state move (no clean->blank, clean->pink, clean->error, pink->blank or blank->error).
- **292 other models kept the same list state (`clean`) but their thumbnail pixel count changed** (167 smaller, 125 larger; sum -29,262 px; largest `idx 1854` 975 -> 231 px). All stay clean and visible. Cause: the converged fit now uses the distance with the lowest error instead of the last iteration distance. No thumbnail went blank from this.
- The `5cd920e8` source differs from `6ef64e2` only in `DqixModelThumbnailFraming.Frame` (plus a test script). The full view does not call this function. The measured result matches the code change.

### Overall counts

Full rest preview (256x192):

| State | `950b96a` | `6ef64e2` | New `5cd920e8` | Change vs `6ef64e2` |
| --- | ---: | ---: | ---: | ---: |
| Clean | 7,396 | 8,481 | **8,481 (96.3%)** | 0 |
| Pink defect | 116 | 117 | **117 (1.3%)** | 0 |
| Blank (0 px) | 1,117 | 31 | **31 (0.4%)** | 0 |
| Error (refused) | 175 | 175 | **175 (2.0%)** | 0 |
| **Total** | **8,804** | **8,804** | **8,804** | 0 |

List thumbnail (44x44):

| State | `950b96a` | `6ef64e2` | New `5cd920e8` | Change vs `6ef64e2` |
| --- | ---: | ---: | ---: | ---: |
| Clean | 7,417 | 8,388 | **8,456** | +68 |
| Pink defect | 116 | 116 | **116** | 0 |
| Blank | 1,096 | 125 | **57** | -68 |
| Error | 175 | 175 | **175** | 0 |
| **Total** | **8,804** | **8,804** | **8,804** | 0 |

Transitions `6ef64e2` -> `5cd920e8`: full clean->clean 8,481, pink->pink 117, blank->blank 31, error->error 175. List clean->clean 8,388, pink->pink 116, error->error 175, blank->blank 57, **blank->clean 68**.

### Every model that changed state `6ef64e2` -> `5cd920e8`

- **68 models, all list thumbnail `blank` -> `clean`; 0 models changed in the full view.** Full list with pixel counts: `J:\q1b-model-audit\5cd920e8\tables\changed-models-5cd.tsv` and `tables-5cd.md`.
  - 33 Maps / environments: `2231, 2233, 2236, 2571, 2835, 2836, 2837, 3013, 3023, 3087, 3132, 3134, 3381, 3449, 3484, 3966, 4441, 4447, 4448, 4449, 4478, 4578, 4680, 4681, 4728, 4748, 4758, 5055, 5057, 5344, 5385, 5390, 5763`
  - 1 Effects: `idx 765` (`eb1500`)
  - 34 Items & equipment: `7003, 7004, 7005, 7006, 7007, 7008, 7009, 7010, 7011, 7012, 7013, 7014, 7015, 7016, 7017, 7018, 7019, 7021, 7022, 7023, 7024, 7025, 7026, 7027, 7028, 7029, 7031, 7032, 7033, 7038, 7041, 8164, 8165, 8167`
  - Thumbnail pixels after the fix: 1 to 75 px (sum 2,209 px). Every one of the 68 is full-view clean at both heads.
  - These 68 are exactly the 68 "thumbnail framing" list-only blanks from the `6ef64e2` audit: 60 already blank in the list at `950b96a` (26 Maps, 34 Items & equipment), plus `idx 765`, `idx 2837`, and the six `950b96a` clean->blank moves.
- **The six clean-to-blank moves are fixed**: `idx 2835` thumb 0 -> 73 px, `3013` 0 -> 47, `3381` 0 -> 10, `3449` 0 -> 31, `5344` 0 -> 40, `5385` 0 -> 40. All clean again in the list, same as at `950b96a`. Full views unchanged.
- **`idx 765` (`eb1500`) thumbnail is fixed**: full clean 460 px; list thumbnail was blank 0 px at `950b96a` and `6ef64e2`, now clean 40 px.
- **`idx 5054` unchanged**: full pink 4,395 px, list thumbnail still blank 0 px (expected).
- **`idx 1333` unchanged**: full clean 1,697 px, list thumbnail still blank (single-sided culling, expected).

### List-thumbnail blanks before and after

| List thumbnail | `6ef64e2` | `5cd920e8` |
| --- | ---: | ---: |
| All list blanks | 125 | **57** |
| - list-only (full clean) | 95 | **27** |
| - single-sided culling (expected, by Jay's decision) | 27 | 27 |
| - thumbnail framing (fixed) | 68 | 0 |
| - over full-view blank (sky 31) | 29 | 29 |
| - over full-view pink (`idx 5054`) | 1 | 1 |

The 27 that stay list-only blank are the same single-sided culling models at both heads (`1074, 1118, 1119, 1120, 1214, 1219, 1333, 1402, 1430, 2511, 4491, 4628, 4647, 5223, 5253, 5268, 5308, 5350, 5541, 5542, 5556, 5645, 5834, 5951, 6011, 6553, 6608`); they also had a blank thumbnail at `950b96a`. This is expected, not a defect.

### New blank, error or pink models

- **New full-view blank: 0.** All 31 full blanks at `5cd920e8` are the same 31 alpha-0/sky models as at `6ef64e2`, in the same list: Effects `1237, 1284, 1317, 1702`; Maps `3568, 3569, 3598, 4406, 4500, 4501, 4504, 4505, 4790, 5413, 5626, 5627, 5658, 5659, 5660, 5796, 5797, 5798, 5869, 5870, 5872, 6067, 6068, 6069, 6188, 6227, 6246`. Known and expected.
- **New list-thumbnail blank: 0.** No thumbnail went from non-blank to blank.
- **New error: 0, new pink: 0, new texture error: 0.** Errors stay 175 with the same causes: E1 empty geometry 155, E4 self-intersecting concave quad 12, E3 converter produced no output 4, E5 invalid finite number 3, E6 cache limit 1. Pink stays 117 models / 183 parts / 316,518 px, all documented C-rule binding refusals.

### Animations (unchanged)

- 2,113 loaded clip contexts / 3,910 clips; 3,910 pose OK, 0 pose errors, 0 render exceptions; 3,715 clips moved / 195 still.
- Mid pose: 3,906 non-blank, **4 blank**. Three are sky models blank at rest too (`1284`, `1317`, `1702`); one is the known `idx 508 b010011` (rest 1,914 px, mid 0 px). Expected.
- Visible moving clips 3,712. Loaded previews blank at rest 31. BCA behind refused preview 162 contexts / 175 members. Unavailable clips 85 in 85 contexts. Withheld BCA 1,121 contexts / 30,169 refs. All equal to `6ef64e2`.

## Remaining

- **Full rest blanks: 31**, all the known alpha-0/sky sub-pixel group. Expected.
- **List thumbnail blanks: 57** = 27 single-sided culling (expected) + 29 sky full-blank thumbnails + 1 full-pink (`idx 5054`).
- **Known open items:** `idx 765` is no longer an open thumbnail item (now clean 40 px). `idx 508` mid-pose clip is still blank at mid pose (unchanged, expected). `idx 5054` list thumbnail stays blank (expected).
- **Not measured:** no GUI window was opened (Play button, clip selector, tile paint and material checkbox not exercised); the list result is the production 44x44 recipe, not a screenshot. `idx 1854` and the other 291 thumbnail pixel-size changes were not checked by eye.

## Measurements

- Run: start `2026-12-22T15:40:12Z`, `ALLDONE 2026-12-22T16:48:58Z`; wall **68 min 46 s**. 2 workers, 4,402 contexts each, skipped 0; worker elapsed 4,067,774 ms (w0) and 4,093,475 ms (w1). Index 8,804 contexts from cache, 0 errors.
- Outputs: `J:\q1b-model-audit\5cd920e8\results\models-q1dfull-w0.tsv`, `-w1.tsv` (8,804 rows), `clips-q1dfull-w0.tsv`, `-w1.tsv` (3,910 rows); `compare-5cd.json`, `tables-5cd.md`; tables `changed-models-5cd.tsv`, `still-blank-5cd.tsv`, `list-only-blank-5cd.tsv`, `list-recovered-5cd.tsv`, `named-5cd.tsv`; logs in `J:\q1b-model-audit\5cd920e8\logs\`.
- Full pixel totals: non-background sum 30,290,268 at both `6ef64e2` and `5cd920e8`; 0 models differ. List pixel sum 3,561,959 at `5cd920e8` (292 models differ in pixel count, 68 of them state changes).
- Worker 0/1 result rows: 4,402 + 4,402 = 8,804 unique idx 0..8,803.

## Defects

1. **Thumbnail framing fit loop (defect 4 of the `6ef64e2` audit) — FIXED at `5cd920e8`.** All 68 framing-caused list-only blanks now render (1-75 px); list-only blanks fell 95 -> 27; the six `950b96a` clean->blank moves are clean again; `idx 765` thumbnail is clean.
2. **Side effect of the fix: 292 clean thumbnails changed pixel count but not state** (167 smaller, 125 larger, sum -29,262 px). All stay clean. Expected from using the best-error distance.
3. **Still expected at `5cd920e8`:** 31 alpha-0/sky full blanks; 27 culling-only blank thumbnails; 117 C-rule pink models; 175 refusals; 1,121 withheld animation contexts; `idx 5054` blank thumb; `idx 508` mid-pose blank clip.
4. **No new blank, error or pink model at `5cd920e8`.**

## Integration

- Audited commit: `5cd920e8` (release head). Audit branch `work/q4b-model-audit` is at merge `092dfcc` plus this docs-only commit. The audited worktree tree equals `5cd920e8` plus docs.
- No product source code changed, no exe built, no GUI window opened, no merge of `release/v1.0-integration`, no force-push. The branch is pushed to `origin` and `gitlab-dqix`; heads are verified in the final message.

## Next action

1. Accept the thumbnail framing fix: no change in the full view, 68 thumbnails recovered, 0 new defects.
2. Optional: re-check `idx 1854` and a few of the 292 pixel-size changes by eye in the GUI, and check a few recovered 1-10 px thumbnails (`2837` 1 px, `2571` 4 px, `2835` 10 px after) to confirm they read as meshes, not dots.
3. `idx 508` mid-pose clip remains a separate open item; not changed by this fix.
4. Optional GUI check of the Models tab (tile paint, Play button, thumbnails); not done in this audit.

## Blockers

- None for this read-only audit; it is complete.
- Accuracy rules still block the 1,121 withheld-animation contexts and the C-rule pink models until new proved evidence exists.
