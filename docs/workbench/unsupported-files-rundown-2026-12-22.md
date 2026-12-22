# Unsupported files and members rundown (2026-12-22)

Agent 3 (coverage ledger owner), branch `work/q3c-unsupported-rundown` at
`a3340cb8192bce98b395579456d0bff37c27de01` (release `release/v1.0-integration`,
version 0.8.0). This is a read-only coverage rundown for Jay's request: one
complete list of files and members the app does not yet support, grouped so one
group can be fixed at a time.

No product code, test, ledger, inventory or manifest was changed. No build, exe
or GUI window was run. The accepted workspace and ROM stayed read-only. All
104,031 ledger rows were counted; no sample was used. Timings below were taken
while Agent 1 and Agent 2 were running on the same PC, so they are **under load**.

## Bottom line

- **29,282 rows (28.15% of 104,031) are non-supported today** by the ledger rule:
  a row is fully supported only when `preview=yes` **and**
  `converted_export=yes`. Of these, 21,819 are non-gap and 7,463 are gap.
- **32,934 rows are not strictly complete** if the 3,652 BCFG clip-list-only
  partial rows are also counted. Strict complete support is 71,097 rows. The
  ledger counts the 3,652 BCFG rows as full because they have a partial
  clip-list preview and export.
- The 29,282 non-supported rows hold **19,329 unique contents** (19,153 non-gap).
  Every row has its own resource ID and original path; 10,066 non-supported rows
  are marked duplicate occurrences (`duplicate_of` non-empty).
- **Tackle first: the model/BMD0 preview group, 8,821 rows** (8,720 unique
  contents). It is a small-effort evidence job: the decoder, preview path, glTF
  export and a 2026-12-22 Models-tab audit already exist. No new decoder is
  needed; only a per-row preview manifest mapped to inventory rows.
- The canonical ledger did not need regeneration. The ledger verifier passed on
  this head.

## Totals and accounting (recomputed on a3340cb)

| Measure | Count |
| --- | ---: |
| Ledger lines / inventory occurrences | 104,032 lines including header / **104,031 rows** |
| Unique content SHA-256 (all rows) | 55,471 |
| Duplicate occurrences | 48,560 (7,499 duplicate groups) |
| Non-gap rows | 96,568 |
| Gap rows (`unreferenced`) | 7,463 |
| Preview yes | 82,963 |
| Converted export yes | 83,579 |
| Fully supported (preview yes and converted export yes) | 74,749 |
| Non-supported (not both yes) | **29,282** |
| Raw export yes, non-gap | 96,568 / 96,568 |
| Raw export yes, all rows | 96,571 / 104,031 (3 gap rows; see Defects) |
| Containers opened by container readers | 8,193 / 8,193; 89,044 member occurrences; 0 empty route outcomes |
| Ledger vs inventory core-field mismatches | 0 |
| Inventory refused rows | 296 (295 script + 1 sound-defines) |

Sum checks:

- 74,749 fully supported + 29,282 non-supported = **104,031**.
- 29,282 non-supported = 21,819 non-gap + 7,463 gap.
- 21,819 non-gap = 8,214 preview only + 8,830 export only + 4,775 decode/table
  only (no preview, no converted export).
- 4,775 decode/table only = 3,458 named refusal + 671 not measured + 646 no
  viewer / generic inspector only.
- 8,214 preview only = 8,189 package + 25 font/MES.
- 8,830 export only = 8,821 model + 6 movie + 3 audio.
- 671 not measured = 667 map + 4 game-font banks.

Unique content accounting: 36,255 unique hashes appear in fully supported rows;
19,329 in non-supported rows; 113 hashes appear in both (the same content under
more than one path or family), which gives the global 55,471.

## Plain states and requested labels

### Disjoint state partition

| State | Rows | Plain definition | Where |
| --- | ---: | --- | --- |
| Fully supported (preview + export) | 74,749 | Ledger `preview=yes` and `converted_export=yes`. Includes 3,652 BCFG rows with clip-list-only partial preview/export. Strict complete = 71,097. | 10 families with zero non-supported rows plus the supported parts of the other 17 |
| Preview only | 8,214 | `preview=yes`, `converted_export=no` | Package 8,189 (NARC, GPC2, PAC, CountOffset); font/MES 25 |
| Export only (preview not measured) | 8,830 | `preview=no`, `converted_export=yes` | Model/BMD0 8,821; movie/MODS 6; audio/SDAT 3 |
| Decode/table only | 4,775 | No preview and no converted export; at most a named refusal, an unmeasured reader, or the generic inspector (metadata, bounded hex, raw export) | Nested in the next three rows; gap is shown separately below |
| — Named refusal | 3,458 | A reader or its measured preview/export path refuses by name | Texture members 1,957; text 1,452; animation 19; data-table 14; cell 10; package 4; sound-defines 1; model 1 |
| — Not measured (reader exists) | 671 | No per-row manifest was recorded in this pass | Map/BMBL 667; game-font banks 4 |
| — No viewer / generic inspector only | 646 | No specialized viewer; opens `DqixGenericInspectorPanel` with metadata, bounded hex and raw export | Code 42; rom-region 1; minimap-manifest 3; unknown `.svn` 265; unknown event placeholders 250; tdata sections 85 |
| Gap | 7,463 | Unreferenced ROM fill; no viewer; named no-panel reason | 7,462 all-`0xFF` fill + 1 mixed gap |

Disjoint sum: 74,749 + 8,214 + 8,830 + 4,775 + 7,463 = **104,031**.

### Mapping to the requested labels

| Requested label | Rows | How it maps |
| --- | ---: | --- |
| Fully supported (preview + export) | 74,749 | Strict, if 3,652 partial BCFG rows are excluded: **71,097** |
| Preview only | 8,214 | Package 8,189 + font/MES 25 |
| Decode/table only | 4,775 | Non-gap rows with no preview and no converted export: the 3,458 named refusals, 671 not-measured rows and 646 generic-inspector rows added together. If gap is also lumped under "raw only", the total is 12,238; this report keeps gap separate. |
| Named refusal | 3,458 | Subset of decode/table only; detail in section B |
| No viewer | 646 | Generic inspector only (no specialized viewer). Gap rows also have a named no-panel reason and no viewer; they are counted under Gap. |
| Gap | 7,463 | `unreferenced` rows, excluded from the non-gap denominator of 96,568 |
| Unknown `.bin` | 342 | Rows in family `unknown`, format `unknown` whose name ends `.bin`: 335 generic inspector (250 event-localization placeholder `.bin` + 85 tdata sections) + 4 game-font `.bin` (Game fonts, not measured) + 3 loose `.bin` fully supported by Loose BIN. Non-supported unknown `.bin` = **339**. (35 overlay `.bin` rows are in the `code` family, not this label.) |
| Container/member not routed | 603 | Member rows that land on Generic inspector: 250 event placeholders + 265 `.svn` metadata + 85 tdata sections + 3 minimap-manifest members. The other 43 generic-inspector rows are top-level or ROM-region rows (code 42 + banner 1). All 8,193 containers and 89,044 member occurrences have a route outcome. |

## Family rundown (27 families)

| Family | Total rows | Fully supported | Non-supported | Unique non-supported contents | Main cause group |
| --- | ---: | ---: | ---: | ---: | --- |
| animation | 15,065 | 15,046 | 19 | 19 | BTA0 frame count 14; BTP0 no pattern tracks 5 |
| audio | 3 | 0 | 3 | 3 | Audio preview not measured (WAV export yes) |
| battle-action | 1,011 | 1,011 | 0 | 0 | — |
| cell | 138 | 128 | 10 | 10 | Affine object 5; empty static cell 0 5 |
| cell-animation | 108 | 108 | 0 | 0 | — |
| code | 42 | 0 | 42 | 39 | Generic inspector only; platform code/tables |
| collision | 1,178 | 1,178 | 0 | 0 | — |
| data-table | 303 | 289 | 14 | 14 | NAT layouts unproved / references disagree |
| effect-table | 107 | 107 | 0 | 0 | — |
| event-script | 736 | 736 | 0 | 0 | — |
| font | 25 | 0 | 25 | 25 | Preview pass; glyph export not mapped to rows |
| map | 667 | 0 | 667 | 664 | BMBL preview/export not measured |
| minimap | 268 | 268 | 0 | 0 | — |
| minimap-manifest | 3 | 0 | 3 | 3 | No viewer; MBK/MAP layout unknown |
| model | 8,822 | 0 | 8,822 | 8,721 | First-frame preview not measured 8,821; name refusal 1 |
| movie | 6 | 0 | 6 | 6 | In-app preview not measured (MP4 export yes) |
| package | 8,193 | 0 | 8,193 | 7,620 | Converted export not measured 8,189; GPC1 2; empty GPC2 2 |
| rom-region | 1 | 0 | 1 | 1 | Generic inspector only; platform banner |
| screen-layer | 38 | 38 | 0 | 0 | — |
| script | 1,068 | 1,068 | 0 | 0 | — |
| sound-defines | 4 | 3 | 1 | 1 | `sound_data.sadl`: no `#def` header |
| sprite | 1,526 | 1,526 | 0 | 0 | — |
| text | 49,041 | 47,589 | 1,452 | 768 | Text reader refusals: record count 794; block offset 657; utility.bin 1 |
| texture | 1,495 | 1,495 | 0 | 0 | — |
| texture-member | 5,609 | 3,652 | 1,957 | 1,100 | Non-BCFG member no canonical image 1,831; BCFG layout variant 126. Strict partial BCFG: 3,652 more |
| unknown | 1,111 | 507 | 604 | 160 | Generic inspector 515 (`.svn` 265 + placeholders 250); tdata 85; game fonts 4 |
| unreferenced | 7,463 | 0 | 7,463 | 176 | Gap |

- 17 families contain non-supported rows; 10 have none: battle-action,
  cell-animation, collision, effect-table, event-script, minimap, screen-layer,
  script, sprite, texture.
- There are 53 family/format groups in the inventory; 35 contain non-supported
  rows. The next table lists all 35.

### Format groups with non-supported rows

| Family / format | Rows | Cause group |
| --- | ---: | --- |
| animation / BTA0 | 14 | B4 |
| animation / BTP0 | 5 | B5 |
| audio / SDAT | 3 | A6 |
| cell / RECN | 10 | B7 (5) + B8 (5) |
| code / overlay | 35 | C1 |
| code / overlay-table | 2 | C1 |
| code / NDS-header | 1 | C1 |
| code / FNT-table | 1 | C1 |
| code / FAT-table | 1 | C1 |
| code / ARM9-image | 1 | C1 |
| code / ARM7-image | 1 | C1 |
| data-table / NAT | 14 | B6 |
| font / MES | 25 | A4 |
| map / BMBL | 667 | A3 |
| minimap-manifest / MBK | 2 | C3 |
| minimap-manifest / MAP | 1 | C3 |
| model / BMD0 | 8,822 | A1 (8,821) + B12 (1) |
| movie / MODS | 6 | A5 |
| package / NARC | 6,049 | A2 |
| package / GPC2 | 1,671 | A2 (1,669) + B10 (2) |
| package / PAC | 466 | A2 |
| package / CountOffset | 5 | A2 |
| package / GPC1 | 2 | B9 |
| rom-region / banner | 1 | C2 |
| sound-defines / SADL | 1 | B11 |
| text / DQIX-text-table | 1,162 | B3a (504 `.mes`), B3b (657 `.dat`), B3c (1 utility.bin) |
| text / NAT | 290 | B3a |
| texture-member / BNSC | 690 | B1 |
| texture-member / BNCG | 408 | B1 |
| texture-member / BNCL | 370 | B1 |
| texture-member / NCGR | 224 | B1 |
| texture-member / NCLR | 139 | B1 |
| texture-member / BCFG | 126 (+3,652 strict-only full) | B2; E1 |
| unknown / unknown | 604 (+3 full) | C4 265; C5 250; C6 85; A7 4 |
| unreferenced / unknown | 7,463 | D |

Unclassified extras found in the canonical inventory (not changed by this
report): 290 `.nat` rows sit in the `text` family (not data-table); 504 `.mes`
rows sit in `text` (503 in `data/data/pack/font.gp2`, 1 in
`data/data/pack_lv5/font_lv5.gp2`) while 25 other `.mes` rows are in `font`; 4
game-font `.bin` rows sit in `unknown`; 3,778 BCFG rows sit in `texture-member`
although BCFG is an animation script; 7,462 gap rows are all `0xFF` fill.

## Cause groups in detail

Counts are ledger rows; "unique" is unique content SHA-256. Examples are real
ledger rows. Code lines are on `a3340cb`. Group IDs match the ranked steps.

### A. Evidence not measured (reader exists; no per-row manifest) — 17,715 rows

All are harness/evidence gaps, not decoder refusals. The "not measured" reason
strings come from the Agent 2 probe/manifest builder; the product panels open
these rows.

| ID | Group (family/format) | Rows (unique) | Representative rows | Exact reason in ledger | Code location / reader | Blocker |
| --- | --- | ---: | --- | --- | --- | --- |
| A1 | Model first-frame preview (model/BMD0) | 8,821 (8,720) | `fat:1132!13` `data/data/ani/def_icon.pac!T00GDS01.nsbmd`; `fat:1132!14` `...T00GDS02.nsbmd` | `not measured: model first-frame preview is not claimed by the glTF export; no GUI/exe build was run.` | `tests/agent2/Build-DqixAgent2Manifests.cs` `DefaultNoEvidenceReason` line 180. Product route `DqixAllFilesRoute.Route` -> Models; readers `DqixModelResources` (`Load`, `LoadThumbnail`), `DqixModelPreview`, `DqixGltfExport` (`src/DqixDesktop/DqixModelResources.cs` line 9792). Reader **yes**; glTF export 8,821/8,822 pass. | No per-inventory-row preview manifest. The 2026-12-22 Models-tab audit covers 8,804 listed models (7,859 clean, 646 pink defect, 39 blank, 260 load refused), not mapped to the 8,821 inventory rows. |
| A2 | Package converted export (package/NARC 6,049; GPC2 1,669; PAC 466; CountOffset 5) | 8,189 (7,617) | `fat:1475` `data/data/bin/btarc.nsarc`; `fat:42` `data/data/ani/bg_cm_ec.gp2`; `fat:41` `data/data/ani/bg_btl3.pac`; `fat:7514!0` `data/data/tmap/tdata.gp2!tdata_fr.pac` | `not measured: package member extraction writes raw member files and no per-package converted export manifest exists in this pass; package preview passed.` | Set after `DqixPackage.Read` / `DqixContainerReader.Read` pass in `tests/agent2/DqixAgent2CoverageProbe.cs` lines 318-341; fallback line 170. Product readers `DqixGpcVerifier`/`DqixPackage` (`DqixGpcVerifier.cs`), `DqixContainerReader`/`DqixContainerView`; export `DqixPackage.ExportMembers` line 396, `DqixContainerView.ExportMemberTo`. Reader **yes**; preview passed 8,189/8,189. | No owner definition of "converted export" for a container and no per-package converted-export manifest. Member extraction writes raw member bytes only; 8,193/8,193 containers and 89,044 members opened by container readers. |
| A3 | Map preview/export (map/BMBL) | 667 (664) | `fat:4988!0` `data/data/map/B01M05.ambl!B01M0500.bmbl`; `fat:4990!0` `data/data/map/B01M06.ambl!B01M0600.bmbl` | `not measured: map preview/export has no per-row harness manifest in this pass.` | `tests/agent2/Build-DqixAgent2Manifests.cs` line 172. Product route -> Maps; `DqixAreaScenes` (`DqixAreaScenes.cs`, `DqixMapViewPanel` line 2493), `DqixMapGeometryExport`; `src/DqixDesktop/DqixTextureViewer.cs` `OpenMapRow`. Reader **yes for area scenes/`.amdj` candidates (667/667 matched)**; BMBL payload-level preview not proved. | No per-row manifest. Only 3/667 maps have OBJ/collision/JSON export samples; 219 of 669 3D map links were unlinked in the recorded Agent 4 baseline. |
| A4 | Font converted export (font/MES) | 25 (25) | `fat:6447!6` `data/data/pack/font.gp2!font12eventN.mes` | `not measured: font converted export manifest is glyph-level and is not mapped to this MES occurrence row in this pass.` | `tests/agent2/Build-DqixAgent2Manifests.cs` line 174. Product `DqixMesFont` (`DqixFonts.cs` line 274), `DqixFontLibrary.Export`, `DqixMesFontPanel` line 400. Reader **yes**; preview 25/25 pass. | Font export is 539 glyph entries (537 PNG masks + 2 metadata) and is not mapped to the 25 occurrence rows. |
| A5 | Movie in-app preview (movie/MODS) | 6 (6) | `fat:6441` `data/data/movie/TD_nouhin_DS_form.mods`; `fat:6442` `...to_be_conteinued_A.mods` | `not measured: movie in-app preview has no per-row harness output in this pass; MP4 export is recorded separately.` | `tests/agent2/Build-DqixAgent2Manifests.cs` line 176. Product `DqixMovieResource` (`DqixMovieResource.cs` line 31), `DqixMovieTools`, `DqixMoviePlayer` (`DqixMovieTools.cs` line 582). Reader **yes**; MP4 export 6/6 pass. | Row-mapped preview manifest is missing, although earlier docs record 6/6 in-app previews with 24 frames each. |
| A6 | Audio preview per row (audio/SDAT) | 3 (3) | `fat:7507` `data/data/sound/bgm.sdat`; `fat:7509` `data/data/sound/se_btl.sdat` | `not measured: audio playback was not measured per row in this pass; one complete sequence per archive is recorded as WAV export.` | `tests/agent2/Build-DqixAgent2Manifests.cs` line 178. Product `DqixAudioInventory` (`DqixAudioInventory.cs` line 20), `DqixAudioBrowser` (`DqixAudioBrowser.cs` line 13). Reader **yes**; one complete sequence per archive exported as WAV (3/3). | Per-row playback/preview evidence missing. Separate scope limit: 1,979 of 1,982 archive sequences are not rendered/exported. |
| A7 | Game-font bank rows (unknown/unknown `.bin`) | 4 (4) | `fat:6452` `data/data/pack_lv5/fd_me.bin`; `fat:6453` `fd_s7.bin`; `fat:6454` `fi_me.bin`; `fat:6455` `fi_s7.bin` | `not measured: Game font bank preview/export has no per-row manifest in this pass.` | `tests/agent2/Build-DqixAgent2Manifests.cs` line 190. Route -> Game fonts; `DqixGameFontPanel` (`src/DqixDesktop/DqixTextureViewer.cs` line 12955), `DqixGameFont`/`DqixFonts` (`DqixFonts.cs` line 926). Reader **yes** (`me` 242, `s7` 245 glyphs). | No per-row Game fonts manifest. |

### B. Named reader refusals — 3,458 rows

Each row has a named refusal from the reader or its measured preview/export
path. The ledger keeps some old export text and PowerShell `Exception calling`
wrappers; the named reader message is given below.

| ID | Group (family/format) | Rows (unique) | Representative rows | Exact refusal | Code location / reader | Blocker |
| --- | --- | ---: | --- | --- | --- | --- |
| B1 | Texture members, non-BCFG (texture-member): BNSC 690/391; BNCG 408/349; BNCL 370/108; NCGR 224/198; NCLR 139/51 | 1,831 (1,097) | `fat:41!2` `data/data/ani/bg_btl3.pac!bg_bt.bnsc`; `fat:41!0` `...bg_bt.bncg`; `fat:41!1` `...bg_bt.bncl`; `fat:102!0!0` `data/data/ani/cell_cm.gp2!cell_cm_fr.pac!cm_cellobj_mainscr_chara.NCGR`; `fat:102!0!1` `...cm_cellobj_mainscr_pltt.NCLR` | `<FMT> is a container member with no standalone canonical image in TEXTURE_LIBRARY; no product per-row preview or converted export exists, and the generic inspector fallback opens metadata, bounded hex and raw export.` (FMT = BNSC/BNCG/BNCL/NCGR/NCLR) | Reason built by `tests/agent2/Build-DqixAgent2Manifests.cs` `TextureMemberReason` lines 159-163. Product route -> Textures (`DqixAllFilesRoute.Route`); `src/DqixDesktop/DqixTextureViewer.cs` `OpenMember` line 3071 -> `OpenTextureRow` line 3192 -> `ResolveTextureAssociation` line 3184 / `NameTextureRefusal` line 3168. Readers: `DqixGraphics.ReadNcgr`/`ReadNclr` decode NCGR/NCLR; test-only `BnCompose` (`tests/v1-01/Invoke-DqixBnscCompose.ps1`) composes 149 BNSC screens; no product per-row decoder for BNSC/BNCG/BNCL. | No container-member-to-canonical-image association. NCGR/NCLR need per-row wiring/export (363 rows); BNSC/BNCG/BNCL need a product composition/decoder path (1,468 rows). |
| B2 | BCFG layout variants (texture-member/BCFG) | 126 (3) | `fat:5340!7` `data/data/map/C01M03.amdj!C01M03G1.bcfg`; `fat:5346!7` `data/data/map/C01M06.amdj!C01M06G1.bcfg` | `refused: BCFG header clip count is outside the supported 1..256 range (unsupported BCFG script layout variant).` | `DqixGameplayData.cs` `DqixBcfgPreview.Read` line 5255; `DqixBcfgReader` decodes header words and clip-name table only. Reader **partial**. | Layout variant unproved (example starts `10 A0 00 00`); needs research-repo evidence. |
| B3a | Text: not a text table, record count (text: 504 `.mes` + 290 `.nat`) | 794 (478) | `fat:1516!0` `data/data/bin/str_err.gp2!str_err_es.nat` (`record count 3940363`); `fat:6447!0` `data/data/pack/font.gp2!f12H06Q.mes` (`record count 202113042`) | `not a text table: record count N is outside 1..65536.` | `src/DqixDesktop/DqixModelResources.cs` `DqixTextTable.Read` line 8768. Reader **yes for dialogue tables** (47,589 pass), not for these layouts. | 504 `.mes` sit in `text` (503 `font.gp2`, 1 `font_lv5.gp2`; 208 unique) and are not dialogue tables; 290 `.nat` (270 unique; 165 `data/data/bin/menu`, 115 `data/data/scenario`, 5 `data/data/bin`, 5 `data/data/prm`) are NAT-family files in the text family and were not measured through the NAT panel. Layout/classification triage needed. |
| B3b | Text: map `.dat` string block (text/DQIX-text-table) | 657 (289) | `fat:4988!1` `data/data/map/B01M05.ambl!B01M0500.dat` (block offset 517) | `Text string block offset N is outside the file.` | `src/DqixDesktop/DqixModelResources.cs` `DqixTextTable.Read` line 8769. | All 657 are `.dat` members of `data/data/map/*.ambl`. They are not dialogue text tables; real layout/classification unproven. |
| B3c | Text: DWC utility (text/DQIX-text-table) | 1 (1) | `fat:7515` `data/dwc/utility.bin` (929,852 B) | `Text table declares 3152 string(s) but its block holds 1286.` | `src/DqixDesktop/DqixModelResources.cs` `DqixTextTable.Read` line 8821. | One-off DWC text layout unproved. |
| B4 | Animation BTA0 frame count (animation/BTA0) | 14 (14) | `fat:5882!40` `data/data/map/M05.amdj!M05M00L2.nsbta` | Named reader text: `BTA0: frame count.` (ledger wraps it as `Exception calling Render ... "BTA0: frame count."`) | `src/DqixDesktop/DqixModelResources.cs` `DqixAnimationFormats.ReadBta` line 3429. Reader **yes** (15,046 animation rows pass). | Frame count falls outside the accepted 1..4096 range or the animation header layout differs; needs evidence from these 14 real files. |
| B5 | Animation BTP0 pattern tracks (animation/BTP0) | 5 (5) | `fat:5299!5` `data/data/map/B08M05.amdj!B08M0500.nsbtp` | `BTP0: no pattern tracks.` (ledger wraps it as `Exception calling Render ...`) | `src/DqixDesktop/DqixModelResources.cs` `DqixAnimationFormats.ReadBtp` line 3409. Reader **yes**. | These 5 files have no proved pattern tracks under the current reader; layout unproven. |
| B6 | Data-table NAT layouts (data-table/NAT: enchab 5; combined itemdt 5; itemdt_b_es 1; itemdt_def 1; mons_info2 1; verinfo 1) | 14 (14) | `fat:6468!0` `data/data/prm/enchab.gp2!enchab_es.nat`; `fat:6474!0` `data/data/prm/itemdt.gp2!itemdt_en.nat`; `fat:6476!3` `data/data/prm/itemdt_b.gp2!itemdt_b_es.nat`; `fat:6478!0` `data/data/prm/itemdt_def.gp2!itemdt_def.nat`; `fat:6513` `data/data/prm/mons_info2.nat`; `fat:6519` `data/data/prm/verinfo.nat` | Ledger text (old text export) plus NAT reader text, e.g. combined itemdt: `combined itemdt layout not proved: head low12=1423; DQIX-3DS d2198899ca8f5469e8d72eabc90b93c63cb3de6d tools/dqixitem.py parse_items reads records at 0x20, Dragon-Quest-IX-Modern 052943b8ee519cea23e8d48d0baac214b489c8f3 runtime/mapmarks.c icon_of reads records at 0x0C; references disagree and no field map is proved`; enchab: `head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B; refused-families-2026-12-11)`; itemdt_b_es: `equipment names block holds 180 names for 183 entries: 64N+100+L closes, but names are not applied`; itemdt_def: `itemdt_def layout raw: 64N+100 closes (N=245, 15,780 B) but the words at +4 are not item ids and no field map is proved`; mons_info2: `head count/text-size split does not apply; text starts 32,301 of 32,588 B (refused-families-2026-12-11)`; verinfo: `head count 27/text size 0 does not close at stride 2..64; text starts 164, count 20 vs 10 not proved` | `DqixGameplayData.cs` `DqixNatPreview.Read` lines 2261 (combined itemdt), 2263 (`itemdt_def`), 2265 (`enchab`), 2267 (`mons_info2`), 2269 (`verinfo`); `DqixNatPreview.ParseItemEquipment` line 2442 (`itemdt_b_es`). Reader **yes**; NAT panel parses 289/303. | Layouts unproved or reference repos disagree (combined itemdt stride 0x20 vs 0x0C); itemdt_b name count mismatch 180 vs 183; itemdt_def has no field map; enchab/mons_info2/verinfo have no closing stride. |
| B7 | Cell affine object (cell/RECN) | 5 (5) | `fat:1428!0!2` `data/data/ani/oq2.gp2!oq2_de.pac!obj_q2.NCER` (Object 3); `fat:1428!4!2` `...oq2_en.pac!...` (Object 2) | `Object 3 is a affine object, which is not drawn.` (ledger: `ShowCell refused: ... \| view=...`; en row says Object 2) | `DqixNitroCell.cs` `DqixNitroCellRaster.Compose` line 642; caught by `DqixNitroCellView.ShowCell` (`DqixNitroCellView.cs` line 121). Reader **yes**; 128/138 cell rows pass. | Affine objects are decoded but not drawn; affine draw support/proof is missing. |
| B8 | Cell empty static cell 0 (cell/RECN) | 5 (5) | `fat:1429!0!2` `data/data/ani/oqmsg.gp2!oqmsg_fr.pac!obj_quest.NCER` (fr/en/it/de/es) | Reader status: `Static cell 0 has no objects, so the cell is empty (no NANR sequence in this package; no timing is claimed).` Export refuses: `No cell frame is displayed: Static cell 0 has no objects, ...` (ledger wraps it as `Exception calling ExportCellFrame ...`) | `DqixNitroCellView.cs` `DqixNitroCellView.ShowCell` line 138; `DqixGameplayData.cs` `DqixViewerExports.ExportCellFrame` line 1246. Reader **yes**. | Cell 0 is a valid empty static cell and there is no NANR sequence; no frame is shown. Need proof whether later cells hold objects and a display rule that does not claim timing. |
| B9 | Package GPC1 prefixed (package/GPC1) | 2 (2) | `fat:3239` `data/data/effect/ev99_liner.gp1`; `fat:3240` `data/data/effect/ev99_ship.gp1` | `Expected a GPC1/GPC2 container.` | `DqixGpcVerifier.cs` `DqixGpcVerifier.Read` line 157, reached through `DqixPackage.Read` line 285. Agent 2 probe sends GPC1/GPC2 to `DqixPackage.Read` (`tests/agent2/DqixAgent2CoverageProbe.cs` line 318). Reader **yes for the real path**: `DqixGpcVerifier.ReadPackedGpc1` line 146 and `DqixContainerReader` wrapper/prefixed-GPC1 path open both (containers-evidence-2026-12-17); inventory opened 8,193/8,193. | The Agent 2 harness used the GPC-only reader for prefixed `.gp1` rows, so the refusal is a measurement-path defect. Preview evidence exists in the container record but not in the per-row manifest; converted export is still not measured. |
| B10 | Package empty GPC2 (package/GPC2) | 2 (1) | `fat:6638` `data/data/scenario/D06G0.gp2`; `fat:7487` `data/data/scenario/X04P0.gp2` | `A package with no members is not a package.` | `DqixGpcVerifier.cs` `DqixPackage.Read` line 305 (same text in `DqixResourceAccess.cs` line 614). Reader `DqixGpcVerifier.Read` decodes both as valid 28-byte GPC2 headers with zero members. | Product rule refuses a valid empty package. An owner decision/display rule is needed; raw export of both is verified in the container record. |
| B11 | Sound-defines SADL (sound-defines/SADL) | 1 (1) | `fat:7512` `data/data/sound/sound_data.sadl` | `refused: no #def header.` | `DqixGameplayData.cs` `DqixSoundDefinesPreview.Read` lines 3547/3553. Reader **yes**; 3 other SADL rows pass. | File has no `#def` header; layout/format unproved. The six-repo check recorded in `sound-defines-2026-12-17.md` found no SADL reader. |
| B12 | Model member name identity (model/BMD0) | 1 (1) | `fat:1965!0` `data/data/chara_sub/s043f01.chr!s043??01.nsbmd` | `member s043??01.nsbmd not found in data\data\chara_sub\s043f01.chr` (ledger also carries the model-first-frame not-measured text after `\|`) | Not a product reader refusal. It came from the one-off glTF full-row harness resolving the inventory name; `DqixGltfExport` is in `src/DqixDesktop/DqixModelResources.cs` line 9792. Reader resolves the member as `s043ｆ01.nsbmd` (fullwidth `ｆ`); the Models-tab audit row 179 shows it renders `ok`. | Inventory replaces the non-ASCII name with `??`, so the harness lookup missed it. Needs name identity resolution/harness re-run, not a model decoder. |

Subcounts for B: 1,831 + 126 + 794 + 657 + 1 + 14 + 5 + 14 + 5 + 5 + 2 + 2 + 1 + 1
= **3,458** rows.

### C. No specialized viewer / generic inspector only — 646 rows

All 646 open the generic inspector (metadata, bounded hex, raw extraction); the
earlier access audit measured 646/646 metadata, hex and raw extraction with
matching SHA-256. None is a container preview failure.

| ID | Group (family/format) | Rows (unique) | Representative rows | Exact reason | Code location | Reader / blocker |
| --- | --- | ---: | --- | --- | --- | --- |
| C1 | Code (overlay 35, overlay-table 2, NDS-header 1, FNT-table 1, FAT-table 1, ARM9-image 1, ARM7-image 1) | 42 (39) | `fat:0` `overlay/overlay_0000.bin`; `region/header`; `region/arm9-overlay-table` | `No viewer for code entries yet.` | `src/DqixDesktop/Shell/AllFilesPage.cs` `DqixAllFilesRoute.Route` lines 227-228 -> Generic inspector; `DqixGenericInspectorPanel` line 2298. | No reader. Platform code/tables, not game assets; generic inspector only. |
| C2 | ROM-region banner (rom-region/banner) | 1 (1) | `region:banner` `region/banner` | `No viewer for rom-region entries yet.` | `DqixAllFilesRoute.Route` lines 227-228. | No reader. Platform banner, not a game asset. |
| C3 | Minimap-manifest (minimap-manifest: MBK 2, MAP 1) | 3 (3) | `fat:6457!39` `data/data/pack_lv5/minimap.gp2!C01M0001.MBK`; `fat:6457!110` `...C01M0000.MBK`; `fat:6457!326` `...C01M0000.MAP` | `No viewer for minimap-manifest entries yet.` | `DqixAllFilesRoute.Route` lines 227-228. | No reader. Six-repo check found no `.MBK`/`.MAP` layout (`minimap-manifest-2026-12-17.md`: 51,158 B, 14,444 B, 81,643 B); layout unknown. |
| C4 | Unknown `.svn` metadata (unknown/unknown) | 265 (122) | `fat:1475!52` `data/data/bin/btarc.nsarc!.svn/entries`; `fat:1475!53` `...!.svn/format` | `Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.` | `DqixAllFilesRoute.Route` lines 229-234; constant `UnknownEntryGenericReason` line 135. | No reader. 259 `.svn-base` + 6 `.svn` metadata (entries 3, format 2, all-wcprops 1); version-control leftovers, not game assets. |
| C5 | Unknown event-localization placeholders (unknown/unknown `.bin`) | 250 (1) | `fat:3722!1` `data/data/event/ev01350.gp2!ev01350_de.bin`; `fat:3722!2` `...ev01350_es.bin` | Route reason: `Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.` Reader has a named refusal if routed: `refused: <leaf> is a 16-byte event-localization placeholder (00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00; u32 values 0, 16, 0, 0) in all 250 census occurrences; no count, terminator, or reference layout is proved; not rendered.` | `DqixAllFilesRoute.Route` lines 229-234. Reader refusal in `DqixGameplayData.cs` `DqixLooseBinPreview.Read` line 4919/4920; `DqixLooseBinPreview.Claimed` line 4751 claims only the 3 proved loose paths. | No layout. All 250 are identical 16-byte placeholders; no content to preview. Optional: route to Loose BIN for the named refusal (0 rows gained). |
| C6 | Unknown tdata CountOffset sections (unknown/unknown `.bin`) | 85 (33) | `fat:7514!0!0` `data/data/tmap/tdata.gp2!tdata_fr.pac!0000.bin`; `fat:7514!0!1` `...0001.bin` | `No viewer for treasure-map tdata CountOffset section (.bin member of tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer format.` | `DqixAllFilesRoute.Route` line 233; constant `TdataSectionReason` line 136. Product container reader `DqixContainerReader` opens the 5 CountOffset containers (85 members); no section content reader. | 5 `tdata_*.pac` CountOffset containers × 17 mixed `.bin` sections. No single confirmed format; needs research-repo evidence/format proof. |

Subcounts for C: 42 + 1 + 3 + 265 + 250 + 85 = **646** rows (199 unique
contents). Container/member share: 265 + 250 + 3 + 85 = 603.

### D. Gap — 7,463 rows (176 unique)

- Examples: `gap:0x00000200` `unreferenced/0x00000200..0x00004000` (15,872 B,
  mixed content: 15,686 zero + 185 non-fill, no known container magic);
  `gap:0x0009FD00` `unreferenced/0x0009FD00..0x0009FE00` (256 B).
- Content: 7,462 rows are all-`0xFF` fill; 1 row is the mixed gap above. The 176
  unique hashes come from varying fill lengths and that one mixed gap.
- Exact reason: `Unknown entry: no viewer can be chosen for it.` Route returns
  `None` (no panel) in `src/DqixDesktop/Shell/AllFilesPage.cs`
  `DqixAllFilesRoute.Route` line 232 (`IsGapRow`).
- Reader: none. Blocker: proven ROM gap/non-asset, excluded from the non-gap
  denominator. Not a coverage target. Raw export path has 3 gap defects (Defects).

### E. Strict-only partial support: BCFG clip-list rows — 3,652 rows (2,035 unique)

- These rows are **counted as fully supported** by the ledger rule because
  `preview=yes` and `converted_export=yes`. They are not in the 29,282; they are
  in the strict count of 32,934.
- Example: `fat:1475!34!0` `data/data/bin/btarc.nsarc!eb0000.chr!eb0000.bcfg`.
- Reader `DqixBcfgReader` decodes the two header words and the clip-name table
  only. Preview/export is a clip list, not animation playback. Timing, looping,
  frame transforms, opcodes and animation playback are not decoded
  (`agent2-v1-completion-2026-12-18.md` §Decoder; `DqixBcfgPreview.Read` in
  `DqixGameplayData.cs`). Blocker: format layout research for the full BCFG
  script; no guessing. The same work covers the 126 refused variants in B2
  (3,778 BCFG rows total).

## Existing material checked (no re-invention)

| Source | What it already gives | What this rundown adds / what changed |
| --- | --- | --- |
| `docs/workbench/coverage-ledger.csv` and `coverage-ledger-summary.md` | Canonical per-row state, hashes, reasons | Recomputed all counts on `a3340cb`; grouped all 29,282 non-supported rows by family and cause. Ledger unchanged since 2026-12-18; no regeneration needed. |
| `docs/workbench/agent2-v1-completion-2026-12-18.md` | Closest earlier rundown: preview 82,963 / converted export 83,579 tables, named refusal register, per-family limits | Reuses its reason strings. Adds disjoint state partition, unique counts, 35 format groups, exact code locations, 603/646 member-routing breakdown and ranked steps. Its refusal register had the model refusal and BCFG partial limits; this report ties each to a ledger row count. |
| `docs/workbench/universal-access-routing-audit-2026-12-17.md` | 95,922 viewer / 646 generic inspector / 7,463 no-panel; 22 destination targets; 0 empty outcomes | Unchanged on `a3340cb`. Reused for the 646 generic-inspector breakdown and container/member share. |
| `docs/workbench/next-cycle-capability-matrix-2026-12-17.md` | 27-family decode / GUI preview / export matrix; earlier priorities: routing, package/text verification, texture/sprite association | Priorities were written before the last evidence waves; this rundown re-ranks the remaining non-supported rows by yield for effort. Model preview now has a 2026-12-22 audit, which changes its effort from "new preview run" to "map existing evidence". |
| `docs/workbench/prioritized-remaining-viewer-work-2026-12-16.md` | P0 wiring (event/battle, text, script, font), P1 evidence (sprite, animation, map, movie/audio, text/data-table, cell/texture-member), P2 no-viewer, P3 non-asset | Most P0/P1 items are now done or superseded: routing 95,922/96,568 non-gap, event/battle/text wired, sprite/animation/map/audio/movie/cell full-row manifests in the ledger. Remaining P1/P2 rows are the groups above. |
| `docs/workbench/refused-families-2026-12-11.md` | Early NAT-family ranking (17 of 81 proved) | Superseded by `nat-data-tables-2026-12-17.md`: NAT panel 289/303 pass, 14 refused. Those 14 are B6. |
| `docs/workbench/export-no-evidence-family-verdicts-2026-12-16.md` | 9 no-evidence families / 14,378 rows; no-reader verdicts | Stale for effect-table, screen-layer and sound-defines readers (now readers/panels exist; the ledger counts effect-table 107 and screen-layer 38 fully supported, sound-defines 3/4). texture-member, unknown, minimap-manifest, code, rom-region and unreferenced remain no-evidence; now given named reasons. |
| `docs/workbench/missing-functionality-2026-12-16.md` | Earlier 455 no-viewer asset list | Superseded by routing audit and generic-inspector fallback: no-viewer non-gap rows are now 646 generic-inspector rows with named reasons. |
| `docs/workbench/models-tab-render-audit-2026-12-22.md` and `...-list.md` (committed at `a3340cb`) | New headless Models-tab audit of 8,804 listed models, under load: 7,859 clean, 646 pink defect, 39 blank, 260 load refused; all 6 clip/pose groups described | Ledger has not yet mapped these results to the 8,821 export-only model rows. It makes A1 the first group to tackle (small effort, existing evidence). |
| `docs/workbench/ASSET-COVERAGE-*` (e.g. `ASSET-COVERAGE-NSB-MODEL-COMPATIBILITY-RESEARCH.md`, NAT/audio research) | Older capability taxonomy and read-only research; proven/inferred/candidate/unknown labels | Not a rundown. Used only for blocker evidence; no earlier complete unsupported rundown was found. |
| `docs/workbench/containers-evidence-2026-12-17.md`, `loose-bin-2026-12-17.md`, `minimap-manifest-2026-12-17.md`, `nat-data-tables-2026-12-17.md`, `sound-defines-2026-12-17.md` | Per-reader real-data evidence, six-repo records, sample hashes | Supplied the reader-exists and blocker statements for package, loose `.bin`, minimap-manifest, NAT and sound-defines groups. |

Research repositories: no local clones remain (`%TEMP%/dqix-refs` is absent).
Earlier six-repo checks are recorded in the docs at pinned commits:
Dragon-Quest-IX-Modern `052943b8ee519cea23e8d48d0baac214b489c8f3`,
DQ9Recompiled `51dc7350d74e75c1ff252ae351fd226a90908842`,
ZevyaDev/dqix-decomp `a106274e8358f70e2f37ddad5edafc97205ac1cf`,
DQIX/dqix-decomp `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7`,
DQIX-3DS `d2198899ca8f5469e8d72eabc90b93c63cb3de6d`,
dqix-enhanced `49060dd7f1f44797264d44a157acfa60bfc13ab4`. No new repo lookup
was done for this report; each group that needs research says so below.

## Ranked next steps (yield for effort)

"Rows recovered" is the potential gain up to the group size; only honestly
measured preview/export passes may become supported. No step relaxes accuracy
rules or guesses names, types or layouts.

| Rank | Group (ID) | Rows recovered (potential) | Effort | Evidence or source needed |
| ---: | --- | ---: | --- | --- |
| 1 | Model first-frame preview (A1) | **8,821** (8,720 unique) | **Small** | Map `models-tab-render-audit-2026-12-22-list.md` (8,804 listed models; 7,859 clean, 646 pink, 39 blank, 260 load refused; production headless path) to the 8,821 inventory rows; write a per-row preview manifest; record defects/refusals honestly. No new decoder; `DqixModelResources.Load`/`LoadThumbnail`, `DqixGltfExport`. |
| 2 | Package converted export (A2) | **8,189** (7,617 unique) | **Medium** | Owner decision on what "converted export" means for a container; then a per-row manifest over existing container open + member extraction/raw hashes (`containers-evidence-2026-12-17.md`, `DqixContainerReader`/`DqixContainerView`/`DqixPackage.ExportMembers`, Agent 2 probe). Preview already passes 8,189; if converted export must be non-raw converted output, this group cannot become full without member converters. |
| 3 | Texture-member NCGR/NCLR per-row wiring (B1 subset) | **363** (NCGR 224, NCLR 139; 249 unique) | **Medium** | Wire existing `DqixGraphics.ReadNcgr`/`ReadNclr` to per-row preview/export with canonical image association; need product per-row association + manifest (`src/DqixDesktop/DqixTextureViewer.cs` `OpenTextureRow`/`ResolveTextureAssociation`; texture-member audits). |
| 4 | Text record-count rows (B3a: 290 `.nat` + 504 `.mes`) | **794** (478 unique) | **Medium** | Triage 290 text-family `.nat` rows through existing `DqixNatPreview.Read` and record results (the 303 NAT panel rows have no ID overlap; 289/303 pass there); triage 504 `.mes` against `DqixMesFont`/font evidence or prove they are not dialogue tables. Sources: `nat-data-tables-2026-12-17.md`, `DqixNatPreview.Read`, `DqixTextTable.Read`; no guessing. |
| 5 | Font converted export mapping (A4) | **25** | **Small** | Map `DqixFontLibrary.Export` 539-entry manifest (537 PNG masks + 2 metadata; `export-font-full-manifest-2026-12-16.tsv`) to the 25 `.mes` occurrence rows; add per-row evidence. |
| 6 | Movie in-app preview manifest (A5) | **6** | **Small** | Map existing 6/6 in-app 24-frame preview evidence and MP4 export to a per-row manifest (`all-files-broken-viewer-associations-2026-12-16.md`, `export-full-row-verification-2026-12-16.md` §1.3/1.5, `DqixMoviePlayer`). |
| 7 | Audio preview per row (A6) | **3** | **Small** | Record per-row playback/preview evidence for the 3 SDAT archives (`DqixAudioBrowser`, WAV export in `export-full-row-verification-2026-12-16.md` §1.4). Full audio sequence scope (1,982 sequences) remains a separate, larger limit. |
| 8 | Package GPC1 prefixed (B9) | **2** | **Small** | Re-run the Agent 2 package preview through `DqixContainerReader`/`DqixGpcVerifier.ReadPackedGpc1` instead of `DqixPackage.Read` for GPC1; preview evidence exists in `containers-evidence-2026-12-17.md`. Export definition from A2. |
| 9 | Package empty GPC2 (B10) | **2** (1 unique) | **Small** | Owner decision on displaying a valid 28-byte GPC2 with zero members as a named empty package instead of throwing "A package with no members is not a package." (`DqixGpcVerifier.Read`, `DqixPackage.Read`; containers evidence). |
| 10 | Model member name identity (B12) | **1** | **Small** | Re-run the glTF lookup using the reader-resolved fullwidth member name (`s043ｆ01.nsbmd`) or fix inventory name normalization; evidence: `models-tab-render-audit-2026-12-22-list.md` row 179, `containers-evidence-2026-12-17.md` §3. |
| 11 | Texture-member BNSC/BNCG/BNCL (B1 remainder) | **1,468** (BNSC 690, BNCG 408, BNCL 370; 848 unique) | **Large** | Product per-row composition/decoder or canonical-image mapping for BNSC/BNCG/BNCL. Test-only `BnCompose` covers 149 BNSC screens (`tests/v1-01/Invoke-DqixBnscCompose.ps1`); extend with evidence, not guesses. |
| 12 | BCFG partial clip-list rows (E1) and layout variants (B2) | **3,652** strict-only (2,035 unique) + **126** refused (3 unique); 3,778 total | **Research needed** | Decode timing, looping, frame transforms, opcodes and full BCFG animation playback; resolve the 126 layout variants (`10 A0 00 00` head). Six-repo BCFG check is recorded in `agent2-v1-completion-2026-12-18.md`; reader `DqixBcfgReader`/`DqixBcfgPreview.Read` (`DqixGameplayData.cs`). |
| 13 | Text map `.dat` block offset (B3b) | **657** (289 unique) | **Research needed** | Identify the real type/layout of 657 `data/data/map/*.ambl!*.dat` members (not dialogue text tables); use map research/docs and six-repo evidence; do not guess a text layout. |
| 14 | Map BMBL preview/export (A3) | **667** (664 unique) | **Large** | Per-row map harness manifest plus BMBL payload preview/export proof (only 3/667 sample map exports; BMBL payload preview not proved; 219/669 3D links unlinked in baseline). Sources: `DqixAreaScenes`, `DqixMapViewPanel`, `DqixMapGeometryExport`, map docs. |
| 15 | Cell affine object (B7) | **5** | **Medium** | Add affine-object draw support/proof in `DqixNitroCellRaster.Compose` (`DqixNitroCell.cs` line 642); need format evidence for the affine transform layout. |
| 16 | Cell empty static cell 0 (B8) | **5** | **Medium** | Prove whether later cells hold objects in the 5 `obj_quest.NCER` packages; add a display rule for a proved non-empty cell or a named empty-cell result with no timing claim (`DqixNitroCellView.ShowCell` line 138, `DqixViewerExports.ExportCellFrame` line 1246). |
| 17 | Unknown tdata CountOffset sections (C6) | **85** (33 unique) | **Research needed** | Format proof for the 17 mixed `.bin` sections in 5 `tdata_*.pac` CountOffset packages; sources: `containers-evidence-2026-12-17.md`, `DqixContainerReader`/CountOffset, six-repo checks. |
| 18 | Data-table NAT layouts (B6) | **14** | **Research needed** | Resolve six layouts: combined `itemdt` stride disagreement (0x20 in DQIX-3DS `d2198899…` vs 0x0C in Dragon-Quest-IX-Modern `052943b8…`), `itemdt_b_es` names 180 vs 183, `itemdt_def` field map, `enchab` stride, `mons_info2`/`verinfo` splits. Sources: `nat-data-tables-2026-12-17.md`, `refused-families-2026-12-11.md`, `DqixNatPreview.Read` lines 2261-2269, `ParseItemEquipment` line 2442. |
| 19 | Animation BTA0 frame count (B4) | **14** | **Research needed** | Inspect the 14 real `.nsbta` files (e.g. `M05M00L2.nsbta`) against `DqixAnimationFormats.ReadBta` line 3429; prove frame-count bounds/layout; animation docs. |
| 20 | Animation BTP0 pattern tracks (B5) | **5** | **Research needed** | Inspect the 5 real `.nsbtp` files (e.g. `B08M0500.nsbtp`) against `DqixAnimationFormats.ReadBtp` line 3409; prove pattern-track layout. |
| 21 | Minimap-manifest MBK/MAP (C3) | **3** | **Research needed** | Find a `.MBK`/`.MAP` layout; six-repo check found none (`minimap-manifest-2026-12-17.md`); sizes and heads 51,158 B `A5 00 C7 D2`, 14,444 B, 81,643 B `A3 01 3E E7`. |
| 22 | Sound-defines SADL (B11) | **1** | **Research needed** | Identify `sound_data.sadl` layout without `#def` header; six-repo check found no SADL reader (`sound-defines-2026-12-17.md`). |
| 23 | Text DWC utility.bin (B3c) | **1** | **Research needed** | Prove or refuse the `data/dwc/utility.bin` text layout (declares 3,152 strings, block holds 1,286); one file, low yield. |
| — | Generic inspector non-assets (C1 42, C2 1, C4 265, C5 250) | 0 | No coverage effort | Already have metadata, bounded hex and raw export; code/ROM/svn/placeholders are not game assets. Optional small task: route the 250 placeholders to `DqixLooseBinPreview` so the named placeholder refusal shows (0 rows gained). |
| — | Gap (D) | 0 | No coverage effort | 7,462 all-`0xFF` fill + 1 mixed gap; proven non-asset gap, excluded from the non-gap denominator. |

Ordering notes: steps 1–10 are evidence/mapping work over existing readers and
give the best yield for effort. Steps 2 and 9 need an owner decision before they
can recover rows. Steps 11–16 need real decoder or display work. Steps 17–23
need reference-repository or format proof and are ranked last by yield/effort.

## Status

### Completed

- Recomputed full-inventory counts on `a3340cb` from the canonical ledger and
  inventory; verified sums to 104,031 and reconciled with the coverage verifier.
- Defined a disjoint state partition (sums to 104,031) and mapped every
  requested label to exact counts.
- Grouped all 29,282 non-supported rows by 27 families, 35 family/format groups
  and cause groups A–E; each group has count, unique content count, real
  examples, exact refusal, code file/function, reader status and blocker.
- Checked existing material (`universal-access-*`, `ASSET-COVERAGE-*`, earlier
  rankings, Agent 2 completion and 2026-12-22 Models-tab audit) and recorded
  what changed.
- Wrote and committed `docs/workbench/unsupported-files-rundown-2026-12-22.md`
  on `work/q3c-unsupported-rundown`; pushed the branch to both remotes.

### Verified

- `tests/coverage/Verify-DqixCoverageLedger.ps1` -> PASS on `a3340cb`
  (elapsed 265,817 ms under load): rows 104,031; non-gap 96,568; preview yes
  82,963; preview_family_run 3,428; converted_export yes 83,579; raw_export
  96,571 all / 96,568 non-gap; failure yes 29,655 all / 22,192 non-gap.
- Ledger SHA-256 `e615fa022f70584f75d62eb200a902d2b8f6ebeeac82624829501eb460be0479`;
  summary SHA-256 `8c740f37a1bed5343bf8ba708da89b91236bcbc815a3806d352dbb6acec33c11`;
  preview manifest SHA-256 `194daa23357e2f47d4c9da446ee10f4d352d229e18667fd657d05f99c80451f6`;
  converted-export manifest SHA-256 `f36fd1152f29209cff4e4646397ae3be6d0234475639d1eccdc70ae1dabafafd`.
  Ledger preview/converted states match both manifests with 0 mismatches.
- Inventory and ledger core-field mismatches = 0; inventory has 104,031 rows,
  55,471 unique SHA-256, 48,560 duplicate occurrences, 27 families, 53
  family/format groups; 8,193 packages parsed (8,191 with children, 2 empty
  GPC2); 89,044 member occurrences; 0 empty route outcomes.
- All representative example rows in this report were read from the ledger and
  exist with the stated state.

### Remaining

- 29,282 rows remain non-supported today (strict 32,934 with 3,652 partial BCFG
  rows). Section "Ranked next steps" gives the one-group-at-a-time order.
- No product source was changed, so no fix is claimed here.
- Ledger regeneration was not needed and not done.

### Measurements

- Coverage verifier: 265,817 ms under load (Agent 1 and Agent 2 active on the
  same PC).
- Inventory/ledger join and grouping were run read-only with local scripts; no
  sampling.
- The 2026-12-22 Models-tab audit was run by another agent under load (10
  workers on a `J:` copy, wall about 44 minutes): 8,804 listed models, full
  preview 7,859 clean / 646 pink defect / 39 blank / 260 load refused. These are
  that audit's numbers, not re-measured here.

### Defects

- 3 gap rows have `raw_export=yes`, `raw_export_hash_match=yes` and
  `hash_verification=yes`: `gap:0x00000200` (receipt refs) and `gap:0x04D539FC`,
  `gap:0x04F3B3FC` (both 4 B, hash `ad95131b…`, raw-agent1-samples refs). The
  summary says gap rows have no file to export; this is a ledger inconsistency,
  not a coverage gain.
- 373 full rows (`preview=yes` and `converted_export=yes`) still carry
  `failure_reason=yes`: 308 script rows (279 BMMP + 12 BMED old "type byte is not
  LZ10", 4 BMMP declared-size, 13 DAT old scene-count text) and 65 data-table
  rows (old text/typed export refusals). The stale failure field makes `failure
  yes` non-gap 22,192 differ by 373 from the 21,819 non-gap non-supported rows.
- Inventory `ParseStatus` still marks 295 script rows refused even though the
  current readers pass them; inventory was not changed.
- Agent 2's package probe sends GPC1/GPC2 rows to `DqixPackage.Read`, so the 2
  prefixed-GPC1 rows are recorded as refused (`Expected a GPC1/GPC2
  container.`) even though the product container path opens them. This is a
  measurement-path defect (B9).
- Model `fat:1965!0` refusal is a harness name lookup miss: inventory `??`
  substitution versus reader fullwidth `ｆ`; the Models-tab audit row 179 shows
  it renders. Not a model decoder defect (B12).
- Inventory classification quirks (not changed): 290 `.nat` in `text`, 504
  `.mes` in `text` (503 `font.gp2`, 1 `font_lv5.gp2`), 4 game-font `.bin` in
  `unknown`, 3,778 BCFG in `texture-member`.
- Agent 2's gap manifest wraps animation/cell reader messages in PowerShell
  `Exception calling ...` text; named reader messages are preserved in the code
  and in section B of this report.
- `BNSC` etc. generic-inspector wording in the Agent 2 reason is a measurement
  label; the product route for those rows is Textures and the association
  refuses in `NameTextureRefusal` (line 3168). No product crash was seen or
  claimed here.
- No GUI window was opened or viewed; all preview evidence quoted is headless
  or documented evidence, not a visual check.

### Integration

- Branch `work/q3c-unsupported-rundown` from `a3340cb`; one report doc commit.
  No ledger regeneration commit. Master integrates; `release/v1.0-integration`
  was not pushed to. Old `work/q3b-test-flake` and the shared `master` worktree
  were not touched.

### Next action

- Jay/Master: start with **model/BMD0 preview evidence** (8,821 rows, small
  effort): map the 2026-12-22 Models-tab audit to inventory rows and record a
  per-row preview manifest; then take package converted-export definition
  (8,189 rows, owner decision) or the small evidence mappings (font 25, movie
  6, audio 3, GPC1 2, empty GPC2 2, model name 1) in the ranked order.

### Blockers

- A2 package converted export needs an owner definition; raw member extraction
  does not by itself prove "converted export".
- B10 empty GPC2 needs an owner display rule; B1 BNSC/BNCG/BNCL and NCGR/NCLR
  need product per-row association/composition; B2/E1 BCFG need full-script
  format research; B6, B3a, B3b, C6, C3, B11 and B3c need format/layout
  evidence from the pinned six repos or the ROM; research clones are not on
  disk, so only recorded checks are available.
- No new decoder, name or type guessing is proposed; any step without evidence
  stays a named refusal or not-measured row.
