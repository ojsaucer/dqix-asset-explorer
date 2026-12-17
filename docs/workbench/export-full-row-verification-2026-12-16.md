# Export full-row verification, 2026-12-16 (v1/19, v1/20, v1/21, v1/22 and v1/23)

Branches `v1/19-export-full-row-verification` (commit `ad790f2`, from `5c2c1ac`), `v1/20-export-gap-closure` (from `ad790f2`) and `v1/21-export-defects-and-next-family` (from `4355eeb`), and `v1/22-export-refusal-review-and-gate-evidence` (from `84a4144`), and `v1/23-texture-export-manifest-and-limits` (from `c23ac96`). Feature freeze: no new family decoders; no
edits to `DqixTextureViewer.cs`, `DqixAllFilesBrowser.cs`, `AllFilesPage.cs`,
`DqixCensusRules.cs`; no exe build/package; no `accept:release`; no tag move. No GUI screen
was viewed; all results are real-data headless API results from the prepared workspace
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` (read-only).

Manifests:
- v1/19: `docs/workbench/export-full-row-manifest-2026-12-16.tsv` (6,026 rows: minimap,
  script, battle-action, event-script, collision, cell packages, 100-clip animation sample,
  1,526 sprite rows, 6 movie preview rows, 3 audio rows).
- v1/20: `docs/workbench/export-gap-closure-manifest-2026-12-16.tsv` (15,320 rows:
  animation 15,065, cell 138, cell-animation 108, movie MP4 6, audio 3).
- v1/21: `docs/workbench/export-font-full-manifest-2026-12-16.tsv` (539 font entries: 537 PNG masks and 2 metadata-only), `docs/workbench/export-data-table-manifest-2026-12-16.tsv` (303 rows: 219 pass, 84 named refusals, 0 fail at v1/21; updated by v1/22 to 224 pass, 79 named refusals, 0 fail) and `docs/workbench/export-model-full-manifest-2026-12-16.tsv` (8,822 rows: 8,821 pass, 1 named refusal, 0 fail).

A `pass` row records output SHA-256 and bytes. A refusal records its named reason and is
never counted as a pass. Temporary PNG/TSV files and harness scripts live under
`C:/Users/johnn/AppData/Local/Temp/dqix-v119/` and `.../dqix-v120/` and are not committed.

## 1. Full-row export passes

| Family | Rows attempted | Pass | Refused | Fail | Output hashes | Bytes | Wall ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| minimap (v1/19) | 268 | 268 | 0 | 0 | 261 PNG SHA | 3,592,432 | 69,697 |
| script (v1/19) | 1,068 | 1,055 | 13 | 0 | 1,053 PNG SHA | 19,148,271 | 322,327 |
| battle-action (v1/19) | 1,011 | 1,011 | 0 | 0 | 997 PNG SHA | 22,768,776 | 315,052 |
| event-script (v1/19) | 736 | 736 | 0 | 0 | 735 PNG SHA | 35,687,618 | 244,072 |
| collision (v1/19) | 1,178 | 1,178 | 0 | 0 | 953 PNG SHA | 12,412,841 | 274,549 |
| animation (v1/20, full) | 15,065 | 15,046 | 19 | 0 | 8,497 PNG SHA | 31,803,897 | 3,223,202 sum of 8 chunks |
| cell (v1/20, all NCER) | 138 | 128 | 10 | 0 | 32 PNG SHA | 48,904 | 19,487 row sum |
| cell-animation (v1/20, all NANR) | 108 | 108 | 0 | 0 | 48 frame PNG SHA | 136,524 (531 PNGs) | 50,379 row sum |
| movie MP4 (v1/20) | 6 | 6 | 0 | 0 | 6 MP4 SHA | 31,084,016 | 111,594 row sum |
| audio full WAV (v1/20) | 3 | 3 | 0 | 0 | 3 WAV SHA | 70,616,318 | 16,831 row sum |
| sprite (v1/19, unchanged) | 1,526 | 1,526 | 0 | 0 | 4,364 frame PNG SHA | 4,592 frame PNGs | 236,638 |
| font full asset (v1/21) | 539 entries | 539 entries | 0 | 0 | 498 PNG SHA | 74,458 | 61,285 |
| data-table text (v1/22) | 303 | 224 | 79 | 0 | CSV/JSON/manifest SHA | 18,215,087 texts output | 11,455 |
| model glTF (v1/21) | 8,822 | 8,821 | 1 | 0 | 8,715 glTF SHA | 238,179,103 glTF+bin | 3,230,059 sum of 8 chunks |

v1/19 details (minimap, script, battle-action, event-script, collision, sprite) are in the
v1/19 section retained in git history and in the v1/19 manifest. The v1/19 script refusals
are 13 `p_50x.dat` rows named with the scene-count reason; they are not passes.

### 1.1 Animation full 15,065-row pass (v1/20)

- Denominator: all 15,065 inventory `animation` rows: 10,484 `.nsbca`, 2,322 `.nsbma`,
  1,685 `.nsbta`, 574 `.nsbtp`.
- Method: `DqixAnimationFramePreview.Render(clip, 0, 160, 120)` followed by
  `DqixAnimationFrameExport.ExportBitmap(...)` (the same export path used by
  `DqixAnimationFrameExport.Export` and `AnimationsPage.ExportDisplayedFrame`). Every PNG
  is reloaded and checked for size, bytes, and SHA-256. 160x120 PNG.
- Result: **15,046 pass, 19 refused, 0 fail**; 8,497 distinct PNG SHA-256; 31,803,897 B.
  Modes: 4,140 posed-model passes and 10,906 channel-graph passes. 0 rows were skipped.
- Refusals (19): 14 `.nsbta` rows fail with `BTA0: frame count.`: `M05M00L2`, `M05M00N2`,
  `X01M01L1`, `X01M01N1`, `X01M03L1`, `X01M03N1`, `X01M04L1`, `X01M04N1`, `X05M01L1`,
  `X05M03L1`, `X05M04L1`, `X05M10L1`, `X05M11L1`, `X05M1202`. 5 `.nsbtp` rows fail with
  `BTP0: no pattern tracks.`: `B08M0500`, `C01M1000`, `C04M09E8`, `D16M1000`,
  `S08M0000`. Each is a named reader refusal of a clip with no frame/track to draw.
- Chunks: 8 parallel chunks (2,000 Ã— 7 + 1,065). Chunk loop wall times: 376,532; 472,237;
  395,358; 385,001; 496,564; 451,822; 441,251; 273,805 ms; sum 3,223,202 ms. Compile time
  is outside these loop times.
- Harness speedup (before/after, measured): the v1/19 harness scanned all 14,815 asset
  directories to find 100 `.nsbca` files; its 100-clip sample wall was 79,238 ms. The
  v1/20 harness pre-indexes the 8,655 `animation-data` SHA entries in `TEXTURE_EXPORT/files.csv`,
  reuses an archive cache for the 3,071 rows without an extracted file, and ran a 100-row
  inventory test in 13,033 ms loop wall (100/100 pass). This is about 6x lower wall time
  for the 100-row harness check, but the row sets differ (old first 100 sorted extracted
  `.nsbca` clips; new inventory rows 0â€“99), so it is a harness-overhead comparison, not a
  per-row product speedup. No product code changed. Product `ExportBitmap` still uses
  the existing `GetPixel` reload check.

### 1.2 Cell and cell-animation full passes (v1/20)

- Cell denominator 138 = 135 package NCER files under `TEXTURE_2D/pac/*` (including the 5
  second banks in `d0007572`â€“`d0007576`) + 3 loose NCER files in `UNPACKED/data/data/ani`.
  All 138 attempted: **128 pass, 10 refused, 0 fail**, 32 distinct PNG SHA-256, 48,904 B.
  All 10 rows from the 5 second NCER banks pass. Named refusals: 5 `obj_q2.NCER` rows
  (`d0007647`â€“`d0007651`: `Object N is a affine object, which is not drawn.`) and 5
  `obj_quest.NCER` rows (`d0007652`â€“`d0007656`: `No cell frame is displayed: Static cell 0
  has no objects...`). Export method: `DqixViewerExports.ExportCellFrame`.
- Cell-animation denominator 108 = 106 package NANR files + 2 loose NANR files. All 108
  attempted: **108 pass, 0 refused, 0 fail**; 531 frame PNGs exported and decoded from the
  first valid single-cell sequence of each row; 48 distinct frame PNG SHA-256; 136,524 B.
  There are 122 sequences across the 108 rows and 14 rows have more than one sequence; the
  additional sequences in those 14 rows are not exported. The reader's NANR 122 sequences
  are all accounted for as structural data; only the first valid sequence per row was drawn.
- This closes the cell/cell-animation preview-plus-export verification gap with existing
  `DqixNitroCellView` and `DqixViewerExports.ExportCellFrame`, no new decoder. The 10 cell
  refusals are exact limits, not failures.

### 1.3 Movie MP4 export (v1/20)

All 6 `.mods` files exported through `DqixMovieTools.ExportMp4` (Native size, workspace
pinned ffmpeg, temp staging root so the accepted workspace is not written). **6/6 pass,
0 fail**; ffmpeg decode readback exit 0, no error on all 6; 31,084,016 B total:
- `TD_nouhin_DS_form.mods`: 6,219,395 B, SHA `07186adacfa06e90c54b57d4b8b112da1e62c11088e5e4323b1f39485db5a24e`.
- `to_be_conteinued_A.mods`: 289,084 B, SHA `863c0b2dc9aae0b1f96ab1a933503dae8017fa0294fb4cea529d000a191c4307`.
- `to_be_conteinued_B.mods`: 122,713 B, SHA `a29b152543f83f1017bd75213f9a024f7aa14c05137dcc8fd51c938b87337ed1`.
- `xenlon_DR_henshu_DS.mods`: 10,363,882 B, SHA `98d15bdde1210a25535b55e22513901dab06a49a55c72be9e106776df068a57c`.
- `xenlon_OP_A.mods`: 7,572,727 B, SHA `7c57734762fbe5ed1ccec454fecd918f1691e85cdfebe66d9a750b8439e4595d`.
- `xenlon_OP_B.mods`: 6,516,215 B, SHA `0e59da78e191ffd0689ef5fbfa2fdea283ee197e5984d390492208178dc9c888`.
### 1.4 Audio full WAV export (v1/20 rerun)

All 3 SDAT archives rendered/exported with one complete sequence each; same hashes as
v1/19: `bgm.sdat` sequence 1, 70,509,440 B, SHA `f20624313994da825ef3363e9e5b6e2683f6c93eda6e9bc07097f1f2779f561b`
(1,075,884 of 1,075,885 ms complete; 8,792 of 8,809 notes; 17 unresolved no key range);
`se_btl.sdat` sequence 0, 53,098 B, SHA `d627ea06569bb6d9195390cffabab870356cf741b6ba521e3a6348b71345a1e8`
(806 of 806 ms complete); `se_norm.sdat` sequence 0, 53,780 B, SHA
`a5beb6b1be3035f7d7db278e8a7de10fbe0c522d8a75af569d92d55eb173e5fe` (816 of 817 ms complete).
Not all 1,982 archive sequences (82 + 1,081 + 819) were rendered; playback is still proven
only on `bgm.sdat`.

### 1.5 Movie in-app preview (v1/19, retained)

All 6 `.mods` files previewed through in-app `DqixMoviePlayer.Play`; 6/6 pass, 24 frames
observed each, 256x192 PNG each. `to_be_conteinued_A` and `xenlon_OP_B` were uniform black
at the 24-frame sample; longer probes reached non-uniform frames at frame 147 (3 sampled
colors, SHA `5b1956ca...`) and frame 69 (191 sampled colors, SHA `3c9218d5...`). All 6 have
meaningful in-app frames; no GUI screen was viewed.

### 1.6 Sprite full pass (v1/19, retained)

1,526/1,526 rows pass, 0 refused, 0 fail; 4,592 frame PNGs; 4,364 distinct frame PNG
SHA-256; 1,466 distinct source SHA-256; wall 236,638 ms (v1/19 manifest); wide-v4 approved
rows included.

### 1.7 Font full export (v1/21)

- Task 1: the existing font export was a 3-glyph sample. `DqixFontLibrary.Export(allIds, parent)` on read-only `ws-a2` now exports every glyph of the font asset, with no product code change.
- Expected font manifest pin: `401C1F5D609001236AFD7F89F98B7B6B82327F53F39F6F6B5A8B7D728740C982`.
- Output: `font-masks-ead8b3d0247b4b8aad1c7a23fce4fb5e`; **539 entries**: **537 PNG masks** (74,458 B total, 498 distinct PNG SHA-256) and **2 metadata-only entries** (0 B, no PNG). 0 manifest hash mismatches; `verification.json` present.
- `font-export.json` 426,894 B SHA `3eb4667d514dbac16bd9fc5577a43fd00c210af1dcc003711175a02ab0df2d62`; `verification.json` 143 B SHA `76257f813769b8736a150562395c036c4962e86b34f1e5827c343ad0e23a4a54`.
- Wall time **61,285 ms**. Per-glyph manifest: `docs/workbench/export-font-full-manifest-2026-12-16.tsv` (539 entries). Preview remains 25/25 `.mes` rows (prior v1/18 proof); All Files routes `.mes` rows to `Fonts` and the four `pack_lv5` fi/fd font-bank rows to `Game fonts` (Agent 1 routing audit); the stale `dqix-ws-nops2` checkpoint remains open. No GUI screen was viewed.

### 1.8 Data-table text export (v1/21)

- Task 2: reproduce the 126/303 refusals of `tests/export/text/Invoke-DqixTextExport.ps1`. Root causes found: (a) `tests/readers/refused/DqixRefusedFamilies.cs` declared `Run` as `string` but returned `int 2` on a missing census header, so any CLI compiling that helper failed to compile (`Cannot implicitly convert type 'int' to 'string'`); fixed to throw `InvalidDataException("census lacks path/offset/size")`; (b) the text CLI never used the already-proved stride framings in `DqixStrideProof` (37 rows) or the proved `itemname` singular/plural layout (5 rows), and reported generic Tagged errors instead of named reasons.
- Small fixes in own files: `DqixRefusedFamilies.cs` compile fix; `DqixTextExport.cs` now frames all 13 proved stride families (actdt_a/b 60, mon_trv1/2 8, skl_art 16, strstd 8, tv 32, expadj 4, actdamage_a/b 8, actname 8, itembtlprm 44, mon_moddata 64), exports `itemname` names and plurals from the proved 16-byte records + tail, writes one status row per occurrence to `file-manifest.tsv`, and gives each remaining refusal a named reason. `Invoke-DqixTextExport.ps1` compiles `DqixLzDecompressor.cs`.
- v1/21 rerun after root-cause fixes: **303 attempted, 219 pass, 84 refused, 0 fail**; 33,311 strings, 1,478,249 UTF-8 bytes.
- v1/22 refusal review checked every group with the existing reader/export code. Cheap fix: the 5 `itemexpl` copies in `iteminfo_*.gp2` are byte-identical to canonical `itemexpl.gp2` members (same SHA-256) and read with the same proved itemexpl framing, so `Special` now exports all 5 copies. Real format limits kept: 51 `itemdt*` numeric tables; 10 `itemplace2`/`itemdrop2` numeric side tables (typed export in `DqixItemSideExport`); 5 `mon_list`, 5 `mon_data`, 1 `mon_btldata` (no proved text layout); 5 `enchab` (head split does not apply, no stride 2..64 closes); 1 `mons_info2` (head split does not apply; text starts 32,301 of 32,588 B); 1 `verinfo` (head count 27/text size 0 does not close; count 20 vs 10 not proved). No new decoder was written.
- Final v1/22 rerun: **303 attempted, 224 pass, 79 refused, 0 fail**; 39,201 strings, 1,834,439 UTF-8 bytes; 42/42 sampled strings verified; 28,150/28,150 rows re-read from ROM over 46 members; itemexpl 11,780/11,780 joined; item_tmn 350 records, 350 ids in the name table; wall **11,455 ms**. Output hashes: texts.csv (6,891,143 B) `a2d0c59c7f25fe27c85c324a98897fa125f9d308f0f9c74fd1478a5e38b04591`; texts.json (11,320,831 B) `30f7ee88f30d845d30661f5aa9df3f008dada439dab3ab456debce62e1d47ad2`; texts-summary.json (3,113 B) `5232070f7e459349c37d81cc16e6e06aedd954d5567824905a62489ace914af3`; manifest `docs/workbench/export-data-table-manifest-2026-12-16.tsv` (`08ff4a445744dac37917ccababf0c5aedd9be3e027e84c5a5155394d5707e374`).
- Remaining 79 named refusals (exact reasons in the manifest): 51 `itemdt*` = `no text column: numeric item table (itemdt fields raw; itemdt_def layout raw); not a string table`; 10 `itemplace2`/`itemdrop2` = `no text column: numeric item side table (value, item id word); typed export in DqixItemSideExport`; 5 `mon_list` = `no proved text framing: mon_list layout not proved (refused-families-2026-12-11)`; 5 `mon_data` = `no proved text framing: mon_data layout not proved (refused-families-2026-12-11)`; 5 `enchab` = `no text framing: head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B; refused-families-2026-12-11)`; 1 `mon_btldata` = `no proved text framing: mon_btldata layout not proved (refused-families-2026-12-11)`; 1 `mons_info2` = `no text framing: head count/text-size split does not apply; text starts 32,301 of 32,588 B (refused-families-2026-12-11)`; 1 `verinfo` = `no text framing: head count 27/text size 0 does not close at stride 2..64; text starts 164, count 20 vs 10 not proved`. No refused row is counted as a pass.

### 1.9 Next family: model full export (v1/21)

- Candidate order assessed: **model** first (existing `DqixGltfExport.Export` export path and `DqixModelPreview` viewer host; no new decoder or main-window edit needed to run the export path). Texture-member was not started because BCFG 3,778 of 5,609 rows are not texture signatures and need a new decoder; package was not started because `DqixPackage`/Packages tab covers GPC1/GPC2 only (NARC 6,049, PAC 466, CountOffset 5 need package/All Files wiring); map was not started because BMBL preview needs code outside viewer/export files (reported for Master).
- Method: all **8,822** inventory `model` rows from read-only `ws-a2` attempted through the existing `DqixGltfExport.Export(tempModel, null, freshDestination)` path with `DqixGltfExport.Options.Workspace` set for the same external-texture binding rules; bytes resolved from the source archive/member chain to temp, each output folder hashed (glTF SHA-256; glTF+bin bytes) and removed; 8 parallel chunks, 8,822 rows total.
- Result: **8,822 attempted, 8,821 pass, 1 named refusal, 0 fail**; 8,715 distinct glTF SHA-256; 238,179,103 glTF+bin bytes; sum of 8 chunk loop wall times **3,230,059 ms** (outer parallel wall about **526 s**, 15:08:39 to 15:17:25). Manifest: `docs/workbench/export-model-full-manifest-2026-12-16.tsv` (8,822 rows).
- Named refusal (1): `s043??01.nsbmd` at `data/data/chara_sub/s043f01.chr!s043??01.nsbmd`: the source member name holds non-UTF-8 bytes and the inventory `?` substitution does not match the archive member name; bytes were not resolved. This is not a model reader refusal and is not counted as a pass.
- Remaining gap: the model viewer first-frame preview (`load.model_preview_first_frame`) is still not measured for the family and needs a fresh exe/window look; the export full-row pass does not claim preview coverage. No GUI screen was viewed.
## 2. Defects, refusals, and product changes

- No product crash, wrong output, or silent empty export was found in v1/20.
- Named refusals recorded and not counted as passes: animation 19 (14 BTA0 frame-count,
  5 BTP0 no-pattern-tracks); cell 10 (5 affine object, 5 empty static cell 0); v1/19 kept
  13 script DAT refusals from v1/19. Total refused rows in v1/20 manifest: 29 of 15,320.
- Limits: cell-animation extra sequences in 14 rows not exported; cell second NCER banks
  now all exported; animation 19 rows refused; audio one complete sequence per archive;
  movie MP4 all 6 exported; cell export wrapper and All Files routes still need v1/06.
- No product source file changed in v1/20. `DqixPreviewExport.cs` v1/19 LockBits change is
  retained from `ad790f2`.

## 3. Family selection for v1/20 (from prioritized list)

The prioritized list is `docs/workbench/prioritized-remaining-viewer-work-2026-12-16.md`
(on `release/v1.0-integration`; not present on this stacked branch). v1/20 closes the
largest remaining Partial family pair that can advance with existing viewer/export code
and no new decoder: **cell + cell-animation (138 + 108 = 246 rows)**, using
`DqixNitroCellView` and `DqixViewerExports.ExportCellFrame`. Larger Partial families are
not started and are reported for Master:
- text (49,041): packaged text-table preview/export needs v1/06 main-window wiring
  (`DqixTextureViewer.cs` `LoadWorkspaceAsync`) outside viewer/export files.
- model (8,822), package (8,193), texture-member (5,609): existing viewer hosts or
  catalog readers, but a full-row preview-plus-export pass is not available without
  family-wide preview wiring or bulk export runs beyond this freeze; no new decoder.
- map (667): BMBL preview needs product code outside viewer/export files (Maps tab is OBG).
- script/battle-action/event-script panels need v1/06 main-window routing.

- v1/21 selection: **model** export path full pass (8,821/8,822 pass, 1 named refusal); texture-member, package and map not started (new decoder or wiring needed) and reported to Master.

## 4. Five separate coverage measures (updated with measured counts)

Census inventory: 104,031 rows / 27 families. Non-gap denominator: 96,568 rows
(104,031 - 7,463 unreferenced). Measures are never combined; skipped or refused rows are
never passes.

### 4.1 Inventory coverage
- 104,031 / 104,031 census rows = 100.000000%; 27 / 27 families.
- Inventory SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`.

### 4.2 Extraction coverage
- 104,031 / 104,031 census rows = 100.000000% have reachable source bytes with SHA-256.
- 8,193 / 8,193 package containers opened. Raw extraction is not converted export.

### 4.3 Preview coverage (family-presence real-data evidence)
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

### 4.4 Export coverage (converted/standard output, excluding raw extraction)
- Full-resource-family verified converted export: **8 families / 6,328 rows = 6.082802% of
  104,031** (texture 1,495; minimap 268; sprite 1,526; collision 1,178; battle-action 1,011;
  event-script 736; cell-animation 108; movie 6). Non-gap view: 6,328 / 96,568 = 6.552895%.
  Every row in these eight families has a verified converted output; animation
  (15,046/15,065; 19 refused), cell (128/138; 10 refused), script (1,055/1,068; 13 refused),
  audio (one sequence per archive), font (full 539 glyph entries exported; preview 25/25), model (8,821/8,822 pass; 1 named refusal), and data-table (224/303 pass; 79 named refusals) are not counted as full-family.
- Any verified converted export evidence: **18 families / 89,653 rows = 86.179120% of 104,031** (same 18 families as v1/18-v1/20; data-table was already in these 18 families; v1/21-v1/22 full-row passes strengthen model, font and data-table evidence without adding a family).
- No converted export evidence: **9 families / 14,378 rows = 13.820880% of 104,031** (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).

### 4.5 Verification coverage (independent real-data check evidence)
- Any real-data verification evidence: **19 families / 90,764 rows = 87.247071% of 104,031**.
- No independent verification evidence recorded: **8 families / 13,267 rows = 12.752929% of
  104,031** (texture-member, effect-table, screen-layer, sound-defines, minimap-manifest,
  code, rom-region, unreferenced).
- Verification is family-presence evidence, not a claim that every row in the family was
  individually verified; v1/19 and v1/20 row-level evidence are in the manifests.

### 4.6 All Files routing coverage (Agent 1 routing audit, 2026-12-16)
- Viewer targets: **88,932 rows = 85.49% of all 104,031 rows; 92.09% of non-gap 96,568 rows**, across 14 viewer targets (including `Game fonts` for the four `pack_lv5` fi/fd font-bank rows).
- Named no-panel outcomes: **15,099 rows = 14.51% of all 104,031 rows; 7.91% of non-gap 96,568 rows**; 0 empty outcomes. Non-gap no-panel rows are 7,636 rows (15,099 minus the 7,463 unreferenced gap rows).
- Routing is not preview coverage and is kept separate from the export measures above. Source: `docs/workbench/all-files-routing-audit-2026-12-16.md`.

## 5. Classification change

- Fully supported (v1/20): **4 families / 3,295 rows = 3.167325% of 104,031**
  (texture 1,495; minimap 268; sprite 1,526; movie 6). Preview and export are verified for
  every row of these families and the viewer host is a main application tab. Movie was
  added after v1/20 verified in-app preview 6/6 and MP4 export 6/6; no GUI screen was viewed.
- Partially supported: all other families with a viewer/panel; exact limits are in the
  matrix. cell-animation is 108/108 rows preview/export verified but stays Partially
  supported because the export button/All Files route needs v1/06 wiring and 14 rows have
  extra sequences not exported. cell is 128/138 with 10 named refusals. animation is
  15,046/15,065 with 19 named refusals and no main-window frame-export button. battle-action
  (1,011/1,011), event-script (736/736), and collision (1,178/1,178) have full-row export
  passes but their routing limits remain. script (1,055/1,068) has 13 named refusals.
  audio has one complete sequence per archive and playback proof only on `bgm.sdat`.
  font preview is 25/25, export is the full 539-entry glyph asset (537 PNGs, 2 metadata-only); font stays Partial for stale workspace checkpoint repair and real-window/per-row load verification. model export is 8,821/8,822 with 1 named refusal and preview first-frame still unmeasured; data-table export is 224/303 with 79 named refusals and no dedicated viewer. No skipped or refused row is counted
  as a pass.

## 6. Checks run (v1/22)

- `CompileAll2.ps1`: exit 0, compile ok.
- `Test-DqixGameplayData.ps1`: exit 0, PASS 38 gameplay-data checks.
- `Test-DqixAllFilesPage.ps1`: exit 0, PASS 292 checks (synthetic gate fixture; 53 matrix rows / 27 families routed).
- `Test-DqixTestRegistry.ps1`: exit 0, PASS 2,973 checks (257 scripts, 11 drivers, 139 gate suites, 5 unverified).
- `Test-DqixPreviewExport.ps1`: exit 0, PASS smoke test (4x4).
- `Test-DqixPreviewExportGuards.ps1`: exit 0, PASS 8 PNG/GIF protected-path checks.
- `tests/v1-01/Test-DqixExportBasket.ps1`: exit 0, PASS 90 export basket checks.
- `tests/v1-01/Test-DqixExportFamilies.ps1`: exit 1, blocked before assertions because it needs the built `src/DqixDesktop/bin/Release/net10.0-windows/DQIXAssetExplorer.dll` (no exe build allowed in this freeze).
- `tests/v1-01/Test-DqixMovieExport.ps1`: exit 2, NOT RUN because no FFmpeg path was named or found.
- Not run: full synthetic gate `Test-DqixPublicReadiness.ps1`, clean-room gate, exe build, `accept:release`, GUI screen review.
## 6.1 Checks run (v1/20)

- `CompileAll2.ps1`: exit 0, compile ok.
- `Test-DqixGameplayData.ps1`: exit 0, PASS 38 checks.
- `Test-DqixAllFilesPage.ps1`: exit 0, PASS 292 checks (synthetic gate fixture).
- `Test-DqixTestRegistry.ps1`: exit 0, PASS 2,973 checks.
- `Test-DqixPreviewExport.ps1`: exit 0, PASS 4x4 smoke test.
- `Test-DqixPreviewExportGuards.ps1`: exit 0, PASS 8 protected-path checks.
- No exe build, no `accept:release`, no tag move, no GUI screen review.

## 7. Remaining limits

- v1/06 wiring: export buttons/All Files routes for scripts, battle-action, event-script,
  collision, cell/cell-animation, animation frame PNG, movie/cell routes; remaining panel
  routes.
- Refused rows remain: animation 19 (14 BTA0 frame count, 5 BTP0 no pattern tracks);
  cell 10 (5 affine, 5 empty static cell 0); script 13 DAT; 0 in cell-animation, movie,
  audio, minimap, battle-action, event-script, collision, sprite.
- cell-animation: 14 rows have extra sequences not exported (122 sequences total).
- audio: one complete sequence per archive, not all 1,982 sequences; playback not
  re-proved on `se_btl`/`se_norm`.
- v1/21-v1/22 closed font asset export (all 539 entries), data-table text export (224/303 pass, 79 named refusals) and model full-row export (8,821/8,822 pass, 1 named refusal). Model preview first-frame, package (NARC/PAC/CountOffset), texture-member (BCFG majority needs new decoder), map (BMBL preview), and text full family still need v1/06 wiring or new preview integration; report to Master.
- Stale `dqix-ws-nops2` workspace checkpoint still needs re-preparation.

## v1/23 texture per-row export manifest (2026-12-16)

Branch `v1/23-texture-export-manifest-and-limits` from `c23ac96`.

- Manifest `docs/workbench/export-texture-full-manifest-2026-12-16.tsv`: 1,495 rows, 507,058 bytes, SHA-256 `0297b216b40cc205d0eaa3ecce123c580867a9114d66a4f520e4c6c98f0fea68`. All 1,495 inventory rows pass, 0 refused; 23,585 PNG rows, 29,155,522 bytes row sum.
- Exact join: 1,495 inventory rows (1,340 distinct SHA-256) to 1,492 catalog source rows (734 compressed-expanded + 758 nitro-input; 1,340 distinct SHA-256) = 5,545 pairs, 0 unmatched inventory, 0 unmatched source; 734 catalog derived rows (719 distinct SHA-256) each have a source parent; 737 inventory rows link 769 derived row links; catalog rows total 2,226. Corrected join CSV `texture-inventory-join-2026-12-16.csv` (1,495 rows, 311,540 bytes, SHA-256 `657729873a981baf3f7a8f22cebac7d774bba69c6bdfd49f31d8953d903a759a`) populates `catalog_decoded_ids`.
- Catalog accounting from the manifest: 1,492/1,492 source rows pass (23,452 PNG, 28,995,513 B) + 734/734 derived rows pass (22,694 PNG, 28,594,775 B) = 2,226/2,226 pass, 0 refused, 46,146 PNG, 57,590,288 B, matching the 2026-12-11 catalog run. Unique decode files: 1,340 (719 derived + 621 plain), 22,843 PNG, 28,425,372 B, wall 219,027 ms with 8 threads, 0 refused. Existing `DqixNsbtx.Read`/`AttachMissing` and `DqixNsbmdExport.WritePng`; no new decoder. Packed sources (734) use the prepared workspace derived `decoded.nsbtx` child row; direct `AttachMissing` on packed bytes fails `TEX0 at 20 declares 1409286144 bytes, past 17269`.
- Named-limits register: `docs/workbench/named-limits-register-2026-12-16.md` (reconciles 104,031 rows, 122 unique export refusals, data-table 79 = 61 numeric typed-covered + 18 text-layout, 5 no-viewer families / 455 rows, row-level no-viewer 8,581, cell-animation 14 extra sequences, audio 3/1,982 sequences, texture/sprite limits). Cell 10 appears in both v1/19 (130 attempted: 120 pass, 10 refused) and v1/20 (138 attempted: 128 pass, 10 refused) and is counted once at 10 unique rows.
