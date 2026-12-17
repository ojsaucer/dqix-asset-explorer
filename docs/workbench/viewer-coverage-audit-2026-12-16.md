# Viewer coverage audit, 2026-12-16

Branch `v1/08-viewer-coverage-audit` at canonical `300922a` (release work paused per Jay).
Machine-readable matrix: `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`.
Directive classification and five coverage measures from `v1/17-viewer-export-audit` are merged below and updated to the post-merge tree; detailed audit deliverables are `export-verification-2026-12-16.md`, `per-family-implementation-status-2026-12-16.md`, `missing-functionality-2026-12-16.md` and `prioritized-remaining-viewer-work-2026-12-16.md`.
Inventory: `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
(SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 rows, same population as All Files).

## Top line: two accounting levels, both total 104,031 rows

The same 104,031 inventory rows are counted two ways. Do not add one level to the other.

| Accounting level | Proven | Partial | No-viewer | Total |
| --- | ---: | ---: | ---: | ---: |
| Family-level (one status per family) | 4 families / 3,295 rows | 15 families / 92,775 rows | 8 families / 7,961 rows | 27 families / 104,031 rows |
| Row-level (sum of CSV `rows` by `status`) | 3,295 rows | 92,155 rows | 8,581 rows | 53 category-format rows / 104,031 rows |

- **Family-level counts** give each of the 27 families one status. Proven preview on real data: **4 families / 3,295 rows = 3.167325% of 104,031 rows; 3.412103% of 96,568 non-gap rows** (texture 1,495; minimap 268; sprite 1,526; movie 6). Partial: **15 families / 92,775 rows = 89.180148% of 104,031 rows; 96.072198% of 96,568 non-gap rows**. No viewer: **8 families / 7,961 rows = 7.652527% of 104,031 rows**; 7,463 of these are unreferenced gap rows, so the non-gap no-viewer count is **498 rows / 96,568 = 0.515699%**. Non-gap denominator: 104,031 - 7,463 = 96,568 rows.
- **Row-level counts** sum the 53 category-format CSV rows directly: proven 3,295, partial 92,155, no-viewer 8,581. The 620-row difference from family-level is **13 `script`/DAT refused rows** and **607 `unknown/unknown` rows**: those families are `partial` at family level, but those rows carry `no-viewer` in the CSV. The 607 group includes 603 named no-panel rows plus 4 `pack_lv5` fi/fd font-bank rows that route to `Game fonts` (see the v1/21 update below). Check: 92,775 - 13 - 607 = 92,155; 7,961 + 13 + 607 = 8,581. Both levels total 104,031 rows.
- **Inventory reconciliation (2026-12-16 QA):** all 53 CSV family-format rows match the real inventory `universal-inventory.json` category-format counts exactly; all 27 family totals match the inventory. CSV total = 104,031 rows.
- **Merged viewer branches (2026-12-16):** `v1/15-battle-action-viewer` (1,011 rows) and `v1/16-event-script-viewer` (736 rows) moved from no-viewer to partial. Before those merges the same two levels were family-level partial 15 / no-viewer 10 and row-level partial 91,940 / no-viewer 10,328; the row-level difference remains the same 620 rows.
- **Current consolidated coverage totals (round 7, after v1/22-v1/24):** export evidence any verified converted **18 families / 89,653 rows = 86.179120%** of 104,031; no converted export evidence **9 families / 14,378 rows = 13.820880%** (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463); full-resource-family converted export **8 families / 6,328 rows = 6.082802%**; real-data verification **19 families / 90,764 rows = 87.247071%**; classification **4 families / 3,295 rows proven = 3.167325%**, **15 / 92,775 partial = 89.180148%**, **8 / 7,961 no-viewer = 7.652527%**. Data-table text export is 303 attempted / 224 pass / 79 named refusals / 0 fail; v1/24 typed numeric proof is 61 rows / 19 pass / 42 named refusals, kept separate.

Update on branch `v1/14-script-viewer` (2026-12-16): the `script` family moved from no-viewer to
partial (1,055 of 1,068 rows parsed and 1,055 table bitmaps rendered; 13 `p_50x.dat` rows refused),
and the 504 `unknown` `.bats` rows moved to partial (504/504 parsed and rendered as tagged tables
after LZ10 wrapper decode). Both use the new headless-proved `DqixScriptPreviewPanel`; main-window
routing is still a v1/06 handoff, so no GUI view was made.

Status rule: `proven` only when a real-data run covers the family and the viewer host exists; a partial run
is `partial`; no reader/viewer is `no-viewer`. Synthetic suites are not evidence for coverage.
Top-line rows count whole families by family status. The CSV keeps row-level status: inside partial
families, `script` has 13 refused `p_50x.dat` rows and `unknown` has 607 rows marked `no-viewer` in the CSV (603 named no-panel rows plus 4 `pack_lv5` fi/fd font-bank rows routed to `Game fonts`); the CSV difference is 620 rows total. A direct CSV status sum therefore gives partial 92,155 and no-viewer
8,581; both sums still total 104,031.

## Family matrix

| Family | Rows | Status | Viewer host | Real-data evidence | Gap |
| --- | ---: | --- | --- | --- | --- |
| texture | 1,495 | proven | Textures tab | v1/23 per-row manifest `export-texture-full-manifest-2026-12-16.tsv`: 1,495/1,495 inventory rows pass, 0 refused; 2,226/2,226 catalog rows accounted (1,492 source + 734 derived), 46,146 PNG, 57,590,288 B; 2026-12-11 result confirmed; SelfCheck Textures PASS | None for preview/export; no GUI visual review; All Files: 34 opened / 1,461 named refusals (1,458 review + 3 BTX0 member); 0 silent |
| minimap | 268 | proven | Maps tab | fresh probe: 268/268 `obg-sources.csv` OBG read and `RenderMap`, 0 failed, 261 distinct PNG SHA-256; SelfCheck Maps PASS | no All Files route |
| model | 8,822 | partial | Models tab; All Files route Models | v1/21 full-row export pass: 8,821/8,822 pass, 1 named refusal (s043??01.nsbmd, source member name non-UTF-8); 8,715 distinct glTF SHA; manifest export-model-full-manifest-2026-12-16.tsv | first-frame viewer preview not measured; needs fresh exe look |
| text | 49,041 | partial | Text tab + Gameplay typed rows | 23,214 decoded of 24,009, 795 refused; GameplayProbe: 6,451 rows, 0 refused | no family preview run; package members absent from Gameplay grid |
| animation | 15,065 | partial | Animations tab / Models pose | 14,349 decoded + 1,724 wrapper-only, 478 refused | AnimationsPage has no frame preview |
| package | 8,193 | partial | Packages tab / All Files nested | 8,522 decoded of 8,994, 472/351 refused; 3 real probe packages | no all-package preview proof |
| texture-member | 5,609 | partial | Textures tab | reader exists, 1,665 image members inside `.pac` | no preview run recorded; All Files: 1 opened / 5,608 named refusals (481 review + 5,127 member format); 0 silent |
| sprite | 1,526 | proven | Sprites tab | v1/19 full-row pass: 1,526/1,526 pass, 4,592 frame PNGs, 4,364 distinct frame SHA-256; wide-v4 approved rows included | no GUI visual review; All Files: 1,410 opened / 116 named refusals (115 review + 1 ambiguous SHA-256) |
| collision | 1,178 | partial | Maps 3D area collision layer | fresh Test-DqixCollision PASS 48: 1,178/1,178 validated, 109,122 triangles, 158,412 cells; PNG 12,838 B + hover 13,103 B | no direct per-file route; layer only inside 3D area view |
| map | 667 | partial | Maps 3D area view / geometry export | 3 real maps exported (B01M05/06/07); catalog 3 of 664 | Maps tab shows OBG (minimap), not BMBL; All Files: 667/667 BMBL match `.amdj` (O00 -> O00a, O01 -> O01a); 0 refused |
| data-table | 303 | no-viewer | All Files raw/hex only; export CLI DqixTextExport | v1/22 text export CLI: 303 rows, 224 pass, 79 named refusals, 0 fail; 39,201 strings; manifest export-data-table-manifest-2026-12-16.tsv; v1/24 typed numeric proof: 61 rows, 19 pass, 42 named refusals (export-typed-numeric-full-manifest-2026-12-16.tsv), separate from text | No dedicated data-table viewer; 79 text refusals remain (61 numeric rows: 19 typed pass / 42 typed named refusals + 18 text-layout rows: 5 mon_list, 5 mon_data, 5 enchab, 1 mon_btldata, 1 mons_info2, 1 verinfo); .nat route to Text needs v1/06 |
| cell | 138 | partial | Cell tab (DqixNitroCellView); All Files route Cell | 138/138 decoded; fresh probe: 3 banks proved, 18 frame PNGs SHA-256, 1 refused (0 NANR) | only 3 banks frame-proven; All Files: 138/138 would-load by static `TEXTURE_2D/files.csv` join and validated pairing; 0 refused; not runtime-verified |
| cell-animation | 108 | partial | Cell tab (DqixNitroCellView); All Files route Cell | 108/108 decoded; fresh probe 3 banks x 6 frames PNG hashes | only 3 banks frame-proven; All Files: 108/108 would-load by static `TEXTURE_2D/files.csv` join and validated pairing; 0 refused; not runtime-verified |
| unknown | 1,111 | partial | Scripts tab for 504 `.bats`; Game fonts for 4 `pack_lv5` fi/fd banks; All Files routes Scripts | 504/504 `.bats` parsed after LZ10 wrapper decode and rendered (6,400 instructions, 0 refused); 4 fi/fd banks open Game fonts (`me` 242 / `s7` 245 glyphs); remaining 603: 338 unresolved `.bin` + 265 `.svn` leftovers | 504 `.bats` route Scripts; 4 fi/fd banks route Game fonts; 603 rows keep named no-panel `Unknown entry`; no reader for 338 `.bin` |
| script | 1,068 | partial | Scripts tab (DqixScriptPreviewPanel); All Files route Scripts | real probe: 1,055 parsed (755 BMDJ, 283 BMMP, 12 BMED, 5 BPOS), 13 DAT refused, 18,395 instructions, 1,055 table bitmaps rendered, 0 render failures | 13 `p_50x.dat` keep named no-panel refusal; no GUI view checked |
| battle-action | 1,011 | partial | Battle actions tab (DqixBattleActionPreviewPanel); All Files route Battle actions | real probe: 1,011/1,011 parsed, 0 refused, 117,236 records, 1,949 sections, 0 unresolved strings, 1,011 table bitmaps rendered, 0 failures, 997 distinct PNG SHA-256 (14 duplicate images) | hosted in main window on v1/20; v1/20 route audit 1,011/1,011 viewer; headless sample rows match records; export preview PNG; tag meanings not proved; real window view not checked |
| event-script | 736 | partial | Event scripts tab (DqixEventScriptPreviewPanel); All Files route Event scripts | real probe: 736/736 parsed, 0 refused, 646,542 instructions, 2,489 sections, 17,382/17,382 string constants resolved, 0 unresolved, 736 table bitmaps rendered, 0 failures, 735 distinct PNG SHA-256 (1 duplicate inevent pair) | full panel hosted in main window on v1/20; v1/20 route audit 736/736 viewer; headless sample rows match instructions; export preview PNG; section headers stay raw; opcode 0x12 unnamed; real window view not checked |
| effect-table | 107 | no-viewer | All Files raw/hex only | no reader class | no reader/viewer |
| code | 42 | no-viewer | All Files raw/hex only | ROM platform data (overlays, images, tables) | not a previewable game asset; no viewer |
| screen-layer | 38 | no-viewer | All Files raw/hex only | LI5 header known; body not decoded | no reader/viewer |
| font | 25 | partial | Fonts tab / Game fonts; All Files route Fonts and Game fonts for 4 `pack_lv5` fi/fd banks | 25/25 OpenMes previews recorded (24 glyph rows + 1 valid empty `font12eventP`); v1/21 full asset export: 539 entries (537 PNG masks, 2 metadata-only), 0 mismatches | per-row GUI load unverified; stale `dqix-ws-nops2` checkpoint must be re-prepared; no GUI visual review |
| movie | 6 | proven | Movies tab | v1/19 in-app preview 6/6 (24 frames each); v1/20 MP4 export 6/6 with decode readback | None for preview/export; no GUI visual review |
| sound-defines | 4 | no-viewer | All Files raw/hex only | plain `#define` text, no parser | no viewer |
| audio | 3 | partial | Audio tab | 3/3 read; bgm.sdat sequence rendered (88,931,982 B WAV, 1,356,990 ms, 8,792 voices, 17 unresolved), playback started; 726 WAV parts | only 1 of 3 rendered/played |
| minimap-manifest | 3 | no-viewer | All Files raw/hex only | `.MBK/.MAP` coding not found | no reader/viewer |
| rom-region | 1 | no-viewer | All Files raw/hex only | ROM banner region | no viewer |
| unreferenced | 7,463 | no-viewer | None (inventory gap) | layer=gap, unreferenced ROM gaps | not a game asset; not previewable |

Per-format rows are in the CSV (53 rows; sums match the 27 family totals). Family status in the table above is family-level; the CSV carries per-row status.

## Directive support classification (post-merge, 2026-12-16)

Labels follow the v1.0 directive: **Fully supported** (usable preview AND verified export), **Partially supported** (some function, important limits remain), **Export only** (reliable extract without integrated preview), **Unsupported** (no functional preview or export), **Unverified** (not enough test evidence). A parser alone is not full support.

| Classification | Resource families | Rows | % of 104,031 census rows |
| --- | ---: | ---: | ---: |
| Fully supported | 1 | 1,495 | 1.437072% |
| Partially supported | 17 | 88,966 | 85.518740% |
| Export only | 1 | 303 | 0.291259% |
| Unsupported | 7 | 7,658 | 7.361267% |
| Unverified | 1 | 5,609 | 5.391662% |
| **Total** | **27** | **104,031** | **100.000000%** |

- **Fully supported:** `texture` (1,495 rows).
- **Partially supported:** `sprite` 1,526; `minimap` 268; `model` 8,822; `text` 49,041; `animation` 15,065; `package` 8,193; `collision` 1,178; `map` 667; `font` 25; `movie` 6; `audio` 3; `cell` 138; `cell-animation` 108; `script` 1,068; `unknown` 1,111; `battle-action` 1,011; `event-script` 736.
- **Export only:** `data-table` (303 rows).
- **Unsupported:** `effect-table` 107; `screen-layer` 38; `sound-defines` 4; `minimap-manifest` 3; `code` 42; `rom-region` 1; `unreferenced` 7,463.
- **Unverified:** `texture-member` (5,609 rows).
- **Limits:** 104,031 is the census inventory, not 104,031 fully supported assets: only 1,495 rows (texture) meet the Fully supported test. `v1/17-viewer-export-audit` at audited head `24f2be7` classified 15 families / 87,219 rows as Partially supported and 9 families / 9,405 rows as Unsupported because the `battle-action` (1,011) and `event-script` (736) panels were still on pending branches. After merging `v1/15`, `v1/16` and `v1/16-viewer-wiring`, this merged classification moves those two families to Partially supported: 17 families / 88,966 rows partial, 7 families / 7,658 rows unsupported. `battle-action` still has no main-window route and `event-script` routes only to the header preview, so neither is fully hosted or exported.

## Five coverage measures (v1/17 audit at audited head 24f2be7, with post-merge notes)

**Historical snapshot:** the five measures below record the v1/17 audit at audited head `24f2be7`; do not use them as current totals. Current reconciled totals are at the top of this document and in `viewer-export-closeout-2026-12-16.md`: preview 6 families / 3,428 rows, 8 / 83,107, 4 / 3,926, 9 / 13,570; export any verified 18 families / 89,653 rows = 86.179120%, no export evidence 9 / 14,378 = 13.820880%, full-family 8 / 6,328 = 6.082802%; verification 19 / 90,764 = 87.247071%; classification 4 / 3,295 proven, 15 / 92,775 partial, 8 / 7,961 no-viewer.

Each measure stands alone. Do not combine these measures into one percentage.

### Inventory coverage

- **104,031 / 104,031 rows = 100.000000%** of the universal inventory census rows; 27 / 27 resource families present.
- Inventory SHA-256: `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`. This says only that every census row is recorded, not that it is supported.

### Extraction coverage

- **104,031 / 104,031 census rows = 100.000000%** have reachable source bytes with SHA-256 verification.
- All 8,193 / 8,193 package containers opened; 89,044 package members accounted for.
- Extraction is a raw byte copy that preserves native asset identities/bytes; it is not converted preview/export.

### Preview coverage (real-data evidence, not every row rendered)

- **Full-resource-family preview proof: 3 resource families / 3,289 rows = 3.161558% of 104,031 rows** (texture 1,495; sprite 1,526; minimap 268). This is a recorded family-wide run measure, not a GUI visual pass and not the same as the stricter family status above: the ledger's proven family preview total is 2 families / 1,763 rows (texture + minimap), because sprite remains partial due to refused/missing rows.
- **Sample/partial preview proof: 11 resource families / 83,246 rows = 80.020379% of 104,031 rows** (model 8,822; text 49,041; animation 15,065; package 8,193; collision 1,178; map 667; font 25; movie 6; audio 3; cell 138; cell-animation 108).
- **Reachable real-data preview evidence total at audited head: 14 resource families / 86,535 rows = 83.181936%**. This is family-presence evidence; it does not mean every row in those families was individually previewed.
- **Headless-only, not reachable in the main window at audited head: 2 resource families / 2,179 rows = 2.094568%** (script 1,068; unknown 1,111). Post-merge: `v1/16-viewer-wiring` routes `script` and `unknown` `.bats` rows from All Files to the Scripts tab (`DqixScriptPreviewPanel`); 607 `unknown` rows still have no reader; no GUI view was checked.
- **No preview evidence at audited head: 11 resource families / 15,317 rows = 14.723496%** (texture-member 5,609; data-table 303; battle-action 1,011; event-script 736; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463). Post-merge: `battle-action` has a merged headless panel that is not routed; `event-script` has a merged panel routed only to a header preview; current family-level totals are 4 families / 3,295 rows proven, 15 / 92,775 partial, 8 / 7,961 no-viewer.
- Check at audited head: 3,289 + 83,246 + 2,179 + 15,317 = 104,031 rows (3 + 11 + 2 + 11 = 27 families).
- Non-gap view only (denominator 96,568 = 104,031 - 7,463 unreferenced rows): full-resource-family preview proof 3,289 / 96,568 = 3.405890%; reachable preview evidence 86,535 / 96,568 = 89.610430%. These are preview-only measures and do not claim full-row rendering.

### Export coverage (converted/standard output, excluding raw extraction)

- **Full-resource-family verified converted export: 1 resource family / 1,495 rows = 1.437072% of 104,031 rows** (texture; catalog run 2,226/2,226 PNG, 46,146 files; full inventory join closed).
- **Sample/partial verified converted export: 11 resource families / 84,829 rows = 81.542040% of 104,031 rows** (sprite 1,526; model 8,822; animation 15,065; text 49,041; package 8,193; map 667; font 25; movie 6; audio 3; collision 1,178; data-table 303).
- **Any verified converted export evidence: 12 resource families / 86,324 rows = 82.979112% of 104,031 rows.**
- **No converted export evidence: 15 resource families / 17,707 rows = 17.020888% of 104,031 rows** (texture-member 5,609; minimap 268; cell 138; cell-animation 108; script 1,068; battle-action 1,011; event-script 736; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).
- `data-table` is classified Export only: the CLI text exporter read 177/303 data-table occurrences and refused 126; it is not an integrated preview.
- Raw package/member extraction is counted under extraction, not as a converted export.

### Verification coverage (independent real-data check evidence)

- **Any real-data verification evidence: 17 resource families / 89,017 rows = 85.567763% of 104,031 rows** (texture 1,495; sprite 1,526; minimap 268; model 8,822; text 49,041; animation 15,065; package 8,193; collision 1,178; map 667; font 25; movie 6; audio 3; cell 138; cell-animation 108; script 1,068; unknown 1,111; data-table 303).
- **No independent verification evidence recorded: 10 resource families / 15,014 rows = 14.432237% of 104,031 rows.**
- Verification means a real-data independent check was recorded: SHA/byte equality, CSV/JSON readback, PNG decode, glTF parse, FFmpeg decode exit 0, collision validation, or ROM re-read. It is family-presence evidence, not a claim that all 89,017 rows were verified individually.
- Data-table verification belongs to the CLI exporter scope (303 occurrences walked; 177 read, 126 refused; 6,245 ROM rows re-read matched); it is not GUI verification.
- External dependencies and evidence gaps from the v1/17 audit are recorded in `missing-functionality-2026-12-16.md` and `export-verification-2026-12-16.md`: FFmpeg 4.4+ (pinned SHA-256 `6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d`), Apicula build 3d4e91e (pinned SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`), Windows/.NET Framework/PowerShell 5.1, and the user ROM. No GUI screen was viewed in the audit; preview evidence is headless output/log evidence. The scratch-workspace font checkpoint pin mismatch and startup-bound area-helper hash block are open defects/probe limits.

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

Row-level `no-viewer` also includes 620 rows inside partial families: `script`/DAT 13 and `unknown/unknown` 607 (603 named no-panel rows plus 4 `pack_lv5` fi/fd font-bank rows routed to `Game fonts`). Those rows are not separate families. `script` and `unknown` `.bats` are routed by All Files to the Scripts tab (hosted `DqixScriptPreviewPanel`); 13 DAT and the 603 no-panel unknown rows keep named no-panel reasons.

## Gaps stopping 100% proven preview coverage

1. All Files dispatch now routes 14 viewer targets across 27 families (88,932 viewer targets; 85.49% of all 104,031 rows and 92.09% of non-gap 96,568 rows; see `all-files-routing-audit-2026-12-16.md`); remaining 15,099 rows have named no-panel reasons (14.51% of all 104,031 rows; 7.91% of non-gap 96,568 rows). Routing is not viewer loading; broken associations are listed in `all-files-broken-viewer-associations-2026-12-16.md`.
2. `unreferenced` 7,463 rows are gap records, not assets; they cannot be previewed and must be excluded from a previewable-asset denominator.
3. No reader/viewer: data-table 303, effect-table 107, screen-layer 38, sound-defines 4, minimap-manifest 3, plus platform code 42 / ROM banner 1 and 7,463 unreferenced gap rows. `script` 1,068 (1,055 routed to Scripts, 13 DAT refused) and `unknown` 1,111 (504 `.bats` routed to Scripts, 4 `pack_lv5` fi/fd banks routed to `Game fonts`, 603 named no-panel) are routed; `event-script` 736 and `battle-action` 1,011 route to their full panels hosted in the main window on `v1/20-host-battle-and-event-viewers`.
4. Remaining family preview limits: sprite has current 1,526/1,526 pass, 0 refused (old 37 wide-v4 failure rows are now PASS historical admitted entries in resource-failures.csv covered by the 49-hash approval, 0 FAIL in that class; no GUI visual review), model (first frame unmeasured), animation (no frame preview in AnimationsPage), text (no preview run; 795 refused; Gameplay grid misses package members), texture-member (no run), package (only 3 probe packages, 472 refused), collision (direct per-file preview missing), map (BMBL not previewed; Maps tab is OBG), font (25/25 OpenMes previews recorded on consistent ws-a2; old 3/25 was blocked scratch-workspace state), movie (in-app playback untested), audio (3/3 archives for one sequence each; playback only bgm.sdat), cell/cell-animation (3 banks proved; All Files association on v1/19: 246/246 static would-load by `TEXTURE_2D/files.csv` join and validated pairing, 0 refused, not runtime-verified; the prior 78 broken / 168 would-load counts are superseded).
5. Maps tab shows 268 OBG minimap sources, not 667 BMBL map rows; collision view is hosted only as a layer inside the 3D area viewer.
6. Inventory/catalog denominators differ (model 8,822 vs 13,105; etc.). Texture join is resolved by v1/23: 1,495 inventory rows vs 2,226 catalog rows = 1,492 source + 734 derived, 0 unmatched (see named-limits register). Other families still need a per-row join before claiming row-level 100%.

## Defects found (with evidence)

1. **All Files Open in viewer routing gap and `.mes` misroute** (`src/DqixDesktop/DqixTextureViewer.cs` `OpenMember` / `DispatchMemberFile`, owned by v1/06). `OpenMember` keeps `row.ResourceCategory` only for model/animation/audio/sequence/text, otherwise replaces it with `DqixResourceCatalog.FamilyOf(OriginalFilename)`. `DqixFamilyMap.ByName` maps `.mes` to `text` (line 3753), so 25 font MES rows go to Text instead of Fonts. Texture, sprite, map, package, movie, cell, collision, minimap, data-table, script return no panel. Handoff required.
2. **Gameplay typed grid truncated to 400 rows and excludes package text members** (`DqixGameplayData.cs`). Real `-GameplayProbe` on scratch workspace: `tables 110; rows 6451; unknown 0; refused 0`, then old exe printed `grid 400 row(s); 6451 typed row(s)... Gameplay rows: 400 of 6451 loaded`. `LoadDirectoryAsync` called `ShowRows(read, 400)`. **Fixed in this branch:** calls `ShowRows(read, 0)` so the existing 20,000 cap applies. Package text tables are still missing from this grid (TextBrowser reads them via `LoadTextMembers`); handoff needed.
3. **Audio duplicate leaf-name selection** (`DqixAudioBrowser.OpenFile`). It selected by `SelectEntry(Path.GetFileName(full))`, so two rows with the same leaf name selected the first row. **Fixed:** selects the row whose full path matches, with filename fallback.
4. **Audio misleading SDAT status** (`DqixAudioBrowser.AddFile`). SDAT rows said "playback requires an approved decoder" while the panel decodes and plays SDAT streams/samples/sequences (proved by `-FamilyProbe audio` and Test-DqixAudioBrowser). **Fixed:** SDAT rows now say "SDAT archive; select a stream, sample or sequence in the lower list to play or export."
5. **Stale capability ledger counts** (`DqixAllFilesBrowser.cs`, owned by All Files/v1/06): texture 2,226, sprite 1,526, text 22,736, cell/cell-animation preview 0, minimap 268/0, collision 1,178/0 are out of date versus current evidence (sprite 1,526/1,526 pass, 0 current refusals; minimap 268 OBG render; cell/animation 3 banks; collision 1,178 validated). Handoff.
6. **No direct collision preview** (`DqixCollisionView.cs` used by Test-DqixCollision; app host is the collision checkbox/export inside `DqixAreaScenes.cs` 3D area view). No per-file route from All Files.
7. **AnimationsPage has no visual frame preview**; it lists decoded clips and exports clip JSON. 15,065 animation rows remain partial.
8. **Font probe blocked on scratch workspace**: `-FamilyProbe font` exit 2, "The checkpoint binds no font package. The font stage receipt differs from its checkpoint pin." This is prepared-workspace state, not an app crash. Font proof is 25/25 OpenMes previews on consistent `ws-a2` (Agent 2 closeout) and v1/21 exported all 539 glyph entries; the old 3/25 figure is superseded, and the stale `dqix-ws-nops2` checkpoint still needs re-preparation.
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
- Real-data route audit: **1,011/1,011 battle-action rows -> `Battle actions`; 736/736 event-script rows -> `Event scripts`**; 0 empty outcomes. The 13 script/DAT refusals keep their exact reason. On this base `title_gyalel.stb` already parses (21 instructions, 1 section) after v1/16; there are no refused event-script rows. Routing totals were later updated by v1/21 (see below).
- Headless hosting check on the compiled desktop DLL: real battle-action and event-script sample rows opened into the panels; list row counts matched decoded records/instructions; export-preview actions wrote 512x320 PNG files. The main-window Export current preview control is enabled on these tabs and uses the same `DqixPreviewExport` path. Full family reader probes remain v1/15 (1,011/1,011 parsed) and v1/16 (736/736 parsed).
- Texture member/format refusal spot check: `fat:1475!34!0` (BCFG `eb0000.bcfg`), `fat:41!2` (BNSC `bg_bt.bnsc`) and `fat:41!1` (BNCL `bg_bt.bncl`) have 0 matches in `TEXTURE_LIBRARY/occurrences.csv`, `assets.csv` and review CSVs; `TEXTURE_2D/files.csv` has only unresolved / `Kind=SCRN` / `Kind=PALT` rows. The 5,130 member/format refusals are genuine limits, not a wrong join or lookup path.
- Headless verified only; real window layout, tab behaviour and list scrolling still need a real window look.

## Branch v1/21-no-panel-evidence-audit update (2026-12-16)

- Base `f35dca9`; the four prepared `pack_lv5` fi/fd font-bank rows (`fi_s7.bin`, `fd_s7.bin`, `fi_me.bin`, `fd_me.bin`) now route to the existing `Game fonts` viewer. Headless proof opened all four with the expected bank (`me` 242 glyphs, `s7` 245 glyphs); a real-window look is still needed. See `docs/workbench/all-files-no-panel-audit-2026-12-16.md`.
- Current routing totals: **88,932 viewer targets** (85.49% of all 104,031 rows; 92.09% of non-gap 96,568 rows) and **15,099 named no-panel outcomes** (14.51% of all 104,031 rows; 7.91% of non-gap 96,568 rows), across 14 viewer targets with 0 empty outcomes. Non-gap no-panel rows are 7,636 (15,099 minus the 7,463 unreferenced gap rows).
- Reconciliation with Agent 2 coverage docs (updated by v1/22): export totals are 18 families / 89,653 rows = 86.179120% any verified converted export; 9 families / 14,378 rows = 13.820880% no converted export evidence; font full asset 539 entries; data-table text 224/303 pass, 79 named refusals, 0 fail; model 8,821/8,822 pass, 1 named refusal. The routing, broken-association, no-panel, closeout, verification and matrix docs carry these same routing and export numbers.

## Time split (approximate, whole audit branch)

- Recon/worktree/inventory parsing: 15%
- Source and docs review: 30%
- Headless probes/tests: 25%
- Code fixes and compile checks: 10%
- Audit matrix, handoff, commit: 20%

## v1/18 viewer export closeout update (2026-12-16)

See `docs/workbench/viewer-export-closeout-2026-12-16.md` for the closeout evidence and the
updated five separate measures. Summary: exports added and real-data verified for minimap, cell,
cell-animation, collision, script, battle-action, event-script, and animation frames (PNG/JPEG);
font startup binding and 25/25 `font*.mes` rows proven on a consistent prepared workspace;
matrix CSV evidence/gap text updated. Fully supported remains texture only (1,495 rows).

## v1/19 export full-row verification update (2026-12-16)

- Full-row evidence: `docs/workbench/export-full-row-verification-2026-12-16.md` and
  `docs/workbench/export-full-row-manifest-2026-12-16.tsv` (6,026 rows).
- Full-resource-family verified converted export: 6 families / 6,214 rows (texture, minimap,
  sprite, collision, battle-action, event-script). Named refusals are not passes: script
  1,055/1,068 (13 DAT refused), cell 120/130 packages (10 refused, plus 5 second NCER banks
  not exported); animation is a 100-clip sample; movie/audio are samples or one sequence.
- Directive classification in `viewer-export-closeout-2026-12-16.md` section 4: Fully supported
  3 families / 3,289 rows (texture 1,495; minimap 268; sprite 1,526). The older classification
  table above is retained as the v1/17 audit snapshot.

## v1/22 correction (2026-12-16)

Branch `v1/22-export-refusal-review-and-gate-evidence` from `84a4144`.

- Corrected the family-level and row-level measures after the v1/20 fully supported classification and the v1/22 matrix status reconciliation: 4 families / 3,295 rows proven (texture, minimap, sprite, movie); 15 families / 92,775 rows partial; 8 families / 7,961 rows no-viewer. Row-level CSV sums: proven 3,295; partial 92,155; no-viewer 8,581 (all total 104,031). Percentages above name their denominator (104,031 all rows; 96,568 non-gap rows after removing 7,463 unreferenced gap rows).
- Corrected the non-gap no-viewer percentage: 7,961 no-viewer rows include 7,463 unreferenced gap rows, so the non-gap no-viewer count is 498 / 96,568 = 0.515699%. The old text paired 0.52% with 7,961 rows and the wrong denominator.
- Data-table row updated after v1/22 refusal review: 303 rows, 224 pass, 79 named refusals, 0 fail; the 5 byte-identical `itemexpl` copies in `iteminfo_*.gp2` now pass. See `docs/workbench/release-gate-export-evidence-2026-12-16.md`.
- Other evidence rows in the historical family matrix above are retained as originally recorded; the current per-format evidence and gaps are in `docs/workbench/viewer-coverage-matrix-2026-12-16.csv`.

## v1/23 texture manifest and limits register update (2026-12-16)

Branch `v1/23-texture-export-manifest-and-limits` from `c23ac96`.

- Texture per-row manifest created: `docs/workbench/export-texture-full-manifest-2026-12-16.tsv` (1,495 rows, 507,058 bytes, SHA-256 `0297b216b40cc205d0eaa3ecce123c580867a9114d66a4f520e4c6c98f0fea68`): 1,495/1,495 inventory rows pass, 0 refused; 23,585 PNG rows, 29,155,522 bytes row sum. Catalog accounting: 1,492/1,492 source rows (23,452 PNG, 28,995,513 B) + 734/734 derived rows (22,694 PNG, 28,594,775 B) = 2,226/2,226 pass, 0 refused, 46,146 PNG, 57,590,288 B, matching the 2026-12-11 run. Exact join: 5,545 inventory-to-source pairs, 0 unmatched inventory, 0 unmatched source, 0 derived rows without a parent; `texture-inventory-join-2026-12-16.csv` (311,540 bytes, SHA-256 `657729873a981baf3f7a8f22cebac7d774bba69c6bdfd49f31d8953d903a759a`) now has `catalog_decoded_ids` populated (737 rows, 769 links to 734 derived rows).
- Matrix texture and sprite rows updated to current evidence. The texture gap "needs per-row join" is closed; sprite current refusals are 0/1,526 and the old 37 failure rows are covered by the approval (37/37 hashes in the 49-hash list).
- `docs/workbench/named-limits-register-2026-12-16.md` created: reconciles 104,031 rows, 122 unique export refusals, data-table 79 (61 numeric typed-covered + 18 text-layout), 5 no-viewer families / 455 rows, row-level no-viewer 8,581, cell-animation 14 extra sequences, audio 3 of 1,982 sequences, and texture/sprite limits. Counts total to the current CSV and evidence docs.
- Measured: 1,340 unique texture decode files exported in 219,027 ms wall (8 threads), 0 refused, 22,843 PNG, 28,425,372 bytes.
