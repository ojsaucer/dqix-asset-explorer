# Raw export and converted export audit, 2026-12-27

Checked release `dd89b9c4fd9ef05f950dad773cffbe4dc0e73303`. Inputs were the
read-only USA ROM with SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`
and a temporary copy of Jay's `b-251d452f2153` prepared workspace. The original
workspace was not modified. Production helpers were compiled from the checked
release into temporary folders. All results are headless. No visible window was
opened and no executable was built.

The prepared checkpoint (`checkpoint/viewer-checkpoint.json`) was checked once
before the runs. Its `RomSHA256` equals the ROM SHA-256 above. The single-row
converted loop did not set a workspace on the page, so it did not read the
checkpoint per row.

## Raw export bytes

Raw single-row export used `DqixAllFilesStore.ExtractRowToFile` into a temporary
folder. For each row I compared the ROM member bytes, the written file, the
inventory `Size` and the inventory `SHA-256`: equal length, equal hash and
byte-for-byte equal.

| Set | Rows | Pass | Mismatch |
| --- | ---: | ---: | ---: |
| Texture members | 5,609 | 5,609 | 0 |
| Verified empty placeholders | 250 | 250 | 0 |
| **Total** | **5,859** | **5,859** | **0** |

Eight texture members are top-level FAT files with no container member suffix:
`fat:55`, `fat:1404`, `fat:1405`, `fat:1447`, `fat:1448`, `fat:1452`,
`fat:1453` and `fat:1468`. They passed with the other 5,601 texture members.
This raw check was not repeated after the earlier measurement.

## Fresh converted-export run

I called the production single-row method `AllFilesPage.ExportConverted(row,
destination)` with the production inventory and ROM for all 5,609 texture
members. Each row used its own new destination folder.

| Result | Rows |
| --- | ---: |
| Converted | 4,683 |
| Refused | 926 |
| **Attempted** | **5,609** |

All 4,683 pass rows have a `provenance.json` whose recorded input SHA-256
equals the row SHA-256 and the converter input. I checked 2,613 PNG, 3,778 CSV
and 3,778 JSON outputs against their provenance sizes and SHA-256 values. PNG
chunk checks and decoded image data, JSON parse and CSV parse passed. All 3,778
BCFG outputs have a clip list whose CSV rows equal the JSON clip list and clip
count. The 126 former BCFG refusals have 4 clips each, equal to the 126 scoped
preview records. Zero issues. No refused row left an output folder.

| Format | Converted | Refused | Refusal reason |
| --- | ---: | ---: | --- |
| BCFG | 3,778 | 0 | |
| BNCG | 272 | 136 | See the reconciliation table |
| BNSC | 532 | 158 | See the reconciliation table |
| NCGR | 101 | 123 | See the reconciliation table |
| BNCL | 0 | 370 | No confirmed converted export route; existing PNG/clip exports stay available |
| NCLR | 0 | 139 | No confirmed converted export route; existing PNG/clip exports stay available |
| **Total** | **4,683** | **926** | |

### Reconciliation with the 2026-12-23 manifest's 789 refusals

| Old refusal group | Old rows | Fresh converted | Fresh refused | Fresh refusal causes | Example |
| --- | ---: | ---: | ---: | --- | --- |
| BNCG palette | 148 | 12 | 136 | ambiguous palette bank 81; missing or ambiguous BNCL pairing 55 | fat:41!0, bg_bt.bncg |
| BNSC pairing | 291 | 135 | 156 | missing or ambiguous BNCL palette pairing 91; ambiguous tile-index fit 50; no sibling BNCG covers the screen 15 | fat:42!0!1, cm_eyecol.bnsc |
| NCGR no grid | 224 | 101 | 123 | OBJ sprite pairing ambiguous or unproved 99; affine object 14; incomplete tile coverage 10 | fat:102!0!0, cm_cellobj_mainscr_chara.NCGR |
| BCFG header variants | 126 | 126 | 0 | | fat:5340!7, C01M03G1.bcfg |
| **Total** | **789** | **374** | **415** | | |

Converted examples from the old refusal groups: `fat:65!0!0` (BNCG),
`fat:41!3` (BNSC), `fat:103!0` (NCGR), `fat:5340!7` (BCFG).

### Fresh refusals outside the old 789

The fresh run has 926 refusals. The other 511 are rows the 2026-12-23 manifest
counted as PNG passes.

- 509 rows have no converted route in this action: 370 BNCL (`fat:41!1`,
  bg_bt.bncl) and 139 NCLR (`fat:102!0!1`, cm_cellobj_mainscr_pltt.NCLR). The
  message is `No confirmed converted export route for texture-member format
  ...; existing PNG/clip exports stay available.` The old manifest counted
  these rows as `png` passes from the older texture-member PNG exporter. I did
  not rerun that separate PNG/clip export path.
- 2 BNSC rows now refuse under strict screen pairing: `fat:93!3`
  (bg_title_main.bnsc) and `fat:93!4` (bg_title_sub.bnsc). The message is
  `Tile-index fit is ambiguous: 2 BNCG candidates cover every SCRN tile index`.
  The old manifest counted both as `png` passes.

### Why the fresh run differs from the 2026-12-23 manifest

The checked-in manifest is from 2026-12-23 (`2e1505d`). The converted-export
route and strict converters used by `ExportConverted` landed after it:
`f396a08` (2026-12-25, LZ10-aware BCFG and strict BNSC tile-fit pairing),
`5d6b3dd` (2026-12-25, wire converted gap exporters into All Files export),
`f7c0f6c` (2026-12-25, NCGR OBJ cell and BNCG screen evidence) and `a31fb96`
(2026-12-26, NCER mode-2 tile addressing). Therefore 374 of the old 789
refusals now convert, 415 still refuse, 509 old PNG passes have no route in
this action, and 2 old PNG passes now fail strict fit.

## BCFG header-variant rows: writer gap, not missing data

All 126 old BCFG refusals exist in the ROM and are compressed with LZ10. After
decoding, each is a 160-byte script with a valid header and a 4-clip name
table. The old manifest parsed the compressed bytes as the 16-byte BCFG
header, so the clip count word fell outside 1..256. Commit `f396a08` added
LZ10 decoding in `ExportBcfg` (`DecodeIfLz10`). On the checked head all 126
decode and write `bcfg.csv` and `bcfg.json` with 4 clips each. The failure was
a writer/reader gap, not missing data.

## Placeholders and model-less tools

- **250 verified empty placeholders:** all 250 opened in the headless generic
  inspector (`DqixGenericInspectorPanel.ShowRow`). Each showed its filename,
  resource ID, SHA-256, `Size: 16`, hex text and the range label
  `Bytes 0x00000000-0x0000000F (16 bytes) of 0x00000010`. All 250 raw exports
  passed in the check above. Example: `fat:3722!1`, ev01350_de.bin.
- **234 model-less tools:** all 234 opened in the headless
  `DqixEquipmentItemPage` with `SelectEntity`. Each returned selected and showed
  its entity ID, name, `Category: tool` and `Model availability:` metadata, with
  no technical filename. Example: `item:22000`. Each tool has one linked
  gameplay-record resource, `fat:6482!3` (`itemdt_t_en.nat`, 11,185 bytes,
  SHA-256 `4bc38f4f61aa6dfab7836b23830649016d0cc19dcc112960721551b20dd1a80d`).
  Its raw export matched the ROM member bytes and the inventory hash.

## Not run

- Visible-window opening, clicks, list rendering or tooltips for the
  placeholders, tools or export buttons. A visible GUI session is needed.
- The batch converted-export path (`ExportConvertedBatch`). The run used the
  production single-row `ExportConverted` method for every row.
- The separate existing PNG/clip texture-member export for the 509 BNCL, NCLR
  and strict-fit BNSC rows.
- Any executable build, release tag or ROM write.
