# Viewer coverage audit, 2026-12-16

Branch `v1/08-viewer-coverage-audit` at canonical `300922a` (release work paused per Jay).
Machine-readable matrix: `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`.
Inventory: `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
(SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 rows, same population as All Files).

## Top line: two accounting levels, both total 104,031 rows

The same 104,031 inventory rows are counted two ways. Do not add one level to the other.

| Accounting level | Proven | Partial | No-viewer | Total |
| --- | ---: | ---: | ---: | ---: |
| Family-level (one status per family) | 2 families / 1,763 rows | 17 families / 94,307 rows | 8 families / 7,961 rows | 27 families / 104,031 rows |
| Row-level (sum of CSV `rows` by `status`) | 1,763 rows | 93,687 rows | 8,581 rows | 53 category-format rows / 104,031 rows |

- **Family-level counts** give each of the 27 families one status. Proven preview on real data: **2 families / 1,763 rows (1.69% of all 104,031 rows; 1.83% of 96,568 non-gap rows)** — `texture` (1,495 BTX0) and `minimap` (268 OBG). Partial: **17 families / 94,307 rows (90.65% all; 97.66% non-gap)**. No viewer: **8 families / 7,961 rows (7.65% all; 0.52% non-gap)**; this includes `unreferenced` 7,463 gap rows, which are not game assets. Non-gap denominator: 104,031 - 7,463 = 96,568 rows.
- **Row-level counts** sum the 53 category-format CSV rows directly: proven 1,763, partial 93,687, no-viewer 8,581. The 620-row difference from family-level is **13 `script`/DAT refused rows** and **607 unresolved `unknown` rows**: those families are `partial` at family level, but those rows carry `no-viewer` in the CSV. Check: 94,307 - 13 - 607 = 93,687; 7,961 + 13 + 607 = 8,581. Both levels total 104,031 rows.
- **Inventory reconciliation (2026-12-16 QA):** all 53 CSV family-format rows match the real inventory `universal-inventory.json` category-format counts exactly; all 27 family totals match the inventory. CSV total = 104,031 rows.
- **Merged viewer branches (2026-12-16):** `v1/15-battle-action-viewer` (1,011 rows) and `v1/16-event-script-viewer` (736 rows) moved from no-viewer to partial. Before those merges the same two levels were family-level partial 15 / no-viewer 10 and row-level partial 91,940 / no-viewer 10,328; the row-level difference remains the same 620 rows.

Update on branch `v1/14-script-viewer` (2026-12-16): the `script` family moved from no-viewer to
partial (1,055 of 1,068 rows parsed and 1,055 table bitmaps rendered; 13 `p_50x.dat` rows refused),
and the 504 `unknown` `.bats` rows moved to partial (504/504 parsed and rendered as tagged tables
after LZ10 wrapper decode). Both use the new headless-proved `DqixScriptPreviewPanel`; main-window
routing is still a v1/06 handoff, so no GUI view was made.

Status rule: `proven` only when a real-data run covers the family and the viewer host exists; a partial run
is `partial`; no reader/viewer is `no-viewer`. Synthetic suites are not evidence for coverage.
Top-line rows count whole families by family status. The CSV keeps row-level status: inside partial
families, `script` has 13 refused `p_50x.dat` rows and `unknown` has 607 unresolved rows marked
`no-viewer` (620 rows total). A direct CSV status sum therefore gives partial 93,687 and no-viewer
8,581; both sums still total 104,031.

## Family matrix

| Family | Rows | Status | Viewer host | Real-data evidence | Gap |
| --- | ---: | --- | --- | --- | --- |
| texture | 1,495 | proven | Textures tab | 2,226/2,226 `.nsbtx` read/exported, 46,146 PNG, 0 refused (2026-12-11); SelfCheck Textures PASS | All Files: 34 opened / 1,461 named refusals (1,458 review + 3 BTX0 member); 0 silent |
| minimap | 268 | proven | Maps tab | fresh probe: 268/268 `obg-sources.csv` OBG read and `RenderMap`, 0 failed, 261 distinct PNG SHA-256; SelfCheck Maps PASS | no All Files route |
| model | 8,822 | partial | Models tab | 13,108/13,114 exported, 6 named refused | first-frame viewer preview not measured |
| text | 49,041 | partial | Text tab + Gameplay typed rows | 23,214 decoded of 24,009, 795 refused; GameplayProbe: 6,451 rows, 0 refused | no family preview run; package members absent from Gameplay grid |
| animation | 15,065 | partial | Animations tab / Models pose | 14,349 decoded + 1,724 wrapper-only, 478 refused | AnimationsPage has no frame preview |
| package | 8,193 | partial | Packages tab / All Files nested | 8,522 decoded of 8,994, 472/351 refused; 3 real probe packages | no all-package preview proof |
| texture-member | 5,609 | partial | Textures tab | reader exists, 1,665 image members inside `.pac` | no preview run recorded; All Files: 1 opened / 5,608 named refusals (481 review + 5,127 member format); 0 silent |
| sprite | 1,526 | partial | Sprites tab | 2026-12-11: 1,526/1,526, 4,592 PNG; 2026-12-14: 1,441 previewed, 37 wide-v4 refused | 37 refused; no current all-row preview run; All Files: 1,410 opened / 116 named refusals (115 review + 1 ambiguous SHA-256) |
| collision | 1,178 | partial | Maps 3D area collision layer | fresh Test-DqixCollision PASS 48: 1,178/1,178 validated, 109,122 triangles, 158,412 cells; PNG 12,838 B + hover 13,103 B | no direct per-file route; layer only inside 3D area view |
| map | 667 | partial | Maps 3D area view / geometry export | 3 real maps exported (B01M05/06/07); catalog 3 of 664 | Maps tab shows OBG (minimap), not BMBL; All Files: 667/667 BMBL match `.amdj` (O00 -> O00a, O01 -> O01a); 0 refused |
| data-table | 303 | no-viewer | All Files raw/hex only | no single layout; no reader | no reader/viewer |
| cell | 138 | partial | Cell tab (DqixNitroCellView); All Files route Cell | 138/138 decoded; fresh probe: 3 banks proved, 18 frame PNGs SHA-256, 1 refused (0 NANR) | only 3 banks frame-proven; All Files: 138/138 would-load by static `TEXTURE_2D/files.csv` join and validated pairing; 0 refused; not runtime-verified |
| cell-animation | 108 | partial | Cell tab (DqixNitroCellView); All Files route Cell | 108/108 decoded; fresh probe 3 banks x 6 frames PNG hashes | only 3 banks frame-proven; All Files: 108/108 would-load by static `TEXTURE_2D/files.csv` join and validated pairing; 0 refused; not runtime-verified |
| unknown | 1,111 | partial | Scripts tab (DqixScriptPreviewPanel) for 504 `.bats`; All Files route Scripts | 504/504 `.bats` parsed after LZ10 wrapper decode and rendered (6,400 instructions, 0 refused); 259 `.svn-base` are version-control metadata; 342 `.bin` + 6 ROM loose unclassified | 504 `.bats` routed to Scripts; 607 unresolved rows keep named no-panel `Unknown entry`; 348 unclassified/non-game rows have no reader |
| script | 1,068 | partial | Scripts tab (DqixScriptPreviewPanel); All Files route Scripts | real probe: 1,055 parsed (755 BMDJ, 283 BMMP, 12 BMED, 5 BPOS), 13 DAT refused, 18,395 instructions, 1,055 table bitmaps rendered, 0 render failures | 13 `p_50x.dat` keep named no-panel refusal; no GUI view checked |
| battle-action | 1,011 | partial | Battle actions tab (DqixBattleActionPreviewPanel); All Files route Battle actions | real probe: 1,011/1,011 parsed, 0 refused, 117,236 records, 1,949 sections, 0 unresolved strings, 1,011 table bitmaps rendered, 0 failures, 997 distinct PNG SHA-256 (14 duplicate images) | hosted in main window on v1/20; v1/20 route audit 1,011/1,011 viewer; headless sample rows match records; export preview PNG; tag meanings not proved; real window view not checked |
| event-script | 736 | partial | Event scripts tab (DqixEventScriptPreviewPanel); All Files route Event scripts | real probe: 736/736 parsed, 0 refused, 646,542 instructions, 2,489 sections, 17,382/17,382 string constants resolved, 0 unresolved, 736 table bitmaps rendered, 0 failures, 735 distinct PNG SHA-256 (1 duplicate inevent pair) | full panel hosted in main window on v1/20; v1/20 route audit 736/736 viewer; headless sample rows match instructions; export preview PNG; section headers stay raw; opcode 0x12 unnamed; real window view not checked |
| effect-table | 107 | no-viewer | All Files raw/hex only | no reader class | no reader/viewer |
| code | 42 | no-viewer | All Files raw/hex only | ROM platform data (overlays, images, tables) | not a previewable game asset; no viewer |
| screen-layer | 38 | no-viewer | All Files raw/hex only | LI5 header known; body not decoded | no reader/viewer |
| font | 25 | partial | Fonts tab / Game fonts; All Files route Fonts | 3 previews recorded of 25; MES reader headless-proved | 3/25; per-row unverified |
| movie | 6 | partial | Movies tab | 6/6 decode frame counts (7,996 frames); MP4 export recorded | meaningful in-app playback not tested on all 6 |
| sound-defines | 4 | no-viewer | All Files raw/hex only | plain `#define` text, no parser | no viewer |
| audio | 3 | partial | Audio tab | 3/3 read; bgm.sdat sequence rendered (88,931,982 B WAV, 1,356,990 ms, 8,792 voices, 17 unresolved), playback started; 726 WAV parts | only 1 of 3 rendered/played |
| minimap-manifest | 3 | no-viewer | All Files raw/hex only | `.MBK/.MAP` coding not found | no reader/viewer |
| rom-region | 1 | no-viewer | All Files raw/hex only | ROM banner region | no viewer |
| unreferenced | 7,463 | no-viewer | None (inventory gap) | layer=gap, unreferenced ROM gaps | not a game asset; not previewable |

Per-format rows are in the CSV (53 rows; sums match the 27 family totals). Family status in the table above is family-level; the CSV carries per-row status.

## Remaining no-viewer families

Counts below are verified against the real inventory. After merging `v1/15-battle-action-viewer` and `v1/16-event-script-viewer`, family-level no-viewer is **8 families / 7,961 rows**. Excluding non-assets (`unreferenced` 7,463 gap rows, `code` 42 platform rows, `rom-region` 1 banner row), **5 families / 455 rows still need a viewer**. `battle-action` (1,011 rows) and `event-script` (736 rows) moved to partial; both panels are hosted in the main window on `v1/20-host-battle-and-event-viewers` (All Files routes battle-action to `Battle actions` and event-script to `Event scripts`).

| Owner handoff | Family | Rows | Format / rows | Need |
| --- | --- | ---: | --- | --- |
| v1/02 reader + v1/06 route | data-table | 303 | NAT 303 | reader and preview panel; route from All Files |
| v1/02 reader + v1/06 route | effect-table | 107 | BEFF 107 | reader and preview panel; route from All Files |
| v1/02 reader + v1/06 route | screen-layer | 38 | LI5 38 | reader and preview panel; route from All Files |
| v1/02/v1/06 decision | sound-defines | 4 | `#def` 3, SADL 1 | text/defines viewer or keep a named no-panel reason |
| v1/02/v1/06 decision | minimap-manifest | 3 | MBK 2, MAP 1 | decode or keep a named no-panel reason |
| not a viewer target | code | 42 | overlay/header/arm images/tables | platform metadata; keep named no-panel reason |
| not a viewer target | rom-region | 1 | banner 1 | ROM metadata; keep named no-panel reason |
| not a viewer target | unreferenced | 7,463 | unknown 7,463 | inventory gaps, not game assets |

Row-level `no-viewer` also includes 620 rows inside partial families: `script`/DAT 13 and unresolved `unknown` 607. Those rows are not separate families. `script` and `unknown` `.bats` are routed by All Files to the Scripts tab (hosted `DqixScriptPreviewPanel`); 13 DAT and 607 unresolved rows keep named no-panel reasons.

## Gaps stopping 100% proven preview coverage

1. All Files dispatch now routes 13 viewer targets across 27 families (see `all-files-routing-audit-2026-12-16.md`); remaining rows have named no-panel reasons. Routing is not viewer loading; broken associations are listed in `all-files-broken-viewer-associations-2026-12-16.md`.
2. `unreferenced` 7,463 rows are gap records, not assets; they cannot be previewed and must be excluded from a previewable-asset denominator.
3. No reader/viewer: data-table 303, effect-table 107, screen-layer 38, sound-defines 4, minimap-manifest 3, plus platform code 42 / ROM banner 1 and 7,463 unreferenced gap rows. `script` 1,068 (1,055 routed to Scripts, 13 DAT refused) and `unknown` 1,111 (504 `.bats` routed to Scripts, 607 unresolved) are routed; `event-script` 736 and `battle-action` 1,011 route to their full panels hosted in the main window on `v1/20-host-battle-and-event-viewers`.
4. Partial families lack a whole-family preview run: sprite (37 wide-v4 refused), model (first frame unmeasured), animation (no frame preview in AnimationsPage), text (no preview run; 795 refused; Gameplay grid misses package members), texture-member (no run), package (only 3 probe packages, 472 refused), collision (direct per-file preview missing), map (BMBL not previewed; Maps tab is OBG), font (3/25), movie (in-app playback untested), audio (1/3), cell/cell-animation (3 banks proved; All Files association on v1/19: 246/246 static would-load by `TEXTURE_2D/files.csv` join and validated pairing, 0 refused, not runtime-verified; the prior 78 broken / 168 would-load counts are superseded).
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
| data-table, effect-table, screen-layer, sound-defines, minimap-manifest, code, rom-region, unreferenced | No viewer yet; keep named "No panel" message |
| script (BMDJ/BMMP/BMED/BPOS), unknown `.bats` | Host `DqixScriptPreviewPanel` from `DqixGameplayData.cs`; call `ShowScript(bytes, name)` or `ShowMember(archivePath, memberName)`; 13 `p_50x.dat` remain refused with the reader reason |
| battle-action (BACT) | Hosted on v1/20 in `BattleActionTab` via `OpenBattleActionRow` and `DqixBattleActionPreviewPanel.ShowBact`; keep tag meanings unnamed |
| event-script (SB2 `.stb`) | Hosted on v1/20 in `EventScriptTab` via `OpenEventScriptRow` and `DqixEventScriptPreviewPanel.ShowScript`; keep refusal text; 0x12 stays numeric |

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

## Branch v1/15-battle-action-viewer update (2026-12-16)

- Base: `92c0c60` (our `v1/14-script-viewer` commit). Branch `v1/15-battle-action-viewer`.
- Added `DqixBattleActionRecordView`, `DqixBattleActionPreview` and `DqixBattleActionPreviewPanel` to
  `DqixGameplayData.cs` (no new runtime file). The reader ports the tagged-table walk from
  `tests/readers/battleaction/DqixBattleActionTable.cs`; panel controls are all present and
  `MissingControls` is empty.
- Real probe over all 1,011 battle-action inventory rows: **1,011 parsed, 0 refused, 0 resolve
  failures, 117,236 records, 1,949 sections, 0 unresolved strings, 1,011 table bitmaps rendered, 0
  render failures, 997 distinct PNG SHA-256**. 14 duplicate images: 13 `spell.dat`/`spell2.dat`
  pairs and 1 `b018b_f.mon`/`b018a_f.mon` pair. No refused row names.
- Container breakdown: `enemy.gp2` 602, `actskl.nsarc` 160, `actspl.nsarc` 84, `actetc.nsarc` 67,
  `battleaction.dat` 53, `spell.dat` 14, `spell2.dat` 14, `chara_mp.gp2` 13, `chara_sub` 2,
  `actdef.nsarc!default.bact` 1, ROM-level `defaultaction.bact` 1.
- Measured refinement to the extra-word framing: on all 967 records with more than four values, the
  extra `0xFFFFFFxx` word has high three bytes `0xFFFFFF` and its low byte carries the 2-bit types
  for values after the first four. Applying that measured rule gives 0 unresolved string offsets;
  the old reader left the extra word unnamed and treated post-four types as zero. Tag meanings are
  still not proved and are never named.
- Evidence document: `docs/workbench/battle-action-viewer-2026-12-16.md`.
- Panel headless samples: `actspl.nsarc!sp009.bact` 25 rows; `actskl.nsarc!sp063.bact` 117 rows;
  `battleaction.dat!sp009.bact` 20 rows; `enemy.gp2!z000a.mon!z000a.bact` 135 rows; Hero
  `chara_mp.gp2!mp0200b.chr!mp0200.bact` 111 rows with the proved script prefix (tag 16, tag 18
  `chara/mp0200be.chr`, tag 9 `3 2 2.0`, tag 77 `0.75`). Refusal paths keep their exact text.
- Checks: `CompileAll2.ps1` exit 0 (`compile ok`); `Test-DqixGameplayData.ps1` PASS 38;
  `Test-DqixWorkers.ps1` PASS 32; `Test-DqixModelAutoLoad.ps1` PASS 258. Not run: full synthetic gate,
  exe build/package, GUI window clicks/screenshots.

## Branch v1/16-event-script-viewer update (2026-12-16)

- Base: `55b4a59` (our `v1/15-battle-action-viewer` commit). Branch `v1/16-event-script-viewer`.
- Extended `DqixEventScriptPreview` in `DqixGameplayData.cs` and added
  `DqixEventScriptInstructionView` and `DqixEventScriptPreviewPanel` (no new runtime file).
- The preview now uses the three-word instruction shape proved on all 736 files by
  `tests/readers/opcodes/DqixOpcodeNames.cs` and `docs/workbench/opcode-names-2026-12-11.md`,
  instead of the old variable-length shape that refused `scenario/title_gyalel.stb`. All 736
  inventory rows resolve (690 named members, 46 ROM loose files) and parse.
- Real probe over all 736 event-script rows: **736 parsed, 0 refused, 0 resolve failures, 646,542
  instructions, 2,489 sections, 1,939,626 code words (3 x 646,542), 17,382/17,382 string constants
  resolved, 0 unresolved, 736 table bitmaps rendered, 0 render failures, 735 distinct PNG
  SHA-256**. The one duplicate image is `event_lv5/inevent.gp2!inevent.stb` and
  `event_lv5/inevent.pac!inevent.stb`.
- By prefix: `data/data/event` 523 files, `evspt_lv5` 165, `event_lv5` 2, ROM loose 46
  (`scenario` 33 + `menu` 13). 24 distinct opcodes: 23 named from the proven report and 0x12 raw
  (21 instructions). 77,825 `invoke_engine_function` instructions have Arg1 1..13 and Arg2 0;
  no trailing value words were consumed. 20,335 calls, 4,493 jumps, 3,212 compares.
- `scenario/title_gyalel.stb` now parses (21 instructions, 1 section); `event_lv5/inevent.pac`
  member `inevent.stb` parses (244 instructions, 3 sections). Refusal text is kept for malformed
  input. Panel controls all present (`EventScriptGrid, EventScriptStatus, EventScriptSummary`).
- Evidence document: `docs/workbench/event-script-viewer-2026-12-16.md`.
- Checks: `CompileAll2.ps1` exit 0 (`compile ok`); `Test-DqixGameplayData.ps1` PASS 38;
  `Test-DqixTestRegistry.ps1` PASS. Not run: full synthetic gate, exe build/package, GUI window
  clicks/screenshots.

## Branch v1/17-allfiles-routing-audit update (2026-12-16)

- Base `2e1ce88` + merged `v1/16-viewer-wiring` `eb4d652` as `a46bcb1`.
- Real inventory routing audit: 104,031 rows -> 87,917 viewer targets (84.50% all; 91.04% non-gap 96,568) and 16,114 named no-panel outcomes (15.49% all; 8.96% non-gap). Full tables: `all-files-routing-audit-2026-12-16.md` and `.csv` (53 category-format rows).
- Broken/missing viewer associations: `all-files-broken-viewer-associations-2026-12-16.md` and `.csv`. Proven broken on v1/17: texture 7,069/7,104, sprite 149/1,526, map 2/2,113, cell 78/246, animation 15,065 by code path. Built-not-hosted: battle-action 1,011, event-script 736 (header preview routed). The v1/19 section below supersedes the four association counts: textures 35 open / 7,069 named refusals, sprites 1,410 open / 116 named refusals, maps 2,113/2,113, cell 246/246 static would-load (not runtime-verified).
- Inventory integrity: `inventory-integrity-report-2026-12-16.md`; 0 blocking defects; 7,521/7,521 workspace files match size and SHA-256.
- Fixes: duplicate `MemberIndexReady` call removed in `DqixAllFilesBrowser.cs` with fresh-build exactly-once test; All Files sort control added (`AllFilesSortOrder`, default Inventory order); stale routing-pending text and matrix duplicate rows fixed.
- Regression tests: `all-files-regression-tests-2026-12-16.md`.

## Branch v1/19-allfiles-association-fixes update (2026-12-16)

- Base `e8e2661`; re-ran the real-data association audit on the reference workspace after fixing textures, sprites, maps and cell rows.
- Textures: 7,104 routed -> **35 opened / 7,069 named refusals** (1,939 canonical review reasons + 5,130 member/format reasons); 0 silent. BTX0 34 opened / 1,461 refused; texture-member 1 opened / 5,608 refused.
- Sprites: 1,526 routed -> **1,410 opened / 116 named refusals** (115 review + 1 ambiguous SHA-256); 0 silent. 149 prior misses reduced by 20 extracted-leaf source hits and 13 unique SHA-256 fallbacks.
- Maps: 2,113 routed -> **2,113 matched** (268 OBG + 1,178 COL2 + 667 BMBL); `O00.ambl!O00.bmbl` -> `O00a`, `O01.ambl!O01.bmbl` -> `O01a`; 0 refused.
- Cell + cell-animation: 246 routed -> **246 would-load by static `TEXTURE_2D/files.csv` join and validated pairing** (221 single-set packages + 20 rows in five two-set `cell_cm_*` packages + 5 loose files); 0 wrong-named duplicates, 0 pairing refusals. **These 246 would-load rows are not runtime-verified; the prior 168 would-load rows were also not runtime-verified.**
- Tests: Release build exit 0; `Test-DqixAllFilesBrowser.ps1` 213 assertions; `Test-DqixAllFilesPage.ps1` synthetic 316 checks; `Test-DqixNavigationDpi.ps1` 25 assertions; `Test-DqixTestRegistry.ps1` 2,973 checks; `Test-DqixHelperDrift.ps1` 18 checks after refreshing `tests/workbench/helper-port-drift.json`. Real-data association audit: 0 empty reasons. No exe build; no `accept:release`.
- Docs updated: `all-files-broken-viewer-associations-2026-12-16.md/.csv`, `all-files-routing-audit-2026-12-16.md`, `viewer-coverage-audit-2026-12-16.md`, `viewer-coverage-matrix-2026-12-16.csv`.

## Branch v1/20-host-battle-and-event-viewers update (2026-12-16)

- Base `f4d2c3f` (`v1/19-allfiles-association-fixes`). Hosted `DqixBattleActionPreviewPanel` and the full `DqixEventScriptPreviewPanel` (instruction list, not only the header) in the main window inspector tabs (`BattleActionTab`, `EventScriptTab`). All Files now routes battle-action rows to `Battle actions` and event-script rows to `Event scripts`; `OpenBattleActionRow` and `OpenEventScriptRow` read workspace archive/loose bytes or materialize the row and call `ShowBact` / `ShowScript`.
- Real-data route audit: **1,011/1,011 battle-action rows -> `Battle actions`; 736/736 event-script rows -> `Event scripts`**; 0 empty outcomes. Totals: **88,928 viewer targets / 15,103 named no-panel** (85.48% / 14.52% of all 104,031; 92.09% / 7.91% of non-gap 96,568). The 13 script/DAT refusals keep their exact reason. On this base `title_gyalel.stb` already parses (21 instructions, 1 section) after v1/16; there are no refused event-script rows.
- Headless hosting check on the compiled desktop DLL: real battle-action and event-script sample rows opened into the panels; list row counts matched decoded records/instructions; export-preview actions wrote 512x320 PNG files. The main-window Export current preview control is enabled on these tabs and uses the same `DqixPreviewExport` path. Full family reader probes remain v1/15 (1,011/1,011 parsed) and v1/16 (736/736 parsed).
- Texture member/format refusal spot check: `fat:1475!34!0` (BCFG `eb0000.bcfg`), `fat:41!2` (BNSC `bg_bt.bnsc`) and `fat:41!1` (BNCL `bg_bt.bncl`) have 0 matches in `TEXTURE_LIBRARY/occurrences.csv`, `assets.csv` and review CSVs; `TEXTURE_2D/files.csv` has only unresolved / `Kind=SCRN` / `Kind=PALT` rows. The 5,130 member/format refusals are genuine limits, not a wrong join or lookup path.
- Headless verified only; real window layout, tab behaviour and list scrolling still need a real window look.

## Time split (approximate, whole audit branch)

- Recon/worktree/inventory parsing: 15%
- Source and docs review: 30%
- Headless probes/tests: 25%
- Code fixes and compile checks: 10%
- Audit matrix, handoff, commit: 20%
