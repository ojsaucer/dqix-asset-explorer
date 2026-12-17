# Next Development Cycle audit: named refusal register and decode-research list (2026-12-17)

Agent 2, branch `work/agent2`, audited head `189324c7a4c1bcedc7f415656c5f7b047f806153`.
This is the companion to `next-cycle-capability-matrix-2026-12-17.md`. No product code,
test, route or ledger was changed. Every refusal below is named; no refused row is counted
as a pass. Section 1 routing counts are the current canonical totals on `339310a`
(`docs/workbench/universal-access-routing-audit-2026-12-17.md`), with the earlier
`189324c` probe kept marked as history; decode and export counts are quoted from the
committed manifests and records named in each section. Canonical `1ea3543` (merged into
`993fc4d`) validated the 13 `param.pac` DAT rows in the inventory: inventory SHA-256
`8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`, 71,842,366 bytes,
`RefusedEntries` 296 (was 309), routing counts unchanged; the earlier inventory SHA-256
`7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` is history.

## 1. Routing no-panel refusals and Generic inspector named reasons

Source for code strings: `src/DqixDesktop/Shell/AllFilesPage.cs`, `DqixAllFilesRoute.Route`.
Counts: canonical `339310a`, measured in `universal-access-routing-audit-2026-12-17.md`
on inventory SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`:
104,031 rows = 95,922 specialized viewer rows (21 targets) + 646 Generic inspector rows
(1 target) + 7,463 named no-panel rows (all `unreferenced` gap rows); non-gap named
no-panel rows = 0; empty outcomes = 0; 22 destination targets.

### 1.1 Named no-panel rows (7,463 rows, 1 exact reason)

| Rows | Exact reason | Rows affected | Source |
| ---: | --- | --- | --- |
| 7,463 | `Unknown entry: no viewer can be chosen for it.` | 7,463 `unreferenced` gap rows only | `universal-access-routing-audit-2026-12-17.md`; `all-files-no-panel-audit-2026-12-16.md` |
| **7,463** | | non-gap named no-panel rows: **0** | |

No no-panel row has an empty reason. The 7,463 gap rows are excluded from the non-gap
96,568 denominator.

### 1.2 Generic inspector rows (646 rows, 5 named reasons)

All 646 rows are non-gap. Each keeps a non-empty exact named reason and routes to
`Generic inspector` (`OpenGenericInspectorRow`; hosted `GenericInspectorTab` /
`DqixGenericInspectorPanel` with metadata, bounded hex and raw extraction).

| Rows | Exact named reason | Rows affected | Source |
| ---: | --- | --- | --- |
| 515 | `Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.` | 250 event-localization 16-byte placeholder `.bin` + 265 `.svn` metadata (259 `.svn-base` + 6 `.svn`) | `universal-access-routing-audit-2026-12-17.md`; `loose-bin-2026-12-17.md` |
| 85 | `No viewer for treasure-map tdata CountOffset section (.bin member of tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer format.` | 5 `tdata_*.pac` CountOffset containers x 17 unnamed `.bin` sections | `universal-access-routing-audit-2026-12-17.md`; `agent1-container-wave-handoff.md`; code constant `DqixAllFilesRoute.TdataSectionReason` |
| 42 | `No viewer for code entries yet.` | 35 overlay + 2 overlay-table + 1 ARM7 + 1 ARM9 + 1 FAT + 1 FNT + 1 NDS-header | `universal-access-routing-audit-2026-12-17.md`; `export-no-evidence-family-verdicts-2026-12-16.md` |
| 3 | `No viewer for minimap-manifest entries yet.` | 2 MBK + 1 MAP | `universal-access-routing-audit-2026-12-17.md`; `minimap-manifest-2026-12-17.md` |
| 1 | `No viewer for rom-region entries yet.` | 1 ROM banner region | `universal-access-routing-audit-2026-12-17.md`; `export-no-evidence-family-verdicts-2026-12-16.md` |
| **646** | | 515 + 85 + 42 + 3 + 1 | |

The 600 `unknown` Generic inspector rows are exactly 250 placeholder `.bin` + 265 `.svn`
+ 85 tdata sections; the remaining 511 `unknown` rows route to Scripts (504 `.bats`),
Loose BIN (3) and Game fonts (4).

Historical `189324c` probe (before the generic-inspector fallback, kept as history):
8,109 named no-panel rows = 7,978 `Unknown entry: no viewer can be chosen for it.`
(7,463 gap + 515 unknown) + 85 tdata + 42 code + 3 minimap-manifest + 1 rom-region. The 646
non-gap rows of that historical table are the 646 Generic inspector rows above.

## 2. All Files viewer association refusals (route exists, row cannot load)

These are measured in the v1/19/v1/20 association audits on the read-only reference
workspace `C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658`.
The texture and sprite association code in `src/DqixDesktop/DqixTextureViewer.cs` has not
changed since that audit. No fresh per-row association run was done in this audit.

### 2.1 Textures: 7,069 of 7,104 routed rows refused (35 opened)

Source: `all-files-broken-viewer-associations-2026-12-16.md` §1; code strings in
`NameTextureRefusal` (`src/DqixDesktop/DqixTextureViewer.cs:2715`).

- 35 opened: 34 BTX0 + 1 BNCG.
- 1,939 rows refused with a canonical review reason:
  `Textures: <display> is not in the canonical image library: <review reason>`
  (BTX0 1,458; BNCG 352; NCGR 129).
- 5,130 rows refused with a member/format reason:
  - 3,778 BCFG: `Textures: <display> is a BCFG texture-configuration member; no standalone canonical image is admitted.`
  - 690 BNSC: `Textures: <display> is a BNSC texture member; no canonical image matches this source in TEXTURE_LIBRARY.`
  - BNCL: `Textures: <display> is a BNCL palette member; it has no standalone canonical image in TEXTURE_LIBRARY.`
  - BNCG: `Textures: <display> is a BNCG texture member; no canonical image matches this source in TEXTURE_LIBRARY.`
  - NCGR: `Textures: <display> is an NCGR tile member; no canonical image matches this source in TEXTURE_LIBRARY.`
  - NCLR: `Textures: <display> is an NCLR palette member; it has no standalone canonical image in TEXTURE_LIBRARY.`
  - BTX0: `Textures: <display> is a BTX0 texture member with no admitted canonical image (duplicate content or withheld source).`
  - Fallback: `Textures: no canonical image matches <display> and no review entry names this source.`
- Split by format: BTX0 34 opened / 1,461 refused; texture-member 1 opened / 5,608
  refused (481 review + 5,127 member/format).
- Spot checks: `fat:1475!34!0` (`data/data/bin/btarc.nsarc!eb0000.chr!eb0000.bcfg`)
  has no canonical image; `fat:41!2` (`bg_btl3.pac!bg_bt.bnsc`, magic `SCRN`) is a
  screen layer; `fat:41!1` (`bg_btl3.pac!bg_bt.bncl`, magic `PALT`) is a palette member.
  These are genuine limits, not a wrong join.

### 2.2 Sprites: 116 of 1,526 routed rows refused (1,410 opened)

Source: `all-files-broken-viewer-associations-2026-12-16.md` §2; code strings in
`ResolveSpriteAssociation` (`src/DqixDesktop/DqixTextureViewer.cs:2760`).

- 1,410 opened / 116 named refusals:
  - 115 rows: `Sprites: <display> is not in the assembled sprite library: <review reason>`
  - 1 row: `Sprites: def_icon.pac!bt_cursor_me.spr matches 2 assembled sprite sources by SHA-256, so no single association is bound.`
  - Fallback: `Sprites: no assembled sprite source matches <display>.`

### 2.3 Other association templates (0 current occurrences)

- Map: `Maps: no 3D map matches <display>.` (2,113/2,113 matched; 0 refused).
- Cell/cell-animation: 246/246 static would-load by `TEXTURE_2D/files.csv` join and
  validated pairing; 0 refused; not runtime-verified. The template if a future package
  fails validation is `The package holds X NCGR, Y NCLR, Z NCER and W NANR, so no single pairing is bound.`
  Source: `all-files-broken-viewer-associations-2026-12-16.md` §3-§4.

## 3. Decode, render and reader refusals on real resources

These are reader/decoder refusals. They are separate from the routing no-panel and
Generic inspector rows and from the converted export manifest rows below.

### 3.1 Text: 795 files refused by the dialogue reader

- Exact recorded reason: `The dialogue reader rejected the file (record count, string block, or size rule)`
- Scope: 795 of the text catalogue files; catalogue decode is 23,214 decoded of 24,009,
  795 refused; 290 inventory NAT text rows are not reconciled to decoded tables.
- Source: `per-resource-capability.md` "Refusals, by the rule that refused them";
  `viewer-coverage-audit-2026-12-16.md`; `viewer-coverage-matrix-2026-12-16.csv`.

### 3.2 Data tables (NAT panel): 14 named refusals of 303 rows

Source: `nat-data-tables-2026-12-17.md` §Real-data result; 289 parsed / 14 refused /
55,817 preview rows.

| Files | Family | Exact reason |
| ---: | --- | --- |
| 5 | combined `itemdt` (`itemdt_<lang>.nat`) | `combined itemdt layout not proved: references disagree on record start (DQIX-3DS 0x20 vs Dragon-Quest-IX-Modern 0x0C)` |
| 1 | `itemdt_b_es.nat` | `equipment names block holds 180 names for 183 entries: 64N+100+L closes, but names are not applied` |
| 1 | `itemdt_def.nat` | `itemdt_def layout raw: 64N+100 closes (N=245, 15,780 B) but the words at +4 are not item ids and no field map is proved` |
| 5 | `enchab` (`enchab_<lang>.nat`) | `head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B)` |
| 1 | `mons_info2.nat` | `head count/text-size split does not apply; text starts at 32,301 of 32,588 B` |
| 1 | `verinfo.nat` | `head count 27/text size 0 does not close at stride 2..64; text starts at 164, count 20 vs 10 not proved` |

### 3.3 Sound defines: 1 named refusal of 4 rows

- `sound_data.sadl` (245 B, starts `#pragma once`): reader `Reason` is exactly
  `refused: no #def header.`; the panel status prefixes the file name:
  `Refused sound_data.sadl: refused: no #def header.`
- Source: `sound-defines-2026-12-17.md`; 3 parsed (`bgm.sadl` 258, `se_btl.sadl` 2,534,
  `se_norm.sadl` 1,665) / 1 refused / 4,457 rows / 4,358 unique names.

### 3.4 Unknown loose `.bin`: 250 event-localization placeholder refusals

All 250 rows are identical 16-byte placeholders with SHA-256
`a02c7a228ec02a8b994a3d4d34df006dfa47f8f70c8c496f1ed833030d7d2966`.
`DqixLooseBinPreview` records this exact refusal:

`refused: <leaf> is a 16-byte event-localization placeholder (00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00 00; u32 values 0, 16, 0, 0) in all 250 census occurrences; no count, terminator, or reference layout is proved; not rendered.`

Other unclaimed shapes get:
`refused: no loose BIN layout is proved for <leaf> (<n> bytes, head <bytes>).`
(0 such real rows in the current inventory.)

Important routing detail: these 250 rows are **not** routed to Loose BIN; the route sends
them to `Generic inspector` with the named reason
`Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.`
(counted in the 515 Generic inspector rows in section 1.2). Only the three exact proved
paths (`data/data/bin/mapname.bin`, `data/data/prm/mons_dmy.bin`,
`data/data/pack_lv5/minimap.gp2!shipMPos.bin`) route to Loose BIN.
Source: `loose-bin-2026-12-17.md`; `universal-access-routing-audit-2026-12-17.md`.

### 3.5 Animation render refusals: 19 of 15,065 rows

Source: `export-full-row-verification-2026-12-16.md` §1.1;
`export-gap-closure-manifest-2026-12-16.tsv`. Underlying messages (the manifest wraps
them in the PowerShell call text `Exception calling "Render" with "4" argument(s): ...`):

- 14 `.nsbta` rows, exact message `BTA0: frame count.`:
  `M05M00L2.nsbta` (`data/data/map/M05.amdj!`), `M05M00N2.nsbta` (`M05.amdj!`),
  `X01M01L1.nsbta` and `X01M01N1.nsbta` (`X01M01.amdj!`), `X01M03L1.nsbta` and
  `X01M03N1.nsbta` (`X01M03.amdj!`), `X01M04L1.nsbta` and `X01M04N1.nsbta`
  (`X01M04.amdj!`), `X05M01L1.nsbta` (`X05M01.amdj!`), `X05M03L1.nsbta` (`X05M03.amdj!`),
  `X05M04L1.nsbta` (`X05M04.amdj!`), `X05M10L1.nsbta` (`X05M10.amdj!`),
  `X05M11L1.nsbta` (`X05M11.amdj!`), `X05M1202.nsbta` (`X05M12.amdj!`).
- 5 `.nsbtp` rows, exact message `BTP0: no pattern tracks.`:
  `B08M0500.nsbtp` (`B08M05.amdj!`), `C01M1000.nsbtp` (`C01M10.amdj!`),
  `C04M09E8.nsbtp` (`C04M09.amdj!`), `D16M1000.nsbtp` (`D16M10.amdj!`),
  `S08M0000.nsbtp` (`S08.amdj!`).

These 19 are also the 19 animation export refusals in section 4.4.

### 3.6 Cell render refusals: 10 of 138 rows

Source: `export-full-row-manifest-2026-12-16.tsv` (rows 4,348-4,357);
`export-full-row-verification-2026-12-16.md` §1.2. Underlying reasons:

- 5 affine-object refusals (`ShowCell failed: Object N is a affine object, which is not drawn.`):
  - `d0007647`: `ShowCell failed: Object 3 is a affine object, which is not drawn.`
  - `d0007648`: `ShowCell failed: Object 2 is a affine object, which is not drawn.`
  - `d0007649`: `ShowCell failed: Object 3 is a affine object, which is not drawn.`
  - `d0007650`: `ShowCell failed: Object 3 is a affine object, which is not drawn.`
  - `d0007651`: `ShowCell failed: Object 3 is a affine object, which is not drawn.`
- 5 empty static cells (manifest wraps in `Exception calling "ExportCellFrame" with "6" argument(s): ...`):
  `No cell frame is displayed: Static cell 0 has no objects, so the cell is empty (no NANR sequence in this package; no timing is claimed).`
  Rows: `d0007652`, `d0007653`, `d0007654`, `d0007655`, `d0007656`.

### 3.7 Model export refusal: 1 of 8,822 rows

- Identity: `s043??01.nsbmd` at `data/data/chara_sub/s043f01.chr!s043??01.nsbmd`.
- Exact reason in `export-model-full-manifest-2026-12-16.tsv`:
  `member s043??01.nsbmd not found in data\data\chara_sub\s043f01.chr`
- Source: `export-model-full-manifest-2026-12-16.tsv`; `export-full-row-verification-2026-12-16.md` §1.9.

### 3.8 Script DAT: validated inventory rows and new reader/export

- The 13 canonical inventory rows (`data/data/tmap/param.pac!p_50x.dat`, `fat:7513!0`
  through `fat:7513!12`) are `ParsingStatus: validated` with an empty `ParseMessage` on
  canonical `1ea3543` (inventory SHA-256 `8710c8d0...`, 71,842,366 bytes, `RefusedEntries`
  296). The old message `refused: type byte is not LZ10.` (inventory SHA-256
  `7087e312...d4802`) is history. `DqixAllFilesRoute` still handles `script/DAT` before
  the generic refused-row check, so all 13 route to `Script DAT`.
- New `DqixScriptDatPreview`: 13 parsed / 0 refused / 1,364 rows (1,287 level + 77 move).
  The current Script DAT panel also exported 13/13 PNGs (0 refused, 492,982 B, 13 distinct
  SHA-256). No live panel refusal exists for these rows (`script-dat-2026-12-17.md`).
- The old committed v1/19 full-row script PNG manifest records 13 legacy raw-reader
  refusals (section 4.6); those records are kept as history, not current Script DAT state.

### 3.9 Historical/superseded refusals (not current active counts)

- Package old catalogue: `viewer-coverage-audit-2026-12-16.md` records 8,522 decoded of
  8,994, 472 refused; `per-resource-capability.md` records 474 package files refused by
  the rule `No NARC or GPC1/GPC2 magic`. These predate Agent 1 Wave 1/2. The current
  inventory probe records **8,193/8,193 containers opened, 0 refused**, 89,044 member
  occurrences (`inventory-coverage-2026-12-15.md`); Agent 1 Verify scripts (37 + 69 real
  assertions) report 0 refused containers and 85 tdata `.bin` descendants with the named
  tdata reason (historical handoff wording: named no-panel; now routed to Generic
  inspector) (`agent1-container-wave-handoff.md`). No active container refusal is
  claimed here; the 472/474 legacy counts need re-measurement if a new catalogue pass is
  wanted.
- Animation old catalogue: 478 files refused with `Declared decoded size does not exceed
  the packed length` (`per-resource-capability.md`); the current animation family routing
  and full-row frame render evidence is 15,046 pass / 19 refused (section 3.5). The old
  478 catalogue refusal is not re-measured in this audit.

## 4. Converted export refusals (122 unique baseline refusals from committed 2026-12-16 manifests)

Baseline ledger: 79 data-table text + 1 model + 19 animation + 10 cell + 13 script = 122.
These are the committed export manifest refusals. Typed numeric proof is a separate
61-row set (19 pass / 42 refused) and is listed in section 4.2; it is not added to the
122 and is not counted as text export. The 13 script entries in that committed baseline are
v1/19 legacy raw-reader refusals (section 4.6) and are historical: the current Script DAT
reader/panel records 13/13 parsed and 13/13 PNG exports with 0 refusals
(`script-dat-2026-12-17.md`). The committed manifest baseline stays 122 for history.

### 4.1 Data-table text export: 79 refused of 303

Source: `export-data-table-manifest-2026-12-16.tsv`; `export-full-row-verification-2026-12-16.md` §1.8;
`release-gate-export-evidence-2026-12-16.md`. Result 303 attempted = 224 pass + 79 refused, 0 fail.

| Count | Members | Exact reason |
| ---: | --- | --- |
| 51 | `itemdt` + `itemdt_a/b/d/h/l/s/t/u/w` (5 languages each) + `itemdt_def` | `no text column: numeric item table (itemdt fields raw; itemdt_def layout raw); not a string table` |
| 10 | `iteminfo_<lang>.gp2!itemplace2.nat` and `!itemdrop2.nat` (5 languages each) | `no text column: numeric item side table (value, item id word); typed export in DqixItemSideExport` |
| 5 | `mon_list_<lang>.nat` | `no proved text framing: mon_list layout not proved (refused-families-2026-12-11)` |
| 5 | `mon_data_<lang>.nat` | `no proved text framing: mon_data layout not proved (refused-families-2026-12-11)` |
| 5 | `enchab_<lang>.nat` | `no text framing: head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B; refused-families-2026-12-11)` |
| 1 | `mon_btldata.nat` | `no proved text framing: mon_btldata layout not proved (refused-families-2026-12-11)` |
| 1 | `mons_info2.nat` | `no text framing: head count/text-size split does not apply; text starts 32,301 of 32,588 B (refused-families-2026-12-11)` |
| 1 | `verinfo.nat` | `no text framing: head count 27/text size 0 does not close at stride 2..64; text starts 164, count 20 vs 10 not proved` |

No refused row is counted as a pass. Per-row paths and SHA-256 values are in the manifest.

### 4.2 Typed numeric proof: 42 separate named refusals of 61 rows

Source: `export-typed-numeric-full-manifest-2026-12-16.tsv`;
`release-gate-export-evidence-2026-12-16.md` "Typed numeric proof". Result: 19 pass
(9 English `itemdt` category rows + 10 `itemplace2`/`itemdrop2`) / 42 refused, 0 fail.

| Count | Rows | Exact reason |
| ---: | --- | --- |
| 36 | `itemdt_a/b/d/h/l/s/t/u/w` non-English language rows (`itemdt_<c>_fr/de/it/es.nat`; 9 categories x 4 languages) | `No existing typed exporter reads itemdt_<c>_<lang>.nat: DqixItemPrices and DqixEquipmentTable read only itemdt_<c>_en.nat.` (the manifest names the concrete file and its `_en` file, e.g. `itemdt_a_de.nat` / `itemdt_a_en.nat`) |
| 5 | `itemdt_<lang>.nat` combined rows (de, en, es, fr, it) | `No existing typed exporter reads itemdt_<lang>.nat: DqixItemPrices and DqixEquipmentTable read only itemdt_<c>_en.nat; DqixItemsTable measures itemdt_en only as raw slots and exports no itemdt rows.` |
| 1 | `itemdt_def.nat` | `No existing typed exporter reads itemdt_def.nat: DqixItemPrices reads only the nine itemdt_<c>_en.nat members and DqixEquipmentTable excludes itemdt_def.gp2; layout stays raw.` |

### 4.3 Model export refusal: 1

See section 3.7: `s043??01.nsbmd` ->
`member s043??01.nsbmd not found in data\data\chara_sub\s043f01.chr`.

### 4.4 Animation export refusals: 19

See section 3.5 for the 14 `BTA0: frame count.` and 5 `BTP0: no pattern tracks.`
identities and exact messages. Source: `export-gap-closure-manifest-2026-12-16.tsv`.

### 4.5 Cell export refusals: 10

See section 3.6 for the 5 affine-object and 5 empty-static-cell identities and exact
messages. Source: `export-full-row-manifest-2026-12-16.tsv` rows 4,348-4,357.

### 4.6 Script export refusals: 13

Source: `export-full-row-manifest-2026-12-16.tsv` rows 1,325-1,337 (v1/19 legacy raw
reader; `export-full-row-verification-2026-12-16.md` §1). For every row the manifest
prefixes the reason with `raw: `.

| Member in `data/data/tmap/param.pac` | Exact reason (manifest text) |
| --- | --- |
| `p_500.dat` | `raw: Declared scene count 7500 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_501.dat` | `raw: Declared scene count 7500 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_502.dat` | `raw: Declared scene count 6500 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_503.dat` | `raw: Declared scene count 8000 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_504.dat` | `raw: Declared scene count 7500 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_505.dat` | `raw: Declared scene count 8000 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_506.dat` | `raw: Declared scene count 7500 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_507.dat` | `raw: Declared scene count 6750 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_508.dat` | `raw: Declared scene count 6000 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_511.dat` | `raw: Declared scene count 8000 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_512.dat` | `raw: Declared scene count 7000 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_513.dat` | `raw: Declared scene count 8500 does not fit in 2417 bytes (largest fitting count 600).` |
| `p_514.dat` | `raw: Declared scene count 8250 does not fit in 2417 bytes (largest fitting count 600).` |

Historical record: the 13 rows above are the v1/19 legacy raw-reader refusals in the
committed `export-full-row-manifest-2026-12-16.tsv` rows 1,325-1,337. Current state
(`script-dat-2026-12-17.md`, canonical inventory `1ea3543`): the 13 inventory rows are
`validated` with an empty `ParseMessage`; `DqixScriptDatPreview` parses 13/13 and the panel
exported 13/13 PNGs (960x540, 492,982 B total, 13 distinct SHA-256), 0 refused. The
committed manifest keeps the old 13 records for history; the old inventory message
`refused: type byte is not LZ10.` is superseded.

## 5. Formats needing additional decoding research or wiring

"Research" means no proved layout/decoder exists in the six reference repositories at
the commits recorded in the wave docs or `agent1-container-wave-handoff.md`. "Wiring"
means a reader/helper exists but no product per-row path or verification exists.

| Family / format | Rows | Current state | Exact blocker | Needed | Source |
| --- | ---: | --- | --- | --- | --- |
| texture-member / BCFG | 3,778 | No reader; All Files association refuses every row | No texture signature and no texture decoder; not a canvas/texture format in the current catalogue | **Decoding research + new decoder** | `export-no-evidence-family-verdicts-2026-12-16.md`; `all-files-broken-viewer-associations-2026-12-16.md` §1 |
| texture-member / BNSC, BNCG, BNCL, NCGR, NCLR | 1,831 (BNSC 690, BNCG 408, BNCL 370, NCGR 224, NCLR 139) | Helpers exist: `BnCompose` test helper exports 149 BNSC screens (not app); `DqixGraphics.ReadNcgr`/`ReadNclr` exist; no product per-row export/full run; All Files association refuses 5,608 of 5,609 rows | No product reader/export wiring and no canonical-image association; BNCG/BNCL need product parsing | **Wiring + verification** (no new decoder for NCGR/NCLR; BNSC helper wiring; confirm BNCG/BNCL readers) | `all-files-broken-viewer-associations-2026-12-16.md` §1; `export-no-evidence-family-verdicts-2026-12-16.md` |
| minimap-manifest / MBK, MAP | 3 (MBK 2, MAP 1) | No reader; 3 Generic inspector rows with named reason | Six-repo check found no layout; raw members have whole and split names; first 4 bytes unclassified (`A5 00 C7 D2`, `A5 00 38 68`, `A3 01 3E E7`) | **Decoding research**; if no reference, owner limit decision | `minimap-manifest-2026-12-17.md` |
| tdata CountOffset sections | 85 (5 containers x 17 sections) | Containers decode; 85 `.bin` members are Generic inspector rows with the named tdata reason | References document only text sections 4, 11, 13, 16 and section-16 boss rows; full schemas of the 17 mixed sections unproved | **Decoding research** (section layouts); route only when a section's format is proved | `agent1-container-wave-handoff.md` "CountOffset"; fresh route probe |
| unknown / event-localization `.bin` placeholders | 250 | Identical 16-byte placeholders; not routed to a specialized viewer; Generic inspector with named reason; exact reader refusal recorded | No count, terminator or reference layout; all 250 bytes are `00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00` | **Decoding research or owner-approved non-asset placeholder limit** | `loose-bin-2026-12-17.md` |
| text / DQIX-text-table | 795 refused catalogue files | Reader rejects files; 23,214 decoded of 24,009 | Record count, string block or size rule fails on these files | **Decoding research** on refused table shapes | `per-resource-capability.md`; `viewer-coverage-audit-2026-12-16.md` |
| data-table / NAT refusals | 14 | New panel parses 289/303; 14 named refusals | Combined `itemdt` record start disagreement (0x20 vs 0x0C); `itemdt_b_es` 180 names for 183 entries; `itemdt_def` field map raw; `enchab`/`mons_info2`/`verinfo` no framing or stride closure | **Decoding research** for each group | `nat-data-tables-2026-12-17.md`; section 3.2 |
| animation / BTA0 and BTP0 edge cases | 19 (14 BTA0 + 5 BTP0) | Full-row render/export refuses 19 clips | `BTA0: frame count.` and `BTP0: no pattern tracks.`; no frame/track to draw | **Reader edge-case research** (is there a valid empty clip, or malformed data?) | `export-full-row-verification-2026-12-16.md` §1.1; section 3.5 |
| cell / affine objects | 5 | Full-row cell export refuses 5 `obj_q2.NCER` rows | `ShowCell failed: Object N is a affine object, which is not drawn.` | **Decoder research** for affine OAM object drawing | `export-full-row-manifest-2026-12-16.tsv`; section 3.6 |
| cell / empty static cells | 5 | Full-row cell export refuses 5 `obj_quest.NCER` rows | Static cell 0 has no objects; no NANR sequence; no timing claimed | **Not decoder research**; likely proven empty-cell limit; keep named refusal | `export-full-row-manifest-2026-12-16.tsv`; section 3.6 |
| model / missing paired member | 1 | Row `s043??01.nsbmd` refused | Member not found in `s043f01.chr`; source package/name mismatch | **Data/source investigation** (not a mesh decoder) | `export-model-full-manifest-2026-12-16.tsv` |
| script / DAT field labels | 13 | New reader parses and exports 13/13 (0 refused); canonical inventory rows `validated`; old v1/19 raw export refused 13 (history) | Sources disagree on `+0x08/+0x0A/+0x0C` labels; no whole-script-family manifest with the new panel | **Research field attribution**; wire/verify whole-family manifest | `script-dat-2026-12-17.md`; section 4.6 |
| package / legacy catalogue refusals | 472/474 historical | Current inventory probe opens 8,193/8,193 containers, 0 refused; 85 tdata `.bin` children are Generic inspector rows with the named tdata reason | Old catalogue pass `No NARC or GPC1/GPC2 magic` not reconciled to new header sniffing | **Re-measure / classify** if old catalogue rows remain; not a current container-open refusal | `inventory-coverage-2026-12-15.md`; `per-resource-capability.md`; `viewer-coverage-audit-2026-12-16.md` |
| map / 3D to 2D links | 219 of 669 maps | Agent 4 clean-room probe: 450 linked / 219 unlinked (214 supported, 5 blocked) | Link mapping not established for 219 maps | **Link research/owner decision**, not format decoding | `v1-acceptance-ledger-2026-12-16-agent4.md`; `v1-0-windows-standalone-acceptance-plan-2026-12-16-agent4.md` |
| audio / unrendered sequences | 1,979 of 1,982 | 3/3 SDAT read; one sequence per archive rendered/exported; playback only `bgm.sdat` | Not a decoder blocker: all 3 SDAT archives decode; only one sequence per archive verified | **Verification/wiring/perf**, not decoding research | `export-full-row-verification-2026-12-16.md` §1.4 |

### 5.1 Proven limits that need no decoding research

Unless Master asks for a new format study, these have no decoder target:

- **code** 42 rows: ROM platform data (overlays, overlay table, ARM7/ARM9 images, FAT,
  FNT, NDS header); Generic inspector with named reason `No viewer for code entries yet.`
- **rom-region** 1 row: ROM banner region; Generic inspector with named reason
  `No viewer for rom-region entries yet.`
- **unreferenced** 7,463 rows: 7,462 all-`0xFF` gaps + 1 mixed gap; the only named
  no-panel rows; `Unknown entry: no viewer can be chosen for it.`
- **`.svn` metadata** 265 unknown rows: 259 `.svn-base` + 6 `.svn` metadata; non-asset;
  Generic inspector with the `Unknown entry: no specialized viewer...` named reason.
- **cell empty static** 5 rows: valid empty static cell; named refusal kept.
- **texture-member BCFG** is not in this list; it is the largest research candidate
  (3,778 rows).

## 6. Accounting check

- Routing: 104,031 rows = 95,922 specialized viewer rows + 646 Generic inspector rows
  (515 + 85 + 42 + 3 + 1) + 7,463 named no-panel gap rows; non-gap named no-panel 0;
  empty 0; 22 destination targets (21 specialized viewer + Generic inspector).
  Historical `189324c` probe: 7,978 + 85 + 42 + 3 + 1 = **8,109** named no-panel rows,
  superseded by the 646 Generic inspector routes above.
- Export refusals (committed 2026-12-16 baseline, historical): 79 + 1 + 19 + 10 + 13 =
  **122** unique refusal records; the 13 script DAT records are superseded for current state
  by the Script DAT reader/export (13/13 parsed, 13/13 PNG export, 0 refused). Typed numeric
  42 is a separate 61-row set.
- New panel reader refusals: data-table 14 + sound-defines 1 = 15 real refusals among
  the new panel families; effect-table 0, screen-layer 0, Loose BIN proven rows 0,
  script DAT 0. The 250 placeholder rows are unknown rows with a recorded reader refusal
  and a Generic inspector named reason; they are not counted twice in routing (they are
  inside the 515 Generic inspector rows).
- No refused or unverified row is counted as a pass, and no family is called complete
  from a sample.
