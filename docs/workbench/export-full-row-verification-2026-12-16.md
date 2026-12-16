# Export full-row verification, 2026-12-16 (v1/19)

Branch `v1/19-export-full-row-verification` from `5c2c1ac` (stacked on
`v1/18-viewer-export-closeout`). Feature freeze: no new family decoders; no edits to
`DqixTextureViewer.cs`, `DqixAllFilesBrowser.cs`, `AllFilesPage.cs`, `DqixCensusRules.cs`;
no exe build/package; no `accept:release`; no tag move. No GUI screen was viewed; all
results are real-data headless API results from the prepared workspace
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` (read-only).

Combined row manifest: `docs/workbench/export-full-row-manifest-2026-12-16.tsv`
(6,026 rows: 268 + 1,068 + 1,011 + 736 + 1,178 + 130 + 100 + 1,526 + 6 + 3).
Each `pass` row records output SHA-256 (or frame/source hash for movie/audio/sprite) and
bytes; each refusal records its named reason. Per-row PNG/TSV files and temporary runner
scripts live in `C:/Users/johnn/AppData/Local/Temp/dqix-v119/` and are not committed.

## 1. Full-row export passes

Every pass calls the reader/preview export method used by the viewer, writes PNG output,
reloads the PNG, and requires exact pixel equality (`DqixPreviewExport.ExportStill`
comparison; `DqixAnimationFrameExport.Export` for animation). A skipped/refused row is
never counted as a pass.

| Family | Inventory/scope rows | Pass | Refused | Fail | Distinct output SHA-256 | Total PNG bytes | Wall ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| minimap | 268 | 268 | 0 | 0 | 261 | 3,592,432 | 69,697 |
| script (BMDJ/BMMP/BMED/BPOS + DAT) | 1,068 | 1,055 | 13 | 0 | 1,053 | 19,148,271 | 322,327 |
| battle-action | 1,011 | 1,011 | 0 | 0 | 997 | 22,768,776 | 315,052 |
| event-script | 736 | 736 | 0 | 0 | 735 | 35,687,618 | 244,072 |
| collision (`.col2`) | 1,178 | 1,178 | 0 | 0 | 953 | 12,412,841 | 274,549 |
| cell / cell-animation packages | 130 packages | 120 | 10 | 0 | 30 | 46,461 | 31,197 |
| animation (real clip sample) | 100 clips | 100 | 0 | 0 | 93 | 279,121 | 79,238 |
| **Still/table subtotal** | **4,491 rows** | **4,468** | **23** | **0** | - | **93,935,520** | **1,336,132** |

Notes:
- minimap: `DqixViewerExports.ExportMinimap` on all 268 inventory OBG rows; barhp sample
  `40f7efd3...` matched v1/18 sample. All 268 outputs non-empty.
- script: all 1,068 rows; 1,055 parsed rows exported through
  `DqixScriptPreviewPanel.ExportDisplayed` (900x600 PNG, reload equal). The 13 refused
  rows are named and not passes: `p_500.dat` ... `p_508.dat`, `p_511.dat` ... `p_514.dat`
  (13 rows), reason for each: `raw: Declared scene count ... does not fit in 2417 bytes
  (largest fitting count 600).` 0 fail; 0 empty output.
- battle-action: all 1,011 rows through `DqixBattleActionPreviewPanel.ExportDisplayed`;
  0 refused/fail; output hashes match prior probe count 997 distinct.
- event-script: all 736 rows through `DqixEventScriptPreview.ExportTableBitmap`
  (same table export method used by the panel; 900x600 PNG); 0 refused/fail.
- collision: all 1,178 rows where `.col2` exists through
  `DqixViewerExports.ExportCollision` (640x480 PNG); 0 refused/fail.
- cell/cell-animation: scope is all 130 extracted `TEXTURE_2D/pac/d*` package directories
  that contain an NCER (135 NCER files total; 5 packages `d0007572`-`d0007576` contain two
  NCER banks; first bank per package was exported). 106 NANR files exist in 101 packages.
  Output key: `DqixViewerExports.ExportCellFrame` on the first cell/frame. 120 pass,
  0 fail; 10 named refusals: `d0007647`-`d0007651` (affine object not drawn, 5) and
  `d0007652`-`d0007656` (`No cell frame is displayed: Static cell 0 has no objects...`, 5).
  The shared 16x16 static cell output (`331fc5b1...`) accounts for 61 rows; 30 distinct
  PNG hashes in total. The 5 second NCER banks are not exported in this run.
- animation: 100 real `.nsbca` clips selected by sorted path (model-posed when a sibling
  model exists, otherwise channel-graph) through `DqixAnimationFrameExport.Export`; 100/100
  pass, 0 refused/fail, 93 distinct PNG hashes. This is a wider sample, not the full
  15,065 animation rows.

## 2. Cheap open verification gaps

- movie: all 6 `.mods` files through the in-app `DqixMoviePlayer.Play` (ffmpeg source);
  6/6 pass, 24 frames observed each, 256x192 PNG output each, wall sum 13,046 ms.
  Frame-24 PNG hashes: `TD_nouhin_DS_form` `8529dd58...`, `to_be_conteinued_A`
  `a5d34feb...`, `to_be_conteinued_B` `b0d25504...`, `xenlon_DR_henshu_DS`
  `0b0a2127...`, `xenlon_OP_A` `c2da3cde...`, `xenlon_OP_B` `a5d34feb...`.
  `to_be_conteinued_A` and `xenlon_OP_B` still showed uniform black at the 24-frame
  sample; longer probes reached non-uniform content at frame 147 (3 sampled colors, SHA
  `5b1956ca...`) and frame 69 (191 sampled colors, SHA `3c9218d5...`). All 6 have
  meaningful in-app frames; no GUI screen was viewed.
- audio: all 3 SDAT archives full WAV render/export through the existing exporter:
  - `bgm.sdat`: sequence 1, 70,509,440 B WAV, SHA
    `f20624313994da825ef3363e9e5b6e2683f6c93eda6e9bc07097f1f2779f561b`; rendered 8,792
    of 8,809 notes with bank 1; 17 unresolved (no key range), 1 unsupported instrument;
    1,075,884 of 1,075,885 ms at 32768 Hz (complete).
  - `se_btl.sdat`: sequence 0, 53,098 B WAV, SHA
    `d627ea06569bb6d9195390cffabab870356cf741b6ba521e3a6348b71345a1e8`; 4/4 notes,
    806/806 ms complete.
  - `se_norm.sdat`: sequence 0, 53,780 B WAV, SHA
    `a5beb6b1be3035f7d7db278e8a7de10fbe0c522d8a75af569d92d55eb173e5fe`; 4/4 notes,
    816/817 ms complete.
  Total wall sum 21,307 ms. One complete sequence per archive was rendered; not all
  1,982 archive sequences (82 + 1,081 + 819).
- sprite all-row pass: 1,526/1,526 rows pass, 0 refused, 0 fail; 4,592 frame PNGs written
  and decoded; 4,364 distinct frame PNG SHA-256; 1,466 distinct source SHA-256; wall
  227,481 ms (reported wall 236,638 ms). Wide-v4 approved rows are included. An initial
  run had 2 harness failures (`bt_combo_!_1.spr`, `bt_combo_!_2.spr`) because the harness
  split on `!` in the file name; resolving the member from `SourceContainer` fixed the
  harness and both rows passed. This was not a product defect.

## 3. Defects and product changes

- No crash, wrong-output, or silent-empty product export defect was found in the full
  passes after the sprite harness fix.
- Recorded limits/refusals: 13 script DAT rows (above) and 10 cell rows (5 affine object
  not drawn, 5 empty static cell 0). Each is a named refusal, not a pass. The 5 second
  NCER banks per package remain unexported.
- `DqixPreviewExport.cs`: `ExportStill` PNG reload pixel check now compares `LockBits`
  32bppARGB buffers in `PixelsEqual` instead of per-pixel `GetPixel`; same exact pixel
  check, same failure handling, error text `Preview PNG reload pixel mismatch.`. This was
  used by every v1/19 still export. No other product files changed.

## 4. Five separate coverage measures (updated only with measured counts)

Census inventory: 104,031 rows / 27 families. Non-gap denominator: 96,568 rows
(104,031 - 7,463 unreferenced). Measures are never combined; skipped rows are not passes.

### 4.1 Inventory coverage
- 104,031 / 104,031 census rows = 100.000000%; 27 / 27 families.
- Inventory SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`.

### 4.2 Extraction coverage
- 104,031 / 104,031 census rows = 100.000000% have reachable source bytes with SHA-256.
- 8,193 / 8,193 package containers opened. Raw extraction is not converted export.

### 4.3 Preview coverage (family-presence real-data evidence)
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

### 4.4 Export coverage (converted/standard output, excluding raw extraction)
- Full-resource-family verified converted export: **6 families / 6,214 rows = 5.973220% of
  104,031** (texture 1,495; minimap 268; sprite 1,526; collision 1,178; battle-action 1,011;
  event-script 736). Non-gap view: 6,214 / 96,568 = 6.434844%. Every row in these six
  families passed the full-row export pass; script (13 refused), cell (10 refused),
  animation (100/15,065 sample), movie, and audio are not counted here.
- Any verified converted export evidence: **18 families / 89,653 rows = 86.179120% of
  104,031** (same 18 families as v1/18; full-row passes strengthen evidence, no new family).
- No converted export evidence: **9 families / 14,378 rows = 13.820880% of 104,031**
  (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4;
  minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).

### 4.5 Verification coverage (independent real-data check evidence)
- Any real-data verification evidence: **19 families / 90,764 rows = 87.247071% of 104,031**.
- No independent verification evidence recorded: **8 families / 13,267 rows = 12.752929% of
  104,031** (texture-member, effect-table, screen-layer, sound-defines, minimap-manifest,
  code, rom-region, unreferenced).
- Verification is family-presence evidence, not a claim that every row in the family was
  individually verified; v1/19 row-level evidence is in the combined manifest.

## 5. Classification change

- Fully supported: **3 families / 3,289 rows = 3.161558% of 104,031** (texture 1,495;
  minimap 268; sprite 1,526). Preview and export are verified for every row of these
  families and the viewer is usable from the main application tabs.
- Partially supported: all other families with a viewer/panel; exact limits are in the
  matrix. battle-action (1,011/1,011), event-script (736/736), and collision (1,178/1,178)
  have full-row export passes, but remain Partially supported: battle-action and
  event-script panels are not routed in the main window (v1/06); collision has no direct
  per-file route (only the 3D area collision layer). script (1,055/1,068) and cell
  (120/130 packages) have named refusals; animation is a 100-clip sample; audio full WAV
  render covers one complete sequence per archive; movie export was not re-run on all 6.
- No skipped or refused row is counted as a pass.

## 6. Checks run

- `CompileAll2.ps1`: compile ok, exit 0.
- `Test-DqixGameplayData.ps1`: PASS 38 checks, exit 0.
- `Test-DqixAllFilesPage.ps1`: PASS 292 checks (synthetic gate fixture), exit 0.
- `Test-DqixTestRegistry.ps1`: PASS 2,973 checks, exit 0.
- `Test-DqixPreviewExport.ps1`: PASS 4x4 smoke test, exit 0.
- `Test-DqixPreviewExportGuards.ps1`: PASS 8 protected-path checks, exit 0.
- No exe build, no `accept:release`, no tag move, no GUI screen review.

## 7. Remaining limits

- v1/06 wiring: export buttons/All Files export path for new methods; panel routing for
  script/battle-action/event-script; direct collision per-file route; `.mes` route to Fonts.
- Non-full rows: 13 script DAT refusals; 10 cell package refusals (5 affine, 5 empty cell 0);
  5 second NCER banks in 5 packages; 15,065 animation rows not all run; movie MP4 export not
  re-run all 6; audio playback not re-proved on se_btl/se_norm and not all sequences.
- Stale `dqix-ws-nops2` workspace checkpoint still needs re-preparation.
