# DQIX Asset Explorer common-format gap inventory - 2026-12-25

Branch: `work/cov-gaps` from `release/v1.0-integration` at `869db79`.
Ledger: `docs/workbench/coverage-ledger.csv` (104,031 rows, schema version 2).
Baseline gap count: **2,983** rows where `converted_export_common_format=no`
(text 1,452; texture-member 789; unknown 600; other 142). This document records
the verified root cause, count, shared container/parser and evidence method for
each gap group, and the order used to close them.

## Evidence files and test methods

- `docs/workbench/export-cov-gaps-common-format-manifest-2026-12-25.tsv`:
  per-row proof for all 2,298 gap rows selected for the targeted run
  (text 1,452, texture-member 789, animation 19, screen-layer 38).
  Columns include `resource_id`, `original_path`, `family`, `format`, `status`,
  `refusal_group`, `reason`, `content_sha256`, `output_kind`, `output_files`,
  `output_sha256`, and the independent verifier result.
- `docs/workbench/export-cov-gaps-proof-2026-12-25.tsv`: proof totals by
  family/format/mechanism: **2,298 rows, 1,734 pass, 564 refused** at baseline.
  Follow-up addendum 2026-12-25: 14 map `BTA0` animation rows now pass clip
  JSON, so current totals are **1,748 pass + 550 refused**, ledger yes 95,333 /
  no 1,235 (see the addendum in `cov-gaps-research-2026-12-25.md`).
- `tests/coverage/Invoke-DqixCovGapsProof.ps1`: real-ROM regression/proof.
  It reads the READ-ONLY ROM `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`
  (SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`)
  and the READ-ONLY accepted workspace, materialises each ledger row, writes
  outputs only under a temp audit directory, then invokes the independent
  Python verifier.
- `tests/coverage/Verify-DqixCovGapsOutputs.py`: Python 3.11 stdlib reader. It
  opens every CSV with `csv`, every JSON with `json`, every TXT line-by-line and
  every PNG with `struct` + `zlib` (signature, IHDR, IDAT decompression and
  pixel size). Latest run result: `python csv/json/png/struct checks pass: 4318 files`.
- Ledger counts below are recomputed from all 104,031 rows; no sample counts
  are used for any total. Baseline per-family numbers are from the pre-change
  ledger snapshot; after numbers are from the rewritten ledger.
- `tests/coverage/Measure-DqixConvertedExport.ps1 -RewriteLedger -UpdateSummary`
  is the only writer of `converted_export_common_format` and the summary counts.

## Shared causes and containers (priority order)

| Priority | Shared cause / container | Gap rows affected | Unique resources | Families |
| ---: | --- | ---: | ---: | --- |
| 1 | Stored GPC/archive member is LZ10-compressed (member starts with `0x10` LZ10 header); existing parser was handed the compressed bytes | 802 | 292 | text `.dat` 657/289, texture-member BCFG 126/3, animation 19/19 |
| 2 | MES font file misclassified as a text table; MES is a glyph bank parsed by the existing `DqixMesFont` | 504 | 208 | text `.mes` |
| 3 | NAT string bank misread as a text table; layout is count/pool header + id/offset entries + NUL-terminated pool | 290 | 270 | text `.nat` |
| 4 | LI5 screen-layer rows had a reader (`DqixScreenLayerPreview.Read`) but no CSV/JSON/TXT exporter | 38 | 14 | screen-layer |
| 5 | BNSC tile image cannot prove its BNCG tile map + BNCL palette pairing under strict rules | 291 | 198 | texture-member BNSC |
| 6 | BNCG palette/bank binding or unreferenced tile is not proved | 148 | 95 | texture-member BNCG |
| 7 | NCGR has no explicit native tile dimensions; guessing a grid is forbidden | 224 | 198 | texture-member NCGR |
| 8 | Unknown/other families: missing common-format target or named format refusal | 742 | 390 | see below |

The LZ10 cluster is one shared container cause because all three families are
GPC/archive members whose stored byte stream is LZ10-compressed before the
Nitro resource header (`BTA0`, `BTP0`, `BCFG`, DQIX text table). The existing
`DqixLzDecompressor.DecompressLz10` was reused; no new compression code was
added. The BNSC/BNCG/BNCL cluster is one shared texture-binding dependency,
governed by the existing tile-index fit, palette pairing and strict bank rules.

## Text gaps (before 1,452 rows / 768 unique)

Ledger predicate: `family=text AND converted_export_common_format=no`.

| Subgroup | Rows / unique | Verified root cause | Shared parser/container | Outcome after change |
| --- | ---: | --- | --- | --- |
| `.dat` DQIX text tables | 657 / 289 | Stored member is LZ10-compressed; text-table parser saw LZ10 bytes, not a table header (`Text string block offset outside file`) | GPC member -> LZ10 -> existing `DqixTextActions.ExportTable` | **657 pass / 289 unique** CSV+JSON+TXT; proof rows `family=text`, `original_path LIKE %.dat`, `status=pass` |
| `.mes` MES font files | 504 / 208 | File is a MES glyph bank, not a DQIX text table; existing text path refused all 504 | MES font -> existing `DqixMesFont.Parse`/`ExportPngTo` | **488 pass / 207 unique** PNG+JSON; **16 refused / 1 unique** because the MES declares 0 glyphs (same payload repeated 16 times) |
| `.nat` NAT string banks | 290 / 270 | NAT string table has a different header; existing text parser read it as a DQIX text table (`not a text table`) | NAT container -> new `DqixCovGapExports.ExportNatString` | **290 pass / 270 unique** CSV+JSON+TXT; strict `4 + count*8 + pool == length` check |
| `.bin` `data/dwc/utility.bin` | 1 / 1 | Neither DQIX text table, NAT bank nor MES font; no text-table header | loose BIN | **1 refused / 1 unique** named reason `text gap is neither a DQIX text table, NAT string bank nor MES font` |

After: **17 no / 2 unique** (the 16 zero-glyph MES rows share one SHA-256, plus
`utility.bin`). Resolved: **1,435 rows / 766 unique**.
Ledger proof: `docs/workbench/export-cov-gaps-common-format-manifest-2026-12-25.tsv`
pass rows `family=text` = 1,435, refused rows = 17; `Invoke-DqixCovGapsProof.ps1`
reported `text DQIX-text-table LZ10+text-table 657/0`, `MES-font 488/0`,
`refused-mes-zero-glyphs 0/16`, `NAT 290/0`, `refused-other 0/1`.

## Texture-member gaps (before 789 rows / 494 unique)

Ledger predicate: `family=texture-member AND converted_export_common_format=no`.

| Subgroup | Rows / unique | Verified root cause | Shared parser/container | Outcome after change |
| --- | ---: | --- | --- | --- |
| BCFG | 126 / 3 | Stored member is LZ10-compressed BCFG; existing clip export refused compressed bytes | GPC member -> LZ10 -> existing `DqixBcfgPreview.ExportClipList` | **126 pass / 3 unique** CSV+JSON; proof rows `format=BCFG`, `status=pass` |
| BNSC | 291 / 198 | Needs a proved BNCG tile-index fit and BNCL palette; strict rules resolve 135 rows / 50 unique and refuse 156 rows / 148 unique | Texture triple: BNSC tiles + BNCG character data + BNCL palette banks | **135 pass / 50 unique** PNG; **156 refused / 148 unique**. Path-level refusal split: 50 ambiguous tile-index fit, 91 palette pairing ambiguous/unproved, 15 no fitting BNCG (50+91+15=156) |
| BNCG | 148 / 95 | Palette bank binding or tile-index coverage is not proved; existing rules forbid guessing a bank/grid | BNCG + BNCL + BNSC screen evidence | **0 pass; 148 refused / 95 unique** (64 bank ambiguity, 55 palette pairing, 24 unreferenced non-transparent tile, 5 multiple genuine bank references) |
| NCGR | 224 / 198 | NCGR has no explicit native tile dimensions; no guessed grid is allowed | standalone NCGR image | **0 pass; 224 refused / 198 unique** (`NCGR has no explicit native tile dimensions`) |

After: **528 no / 441 unique** (BNSC 156/148 + BNCG 148/95 + NCGR 224/198).
Resolved: **261 rows / 53 unique** (126 BCFG + 135 BNSC).
Proof totals in `export-cov-gaps-proof-2026-12-25.tsv`:
BCFG `126/0`, BNSC `tile-index-fit-screen 135/0`, BNSC `refused-pairing 0/156`,
BNCG `refused-palette-bank 0/148`, NCGR `refused-no-grid 0/224`.
The pink exceptions, texture binding rules, single-sided culling and
`NativeAlpha` were not changed.

## Animation gap (before/after 19 rows / 19 unique, resolved 0)

Ledger predicate: `family=animation AND converted_export_common_format=no`.
Rows are `BTA0` 14 and `BTP0` 5; all stored members are LZ10-compressed. The
new standalone `ExportAnimation` path decodes LZ10 and calls the existing
`DqixAnimationFormats.Read`. On the real ROM the existing reader still refuses
all 19 decoded clips: `BTA0: frame count.` (14) and `BTP0: no pattern tracks.`
(5). These are recorded as named refusals with group
`animation-clip-variant`; **no animation coverage is claimed**. After: 19 no /
19 unique.

## Unknown gaps (unchanged 600 rows / 156 unique)

Ledger predicate: `family=unknown AND converted_export_common_format=no`.
All 600 rows remain named refusals from the 2026-12-23 coverage-completion proof:
250 16-byte placeholders, 265 `.svn` metadata paths and 85 `tmap`/`tdata`
CountOffset sections. No common-format target exists for these bytes, and no
raw-copy or alias was promoted to coverage. They are not in the cov-gaps proof
manifest (it targets the four common-format gap families).

## Other gaps (before 142 rows, after 104 rows)

Baseline `other` is the remaining families with `no` rows:

| Family | Format | Before rows / unique | Verified root cause | After | Evidence |
| --- | --- | ---: | --- | ---: | --- |
| screen-layer | LI5 | 38 / 14 | Reader existed (`DqixScreenLayerPreview.Read`), exporter was missing | **38 pass / 0 no** (14 unique) | cov-gaps proof rows `LI5-table-export 38/0`, CSV+JSON+TXT |
| animation | BTA0/BTP0 | 19 / 19 | LZ10 member + existing reader refuses decoded clip variant | 19 / 19 | cov-gaps proof refusals; no coverage claimed |
| cell | RECN | 10 / 10 | RECN collision records have no common-format exporter | 10 / 10 unchanged | coverage-completion named refusals |
| code | overlay/headers/tables/ARM images | 42 / 39 | Not a single convertible resource type; headers/FAT/overlay tables etc. | 42 / 39 unchanged | coverage-completion named refusals |
| data-table | NAT | 14 / 14 | NAT rows outside the text-family NAT batch; kept as existing named data-table refusals | 14 / 14 unchanged | data-table common-format manifest |
| font | MES | 1 / 1 | MES declares 0 glyphs; no glyph sheet exists | 1 / 1 unchanged | coverage-completion named refusal |
| map | BMBL | 10 / 10 | 2 no visible model geometry, 8 missing shared texture bank | 10 / 10 unchanged | coverage-completion named refusals |
| minimap-manifest | MBK/MAP | 3 / 3 | Manifest/index rows have no common-format target | 3 / 3 unchanged | coverage-completion named refusals |
| model | BMD0 | 1 / 1 | Model dictionary refusal | 1 / 1 unchanged | coverage-completion named refusal |
| package | GPC2 | 2 / 1 | Zero-member GPC2 archive; nothing to write | 2 / 1 unchanged | package common-format manifest |
| rom-region | banner | 1 / 1 | ROM banner is raw-only; no common-format exporter proved | 1 / 1 unchanged | baseline ledger |
| sound-defines | SADL | 1 / 1 | `sound_data.sadl` has no `#def` header | 1 / 1 unchanged | sound common-format manifest |

After other: 104 no (142 - 38 screen-layer). Remaining zero-export families:
`code`, `minimap-manifest`, `rom-region`. `screen-layer` now has 38/38 yes.

## Prioritised work order used

1. LZ10 stored-member wrapper for text `.dat`, BCFG, animation (highest shared
   row count; 802 rows affected).
2. NAT string-bank parser/exporter (290 rows, low complexity, strict container).
3. MES font conversion path using the existing `DqixMesFont` (504 rows; 16
   named-zero-glyph refusals kept).
4. LI5 screen-layer CSV/JSON/TXT exporter (38 rows / 14 unique, single family).
5. BNSC strict tile-index-fit + palette operability (135 rows / 50 unique;
   ambiguous cases kept refused).
6. BNCG/NCGR strict checks were attempted, but no additional row passed without
   violating palette-bank/grid proof rules; all remain named refusals.
7. Unknown/other families outside the shared causes were left untouched and
   continue to hold named refusals; no alias or raw fallback was used.

## Tests run and tests not run

Run:
- `scripts/CompileAll2.ps1` (headless compile, no exe/window): `compile ok`.
- `tests/coverage/Invoke-DqixCovGapsProof.ps1` against the real ROM: exit 0,
  `rows=2298 pass=1734 refused=564`, audit kept in temp.
- `tests/coverage/Verify-DqixCovGapsOutputs.py`: `python csv/json/png/struct checks pass: 4318 files`.
- `tests/coverage/Measure-DqixConvertedExport.ps1 -RewriteLedger -UpdateSummary`:
  exit 0, `yes=95319 no=1249 not_run=0 not_applicable=7463 package_yes=8191`.
- `tests/coverage/Verify-DqixConvertedExportDefinition.ps1`: PASS,
  `checks=131548 rows=104031 yes=95319 no=1249 not_run=0 not_applicable=7463
  package_yes=8191 package_preview_yes=8189` (updated expected counts and
  cov-gaps manifest assertions).

Not run (out of scope or slow under current machine load):
- Explorer GUI window, exe build, full UI click-through, full public-readiness
  gate.
- Any third-party GUI editor (Excel/LibreOffice/GIMP/Blender) for opening the
  exported files; independent readers were Python 3.11 stdlib CSV/JSON/struct/zlib.
- ROM reimport, emulator integration, live scene identification, companion app.
