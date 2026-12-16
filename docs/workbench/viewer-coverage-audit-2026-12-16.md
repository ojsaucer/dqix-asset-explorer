# Viewer coverage audit, 2026-12-16

Branch `v1/08-viewer-coverage-audit` at canonical `300922a` (release work paused per Jay).
Machine-readable matrix: `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`.
Inventory: `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
(SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 rows, same population as All Files).

## Top line: two accounting levels, both total 104,031 rows

The same 104,031 inventory rows are counted two ways. Do not add one level to the other.

| Accounting level | Proven | Partial | No-viewer | Total |
| --- | ---: | ---: | ---: | ---: |
| Family-level (one status per family) | 2 families / 1,763 rows | 15 families / 92,560 rows | 10 families / 9,708 rows | 27 families / 104,031 rows |
| Row-level (sum of CSV `rows` by `status`) | 1,763 rows | 91,940 rows | 10,328 rows | 53 category-format rows / 104,031 rows |

- **Family-level counts** give each of the 27 families one status. Proven preview on real data: **2 families / 1,763 rows (1.69% of all rows; 1.83% of 96,568 non-gap rows)** — `texture` (1,495 BTX0) and `minimap` (268 OBG). Partial: **15 families / 92,560 rows (88.97% all; 95.85% non-gap)**. No viewer: **10 families / 9,708 rows (9.33% all; 2.32% non-gap excluding gaps)**. Non-gap denominator: 104,031 - 7,463 = 96,568 rows.
- **Row-level counts** sum the 53 category-format CSV rows directly: proven 1,763, partial 91,940, no-viewer 10,328. The 620-row difference from family-level is **13 `script`/DAT refused rows** and **607 unresolved `unknown` rows**: those families are `partial` at family level, but those rows carry `no-viewer` in the CSV. Check: 92,560 - 13 - 607 = 91,940; 9,708 + 13 + 607 = 10,328.
- **Inventory reconciliation (2026-12-16 QA):** all 53 CSV family-format rows match the real inventory `universal-inventory.json` category-format counts exactly; all 27 family totals match the inventory. CSV total = 104,031 rows.
- **Pending battle-action viewer branch (not merged into this base):** `v1/15-battle-action-viewer` moves `battle-action` 1,011 rows from no-viewer to partial. On that branch the same two levels reconcile as: family-level partial 93,571 / no-viewer 8,697 / proven 1,763; row-level partial 92,951 / no-viewer 9,317 / proven 1,763. The row-level difference remains the same 620 rows; all totals equal 104,031.

Update on branch `v1/14-script-viewer` (2026-12-16): the `script` family moved from no-viewer to
partial (1,055 of 1,068 rows parsed and 1,055 table bitmaps rendered; 13 `p_50x.dat` rows refused),
and the 504 `unknown` `.bats` rows moved to partial (504/504 parsed and rendered as tagged tables
after LZ10 wrapper decode). Both use the new headless-proved `DqixScriptPreviewPanel`; main-window
routing is still a v1/06 handoff, so no GUI view was made.

Status rule: `proven` only when a real-data run covers the family and the viewer host exists; a partial run
is `partial`; no reader/viewer is `no-viewer`. Synthetic suites are not evidence for coverage.

## Family matrix

| Family | Rows | Status | Viewer host | Real-data evidence | Gap |
| --- | ---: | --- | --- | --- | --- |
| texture | 1,495 | proven | Textures tab | 2,226/2,226 `.nsbtx` read/exported, 46,146 PNG, 0 refused (2026-12-11); SelfCheck Textures PASS | inventory 1,495 vs 2,226 catalog basis needs per-row join |
| minimap | 268 | proven | Maps tab | fresh probe: 268/268 `obg-sources.csv` OBG read and `RenderMap`, 0 failed, 261 distinct PNG SHA-256; SelfCheck Maps PASS | no All Files route |
| model | 8,822 | partial | Models tab | 13,108/13,114 exported, 6 named refused | first-frame viewer preview not measured |
| text | 49,041 | partial | Text tab + Gameplay typed rows | 23,214 decoded of 24,009, 795 refused; GameplayProbe: 6,451 rows, 0 refused | no family preview run; package members absent from Gameplay grid |
| animation | 15,065 | partial | Animations tab / Models pose | 14,349 decoded + 1,724 wrapper-only, 478 refused | AnimationsPage has no frame preview |
| package | 8,193 | partial | Packages tab / All Files nested | 8,522 decoded of 8,994, 472/351 refused; 3 real probe packages | no all-package preview proof |
| texture-member | 5,609 | partial | Textures tab | reader exists, 1,665 image members inside `.pac` | no preview run recorded |
| sprite | 1,526 | partial | Sprites tab | 2026-12-11: 1,526/1,526, 4,592 PNG; 2026-12-14: 1,441 previewed, 37 wide-v4 refused | 37 refused; no current all-row preview run |
| collision | 1,178 | partial | Maps 3D area collision layer | fresh Test-DqixCollision PASS 48: 1,178/1,178 validated, 109,122 triangles, 158,412 cells; PNG 12,838 B + hover 13,103 B | no direct per-file route; layer only inside 3D area view |
| map | 667 | partial | Maps 3D area view / geometry export | 3 real maps exported (B01M05/06/07); catalog 3 of 664 | Maps tab shows OBG (minimap), not BMBL |
| data-table | 303 | no-viewer | All Files raw/hex only | no single layout; no reader | no reader/viewer |
| cell | 138 | partial | Texture panel cell view | 138/138 decoded; fresh probe: 3 banks proved, 18 frame PNGs SHA-256, 1 refused (0 NANR) | only 3 banks frame-proven |
| cell-animation | 108 | partial | Texture panel cell view | 108/108 decoded; fresh probe 3 banks x 6 frames PNG hashes | only 3 banks frame-proven |
| unknown | 1,111 | partial | DqixScriptPreviewPanel (added; v1/06 routing pending) | 504/504 `.bats` parsed after LZ10 wrapper decode and rendered (6,400 instructions, 0 refused); 259 `.svn-base` are version-control metadata; 342 `.bin` + 6 ROM loose unclassified | panel not routed; 348 unclassified/non-game rows have no reader |
| script | 1,068 | partial | DqixScriptPreviewPanel (added; v1/06 routing pending) | real probe: 1,055 parsed (755 BMDJ, 283 BMMP, 12 BMED, 5 BPOS), 13 DAT refused, 18,395 instructions, 1,055 table bitmaps rendered, 0 render failures | panel not routed in main window; 13 `p_50x.dat` not a tagged table; no GUI view checked |
| battle-action | 1,011 | no-viewer | All Files raw/hex only | no reader class; record layer not decoded | no reader/viewer |
| event-script | 736 | no-viewer | All Files raw/hex only | SB2 header known; block layout fails offset test | no reader/viewer |
| effect-table | 107 | no-viewer | All Files raw/hex only | no reader class | no reader/viewer |
| code | 42 | no-viewer | All Files raw/hex only | ROM platform data (overlays, images, tables) | not a previewable game asset; no viewer |
| screen-layer | 38 | no-viewer | All Files raw/hex only | LI5 header known; body not decoded | no reader/viewer |
| font | 25 | partial | Fonts tab / Game fonts | 3 previews recorded of 25 | 3/25; `.mes` misroutes to Text from All Files |
| movie | 6 | partial | Movies tab | 6/6 decode frame counts (7,996 frames); MP4 export recorded | meaningful in-app playback not tested on all 6 |
| sound-defines | 4 | no-viewer | All Files raw/hex only | plain `#define` text, no parser | no viewer |
| audio | 3 | partial | Audio tab | 3/3 read; bgm.sdat sequence rendered (88,931,982 B WAV, 1,356,990 ms, 8,792 voices, 17 unresolved), playback started; 726 WAV parts | only 1 of 3 rendered/played |
| minimap-manifest | 3 | no-viewer | All Files raw/hex only | `.MBK/.MAP` coding not found | no reader/viewer |
| rom-region | 1 | no-viewer | All Files raw/hex only | ROM banner region | no viewer |
| unreferenced | 7,463 | no-viewer | None (inventory gap) | layer=gap, unreferenced ROM gaps | not a game asset; not previewable |

Per-format rows are in the CSV (53 rows; sums match the 27 family totals). Family status in the table above is family-level; the CSV carries per-row status.

## Remaining no-viewer families

Counts below are verified against the real inventory. Family-level no-viewer on this base is **10 families / 9,708 rows**. Excluding non-assets (`unreferenced` 7,463 gap rows, `code` 42 platform rows, `rom-region` 1 banner row), **7 families / 2,202 rows still need a viewer**. After the pending battle-action viewer branch merges, `battle-action` (1,011 rows) leaves the list, leaving **6 families / 1,191 rows**.

| Owner handoff | Family | Rows | Format / rows | Need |
| --- | --- | ---: | --- | --- |
| pending `v1/15-battle-action-viewer` | battle-action | 1,011 | BACT 1,011 | panel proved on that branch; v1/06 All Files route still pending |
| v1/02 reader + v1/06 route | event-script | 736 | SB2 736 | reader and preview panel; route from All Files |
| v1/02 reader + v1/06 route | data-table | 303 | NAT 303 | reader and preview panel; route from All Files |
| v1/02 reader + v1/06 route | effect-table | 107 | BEFF 107 | reader and preview panel; route from All Files |
| v1/02 reader + v1/06 route | screen-layer | 38 | LI5 38 | reader and preview panel; route from All Files |
| v1/02/v1/06 decision | sound-defines | 4 | `#def` 3, SADL 1 | text/defines viewer or keep a named no-panel reason |
| v1/02/v1/06 decision | minimap-manifest | 3 | MBK 2, MAP 1 | decode or keep a named no-panel reason |
| not a viewer target | code | 42 | overlay/header/arm images/tables | platform metadata; keep named no-panel reason |
| not a viewer target | rom-region | 1 | banner 1 | ROM metadata; keep named no-panel reason |
| not a viewer target | unreferenced | 7,463 | unknown 7,463 | inventory gaps, not game assets |

Row-level `no-viewer` also includes 620 rows inside partial families: `script`/DAT 13 and unresolved `unknown` 607. Those rows are not separate families. `script` and `unknown` `.bats` have a preview panel component on the v1/14 branch but still need v1/06 main-window routing.

## Gaps stopping 100% proven preview coverage

1. All Files dispatch reaches only 22 of 27 families; the 5 handled families are model/animation/audio/sequence/text, and text misroutes `.mes` font rows. All other categories return `No panel for this format yet`.
2. `unreferenced` 7,463 rows are gap records, not assets; they cannot be previewed and must be excluded from a previewable-asset denominator.
3. No reader/viewer: battle-action 1,011, event-script 736, data-table 303, effect-table 107, screen-layer 38, sound-defines 4, minimap-manifest 3, plus platform code 42 / ROM banner 1. `script` 1,068 (1,055 parsed, 13 DAT refused) and `unknown` 1,111 (504 `.bats` parsed, 607 unresolved) now have a proved preview panel component but no main-window route yet.
4. Partial families lack a whole-family preview run: sprite (37 wide-v4 refused), model (first frame unmeasured), animation (no frame preview in AnimationsPage), text (no preview run; 795 refused; Gameplay grid misses package members), texture-member (no run), package (only 3 probe packages, 472 refused), collision (direct per-file preview missing), map (BMBL not previewed; Maps tab is OBG), font (3/25), movie (in-app playback untested), audio (1/3), cell/cell-animation (3 banks proved).
5. Maps tab shows 268 OBG minimap sources, not 667 BMBL map rows; collision view is hosted only as a layer inside the 3D area viewer.
6. Inventory/catalog denominators differ (texture 1,495 inventory vs 2,226 catalog; model 8,822 vs 13,105; etc.) and need a per-row join before claiming row-level 100%.

## Defects found (with evidence)

1. **All Files Open in viewer routing gap and `.mes` misroute** (`src/DqixDesktop/DqixTextureViewer.cs` `OpenMember` / `DispatchMemberFile`, owned by v1/06). `OpenMember` keeps `row.ResourceCategory` only for model/animation/audio/sequence/text, otherwise replaces it with `DqixResourceCatalog.FamilyOf(OriginalFilename)`. `DqixFamilyMap.ByName` maps `.mes` to `text` (line 3753), so 25 font MES rows go to Text instead of Fonts. Texture, sprite, map, package, movie, cell, collision, minimap, data-table, script return no panel. Handoff required.
2. **Gameplay typed grid truncated to 400 rows and excludes package text members** (`DqixGameplayData.cs`). Real `-GameplayProbe` on scratch workspace: `tables 110; rows 6451; unknown 0; refused 0`, then old exe printed `grid 400 row(s); 6451 typed row(s)... Gameplay rows: 400 of 6451 loaded`. `LoadDirectoryAsync` called `ShowRows(read, 400)`. **Fixed in this branch:** calls `ShowRows(read, 0)` so the existing 20,000 cap applies. Package text tables are still missing from this grid (TextBrowser reads them via `LoadTextMembers`); handoff needed.
3. **Audio duplicate leaf-name selection** (`DqixAudioBrowser.OpenFile`). It selected by `SelectEntry(Path.GetFileName(full))`, so two rows with the same leaf name selected the first row. **Fixed:** selects the row whose full path matches, with filename fallback.
4. **Audio misleading SDAT status** (`DqixAudioBrowser.AddFile`). SDAT rows said "playback requires an approved decoder" while the panel decodes and plays SDAT streams/samples/sequences (proved by `-FamilyProbe audio` and Test-DqixAudioBrowser). **Fixed:** SDAT rows now say "SDAT archive; select a stream, sample or sequence in the lower list to play or export."
5. **Stale capability ledger counts** (`DqixAllFilesBrowser.cs`, owned by All Files/v1/06): texture 2,226, sprite 1,526, text 22,736, cell/cell-animation preview 0, minimap 268/0, collision 1,178/0 are out of date versus current evidence (sprite partial 1,441/37 refused; minimap 268 OBG render; cell/animation 3 banks; collision 1,178 validated). Handoff.
6. **No direct collision preview** (`DqixCollisionView.cs` used by Test-DqixCollision; app host is the collision checkbox/export inside `DqixAreaScenes.cs` 3D area view). No per-file route from All Files.
7. **AnimationsPage has no visual frame preview**; it lists decoded clips and exports clip JSON. 15,065 animation rows remain partial.
8. **Font probe blocked on scratch workspace**: `-FamilyProbe font` exit 2, "The checkpoint binds no font package. The font stage receipt differs from its checkpoint pin." This is prepared-workspace state, not an app crash; font proof stays 3/25 from the recorded run.
9. **Cell probe refusal example**: `-FamilyProbe cell -Limit 3` proved `inst_obj`, `obj_def`, `skip` (6 frames each, PNG SHA-256), refused `jr_cell_sub_obj.NCER` because its package holds 1 NCGR, 1 NCLR and 0 NANR. A cell bank without NANR cannot be paired by this probe.

## Fixes made in this branch (own files)

- `DqixAudioBrowser.cs`: exact full-path selection in `OpenFile`; separate SDAT status detail.
- `DqixGameplayData.cs`: remove the 400-row initial truncation in `LoadDirectoryAsync` (uses the class 20,000 cap).
- `docs/workbench/viewer-coverage-matrix-2026-12-16.csv` and this audit document.

## Checks run

- `CompileAll2.ps1`: exit 0, `compile ok`.
- `Test-DqixWorkers.ps1`: exit 0, `PASS: 32 worker checks`.
- `Test-DqixAudioBrowser.ps1`: exit 0, all synthetic browser checks PASS (synthetic, not coverage proof).
- `Test-DqixCollision.ps1 -Workspace <nops2 build>`: exit 0, `PASS: 48 collision checks`, 1,178/1,178 validated.
- Canonical exe `DQIXAssetExplorer-300922a95bf6.exe -SelfCheck` on nops2 build: exit 0, all sections and 11 control groups PASS.
- Canonical exe `-GameplayProbe`: exit 0, tables 110, rows 6,451, unknown 0, refused 0; grid showed 400 of 6,451 before the fix.
- Canonical exe `-FamilyProbe cell -Limit 3`: exit 0, 3 banks proved, 1 refused.
- Minimap real probe (`a2-viewer-coverage-obg.ps1`, same `DqixObg.Read/RenderMap`): 268 rows, 268 rendered, 0 failed, 261 distinct PNG SHA-256.
- `-FamilyProbe font` on nops2: exit 2, checkpoint font receipt mismatch (workspace state).
- Not run: full ROM-free gate, new exe build, GUI/window tests, screenshots.

## Integration handoff (v1/06 All Files/main window, via Agent 1)

`OpenInViewer` should route by `row.ResourceCategory` first (only fall back to filename when category is empty/unknown):

| Family | Target viewer / action |
| --- | --- |
| model, animation | Models: `OpenLooseModel(file)` / animation clip; keep animation clip route |
| texture, texture-member | Textures: inspect staged image / select asset by source identity (avoid leaf-name selection) |
| sprite | Sprites: select source by `Source`/`SourceSHA256` |
| minimap | Maps: `SelectSource(identity)` using OBG source id |
| map | Maps 3D area view / geometry export by map id |
| collision | Maps 3D area view collision layer (or host `DqixCollisionView` for the `.col2` file) |
| font | Fonts tab + Game fonts; do not route `.mes` to Text |
| movie | Movies: add path-based selection/play (`MoviesPage` currently lists from catalog only) |
| audio, sequence | Audio: `OpenFile(path)` (now exact-path selection) |
| text | Text: `OpenFile(path)`; packaged text members via Text tab |
| package | Packages: open package archive/member |
| cell, cell-animation | Texture panel cell view (`DqixNitroCellView`); NCER needs matching NCGR/NCLR/NANR pair |
| data-table, event-script, battle-action, effect-table, screen-layer, sound-defines, minimap-manifest, code, rom-region, unreferenced | No viewer yet; keep named "No panel" message |
| script (BMDJ/BMMP/BMED/BPOS), unknown `.bats` | Host `DqixScriptPreviewPanel` from `DqixGameplayData.cs`; call `ShowScript(bytes, name)` or `ShowMember(archivePath, memberName)`; 13 `p_50x.dat` remain refused with the reader reason |

Also hand off: update `DqixAllFilesBrowser` capability ledger counts to the current evidence; add a package-member path into `DqixGameplayGrid` (or feed `DqixTextBrowser` member tables); add visual frame preview to `AnimationsPage` when frame sampling is proven.

## Branch v1/14-script-viewer update (2026-12-16)

- Base: `7317d19` (our `v1/10-viewer-frame-previews` commit, being merged by Agent 1; remote
  `release/v1.0-integration` head was `3685d08` and did not contain it yet).
- Added `DqixScriptPreview` and `DqixScriptPreviewPanel` in `DqixGameplayData.cs` (no new runtime
  file). Reader uses `DqixAreaScenes.ReadScript`; panel controls all present.
- Real script probe: 1,068 inventory rows -> 1,055 parsed, 13 refused, 18,395 instructions, 1,055
  table bitmaps rendered, 0 failures, 1,052 distinct PNG hashes. Breakdown: BMDJ 755/755 (15,290),
  BMMP 283/283 (2,899), BMED 12/12 (111), BPOS 5/5 (95), DAT 0/13 refused.
- Real unknown probe: 504 `.bats` rows -> 504 parsed, 0 refused, 6,400 instructions, 504 bitmaps
  rendered, 504 distinct hashes, 0 failures. 259 `.svn-base` are version-control metadata; 342
  `.bin` + 6 ROM loose remain unclassified.
- Evidence document: `docs/workbench/script-viewer-2026-12-16.md`.
- Checks: `CompileAll2.ps1` exit 0; `Test-DqixGameplayData.ps1` PASS 38; `Test-DqixWorkers.ps1`
  PASS 32; `Test-DqixModelAutoLoad.ps1` PASS 258. `Test-DqixSpritePreview.ps1` exited 1 before
  assertions because `TEXTURE_LIBRARY_V2.work/context-refinement-20261012/research/Sprites.md`
  (referenced at lines 152-155) is outside the repo; it is not passed.
- Not run: full synthetic gate, exe build/package, GUI window clicks/screenshots.

## Time split (approximate, whole audit branch)

- Recon/worktree/inventory parsing: 15%
- Source and docs review: 30%
- Headless probes/tests: 25%
- Code fixes and compile checks: 10%
- Audit matrix, handoff, commit: 20%
