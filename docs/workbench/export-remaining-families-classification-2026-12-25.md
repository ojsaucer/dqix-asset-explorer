# Remaining families and unknown-row classification (2026-12-25)

Branch: `work/cov-gaps` (Agent 2). ROM SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
Proof: `tests/coverage/Invoke-DqixRemainingFamiliesProof.ps1`; independent verifier:
`tests/coverage/Verify-DqixRemainingFamiliesOutputs.py`.

The proof read 646 rows from the canonical ledger and materialized each one from the pinned
ROM/workspace. Every materialized byte count and SHA-256 matched the ledger and inventory. No
ROM-derived asset is committed. The 415 texture-member refusals were not touched.

## Ledger before and after

| Converted export status | Before | After | Change |
| --- | ---: | ---: | ---: |
| yes | 95,446 | 95,564 | +118 |
| no | 1,122 | 739 | -383 |
| not_run | 0 | 0 | 0 |
| not_applicable | 7,463 | 7,728 | +265 |
| total | 104,031 | 104,031 | 0 |

Proof manifest: `docs/workbench/export-remaining-families-manifest-2026-12-25.tsv` (646 rows:
118 pass, 263 refused, 265 not_applicable). Proof summary:
`docs/workbench/export-remaining-families-proof-2026-12-25.tsv`.

## Part A: code, minimap-manifest, rom-region

| Family | Rows | Result | Evidence |
| --- | ---: | --- | --- |
| `code` | 42 | 42 pass | Lossless C source byte array `.c` per row (`DqixCovGapExports.ExportCodeArray`), not disassembly. |
| `minimap-manifest` | 3 | 3 refused | No proved MBK/MAP layout; raw GPC2 members left refused. |
| `rom-region` | 1 | 1 pass | Standard 2,112-byte NDS banner decoded to 32x32 PNG icon and six-title UTF-8 TXT (`DqixCovGapExports.ExportBanner`). |

### `code` (42 rows)

What the bytes are: 35 `overlay/overlay_0000..0034.bin` images (123,832 B down to four 20-byte
overlays), `region:header` (512 B NDS header), `region:fnt-table` (90,629 B), `region:fat-table`
(60,128 B), `region:arm9-image` (638,208 B), `region:arm7-image` (167,876 B),
`region:arm9-overlay-table` (1,120 B) and zero-length `region:arm7-overlay-table` (0 B).
These are platform code/tables, not previewable game assets. No ARM/Thumb mode map is proved for
the overlays, so disassembly would have to guess an instruction set mode; this export does not
guess one.

Converted form actually written: one `.c` file per row with a header comment naming the source
resource, exact stored byte count, SHA-256 and the sentence "lossless C byte array (not
disassembly)", followed by `static const unsigned char dqix_member[N] = { ... };` listing every
stored byte in order, 16 per line, as `0xNN` constants. The 0-byte row contains only the comment
and "Zero-length member: no bytes to encode." The independent Python verifier re-parsed every
`.c` file, rebuilt all 42 byte arrays and compared each SHA-256 with the input; all 42 matched.

Editor check: **Visual Studio Code 1.139.1** (x64, commit `04c0d99f4fb0d8afe6ce4f0c58e31e183ac3e4b1`)
opened `out/00001-fat_0/code/member.c` (`fat:0`, 123,832 B). The window showed the comment block
(lines 1-6: source `overlay/overlay_0000.bin`, stored count 123832, SHA-256
`da7ed929...`, lossless C byte array not disassembly), then line 7
`static const unsigned char dqix_member[123832] = {` and the hexadecimal byte rows starting
`0x15, 0x50, 0x2a, 0x15, 0x40, 0xdc, ...`. The content looked right for the stated format:
exact source bytes in a valid C source layout, with no disassembly claim.

### `minimap-manifest` (3 rows)

The three rows are GPC2 members of `data/data/pack_lv5/minimap.gp2`:
`C01M0001.MBK` (14,444 B, head `A5 00 38 68`), `C01M0000.MBK` (51,158 B, head
`A5 00 C7 D2`) and `C01M0000.MAP` (81,643 B, head `A3 01 3E E7`). None starts with LZ10
(`0x10`) or LZ11 (`0x11`). The printable content contains whole and split names
(`C01M0001.bmd`, `A0010.col`, `TEX02.nsbtx`) but no proved framing or layout. The six public
reference repositories checked in `docs/workbench/minimap-manifest-2026-12-17.md` have no
MBK/MAP payload reader; `Dragon-Quest-IX-Modern` only reads `.bmmp` members. No honest converted
form can be named, so all 3 stay refused with `refusal_group=minimap-no-layout`, offset/header/
format-id evidence and no JSON or guessed decoder.

### `rom-region` (1 row)

`region/banner` is the standard 2,112-byte (`0x840`) NDS banner: version `1` at 0x00, stored
CRC16 `0x3177` at 0x02, 16-color BGR555 palette at 0x20 (32 B), 32x32 4bpp bitmap at 0x40
(512 B, low nibble first), and six 0x100-byte UTF-16LE title blocks at 0x240 (each null-
terminated and zero-padded; trailing bytes checked). The computed CRC16 over `0x20..0x840`
using polynomial `0xA001` and initial value `0xFFFF` is `0x3177`, equal to the stored value.

Converted form written: `banner.png` (32x32 RGB PNG, every pixel derived from the stored
palette and 4bpp nibbles) and `banner.txt` (UTF-8; six `title_N=` lines; CR/LF inside a title
is written as the two characters `\r`/`\n`). The independent Python verifier decoded the PNG
without a third-party library and matched all 1,024 pixels to the raw palette/nibbles; it also
matched every title line to the raw UTF-16LE blocks.

Editor checks:
- **GIMP 2.10.32** (`gimp-console-2.10.exe`, non-interactive batch) loaded `banner.png` and
  reported `GIMP-LOAD-OK 32x32`. The file opened as a 32x32 image; the small icon has the
  expected low-resolution orange/blue palette shape and all pixels match the raw data.
- **Visual Studio Code 1.139.1** opened `banner.txt` and showed six lines:
  `title_0=DRAGON QUEST IX\nSentinels of the Starry Skies\nNintendo`,
  `title_1=` the same, `title_2=DRAGON QUEST IX\nLes sentinelles du firmament\nNintendo`,
  `title_3=` and `title_4=` the English title, and
  `title_5=DRAGON QUEST IX\nCentinelas del firmamento\nNintendo`. The content looked right:
  the escaped newlines and six language blocks are visible and match the raw UTF-16LE blocks.

## Part B: the 600 unknown rows

| Group | Rows | Classification | Ledger result | Rule / evidence |
| --- | ---: | --- | --- | --- |
| 16-byte placeholders | 250 | Empty headered container (not zero-length) | Stayed `no` (refused) | Every row is 16 B, SHA-256 `a02c7a22...`, exact bytes `00000000100000000000000000000000` = u32 `0,16,0,0`; zero payload. |
| `.svn` metadata | 265 | Version-control metadata, not an asset | Moved `no` -> `not_applicable` (265) | Rule `svn-metadata`: family `unknown`, original path contains `.svn/`, leaf is a known SVN metadata suffix. |
| `tmap`/`tdata` sections | 85 | Real fixed or text tables; 2 sections unproved | 75 `yes`; 10 stayed `no` | 5 languages x 17 sections; 15 sections decoded and exported; sections 14/15 have no proved layout. |

### 16-byte placeholders (250 rows)

Every one of the 250 rows is size 16 with the identical SHA-256
`a02c7a228ec02a8b994a3d4d34df006dfa47f8f70c8c496f1ed833030d7d2966` and exact bytes
`00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00` (u32 little-endian `0, 16, 0, 0`). They are
headered empty containers, **not** zero-length files and **not** all-zero blocks (the second u32
is `16`). They are spread across event `.gp2` packages and language members, all with the same
empty placeholder record. There is no payload to convert, so they keep `refused` (`no`) with
`refusal_group=placeholder-16b` and the exact bytes in the reason.

### `.svn` rows (265 rows, moved to `not_applicable`)

All 265 paths contain a `.svn/` path segment inside three archive members:
`data/data/bin/btarc.nsarc!` (90), `data/data/bin/icon.nsarc!` (90) and
`data/data/scenario/flditem.pac!` (85). Leaf suffix counts: 259 `*.svn-base` (pristine/property
store copies; 139 carry the text header `K 13\nsvn:mime-type\nV 24\napplication/octet-stream`
and the rest are binary pristine copies), 3 `entries` (`8\n\ndir\n` / `9\n\ndir\n` /
`10\n\ndir\n` SVN directory files), 2 `format` (`8\n` and `9\n`) and 1 `all-wcprops`
(`K 25\nsvn:...`). Path and content are both version-control metadata, not game assets.

Rule used for the move: a row is `not_applicable` only when all of these hold: family is
`unknown`; `original_path` contains `.svn/`; the leaf is one of `*.svn-base`, `entries`, `format`
or `all-wcprops`; `entries` contains a numeric header and `dir\n`, `format` is a single numeric
version line, and `all-wcprops` starts with `K ` and contains `svn:`. The manifest records
`status=not_applicable`, `refusal_group=svn-metadata`, and a reason starting
`not_applicable:` with the path/leaf, offset, header and `rule svn-metadata`. Ledger count moved:
`no` -265, `not_applicable` +265; the total stays 104,031.

### `tmap`/`tdata` sections (85 rows)

The 85 rows are the 17 `.bin` sections of each of the five language packages
`data/data/tmap/tdata.gp2!tdata_{de,en,es,fr,it}.pac!0000..0016.bin`. No field names beyond raw
bytes are guessed.

- **Fixed-record sections 0,1,2,3,5,6,7,8,9,10,12 (55 rows):** exact `u16 count` followed by
  equal fixed records; `2 + count * stride == file length` for every row. Strides: sections
  0,1,3,5,7,10,12 = 4 B; section 2 = 2 B; section 6,9 = 3 B; section 8 = 28 B (150 records).
  Exported `section.csv` (`record_index,offset,record_hex`) and `section.json`, keeping raw
  record hex only.
- **Text sections 4,11,13,16 (20 rows):** exact `u16 count`, then each record's prefix and text
  tokens `u16 kind=8, u16 length, bytes`. Section 4 and 13 have one `u8` raw prefix and one text;
  section 11 has one `u8` raw prefix and five texts; section 16 has ten raw bytes (five u16
  fields) and two texts. All text bytes in these five Western packages are ASCII; the parser
  consumes every file exactly to the last byte. Exported `section.csv` and `section.json` with
  raw prefix hex and decoded text fields; a sample section 4 CSV (`fat:7514!0!4`, `fr`, 248 B)
  shows header `record_index,raw_prefix_hex,text_0` and rows such as `0,01,d<1>argile `,
  `1,02,de pierre `, ... `15,10,de diamant`. The `<1>` markers are source text bytes and were
  kept literally.
- **Unproved sections 14 and 15 (10 rows):** section 14 (144 B) and section 15 (1,196 B) in
  each of the five languages have no proved record layout, so they remain refused with
  `refusal_group=tdata-unproved-section-14-15` and the exact sizes/offset/header/format id.
- **Editor check for `tdata`:** **Visual Studio Code 1.139.1** opened
  `out/00563-fat_7514_0_4/tdata/section.csv` and showed the header and all 16 rows
  (French section 4: `d<1>argile`, `de pierre`, ..., `de diamant`). The content looked right:
  ASCII CSV table with raw prefix hex and literal `<1>` markers; independent Python re-built the
  original 248 bytes from the CSV/JSON and matched the input SHA-256.

The 75 exported section rows pass (55 fixed + 20 text), and the 10 section 14/15 rows stay
refused. The fixed sections are byte-identical across the five language packages, but each is a
separate package member with its own `resource_id`; none was reclassified as a duplicate.

## Verification run

- `tests/coverage/Invoke-DqixRemainingFamiliesProof.ps1 -KeepAudit`: 646 target rows, 0 row
  failures; independent Python checks passed 194 files; totals 118 pass / 263 refused / 265
  not_applicable.
- `tests/coverage/Measure-DqixConvertedExport.ps1 -RewriteLedger -UpdateSummary`:
  yes 95,564, no 739, not_run 0, not_applicable 7,728 (sum 104,031).
- `scripts/CompileAll2.ps1`: compile ok.
- `tests/coverage/Verify-DqixConvertedExportDefinition.ps1`: PASS checks=132552 rows=104031
  yes=95564 no=739 not_run=0 not_applicable=7728 package_yes=8191 package_preview_yes=8189.
- `tests/coverage/Invoke-DqixCovGapsProof.ps1` rerun against a temporary manifest copy (so the
  committed cov-gaps manifest is unchanged): 2,298 rows, 1,861 pass, 437 refused; independent
  verifier passed 6,153 files.
- `tests/coverage/Verify-DqixCoverageLedger.ps1`: PASS rows=104031 non_gap=96568
  ledger_sha256=a268397ac3c9970e712492f3395455f8c340369ccc23c498f8a927daf2865e4d
  markdown_sha256=e0c4ad40a91b008a8d7d4766e3600abb2b154e2155c568c0a516a6f2ebc15deb;
  not-applicable reasons padding=7461 tail=1 dsi=1 non_gap_empty=yes.
