# Named limits register, 2026-12-16

Branch `v1/24-typed-export-and-gap-verdicts` (from `e8453b7`; v1/23 register base), Agent 2, Viewer
Completeness & Export. Feature freeze: no new viewer, no new decoder, no exe build, no
`accept:release`, no tag move, no merge. This register lists each known limit across preview,
export and verification. Each count reconciles with the current matrix, manifests and
evidence docs; v1/24 adds the typed numeric data-table manifest, cleans the 37 historical
sprite rows, and records the no-evidence family verdicts.

## 1. Baseline totals

Census: 104,031 rows in 27 families.

| Measure | Total rows | Proven | Partial | No-viewer |
|---|---:|---:|---:|---:|
| Family-level coverage (`viewer-coverage-matrix-2026-12-16.csv`) | 104,031 | 3,295 (4 families) | 92,775 (15 families) | 7,961 (8 families) |
| Row-level coverage (`viewer-coverage-matrix-2026-12-16.csv`) | 104,031 | 3,295 | 92,155 | 8,581 |

| Measure | Count | Source |
|---|---:|---|
| Preview categories: full / sample / headless / none | 6 fam / 3,428 rows; 8 / 83,107; 4 / 3,926; 9 / 13,570 | `viewer-coverage-audit-2026-12-16.md`; `release-gate-export-evidence-2026-12-16.md` |
| Export evidence: full-resource-family / any verified converted / none | 8 fam / 6,328 rows; 18 / 89,653; 9 / 14,378 | `release-gate-export-evidence-2026-12-16.md` |
| Verification: verification record / no verification | 19 fam / 90,764 rows; 8 / 13,267 | `release-gate-export-evidence-2026-12-16.md` |
| Current export refusals, unique rows: data-table 79 + model 1 + animation 19 + cell 10 + script 13 | 122 | Section 2; manifests below |
| Texture per-row inventory export manifest | 1,495 pass / 0 refused | `export-texture-full-manifest-2026-12-16.tsv` |
| Texture catalog rows accounted: 1,492 source + 734 derived | 2,226 pass / 0 refused | Section 3.1 |
| Typed numeric data-table rows: 61 | 19 pass / 42 named refusals | `export-typed-numeric-full-manifest-2026-12-16.tsv` |

## 2. Export and preview limits by family (named refusals and scope limits)

### 2.1 Data-table: text 303 rows / 224 pass / 79 refused; typed numeric 61 rows / 19 pass / 42 refused

Sources: `export-data-table-manifest-2026-12-16.tsv`;
`export-typed-numeric-full-manifest-2026-12-16.tsv`; `export-full-row-verification-2026-12-16.md`
section 4; `release-gate-export-evidence-2026-12-16.md` Box 5; `DqixTextExport.cs`;
`DqixItemPrices.cs`; `DqixEquipmentTable.cs`; `DqixItemSideExport.cs`.

Text export stays **303 attempted, 224 pass, 79 named refusals, 0 fail** (manifest SHA-256
`08ff4a44...`). The 79 text refusals split into **61 numeric rows** and **18 text-layout rows**.
Typed export is verified separately and no typed pass is counted as a text pass.

**Typed numeric proof (v1/24; 61 rows, 19 pass, 42 named refusals):**
`docs/workbench/export-typed-numeric-full-manifest-2026-12-16.tsv` (61 data rows, 37,098 bytes,
SHA-256 `68462dc95ca75ce5d2379e51721c30d6218cc0cb550a9e4d5ab0cefd5fdae8a6`); each pass row has
a row-specific proof CSV/SHA-256 and source package SHA-256 equal to the census package
SHA-256 (`workspace_match=yes` on all 61).

| Group | Rows | Typed pass | Named typed refusal | Verified typed result / exact refusal |
|---|---:|---:|---:|---|
| `itemdt_<c>_en` (`w,s,b,u,h,a,l,d`) | 8 | 8 | 0 | `item-prices+equipment-stats`; 944 price rows + 944 equipment rows; existing `DqixItemPrices` + `DqixEquipmentTable`; `t` excluded from equipment stats |
| `itemdt_t_en` | 1 | 1 | 0 | `item-prices` only; 234 rows; no equipment-stats table for tools |
| non-English `itemdt_<c>_<lang>` | 36 | 0 | 36 | `No existing typed exporter reads itemdt_<c>_<lang>.nat: DqixItemPrices and DqixEquipmentTable read only itemdt_<c>_en.nat.` |
| `itemdt_<lang>` (`en,de,es,fr,it`) | 5 | 0 | 5 | `No existing typed exporter reads itemdt_<lang>.nat: DqixItemPrices and DqixEquipmentTable read only itemdt_<c>_en.nat; DqixItemsTable measures itemdt_en only as raw slots and exports no itemdt rows.` |
| `itemdt_def` | 1 | 0 | 1 | `No existing typed exporter reads itemdt_def.nat: DqixItemPrices reads only the nine itemdt_<c>_en.nat members and DqixEquipmentTable excludes itemdt_def.gp2; layout stays raw.` |
| `itemplace2` (5 languages) | 5 | 5 | 0 | `item-side-tables`; 5 x 747 = 3,735 rows; existing `DqixItemSideExport` |
| `itemdrop2` (5 languages) | 5 | 5 | 0 | `item-side-tables`; 5 x 263 = 1,315 rows; existing `DqixItemSideExport` |
| **Subtotal** | **61** | **19** | **42** | 51 `itemdt*` rows = 9 pass + 42 refused; 10 item-side rows = 10 pass |

Aggregate exporter outputs from the run: `item-prices.csv` 93,319 B SHA-256
`1c627259f8a787624bd447769eea84afcaaf0bf1463d846bda6206d4e88ebec0` (1,178 rows); `equipment.csv`
72,510 B SHA-256 `dab4b65b731bf34d6eb102a80479c1efca888cc0ecbeb4f2fc20788b2048065d` (944 rows);
`item-side-tables.csv` 396,962 B SHA-256
`2a92cf5a9c3698f95c3e5deac9e7093f6e894821ef57a55f63959bf5f9d5eb3e` (5,050 rows). All five
item-side languages are present, including `en` (the 2026-12-11 spec notes predate the current
census/GPC2 path). No row is counted as both text and typed pass; the text-export status of the
61 numeric rows remains refused with the exact reasons below.

**Text-export status of the 61 numeric rows (unchanged; 0 pass):**

| Group | Rows | Exact text-export reason |
|---|---:|---|
| `itemdt*` | 51 | `no text column: numeric item table (itemdt fields raw; itemdt_def layout raw); not a string table` |
| `itemplace2` / `itemdrop2` | 10 (5 + 5) | `no text column: numeric item side table (value, item id word); typed export in DqixItemSideExport` |

**18 text-layout refusals:**

| Group | Rows | Exact reason | Source |
|---|---:|---|---|
| `mon_list` | 5 | `no proved text framing: mon_list layout not proved (refused-families-2026-12-11)` | data-table manifest |
| `mon_data` | 5 | `no proved text framing: mon_data layout not proved (refused-families-2026-12-11)` | data-table manifest |
| `enchab` | 5 | `no text framing: head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B; refused-families-2026-12-11)` | data-table manifest |
| `mon_btldata` | 1 | `no proved text framing: mon_btldata layout not proved (refused-families-2026-12-11)` | data-table manifest |
| `mons_info2` | 1 | `no text framing: head count/text-size split does not apply; text starts 32,301 of 32,588 B (refused-families-2026-12-11)` | data-table manifest |
| `verinfo` | 1 | `no text framing: head count 27/text size 0 does not close at stride 2..64; text starts 164, count 20 vs 10 not proved` | data-table manifest |
| **Subtotal** | **18** | | |

Check: text export 303 = 224 pass + 79 refused; 79 = 61 numeric + 18 text-layout; 18 = 5 + 5 + 5 +
1 + 1 + 1. Typed numeric proof 61 = 19 pass + 42 refused; 19 = 9 `itemdt` English categories + 10
`itemplace2`/`itemdrop2`; 42 = 36 non-English categories + 5 `itemdt_<lang>` + 1 `itemdt_def`;
item-side 5,050 = 5 x 747 + 5 x 263; item-prices 1,178 = 268+45+183+85+132+78+101+52+234;
equipment 944 = 1,178 - 234 (`t` has no equipment stats). No typed pass is counted as a text pass.

### 2.2 Model: 8,822 rows, 8,821 pass, 1 refused

| Identity | Rows | Exact reason | Source |
|---|---:|---|---|
| `data/data/chara_sub/s043f01.chr!s043??01.nsbmd` | 1 | `member s043??01.nsbmd not found in data\data\chara_sub\s043f01.chr` | `export-model-full-manifest-2026-12-16.tsv`; `export-full-row-verification-2026-12-16.md` |

This is a member-resolution refusal, not a model decoder refusal. No other model row is refused
by the export manifest.

### 2.3 Animation: 15,065 rows, 15,046 pass, 19 refused

Source: `export-gap-closure-manifest-2026-12-16.tsv`; `export-full-row-verification-2026-12-16.md`.
The manifest records the exact exception wrapper: `Exception calling "Render" with "4"
argument(s): "<reason>"`.

| Group | Rows | Exact reason | Rows / identities | Source |
|---|---:|---|---|---|
| BTA0 | 14 | `BTA0: frame count.` | `M05M00L2.nsbta`, `M05M00N2.nsbta`, `X01M01L1.nsbta`, `X01M01N1.nsbta`, `X01M03L1.nsbta`, `X01M03N1.nsbta`, `X01M04L1.nsbta`, `X01M04N1.nsbta`, `X05M01L1.nsbta`, `X05M03L1.nsbta`, `X05M04L1.nsbta`, `X05M10L1.nsbta`, `X05M11L1.nsbta`, `X05M1202.nsbta` | gap-closure manifest |
| BTP0 | 5 | `BTP0: no pattern tracks.` | `B08M0500.nsbtp`, `C01M1000.nsbtp`, `C04M09E8.nsbtp`, `D16M1000.nsbtp`, `S08M0000.nsbtp` | gap-closure manifest |
| **Total** | **19** | | | |

Check: 15,065 = 15,046 pass + 19 refused; 19 = 14 BTA0 + 5 BTP0. The same 19 rows remain
refused in the preview/export scope; no new decoder was written.

### 2.4 Cell: 138 rows, 128 pass, 10 refused

Source: `export-gap-closure-manifest-2026-12-16.tsv` and `export-full-row-manifest-2026-12-16.tsv`. v1/19 full-row manifest attempted 130 of 138 rows (120 pass, 10 refused; first bank per package); v1/20 gap-closure manifest attempted all 138 rows (128 pass, 10 refused; all second banks pass). The same 10 cell rows are refused in both; count them once (10 unique rows). Current result: 138 rows, 128 pass, 10 refused.

| Group | Rows | Exact reason | Identities | Source |
|---|---:|---|---|---|
| Affine objects | 5 | `ShowCell refused: Object 3 is a affine object, which is not drawn.` (4 rows); `ShowCell refused: Object 2 is a affine object, which is not drawn.` (1 row) | 5 rows of `entry_00002/obj_q2.NCER` | both manifests |
| Empty static cell 0 | 5 | `No cell frame is displayed: Static cell 0 has no objects, so the cell is empty (no NANR sequence in this package; no timing is claimed).` | 5 rows of `entry_00002/obj_quest.NCER` | both manifests |
| **Total** | **10** | | | |

Check: 138 = 128 pass + 10 refused; 10 = 5 affine + 5 empty static; affine 5 = 4 Object 3 +
1 Object 2.

### 2.5 Script: 1,068 rows, 1,055 pass, 13 refused

Source: `export-full-row-manifest-2026-12-16.tsv`; `export-full-row-verification-2026-12-16.md`.
All 13 rows are `data/data/tmap/param.pac` members.

| Group | Rows | Exact reason | Members | Source |
|---|---:|---|---|---|
| DAT scene count overrun | 13 | `raw: Declared scene count <N> does not fit in 2417 bytes (largest fitting count 600).` where `<N>` is the row's declared count | `p_500` 7500, `p_501` 7500, `p_502` 6500, `p_503` 8000, `p_504` 7500, `p_505` 8000, `p_506` 7500, `p_507` 6750, `p_508` 6000, `p_511` 8000, `p_512` 7000, `p_513` 8500, `p_514` 8250 | full-row manifest |
| **Total** | **13** | | 13 `p_50x`/`p_51x` `.dat` files | |

Check: 1,068 = 1,055 pass + 13 refused; all 13 have the same framing failure with declared
count greater than the largest fitting count 600. These 13 rows are also in row-level
no-viewer (section 4.2), not in section 4.1 family-level no-viewer.

### 2.6 Cell-animation: 108 rows, 122 sequences, 531 frames; 14 rows with extra sequences

Source: `export-gap-closure-manifest-2026-12-16.tsv`;
`export-full-row-verification-2026-12-16.md`; `viewer-export-closeout-2026-12-16.md`.

| Limit | Row count | Exact reason / detail | Source |
|---|---:|---|---|
| Extra sequences not exported | 14 of 108 | Manifest records `sequences=2;frames=6;first_sequence=0`. Export writes the first valid sequence only. 108 rows hold 122 sequences total, so 14 extra sequences (one per listed row) have no PNG output. 531 frames is the exported first-sequence frame total. | gap-closure manifest |
| Rows with 2 sequences | 14 | `obj_luida`, `opening_cell`, `obj_rikka`, `pen00`; 5 `obj_dqa` rows; 5 `obj_renkin` rows (all NANR) | gap-closure manifest |

Check: 122 sequences = 108 first sequences + 14 extra sequences; 14 rows = 4 named + 5 `obj_dqa`
+ 5 `obj_renkin`. No cell-animation row is refused.

### 2.7 Audio: 3 rows / 3 archives, one complete sequence per archive

Source: `export-full-row-manifest-2026-12-16.tsv`; `export-gap-closure-manifest-2026-12-16.tsv`;
`viewer-export-closeout-2026-12-16.md`.
The 3 rows pass. Each archive exports 1 complete sequence, not all sequences in the archive.

| Archive | Rows | Sequences exported / available | Exact reason / limit | Source |
|---|---:|---:|---|---|
| `bgm` | 1 | 1 / 82 | One complete sequence per archive; 81 sequences not exported. 70,509,440 WAV bytes for exported sequence. | full-row/gap manifests; closeout |
| `se_btl` | 1 | 1 / 1,081 | One complete sequence per archive; 1,080 sequences not exported. 53,098 WAV bytes. | same |
| `se_norm` | 1 | 1 / 819 | One complete sequence per archive; 818 sequences not exported. 53,780 WAV bytes. | same |
| **Total** | **3** | **3 / 1,982** | 1,979 sequences not exported | same |

Check: 1,982 = 82 + 1,081 + 819; exported 3 = 1 + 1 + 1; 1,982 - 3 = 1,979 not exported.
Playback was proved only for `bgm.sdat`; `se_btl`/`se_norm` playback is not re-proved
(`viewer-export-closeout-2026-12-16.md`).

## 3. Texture and sprite association limits

### 3.1 Texture family (BTX0): 1,495 inventory rows, 2,226 catalog rows, 0 refused

Sources: `docs/workbench/export-texture-full-manifest-2026-12-16.tsv` (1,495 data rows,
507,058 bytes, SHA-256 `0297b216b40cc205d0eaa3ecce123c580867a9114d66a4f520e4c6c98f0fea68`);
`docs/workbench/texture-inventory-join-2026-12-16.csv` (1,495 rows, 311,540 bytes, SHA-256
`657729873a981baf3f7a8f22cebac7d774bba69c6bdfd49f31d8953d903a759a`);
`viewer-frame-previews-2026-12-16.md` section 4.

| Item | Count | Exact result / limit | Source |
|---|---:|---|---|
| Inventory rows | 1,495 (1,340 distinct SHA-256; 40 hashes repeated; 155 rows are duplicate-content occurrences) | All 1,495 rows pass; 0 refused. Aggregate manifest PNG rows 23,585; byte sum 29,155,522; per-row `sha256` gives the sorted set hash. | manifest; join CSV |
| Catalog source rows | 1,492 (734 `compressed-expanded` + 758 `nitro-input`; 1,340 distinct SHA-256) | All 1,492 rows pass; 23,452 PNG; 28,995,513 bytes. | manifest; join CSV; catalog export |
| Catalog derived rows | 734 (`... > decoded.nsbtx`, `Parent` = compressed source ID; 719 distinct SHA-256) | All 734 rows pass; 22,694 PNG; 28,594,775 bytes. | manifest; join CSV; catalog export |
| Catalog rows total | 2,226 = 1,492 + 734 | 2,226/2,226 pass; 0 refused; 46,146 PNG; 57,590,288 bytes. Matches the 2026-12-11 catalog run. | manifest; closeout |
| Inventory-to-source join | 5,545 row pairs; 1,492 distinct source rows; 0 unmatched inventory, 0 unmatched source | SHA-256 join; 189 inventory rows link 2 or more source rows; 1,495 inventory rows vs 1,492 source rows is a 3-row count difference at equal 1,340 distinct hashes. | manifest; join CSV |
| Inventory-to-derived links | 769 row-to-derived links on 737 inventory rows (734 distinct derived rows) | Parent link from compressed source row to its single derived child row. `catalog_decoded_ids` is populated on these 737 rows in the corrected join CSV. | join CSV |
| Unique decode files | 1,340 = 719 derived + 621 plain source | All 1,340 pass; 22,843 PNG; 28,425,372 bytes; wall 219,027 ms with 8 threads. Duplicate rows reuse existing hash. | temp harness result recorded in closeout/verification |
| Packed `compressed-expanded` source rows | 734 source rows; 737 inventory rows link at least one | No refusal and no new decoder. Export uses the prepared workspace's existing derived `decoded.nsbtx` child row (`Parent` = compressed source Id). Direct `DqixNsbtx.AttachMissing` on the packed source bytes fails before payload use because existing code reads `TEX0` at byte 20 of the original compressed bytes; the direct-probe error observed in v1/23 was `TEX0 at 20 declares 1409286144 bytes, past 17269`. Existing derived row decodes with the same `DqixNsbtx.Read` / `AttachMissing` and `DqixNsbmdExport.WritePng`. | manifest; closeout |
| Manifest hash rule | 1 row per inventory row | Row `sha256` = SHA-256 of sorted UTF-8 lines `textureName<TAB>width<TAB>height<TAB>pngBytes<TAB>pngSHA256\n`. `width,height` are the first PNG dimensions for that bank. `export_kind` is `derived` or `source`; `export_file` is workspace-relative with `/`. | manifest; frame-previews section 4 |
| Join link column sums | Source links 5,545 on 1,495 rows; derived links 769 | Row-link sums are not distinct catalog rows; distinct catalog rows are 1,492 source + 734 derived = 2,226. | manifest; register |

### 3.2 Texture-member family (5,609 rows): preview/export limit

Source: `viewer-coverage-matrix-2026-12-16.csv` (`texture-member`); `viewer-coverage-audit-2026-12-16.md`;
`viewer-export-closeout-2026-12-16.md`.

| Format / group | Rows | Exact reason / limit | Source |
|---|---:|---|---|
| BCFG | 3,778 | No texture signature. Needs a new decoder for preview/export; no preview run. No new decoder was written under the freeze. | matrix; audit; closeout |
| BNSC | 690 | Inside `.pac`; no preview run recorded. | matrix; audit |
| BNCG | 408 | Inside `.pac`; no preview run recorded. | matrix; audit |
| BNCL | 370 | Inside `.pac`; no preview run recorded. | matrix; audit |
| NCGR | 224 | Inside `.pac`; no preview run recorded. | matrix; audit |
| NCLR | 139 | Inside `.pac`; no preview run recorded. | matrix; audit |
| **Total** | **5,609** | Partial; 1,665 image members inside `.pac` per reader; no converted export evidence; no preview run. | matrix; audit; closeout |

Check: 5,609 = 3,778 + 690 + 408 + 370 + 224 + 139; 1,831 non-BCFG = 690 + 408 + 370 +
224 + 139.

### 3.3 Model texture-binding association limits

Source: `per-resource-capability.md` (model texture-binding sections, 2026-12-11/13);
`viewer-coverage-audit-2026-12-16.md`.

| Limit | Row count | Exact reason / detail | Source |
|---|---:|---|---|
| Models with no textured material | 97 (of the model-texture association subset) | 24 name 9 missing textures (ROM scan 0 hits; only 13 model files own a `TEX0`); 24 area banks carry none; 49 have no zone in this build. These are texture-association limits in the older model-texture proof, not export row refusals; v1/21 model export passes 8,821/8,822 rows. | `per-resource-capability.md`; model manifest |
| Models refused as not unique | 10 of the 49 no-zone models (subset; do not add to 97 again) | Picture name is held identically by two banks, so the binding is refused as not unique. | `per-resource-capability.md` |
| Models with no material record | 4,510 (older model count; separate subset) | No material record in the older model population; retained as an association limit, not a current export refusal. | `per-resource-capability.md` |

### 3.4 Sprite family and sprite association limits

Sources: `viewer-frame-previews-2026-12-16.md` section 3;
`release-gate-export-evidence-2026-12-16.md`; `resource-failures.csv`;
`per-resource-capability.md`.

| Limit | Row count | Exact reason / detail | Source |
|---|---:|---|---|
| Current sprite preview/export refusals | 0 of 1,526 | 1,526/1,526 pass; 4,592 preview frame PNGs; 60 wide version-4 rows accepted with exact-source approval (49 approved hashes cover 60 paths). No current refusal. | frame-previews section 3; release-gate |
| Historical admitted `resource-failures.csv` rows | 37 rows in class `SPRITE-LANGUAGE-ADMITTED-WIDE-V4`; 49 approved hashes cover 60 wide-v4 rows | v1/24 cleanup: these 37 rows are now status `PASS` historical admitted entries with the approval reference (`DqixSpriteLayoutApproval.ApprovedHashes`; 49 approved hashes cover 60 paths) in reason and evidence; class, path and hash kept. All 37/37 hashes are in the approval list; 0 `FAIL` rows remain in the class. Current sprite result is 1,526/1,526 pass, 0 refused. `resource-failures.csv` now has 1,769 rows: PASS 81, FAIL 1,148, UNIMPLEMENTED 529, NOT_APPLICABLE 11. | `resource-failures.csv` (SHA-256 `f56cca96...`); frame-previews section 3; per-resource-capability |
| Historical headless export refusals (Phase 0) | 12 of 1,381 offered (1,369 pass; 78 `.gp2` rows not offered then) | `Wide version-4 sprite selectors >=5 require exact-source caller layout approval.` Historical run before approval; current family has 0 refused. | `per-resource-capability.md`; `resource-evidence-contracts-2026-12-12.md` |
| Duplicate language rows | 11 byte-identical duplicates | 11 duplicate occurrences collapsed; 26 admitted; 0 unapproved refusals. These are not current export refusals. | `per-resource-capability.md` |

## 4. No-viewer and row-level preview limits

### 4.1 Five no-viewer families that need a viewer: 455 rows

Source: `viewer-coverage-matrix-2026-12-16.csv`; `viewer-coverage-audit-2026-12-16.md`;
`release-gate-export-evidence-2026-12-16.md`.

| Family | Rows | Exact reason | Source |
|---|---:|---|---|
| data-table | 303 | No dedicated data-table viewer; All Files tab shows raw/hex only; `.nat` route to Text needs `v1/06`. Text export CLI passes 224/303 and refuses 79 (section 2.1). | matrix; audit |
| effect-table | 107 | No reader/viewer (no effect-table reader class); All Files shows raw/hex only. | matrix; audit |
| screen-layer | 38 | `LI5` header known; body not decoded; no reader/viewer (raw/hex only). | matrix; audit |
| sound-defines | 4 | 3 `#def` rows: `plain #define text, no parser`; 1 `SADL` row: `type not LZ10`. No viewer. | matrix; audit |
| minimap-manifest | 3 | 2 `MBK` rows and 1 `MAP` row: `.MBK`/`.MAP` coding not found; no reader/viewer. | matrix; audit |
| **Total** | **455** | | |

Check: 455 = 303 + 107 + 38 + 4 + 3; sound-defines 4 = 3 `#def` + 1 `SADL`; minimap-manifest
3 = 2 `MBK` + 1 `MAP`.

### 4.2 Non-target no-viewer families and row-level no-viewer

Source: `viewer-coverage-matrix-2026-12-16.csv`; `viewer-coverage-audit-2026-12-16.md`.

| Family / group | Rows | Exact reason | Source |
|---|---:|---|---|
| code (`overlay` 35, `overlay-table` 2, `ARM7` 1, `ARM9` 1, `FAT` 1, `FNT` 1, `NDS-header` 1) | 42 | ROM platform data; not a previewable game asset; no viewer. | matrix; audit |
| rom-region (`banner`) | 1 | ROM banner region; no viewer; not a previewable game asset. | matrix; audit |
| unreferenced (gap) | 7,463 | Layer=gap; unreferenced ROM gaps; not game assets; not previewable. | matrix; audit |
| **Family-level no-viewer total** | **7,961** | = 455 (5 viewer families) + 42 + 1 + 7,463 | matrix |
| script/DAT rows | 13 | Refused DAT records (`raw: Declared scene count ...`); marked no-viewer at row level (section 2.5). | matrix; full-row manifest |
| unknown unresolved rows | 607 | Unresolved rows in unknown family; no reader/viewer. 504 `.bats` parse and pass; 259 `.svn-base` are version-control metadata; 342 `.bin` + 6 ROM loose rows are unclassified. | matrix; audit |
| **Row-level no-viewer total** | **8,581** | = 7,961 + 13 + 607 | matrix |

Check: 7,961 = 455 + 42 + 1 + 7,463; 8,581 = 7,961 + 13 + 607; 42 = 35 + 2 + 1 + 1
+ 1 + 1 + 1. Row-level partial 92,155 contains the 13 script rows and 607 unknown rows that
are family-level partial but row-level no-viewer: 92,775 - 13 - 607 = 92,155; 3,295 + 92,155
+ 8,581 = 104,031.

### 4.3 Other preview limits in partial families

Source: `viewer-coverage-matrix-2026-12-16.csv`; `viewer-coverage-audit-2026-12-16.md`;
`release-gate-export-evidence-2026-12-16.md`.

| Family | Rows | Exact limit / reason | Source |
|---|---:|---|---|
| text | 49,041 | Partial: 23,214 decoded of 24,009, 795 refused; no family-wide preview run; Gameplay typed grid covers 6,451 loose rows, 0 refused, but excludes package text members; `.mes` route to Fonts needs `v1/06`. | matrix; audit |
| package | 8,193 | Partial: GPC-only `DqixPackage`; only 3 probe packages; NARC, PAC and CountOffset need `v1/06` wiring; matrix records 8,522 decoded of 8,994 and 472/351 refused (format/side counts as recorded in matrix). | matrix; audit |
| map | 667 | Partial: 3 real maps exported (catalog 3/664); Maps tab uses OBG, not BMBL; BMBL preview/route is outside the viewer; no per-file route. | matrix; audit; closeout |
| collision | 1,178 | Partial: export 1,178 pass; direct per-file preview missing; collision layer shows only inside 3D area view. | matrix; audit |
| script | 1,068 | Partial: 1,055 pass, 13 DAT refused (section 2.5); panel is not routed in the main window (`v1/06`). | matrix; audit; full manifest |
| battle-action | 1,011 | Partial: 1,011 pass / 0 refused; panel is not routed in the main window (`v1/06`). | matrix; audit; closeout |
| event-script | 736 | Partial: 736/736 parse and render, 0 refused (735 distinct PNG SHA-256, 35,687,618 B; full-row export 736/736 pass); panel is not routed in the main window (`v1/06`). The older 735/736 reader caveat in frame-previews is superseded. | matrix; audit; full-row manifest |
| cell | 138 | Partial: 128 pass, 10 refused (section 2.4); only 3 banks have frame proof; no All Files route (`v1/06`). | matrix; audit; gap manifest |
| cell-animation | 108 | Partial: 108 pass; 14 rows have extra sequences not exported (section 2.6); export button/All Files route needs `v1/06`. | matrix; audit; gap manifest |
| animation | 15,065 | Partial: 15,046 pass, 19 refused (section 2.3); not all rows are frame-rendered in preview; frame PNG export needs main-window/All Files route (`v1/06`). | matrix; audit; closeout |
| unknown | 1,111 | Partial: `unknown.bats` parses 504 rows and existing `DqixScriptPreviewPanel.ExportDisplayed` can write a table-bitmap PNG for them (no converted row manifest; panel not routed, `v1/06`); 259 `.svn-base` version-control metadata; 342 `.bin` + 6 ROM loose unclassified rows; 607 row-level no-viewer (section 4.2). Verdict: `export-no-evidence-family-verdicts-2026-12-16.md`. | matrix; audit; verdicts |
| font | 25 | Partial: preview 25/25; export 539 entries (537 PNG + 2 metadata); `.mes` All Files misroute/checkpoint repair open (`v1/06`). | matrix; closeout |
| audio | 3 | Partial: 3/3 rows pass, 1 complete sequence per archive; 1,979 of 1,982 sequences not exported (section 2.7); `bgm.sdat` playback proved only. | matrix; closeout; full manifest |
| sprite | 1,526 | Proven: 1,526/1,526 pass; 0 refused; 60 wide-v4 approved; 37 historical wide-v4 rows are now PASS admitted entries covered by approval (section 3.4). | matrix; frame-previews |
| texture-member | 5,609 | Partial: no preview run; BCFG 3,778 need new decoder; other formats 1,831 (section 3.2). | matrix; audit |
| model | 8,822 | Partial: export 8,821/8,822 pass; model preview first-frame is unmeasured for all 8,822 rows; needs fresh exe GUI check (Jay's call, not approved). | matrix; audit; model manifest |
| texture | 1,495 | Proven: 1,495/1,495 inventory rows pass; 2,226/2,226 catalog rows accounted; per-row manifest v1/23 (section 3.1). | matrix; new manifest |
| movie | 6 | Proven: 6/6 pass; 1 MP4 row with real FFmpeg plus 5 native render rows; no GUI visual review. | matrix; closeout |
| minimap | 268 | Proven: 268/268 preview pass; export pass; no All Files route (`v1/06`). | matrix; release-gate |

## 5. Verification limits (no approve of fresh exe)

Source: `viewer-coverage-audit-2026-12-16.md`; `release-gate-export-evidence-2026-12-16.md`.

| Limit | Scope / count | Exact limit | Source |
|---|---|---:|---|
| Model preview first-frame verification | 8,822 model rows | Export is verified; first rendered frame in the real UI is unmeasured. Needs fresh exe and GUI view; Jay has not approved the fresh-exe check. | audit; matrix |
| GUI visual review | All families | No GUI screen or theme/layout review was done; layout, preview and control behavior remain unverified visually. | audit; closeout |
| Fresh exe / clean-room / full synthetic gate | All families | No exe build, no fresh portable exe, no clean-room acceptance, no full `Test-DqixPublicReadiness.ps1` run in this freeze. | release-gate; verification |
| All Files viewer dispatch | 22/27 families | 5 families are handled (data-table 303, effect-table 107, screen-layer 38, sound-defines 4, minimap-manifest 3 = 455 rows); dispatch needs `v1/06`. | matrix; audit |
| Per-row preview manifest | 104,031 rows | No per-row preview manifest exists for all families; export evidence has per-row manifests for model, data-table, font, full-row/gap families and now texture inventory rows. | release-gate; closeout |
| Test blockers | 2 export test files | `tests/v1-01/Test-DqixExportFamilies.ps1` exits 1 because built `src/DqixDesktop/bin/Release/net10.0-windows/DQIXAssetExplorer.dll` is absent (no exe build allowed); `tests/v1-01/Test-DqixMovieExport.ps1` exits 2 because no FFmpeg path is named or found. | verification; release-gate |
| `Test-DqixSpritePreview.ps1` blocker | 1 test file | Needs a research file outside this worktree; it did not execute. | frame-previews |
| Package text load | 112 s reference workspace; 20,000-row display cap per view | Gameplay package text load takes 112 s; the status line shows total loaded count; main-window wiring and MemberIndexReady refresh wait for `v1/06`. | frame-previews |

## 6. Reconciliation checks

1. 104,031 = 3,295 proven + 92,775 partial + 7,961 family-level no-viewer; = 3,295 + 92,155
   + 8,581 row-level no-viewer.
2. 7,961 = 455 (five no-viewer families) + 42 code + 1 rom-region + 7,463 unreferenced.
3. 8,581 = 7,961 + 13 script/DAT + 607 unknown unresolved.
4. 455 = 303 data-table + 107 effect-table + 38 screen-layer + 4 sound-defines +
   3 minimap-manifest.
5. 122 unique export refusals = 79 data-table + 1 model + 19 animation + 10 cell + 13 script;
   texture and sprite have 0 current refusals. Cell 10 is counted once: v1/19 full-row
   manifest attempted 130 rows (120 pass, 10 refused), v1/20 gap-closure manifest attempted
   all 138 rows (128 pass, 10 refused).
6. 303 data-table = 224 pass + 79 refused; 79 = 61 numeric + 18 text-layout; 61 = 51
   `itemdt*` + 10 `itemplace2`/`itemdrop2`; 18 = 5 `mon_list` + 5 `mon_data` + 5 `enchab` +
   1 `mon_btldata` + 1 `mons_info2` + 1 `verinfo`.
7. 2,226 texture catalog rows = 1,492 source + 734 derived; 1,492 source = 734
   `compressed-expanded` + 758 `nitro-input`; catalog PNG 46,146 = 23,452 + 22,694;
   catalog bytes 57,590,288 = 28,995,513 + 28,594,775.
8. Inventory texture: 1,495 rows = 1,340 distinct SHA-256 + 155 duplicate-content occurrences;
   1,495 inventory rows vs 1,492 source rows is a 3-row difference at equal 1,340 distinct
   SHA-256; join pairs 5,545; derived links 769 on 737 rows; distinct derived rows 734.
9. Inventory manifest PNG 23,585 / 29,155,522 bytes vs unique decode files 22,843 PNG /
   28,425,372 bytes: the 742 PNG / 730,150 bytes difference is duplicate-content row reuse,
   not missing output.
10. Preview categories sum: 3,428 + 83,107 + 3,926 + 13,570 = 104,031. Export categories:
    6,328 + 83,325 = 89,653; 89,653 + 14,378 = 104,031; full-resource-family 6,328 of 89,653.
    Verification: 90,764 + 13,267 = 104,031.
11. Cell-animation: 122 sequences = 108 first sequences + 14 extra sequences; 14 extra rows
    have 2 sequences, 6 frames each. Audio: 1,982 sequences = 82 + 1,081 + 819; exported 3,
    not exported 1,979.

## 7. Doc mismatches fixed in this branch

| Doc | Mismatch fixed |
|---|---|
| `viewer-frame-previews-2026-12-16.md` section 4 | Replaced the incomplete "three duplicate-content occurrences" explanation of the 3-row difference with the exact join result (1,495 inventory rows, 1,492 source rows, 1,340 distinct SHA-256 each, 5,545 pairs, 0 unmatched, derived rows 734), added the v1/23 plain-text manifest hash/counts and the corrected join CSV hash/bytes. |
| `texture-inventory-join-2026-12-16.csv` | Populated `catalog_decoded_ids` for 737 inventory rows (769 links to 734 derived rows); refreshed bytes/hash to 311,540 bytes / `65772987...`. |
| `viewer-coverage-matrix-2026-12-16.csv` (texture row) | Changed gap from "inventory 1,495 vs 2,226 catalog basis needs per-row join" to none for preview/export; added v1/23 per-row manifest evidence (1,495/1,495 pass, 0 refused; 2,226 catalog rows; 46,146 PNG; 57,590,288 B). |
| `viewer-coverage-audit-2026-12-16.md` | Updated texture row gap/evidence, replaced stale "sprite (37 wide-v4 refused)" and "sprite partial 1,441/37 refused" with current 1,526/1,526 pass / 0 refused and the approval covering all 37 old hashes; changed gap 6 to note texture join is resolved by v1/23 and added a v1/23 update section. |
| `release-gate-export-evidence-2026-12-16.md` | Box 5 now records the v1/23 texture manifest and exact join; removed the "per-row texture export manifest" missing item and next action; updated the full-resource-family row verdict; added the manifest/register to evidence files checked and added a v1/23 update section. |
| `viewer-export-closeout-2026-12-16.md` | Added the v1/23 texture manifest result and link to this register; kept full-resource-family count at 6,328 rows / 8 families. |
| `export-full-row-verification-2026-12-16.md` | Added the v1/23 texture manifest result, exact join, and this register as current evidence; kept existing full-row refusal counts unchanged. |
| `viewer-frame-previews-2026-12-16.md` section 5 and defects caveat | Superseded the earlier 735/736 event-script probe that refused `title_gyalel.stb`: current preview parses 736/736 rows, 0 refused, and full-row export passes 736/736 rows; `title_gyalel.stb` parses (21 instructions, 1 section). |
| `viewer-coverage-audit-2026-12-16.md` defect 8 and gap 4 | Replaced the stale font 3/25 figure and audio 1/3 line with the current 25/25 preview / 539-entry export and 3/3 archives for one sequence each (playback only `bgm.sdat`). |

## 8. v1/24 update (2026-12-16)

Branch `v1/24-typed-export-and-gap-verdicts` from `e8453b7`; no code changes.

- **Typed numeric data-table proof:** `docs/workbench/export-typed-numeric-full-manifest-2026-12-16.tsv` has 61 data rows, 37,098 bytes, SHA-256 `68462dc95ca75ce5d2379e51721c30d6218cc0cb550a9e4d5ab0cefd5fdae8a6`. Result: **19 pass, 42 named refusals**. Pass 19 = 9 English `itemdt` categories (8 `item-prices+equipment-stats`, 1 `item-prices` for `t`) + 10 `itemplace2`/`itemdrop2` (5 languages each). Refused 42 = 36 non-English category rows + 5 `itemdt_<lang>` rows + 1 `itemdt_def` row. Per-row proof CSVs (27 files) and aggregate outputs (`item-prices.csv` 93,319 B SHA-256 `1c627259...`, `equipment.csv` 72,510 B SHA-256 `dab4b65b...`, `item-side-tables.csv` 396,962 B SHA-256 `2a92cf5a...`); 1,178 price rows, 944 equipment rows, 5,050 item-side rows. All 61 source package SHA-256 values match both ws-a2 and the census. Text export is unchanged: 303 = 224 pass + 79 refused; the 61 numeric rows remain text-refused, and typed pass rows are not counted as text passes.
- **Sprite failure rows cleaned:** `docs/workbench/resource-failures.csv` (1,769 rows, 716,486 bytes, SHA-256 `f56cca9655089c8212670702f4135ff254b1e21eee876d5b969a0439d8d8475f`) changed the 37 `SPRITE-LANGUAGE-ADMITTED-WIDE-V4` rows from FAIL to PASS historical admitted entries with `DqixSpriteLayoutApproval.ApprovedHashes` in reason and evidence; class, paths and hashes kept. All 37/37 hashes are in the approval list (49 hashes cover 60 wide-v4 paths); 0 FAIL rows remain in the class. File status counts: PASS 81, FAIL 1,148, UNIMPLEMENTED 529, NOT_APPLICABLE 11. Citing docs updated: `viewer-frame-previews-2026-12-16.md` section 3, `viewer-coverage-audit-2026-12-16.md` gap 4, `per-resource-capability.md` language-ruling sections, `resource-coverage.csv` sprite rows, `resource-regressions.csv` R-011.
- **No-evidence verdicts:** `docs/workbench/export-no-evidence-family-verdicts-2026-12-16.md` gives one line for each of the 9 families / 14,378 rows (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463): existing code can export some rows for `texture-member` (149 BNSC screens, test helper) and `unknown` (504 `.bats` table bitmaps via existing panel); the other 7 families need new format research/small decoder or are proven limits. No new decoder was written.
- **Checks run:** `CompileAll2.ps1` exit 0 `compile ok` (12,589 ms); `Test-DqixGameplayData.ps1` exit 0 PASS 38 (11,876 ms); `Test-DqixAllFilesPage.ps1` exit 0 PASS 292 (20,095 ms); `Test-DqixTestRegistry.ps1` exit 0 PASS 2,973 (8,483 ms); `Test-DqixPreviewExport.ps1` exit 0 PASS 4x4 smoke (2,937 ms); `Test-DqixPreviewExportGuards.ps1` exit 0 PASS 8 guards (3,057 ms); `Test-DqixTextureExportIdentity.ps1` exit 0 32 assertions (4,311 ms); `tests/v1-01/Test-DqixExportBasket.ps1` exit 0 PASS 90 (59,871 ms); `tests/v1-01/Test-DqixExportFamilies.ps1` exit 1 blocked before assertions because built `DQIXAssetExplorer.dll` is absent (1,226 ms); `tests/v1-01/Test-DqixMovieExport.ps1` exit 2 NOT RUN because no FFmpeg path was named (10,607 ms).
- **Release gate:** Box 5 stays open for remaining refusals and no-evidence families; no exe build, no `accept:release`, no tag move, no merge.
