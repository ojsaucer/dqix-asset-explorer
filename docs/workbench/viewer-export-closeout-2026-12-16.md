# Viewer export closeout, 2026-12-16 (v1/18, updated by v1/19, v1/20, v1/21, v1/22 and v1/23)

Branch `v1/18-viewer-export-closeout` from `gitlab-dqix/release/v1.0-integration` head
`2e1ce88`. Feature freeze: no new family decoders; no edits to `DqixTextureViewer.cs`,
`DqixAllFilesBrowser.cs`, `AllFilesPage.cs`, `DqixCensusRules.cs`; no exe build/package;
no `accept:release`; no tag move. No GUI screen was viewed; all evidence is real-data
headless API/startup proof.

## 1. Exports added (real-data proof)

| Family | Public export method | Real sample | Result |
| --- | --- | --- | --- |
| minimap | `DqixViewerExports.ExportMinimap` (`DqixGameplayData.cs`) | `barhp.obg` | 32x8 PNG, 135 B, SHA `40f7efd3b4cf85928befc88688596a5cdb61b9621bd06510cdce4a0b6e287a7b` |
| minimap | same | `barmp.obg` | 32x8 PNG, 135 B, SHA `0e914fd40bc59c641b8a44c451b4baf47a55e36bb4a1652f22aa032e7d639036` |
| minimap | same | `C01M0001` OBG | 200x248 PNG, 26,558 B, SHA `e3beb3b873940cf872ee02616880dd8d09df5f63866048bcf6439ddb5118bc69` |
| cell / cell-animation | `DqixViewerExports.ExportCellFrame` | `d0000069` `inst_obj` frame 0 (NANR) | 16x16 PNG, 270 B, SHA `331fc5b11dd88d554c585193371854d9f5a7adabb3b4bb44acc0bcd31ab23092` |
| cell (static) | same + `DqixNitroCellView.ShowCell(0)` | same package, no NANR path | 16x16 PNG, 270 B, SHA `331fc5b11dd88d554c585193371854d9f5a7adabb3b4bb44acc0bcd31ab23092` |
| collision | `DqixViewerExports.ExportCollision` | `C01A0000.col2` | 640x480 PNG, 20,498 B, SHA `d844046d9200b13b12ff753e78977b7eee15995ea915e52e75e8a8d6838f8366` |
| script | `DqixScriptPreviewPanel.ExportDisplayed` / `DqixScriptPreview.ExportTableBitmap` | `B01M0500.bmdj` | 23 rows; 900x600 PNG, 24,113 B, SHA `c178d38fa2038f16fac7a34467222082c721c469beb7535a4bc84a8a81cb1431` |
| battle-action | `DqixBattleActionPreviewPanel.ExportDisplayed` / `DqixBattleActionPreview.ExportTableBitmap` | `sp253.bact` | 25 rows; 900x600 PNG, 20,658 B, SHA `10fa92ec065faacdf2e7bdb2278d84e5152a6fce363269f9b4d389ec972a146f` |
| event-script | `DqixEventScriptPreviewPanel.ExportDisplayed` / `DqixEventScriptPreview.ExportTableBitmap` | `ev01130.stb` | 329 code rows; 900x600 PNG, 52,024 B, SHA `1230b9d2a149adaec5d89f0f50e8564985696587673e5e4747adbe04441ebdda` |
| animation | `AnimationsPage.ExportDisplayedFrame` / `DqixAnimationFrameExport` | `eb0000.nsbca` frame 1 (posed on `eb0000.nsbmd`) | 160x120 PNG, 1,378 B, SHA `1ce929a737564000642c0314f367040ef4cf98234780c60ed7e259b44b3e0ecc`, exact readback; JPEG 7,343 B, SHA `69ff262dbdb459023e8ffc91d7ed90d3207ddb96899c6427ce690fe9d3c8b101`, mean error 0.704097 (limit 4.0) |

`DqixPreviewExport.ExportStill` now reloads every exported PNG and compares every pixel to the
saved bitmap; `ExportTableBitmap` methods feed the same decoded preview used by the panel.
Each `StillResult` was checked for file existence, byte size, SHA-256, PNG decode, and
dimensions matching the preview. Protected roots were passed to every export.

## 1.1 v1/21 export updates (real-data proof)

- Font: full font-asset export via `DqixFontLibrary.Export(allIds,parent)` on ws-a2: 539 entries, 537 PNG masks (74,458 B, 498 distinct PNG SHA-256), 2 metadata-only, wall 61,285 ms; manifest `docs/workbench/export-font-full-manifest-2026-12-16.tsv`.
- Data-table text export: v1/21 rerun fixed the CLI and got 303 rows attempted, 219 pass, 84 named refusals, 0 fail; v1/22 reviewed all refusal groups and fixed the 5 duplicate `itemexpl` copies in `iteminfo_*.gp2` (byte-identical to canonical copies, same proved framing). Final v1/22 rerun: **303 rows attempted, 224 pass, 79 named refusals, 0 fail**; 39,201 strings, 1,834,439 bytes; 42/42 sampled strings matched; 28,150/28,150 rows re-read from ROM over 46 members; itemexpl 11,780/11,780 joined; wall 11,455 ms; manifest `docs/workbench/export-data-table-manifest-2026-12-16.tsv`. Remaining 79 refusals: 51 itemdt numeric, 10 itemplace2/itemdrop2 numeric, 5 mon_list, 5 mon_data, 5 enchab, 1 mon_btldata, 1 mons_info2, 1 verinfo. Details: `docs/workbench/release-gate-export-evidence-2026-12-16.md`.
- Model glTF export: 8,822 rows attempted, 8,821 pass, 1 named refusal, 0 fail; 8,715 distinct glTF SHA-256; 238,179,103 glTF+bin bytes; chunk loop wall sum 3,230,059 ms; manifest `docs/workbench/export-model-full-manifest-2026-12-16.tsv`. Model preview first-frame is still not measured.

## 2. Font startup checkpoint pin

- Root cause: `dqix-ws-nops2/a5bbe96f69256d97/b-7cba6c682658` is a mixed/stale workspace.
  Its checkpoint pins fonts manifest `03EB131E...` and receipt `02F40E25...`, but the actual
  `FONT_MASK_LIBRARY/manifest.json` is `401C1F5D...` and `stage-fonts.json` is `6A536EB7...`.
  Its font stage fingerprint (`a1cc36...`) also differs from the symbols/checkpoint binding.
- On a consistent prepared workspace (`v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`,
  read-only), `Initialize-DqixViewerStartup.ps1` completed: fonts=539, symbols=53,
  `FontManifestSHA256=401C1F5D...`.
- `DqixFontBrowser` with that startup result opened **25/25** `font*.mes` rows through
  `OpenMes`; 24 rows have glyphs and `font12eventP.mes` is a valid 16-byte empty table (0 glyphs,
  status text says no glyph keys/masks; `MesPreviewReady` is true). `SelectMesGlyph(0)` passed on
  all rows with glyphs.
- The product guard correctly refuses the stale scratch workspace. Repair is to re-run the
  preparation/checkpoint stage (or use a consistent prepared workspace); no bypass was added.
  All Files routes `.mes` rows to `Fonts` (Agent 1 routing audit); the four `pack_lv5` fi/fd font-bank rows route to `Game fonts`.
- Startup helper list now includes `DqixCollisionView.cs` so `DqixGameplayData.cs` export code
  compiles on the normal launcher path.

## 3. Five separate coverage measures (updated by v1/20 gap closure and v1/21, denominators explicit)

Census inventory: 104,031 rows / 27 families. Non-gap denominator: 96,568 rows
(104,031 - 7,463 unreferenced). Measures are never combined; skipped or refused rows are
never passes. Full-row evidence is in
`docs/workbench/export-full-row-manifest-2026-12-16.tsv`,
`docs/workbench/export-gap-closure-manifest-2026-12-16.tsv` (15,320 rows), the v1/21 manifests, and
`docs/workbench/export-full-row-verification-2026-12-16.md`.

### 3.1 Inventory coverage
- 104,031 / 104,031 census rows = 100.000000%; 27 / 27 resource families.
- Inventory SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`.

### 3.2 Extraction coverage
- 104,031 / 104,031 census rows = 100.000000% have reachable source bytes with SHA-256.
- 8,193 / 8,193 package containers opened. Raw extraction is not converted export.

### 3.3 Preview coverage (family-presence real-data evidence)
- Full-resource-family preview proof: **6 families / 3,428 rows = 3.295172% of 104,031**
  (texture 1,495; sprite 1,526; minimap 268; font 25; cell-animation 108; movie 6).
  Non-gap view: 3,428 / 96,568 = 3.549830%.
- Sample/partial preview proof: **8 families / 83,107 rows = 79.886765% of 104,031**
  (model 8,822; text 49,041; animation 15,065; package 8,193; collision 1,178; map 667;
  audio 3; cell 138).
- Headless-only (panel exists, not reachable in main window): **4 families / 3,926 rows =
  3.773875% of 104,031** (script 1,068; unknown 1,111; battle-action 1,011; event-script 736).
- No preview evidence: **9 families / 13,570 rows = 13.044189% of 104,031**
  (texture-member 5,609; data-table 303; effect-table 107; screen-layer 38; sound-defines 4;
  minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).
- Sum check: 3,428 + 83,107 + 3,926 + 13,570 = 104,031 rows; 6 + 8 + 4 + 9 = 27 families.

### 3.4 Export coverage (converted/standard output, excluding raw extraction)
- Full-resource-family verified converted export: **8 families / 6,328 rows = 6.082802% of
  104,031** (texture 1,495; minimap 268; sprite 1,526; collision 1,178; battle-action 1,011;
  event-script 736; cell-animation 108; movie 6). Non-gap view: 6,328 / 96,568 = 6.552895%.
  Every row in these eight families has a verified converted output. animation
  (15,046/15,065; 19 refused), cell (128/138; 10 refused), script (1,055/1,068; 13 refused),
  audio (one complete sequence per archive), font (full 539 glyph entries exported; preview 25/25), model (8,821/8,822 pass; 1 named refusal), and data-table (224/303 pass; 79 named refusals) are not counted as full-family.
- Any verified converted export evidence: **18 families / 89,653 rows = 86.179120% of 104,031** (same 18 families as v1/18-v1/20; data-table was already in these 18 families; v1/21-v1/22 full-row passes strengthen model, font and data-table evidence without adding a family).
- No converted export evidence: **9 families / 14,378 rows = 13.820880% of 104,031** (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).

### 3.5 Verification coverage (independent real-data check evidence)
- Any real-data verification evidence: **19 families / 90,764 rows = 87.247071% of 104,031**.
- No independent verification evidence recorded: **8 families / 13,267 rows = 12.752929% of
  104,031** (texture-member, effect-table, screen-layer, sound-defines, minimap-manifest,
  code, rom-region, unreferenced).
- Verification is family-presence evidence, not a claim that every row in the family was
  individually verified; row-level evidence is in the manifests.

### 3.6 All Files routing coverage (Agent 1 routing audit, 2026-12-16)
- Viewer targets: **88,932 rows = 85.49% of all 104,031 rows; 92.09% of non-gap 96,568 rows**, across 14 viewer targets (including `Game fonts` for the four `pack_lv5` fi/fd font-bank rows).
- Named no-panel outcomes: **15,099 rows = 14.51% of all 104,031 rows; 7.91% of non-gap 96,568 rows**; 0 empty outcomes. Non-gap no-panel rows are 7,636 rows (15,099 minus the 7,463 unreferenced gap rows).
- Routing is not preview coverage; the preview and export measures in 3.1-3.5 stay separate. Source: `docs/workbench/all-files-routing-audit-2026-12-16.md`.

## 4. Classification change

- Fully supported (v1/20): **4 families / 3,295 rows = 3.167325% of 104,031**
  (texture 1,495; minimap 268; sprite 1,526; movie 6). Preview and export are verified for
  every row of these families and the viewer host is a main application tab. Movie was added
  after v1/20 verified in-app preview 6/6 and MP4 export 6/6; no GUI screen was viewed.
- Partially supported: all other families with a viewer/panel; exact limits are in the
  matrix. cell-animation is 108/108 rows preview/export verified but stays Partially
  supported because the export button/All Files route needs v1/06 wiring and 14 rows have
  extra sequences not exported. cell is 128/138 with 10 named refusals (all 5 second NCER
  banks pass). animation is 15,046/15,065 with 19 named refusals and no main-window
  frame-export button. battle-action (1,011/1,011), event-script (736/736), and collision
  (1,178/1,178) have full-row export passes but their routing limits remain. script
  (1,055/1,068) has 13 named refusals. audio has one complete sequence per archive and
  playback proof only on `bgm.sdat`. font preview is 25/25, export is the full 539-entry glyph asset (537 PNGs, 2 metadata-only); font stays Partial for stale workspace checkpoint repair and real-window/per-row load verification. model export is 8,821/8,822 with 1 named refusal and preview first-frame still unmeasured; data-table text export is 224/303 with 79 named refusals and no dedicated viewer; v1/24 typed numeric proof adds 19 pass / 42 named refusals across 61 numeric rows, kept separate from text.
  No skipped or refused row is counted as a pass.

## 5. Remaining items (not done in this round)

- v1/06 wiring: export buttons or All Files export path for scripts, battle-action,
  event-script, collision, cell/cell-animation, animation frame PNG, movie/cell routes;
  `.mes` route to Fonts; panel routing.
- Current named export refusals: 122 unique rows = data-table 79 (61 numeric rows covered
  by typed export, stated separately; 18 text-layout rows), model 1, animation 19 (14 BTA0
  frame count, 5 BTP0 no pattern tracks), cell 10 (5 affine, 5 empty static cell 0),
  script 13 DAT; 0 in texture, sprite, cell-animation, movie, audio, minimap,
  battle-action, event-script, collision, font. See `named-limits-register-2026-12-16.md`.
- cell-animation extra sequences in 14 rows not exported (122 sequences total; 531 frames
  of first valid sequence exported).
- Audio: one complete sequence per archive, not all 1,982 sequences; playback not
  re-proved on `se_btl`/`se_norm`.
- v1/21-v1/22 closed font full-asset export (539 entries), data-table text export (224/303 pass, 79 named refusals) and model full-row export (8,821/8,822 pass, 1 named refusal). Data-table remaining refusals: 51 itemdt numeric, 10 itemplace2/itemdrop2 numeric, 5 mon_list, 5 mon_data, 5 enchab, 1 mon_btldata, 1 mons_info2, 1 verinfo. Larger Partial families still for Master: text (49,041) needs v1/06 `LoadWorkspaceAsync` routing; model preview first-frame still needs window/fresh exe look; package (8,193: GPC-only DqixPackage; NARC/PAC/CountOffset need wiring), texture-member (5,609: BCFG 3,778 need new decoder) and map (667: BMBL preview outside viewer/export files).
- Stale `dqix-ws-nops2` workspace checkpoint must be re-prepared (read-only evidence was
  taken from consistent `ws-a2`).
- GUI visual review not performed.
- `Test-DqixSpritePreview` is still blocked by the external `Sprites.md` research file.

## v1/23 texture manifest and limits register update (2026-12-16)

Branch `v1/23-texture-export-manifest-and-limits` from `c23ac96`.

- Texture per-row manifest created: `docs/workbench/export-texture-full-manifest-2026-12-16.tsv` (1,495 rows, 507,058 bytes, SHA-256 `0297b216b40cc205d0eaa3ecce123c580867a9114d66a4f520e4c6c98f0fea68`): 1,495/1,495 inventory rows pass, 0 refused; 23,585 PNG rows, 29,155,522 bytes row sum. Catalog accounting: 1,492/1,492 source rows (23,452 PNG, 28,995,513 B) + 734/734 derived rows (22,694 PNG, 28,594,775 B) = 2,226/2,226 pass, 0 refused, 46,146 PNG, 57,590,288 B, matching the 2026-12-11 run. Exact join: 5,545 inventory-to-source pairs, 0 unmatched inventory, 0 unmatched source, 0 derived rows without a parent; `texture-inventory-join-2026-12-16.csv` (311,540 bytes, SHA-256 `657729873a981baf3f7a8f22cebac7d774bba69c6bdfd49f31d8953d903a759a`) now has `catalog_decoded_ids` populated (737 rows, 769 links to 734 derived rows).
- Matrix texture and sprite rows updated to current evidence. The texture gap "needs per-row join" is closed; sprite current refusals are 0/1,526 and the old 37 failure rows are covered by the approval (37/37 hashes in the 49-hash list).
- `docs/workbench/named-limits-register-2026-12-16.md` created: reconciles 104,031 rows, 122 unique export refusals, data-table 79 (61 numeric typed-covered + 18 text-layout), 5 no-viewer families / 455 rows, row-level no-viewer 8,581, cell-animation 14 extra sequences, audio 3 of 1,982 sequences, and texture/sprite limits. Counts total to the current CSV and evidence docs.
- Measured: 1,340 unique texture decode files exported in 219,027 ms wall (8 threads), 0 refused, 22,843 PNG, 28,425,372 bytes.

## v1/24 typed numeric proof and gap verdicts update (2026-12-16)

Branch `v1/24-typed-export-and-gap-verdicts` from `e8453b7`; no code changes.

- Typed numeric data-table proof: 61 rows, 37,098 bytes, SHA-256 `68462dc95ca75ce5d2379e51721c30d6218cc0cb550a9e4d5ab0cefd5fdae8a6`; **19 pass / 42 named refusals**, kept separate from text export (303 attempted, 224 pass, 79 named refusals, 0 fail). No typed pass is counted as a text pass.
- `docs/workbench/export-no-evidence-family-verdicts-2026-12-16.md` gives one-line verdicts and closure paths for the 9 families / 14,378 rows with no converted export evidence.
- `docs/workbench/resource-failures.csv` changed 37 `SPRITE-LANGUAGE-ADMITTED-WIDE-V4` rows from FAIL to PASS historical admitted entries; 0 FAIL rows remain in that class.
- Coverage totals are unchanged: any verified converted export 18 families / 89,653 rows = 86.179120%; no converted export evidence 9 families / 14,378 rows = 13.820880%; full-resource-family export 8 families / 6,328 rows = 6.082802%; real-data verification 19 families / 90,764 rows = 87.247071%. Box 5 stays open; no exe build, no `accept:release`, no tag move.
