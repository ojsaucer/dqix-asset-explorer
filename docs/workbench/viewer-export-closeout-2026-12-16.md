# Viewer export closeout, 2026-12-16 (v1/18)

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
  `.mes` routing from All Files to Text remains v1/06 handoff.
- Startup helper list now includes `DqixCollisionView.cs` so `DqixGameplayData.cs` export code
  compiles on the normal launcher path.

## 3. Five separate coverage measures (updated by v1/19 full-row pass, denominators explicit)

Census inventory: 104,031 rows / 27 families. Non-gap denominator: 96,568 rows
(104,031 - 7,463 unreferenced). Measures are never combined; skipped or refused rows are
never passes. Full-row evidence is in
`docs/workbench/export-full-row-manifest-2026-12-16.tsv` and
`docs/workbench/export-full-row-verification-2026-12-16.md`.

### 3.1 Inventory coverage
- 104,031 / 104,031 census rows = 100.000000%; 27 / 27 resource families.
- Inventory SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`.

### 3.2 Extraction coverage
- 104,031 / 104,031 census rows = 100.000000% have reachable source bytes with SHA-256.
- 8,193 / 8,193 package containers opened. Raw extraction is not converted export.

### 3.3 Preview coverage (family-presence real-data evidence)
- Full-resource-family preview proof: **4 families / 3,314 rows = 3.185589% of 104,031**
  (texture 1,495; sprite 1,526; minimap 268; font 25). Non-gap view: 3,314 / 96,568 =
  3.431779%.
- Sample/partial preview proof: **10 families / 83,221 rows = 79.996347% of 104,031**
  (model 8,822; text 49,041; animation 15,065; package 8,193; collision 1,178; map 667;
  movie 6; audio 3; cell 138; cell-animation 108).
- Headless-only (panel exists, not reachable in main window): **4 families / 3,926 rows =
  3.773875% of 104,031** (script 1,068; unknown 1,111; battle-action 1,011; event-script 736).
- No preview evidence: **9 families / 13,570 rows = 13.044189% of 104,031**
  (texture-member 5,609; data-table 303; effect-table 107; screen-layer 38; sound-defines 4;
  minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).
- Sum check: 3,314 + 83,221 + 3,926 + 13,570 = 104,031 rows; 4 + 10 + 4 + 9 = 27 families.

### 3.4 Export coverage (converted/standard output, excluding raw extraction)
- Full-resource-family verified converted export: **6 families / 6,214 rows = 5.973220% of
  104,031** (texture 1,495; minimap 268; sprite 1,526; collision 1,178; battle-action 1,011;
  event-script 736). Non-gap view: 6,214 / 96,568 = 6.434844%. Every row in these six
  families passed the v1/19 full-row export pass. script (1,055/1,068; 13 named refusals),
  cell (120/130 packages; 10 named refusals), animation (100/15,065 sample), movie (export
  sample), and audio (one complete sequence per archive) are not counted as full-family.
- Any verified converted export evidence: **18 families / 89,653 rows = 86.179120% of
  104,031** (same 18 families as v1/18; full-row passes strengthen evidence, no new family).
- No converted export evidence: **9 families / 14,378 rows = 13.820880% of 104,031**
  (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4;
  minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).

### 3.5 Verification coverage (independent real-data check evidence)
- Any real-data verification evidence: **19 families / 90,764 rows = 87.247071% of 104,031**.
- No independent verification evidence recorded: **8 families / 13,267 rows = 12.752929% of
  104,031** (texture-member, effect-table, screen-layer, sound-defines, minimap-manifest,
  code, rom-region, unreferenced).
- Verification is family-presence evidence, not a claim that every row in the family was
  individually verified; v1/19 row-level evidence is in the combined manifest.

## 4. Classification change

- Fully supported (v1/19): **3 families / 3,289 rows = 3.161558% of 104,031**
  (texture 1,495; minimap 268; sprite 1,526): preview and export verified for every row
  and the viewer is usable from the main application tabs.
- Partially supported: all other families with a viewer/panel; exact limits are in the
  matrix. battle-action (1,011/1,011), event-script (736/736), and collision (1,178/1,178)
  have full-row export passes but remain Partially supported: battle-action and
  event-script panels are not routed in the main window (v1/06); collision has no direct
  per-file route (only the 3D area collision layer). script (1,055/1,068) and cell
  (120/130 packages) have named refusals; animation is a 100-clip sample; audio full WAV
  render covers one complete sequence per archive; movie export was not re-run on all 6.
- No skipped or refused row is counted as a pass.
## 5. Remaining items (not done in this round)

- Named non-full rows from v1/19: 13 script DAT refusals; 10 cell package refusals (5 affine,
  5 empty cell 0); 5 second NCER banks in 5 packages; animation 100/15,065 sample; movie MP4
  export not re-run on all 6; audio one complete sequence per archive, not all 1,982 sequences;
  audio playback not re-proved on se_btl/se_norm.
- v1/06 wiring: export buttons or All Files export path for the new methods; `.mes` route to
  Fonts; panel routing for script/battle-action/event-script; direct collision per-file route.
- Stale `dqix-ws-nops2` workspace checkpoint must be re-prepared (read-only evidence was taken
  from consistent `ws-a2`).
- GUI visual review not performed.
- `Test-DqixSpritePreview` is still blocked by the external `Sprites.md` research file.
