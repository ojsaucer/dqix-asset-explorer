# DQIX common-format gap research and implementation record - 2026-12-25

This record covers step 2 (research before new readers) and step 3 (standalone
Asset Explorer exporters) for branch `work/cov-gaps`, based on the inventory in
`docs/workbench/cov-gaps-inventory-2026-12-25.md`.

## Research findings

| Reference repository and revision | Implementation / file | Technical finding | Applicability to Asset Explorer | Licensing | Independent validation evidence | Expected coverage / fidelity improvement |
| --- | --- | --- | --- | --- | --- | --- |
| `dqix-decomp` (GitLab DQIX decompilation) HEAD `38774452e47100a53ec596ae530866bba62df386` | `src/Resource/BCFG.cpp`, `include/Resource/BCFG.h` | Confirms BCFG is a Nitro texture-coordinate animation clip container and documents its header/clip-list layout; compressed archive members must be decoded before the BCFG resource header is read. | Used as format documentation for `DqixCovGapExports.ExportBcfg`: standalone LZ10 decode via existing `DqixLzDecompressor`, then existing `DqixBcfgPreview.ExportClipList` writes CSV/JSON. No C++ code was copied. | Public domain / Unlicense (repository LICENSE). | Real-ROM regression: 126 BCFG ledger rows (3 unique payloads) decode and export CSV/JSON; Python `csv`/`json` opens all 126 outputs; proof summary `BCFG LZ10+clip-list 126/0`. | +126 rows / +3 unique texture-member rows; BCFG moves from refused to pass. |
| `dqix-decomp` HEAD `38774452e47100a53ec596ae530866bba62df386` | `src/Resource/Script.cpp`, `include/Resource/Script.h` | Documents how DQIX script/text resources are dispatched by resource type and that profile/text-table payloads are not raw character blobs; the text parser needs the decoded table payload. | Used to confirm the text gap split: `.dat` rows are DQIX text tables needing LZ10 decode before the existing `DqixTextActions.ExportTable`; `.mes` and `.nat` are different resource types and must be routed separately. No code copied. | Public domain / Unlicense. | Real-ROM proof: 657 `.dat` rows (289 unique) export CSV+JSON+TXT; Python `csv`/`json` and line checks pass 657 outputs; proof `text DQIX-text-table LZ10+text-table 657/0`. | +657 rows / +289 unique text rows. |
| `DQ9-Modern-3DS` HEAD `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | `docs/re/ASSET_FORMATS.md` (NAT string-list layout) | NAT layout documented as a 2-byte header: low 12 bits = string count, upper bits = string-pool length; entries start at offset 4 as repeated `(u32 id, u32 offset)`; base of pool = `4 + count*8`; strings are NUL-terminated. In the sample `str_in11_de.nat`, header `0D 70` gives count 13, pool 1559, base 108 and file length 1667 (`108+1559`). | Implemented independently in `DqixCovGapExports.ExportNatString` as a strict parser/exporter with CSV, JSON and TXT; refuses a file whose `4 + count*8 + pool != length` or whose offsets are out of pool range. No code was copied (no LICENSE file was found in the local checkout; only the documented format facts were used). | No licence file found in the local checkout -> treated as all-rights-reserved for code; format facts reimplemented from scratch. | Real-ROM proof: 290 NAT text rows / 270 unique export CSV+JSON+TXT; Python `csv`/`json`/text checks pass; proof `NAT nat-string-table 290/0`. Strict size invariant held for every pass row. | +290 rows / +270 unique text rows; no permissive fallback for malformed files. |
| `DQ9Recompiled` (`birabittoh/DQ9Recompiled`), local release binary `DQ9Recompiled-v1.1.3-win-amd64`, README v1.1.3; repository commit not recorded in the local checkout | README and runtime release package | Recomp project confirms DQIX uses standard Nitro archive/compression/resource conventions and maintains its own runtime decoders; reviewed for orientation only. | No runtime dependency, emulator integration, live scene identification or code import. The project is not required to decode or export any file; Asset Explorer uses its own standalone decoders. | MIT LICENSE (repository). | No direct validation evidence from the binary was used for any count; validation is the real-ROM Asset Explorer proof above. | 0 direct rows from recomp; avoids a forbidden runtime dependency and keeps all coverage claims from standalone code. |

## Implemented standalone functionality

New file: `src/DqixDesktop/Export/DqixCovGapExports.cs` (no WinForms/UI
dependency, compiled by the existing csproj wildcard `Export\*.cs`).

- `ExportText`: accepts stored GPC/archive bytes; decodes LZ10 when the member
  starts with the LZ10 header and calls the existing DQIX text table exporter
  (CSV/JSON/TXT). Used for the 657 `.dat` rows.
- `ExportNatString`: standalone NAT parser and CSV/JSON/TXT writer with strict
  header/base/pool validation.
- `ExportMes`: refuses zero-glyph MES by name; otherwise calls existing
  `DqixMesFont` PNG + JSON exporters.
- `ExportAnimation`: LZ10 decode + existing `DqixAnimationFormats.Read`; on the
  real ROM all 19 decoded clips are still refused by the existing reader, so
  this path adds no pass rows and claims no animation coverage.
- `ExportBcfg`: LZ10 decode + existing BCFG clip list CSV/JSON exporter.
- `ExportScreenLayer`: LI5 CSV/JSON/TXT layer table using existing
  `DqixScreenLayerPreview.Read`; no new graphics/palette binding.
- `TryExportScreen` / `TryExportTile`: BNSC/BNCG strict tile-index-fit and
  strict palette/bank checks; only unique fits pass (135 BNSC rows / 50 unique);
  ambiguous BNSC and all BNCG/NCGR remain named refusals; existing pink
  exceptions, texture binding rules, single-sided culling and `NativeAlpha`
  rendering rules were not modified.

Final targeted checks: `scripts/CompileAll2.ps1` -> `compile ok`;
`Invoke-DqixCovGapsProof.ps1` -> exit 0, `rows=2298 pass=1734 refused=564`;
`Verify-DqixCovGapsOutputs.py` -> `python csv/json/png/struct checks pass: 4318 files`;
`Verify-DqixConvertedExportDefinition.ps1` -> PASS,
`checks=131548 rows=104031 yes=95319 no=1249 not_run=0 not_applicable=7463`.

Proof scripts added: `tests/coverage/Invoke-DqixCovGapsProof.ps1` (real-ROM
targeted regression, headless) and `tests/coverage/Verify-DqixCovGapsOutputs.py`
(independent Python 3.11 stdlib reader). Measurement/verification updates:
`tests/coverage/Measure-DqixConvertedExport.ps1`,
`tests/coverage/Verify-DqixConvertedExportDefinition.ps1`.

## Before/after ledger counts per family

Baseline was captured from the ledger before the change; after counts come from
the rewritten 104,031-row `docs/workbench/coverage-ledger.csv`, cross-checked by
`Verify-DqixConvertedExportDefinition.ps1`.

| Family | Before no rows | Before no unique | After no rows | After no unique | Resolved rows | Resolved unique | Proof / evidence |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| text | 1,452 | 768 | 17 | 2 | 1,435 | 766 | 657 `.dat` + 290 NAT + 488 MES pass; 16 zero-glyph MES + 1 `utility.bin` refused; cov-gaps manifest |
| screen-layer | 38 | 14 | 0 | 0 | 38 | 14 | 38 LI5 rows / 14 unique pass CSV+JSON+TXT; cov-gaps manifest |
| texture-member | 789 | 494 | 528 | 441 | 261 | 53 | 126 BCFG + 135 BNSC pass; 156 BNSC + 148 BNCG + 224 NCGR refused; cov-gaps manifest |
| animation | 19 | 19 | 19 | 19 | 0 | 0 | all 19 decoded and refused by existing reader; no coverage claimed |
| cell | 10 | 10 | 10 | 10 | 0 | 0 | unchanged named refusals |
| code | 42 | 39 | 42 | 39 | 0 | 0 | unchanged named refusals |
| data-table | 14 | 14 | 14 | 14 | 0 | 0 | unchanged data-table NAT refusals |
| font | 1 | 1 | 1 | 1 | 0 | 0 | unchanged zero-glyph MES refusal |
| map | 10 | 10 | 10 | 10 | 0 | 0 | unchanged named refusals |
| minimap-manifest | 3 | 3 | 3 | 3 | 0 | 0 | unchanged named refusals |
| model | 1 | 1 | 1 | 1 | 0 | 0 | unchanged named refusal |
| package | 2 | 1 | 2 | 1 | 0 | 0 | unchanged zero-member GPC2 refusals |
| rom-region | 1 | 1 | 1 | 1 | 0 | 0 | unchanged named refusal |
| sound-defines | 1 | 1 | 1 | 1 | 0 | 0 | unchanged named refusal |
| unknown | 600 | 156 | 600 | 156 | 0 | 0 | unchanged completion-proof refusals |
| **Total** | **2,983** | **1,532** | **1,249** | **699** | **1,734** | **833** | ledger totals; unique after hash count = 699 |

Ledger status totals: `yes` **93,585 -> 95,319**, `no` **2,983 -> 1,249**,
`not_run` 0, `not_applicable` 7,463, sum 104,031. Remaining zero-export
families: `code`, `minimap-manifest`, `rom-region`.

Exact proof totals from `export-cov-gaps-proof-2026-12-25.tsv`:
- text: 657 pass LZ10 text tables, 488 pass MES, 290 pass NAT, 16 refused
  zero-glyph MES, 1 refused `utility.bin`.
- screen-layer: 38 pass LI5.
- texture-member: 126 pass BCFG, 135 pass BNSC, 156 refused BNSC, 148 refused
  BNCG, 224 refused NCGR.
- animation: 19 refused (`BTA0` 14, `BTP0` 5).
- Overall: 2,298 rows = 1,734 pass + 564 refused; no failed rows.

## Changed files

- `src/DqixDesktop/Export/DqixCovGapExports.cs` (new standalone exporters).
- `tests/coverage/Invoke-DqixCovGapsProof.ps1` (new real-ROM regression/proof).
- `tests/coverage/Verify-DqixCovGapsOutputs.py` (new independent verifier).
- `tests/coverage/Measure-DqixConvertedExport.ps1` (cov-gaps manifest support,
  summary count regex fixes for pretty-printed JSON, target notes).
- `tests/coverage/Verify-DqixConvertedExportDefinition.ps1` (updated expected
  counts and added cov-gaps manifest assertions).
- `scripts/CompileAll2.ps1`, `scripts/DqixHostCompile.ps1`,
  `scripts/Initialize-DqixSymbolsHelpers.ps1`,
  `scripts/Initialize-DqixViewerStartup.ps1`, `scripts/DqixPreparationStages.ps1`,
  `data/dqix-release-files.json`, `data/dqix-file-owners.json` (register the new
  source file and proof helpers in existing file lists).
- `docs/workbench/coverage-ledger.csv`,
  `docs/workbench/coverage-ledger-summary.json`,
  `docs/workbench/coverage-ledger-summary.md`,
  `docs/workbench/converted-export-measurement-2026-12-23.md`/`.csv`
  (regenerated by Measure).
- `docs/workbench/export-cov-gaps-common-format-manifest-2026-12-25.tsv`,
  `docs/workbench/export-cov-gaps-proof-2026-12-25.tsv`.
- `docs/workbench/cov-gaps-inventory-2026-12-25.md`,
  `docs/workbench/cov-gaps-research-2026-12-25.md`.

No ROM-derived binary assets are committed; manifests contain only identifiers,
paths, hashes, sizes, reasons and verification metadata. No GUI/exe build was done.


## Addendum 2026-12-25: proved BTA0 map animation rule and remaining refusals

Scope: proof cycle on branch `work/cov-gaps` from `942d483`. All hard rules held:
no guessed ASCII names, palettes or grids; strict palette, tile-fit and glyph
checks unchanged; 183 pink texture bindings untouched; ROM/BIOS read-only; no
ROM-derived assets committed; no Master file edited; no exe/GUI run.

### Movement

- **Animation:** 14 of 19 gap rows moved from `refused` to `pass`, all `BTA0`
  map sky clips. Each now writes one verified clip JSON (14 new JSON files;
  verifier total 4,332 files). The 5 `BTP0` rows remain refused.
- **Texture-member:** 0 of 528 moved. `BNCG` 148, `NCGR` 224 and `BNSC` 156 stay
  refused under the existing strict rules (exact counts below).
- **Text:** 0 of 17 moved. 16 zero-glyph MES rows and `data/dwc/utility.bin`
  stay refused with the exact identities recorded below.
- **Ledger:** `yes` 95,319 -> 95,333; `no` 1,249 -> 1,235; unique open hashes
  699 -> 685; resolved rows 1,734 -> 1,748; resolved unique 833 -> 847;
  `not_run` 0; `not_applicable` 7,463 (total 104,031).
- **Cov-gaps proof manifest:** 2,298 rows, pass 1,734 -> 1,748, refused
  564 -> 550; text 1,435 pass / 17 refused; texture-member 261 pass / 528
  refused; screen-layer 38 pass; animation 14 pass / 5 refused.

### 1. Animation: BTA0 14 pass, BTP0 5 refused

**Proved BTA0 rule.** A `BTA0` material animation stores its frame count as an
unsigned 16-bit integer at clip offset `M\0AT + 4`; the format does not impose
a 4096-frame limit. The existing reader `DqixAnimationFormats.ReadBta` refused
14 real map clips only because of its own `frames <= 4096` check
(`BTA0: frame count.`). The existing repository map decoder
`DqixAreaScenes.ReadMaterialTracks(bytes, uv: true)` already follows the native
SDK `sdk_o2/Graphics/NSBXX/{MAT,MAM}.cpp` sampler rules (constant, full-rate,
half-rate, quarter-rate and trailing-sample flags) and decodes all 14 clips
without error. The new `DqixCovGapExports.ReadMapBtaClip` adds strict container
checks before calling that existing decoder:

- `BTA0` signature, BOM `0xFEFF`, version 1, declared file length, header size
  `0x10`, one section, and an `SRT0` section that closes the file;
- clip dictionary node header, count > 0, entry stride 4, and every clip
  offset inside the section;
- each clip stamp `M\0AT`, stored u16 frame count >= 1, and all clips agreeing
  on the frame count;
- decoded track frame counts and every channel length equal the stored count.

The 14 real clips (all in `data/data/map/*.amdj`, LZ10-stored):
`M05M00L2.nsbta` and `M05M00N2.nsbta` have **7,561** frames, 1 track (5
channels); `X01M01L1/N1`, `X01M03L1/N1`, `X01M04L1/N1`, `X05M01L1`,
`X05M03L1`, `X05M04L1`, `X05M10L1`, `X05M11L1`, `X05M1202` have **5,401**
frames, with 1, 2 or 3 tracks (5, 10 or 15 channels). Channel mapping is the
native UV track order: channel 0 `uvScaleX` and 1 `uvScaleY` (fixed 1.12,
divided by 4096), channel 2 `uvRotation` (packed low16 sin/high16 cos, fixed
1.12, stored raw integer), channel 3 `uvTranslationU` and 4
`uvTranslationV` (fixed 1.10.5, divided by 32). No value is interpolated or
invented: each JSON channel carries exactly one decoded value per stored
frame, `unsupported=false`.

**BTP0 5 refused.** Each is a valid, decompressed 96-byte `BTP0`/`PAT0` clip:
`M\0PT` offset 68, stored frame counts 400, 600, 109, 1,401 and 501
(`B08M0500.nsbtp`, `C01M1000.nsbtp`, `C04M09E8.nsbtp`, `D16M1000.nsbtp`,
`S08M0000.nsbtp`), texture name count 0, palette name count 0, and pattern
track dictionary count 0. `DqixAreaScenes.ReadPatterns` accepts each as one
pattern with zero tracks, and `DqixAnimationFormats.ReadBtp` refuses with
`BTP0: no pattern tracks.` There is no stored texture/palette key or track to
export; creating channels would be a guess, so all 5 stay refused. Exact
missing evidence: a pattern track, or stored texture/palette names, is absent.

### 2. NCGR 224 refused

All 224 real NCGR rows parse with `DqixGraphics.ReadNcgr` (no decode errors,
4bpp). Header OBJ mapping flags measured across all 224: **214 rows**
`mapping=0x10`, **10 rows** `mapping=0x200010`; all have `linear=False`,
`vram=False`, and `DisplayDimensions=True`. For OBJ mapping modes the reader
only synthesizes a 32-tile-wide display layout from the character count; that
layout is a viewer convention, not a stored native tile grid. No NCGR row has
an explicit matching native width/height grid, and no runtime/companion
pairing rule in the research assets binds a proved grid to the OBJ sheet.
Exact missing evidence: explicit native tile-sheet dimensions (or a proved
OBJ-atlas grid rule); guessing a grid is forbidden, so all 224 stay refused.

### 3. Texture members BNCG 148 and BNSC 156 refused

**BNCG 148:** 92 rows have an unambiguous paired BNCL whose PALT holds **16
banks**, but no single bank is proved for the sheet and no sibling screen
evidence resolves it (54 have 1 BNCL and 2 BNCG siblings, 17 have 1 BNCL and
1 BNCG, 11 exact-basename palette, 5 minimap exact palettes with 6 BNCG/BNCL
siblings, 4 exact palette with 2 BNCG, 1 exact palette with 2 BNCG). The
remaining 56 have no proved BNCL pairing: 55 containers hold two non-basename
BNCL candidates and tile-index-fit sibling screens bind 0 palette candidates;
1 loose `data/data/ani/windata3.bncg` has no BNCL sibling at all. Exact missing
evidence: a proved palette candidate and/or per-tile palette-bank assignment;
no bank or palette is guessed.

**BNSC 156:** 50 rows have ambiguous tile-index fit (two BNCG candidates cover
every SCRN tile index); 15 rows have no sibling BNCG tile count covering the
screen, and the three containers involved (`bglii20.gp2`, `bglii21.gp2`,
`bglii22.gp2`) each hold only language PACs containing the single `.bnsc`
member and no BNCG/BNCL resource at all; 91 rows have a proved tileset fit but
missing or ambiguous BNCL palette pairing (typically two non-basename
candidates such as `*_pltt.bncl` and `*_npc_pltt.bncl` with no exact-basename
or binding screen evidence). Exact missing evidence: one unique proved
tileset/palette pair; no pairing is guessed.

### 4. Text 17 refused: exact identities

**16 zero-glyph MES rows** (16 filenames in `data/data/pack/font.gp2`, all
with the same SHA-256
`2e2c193212f8af418bf62d28650e272130fa1ab76bb292d13f55ab4bd9d4bd38` and size
36 bytes). The exact 36 bytes are the 16-byte header
`12 00 0C 0C 0C 00 00 00 10 00 00 00 10 00 00 00` followed by 20 zero bytes:
record size 18 bytes, fixed cell 12x12 with cell field 12, reserved byte 5
zero, glyph count **0**, key-table offset 16, glyph-table offset 16. The
existing `DqixMesFont.Parse` accepts the header and zero padding, then the
exporter refuses because no glyph masks or keys exist. These are valid empty
12x12 MES placeholders repeated under 16 names; exporting a sheet would invent
glyphs, so they stay refused.

**`data/dwc/utility.bin`** (fat:7515, size 929,852 bytes, ROM offset
256,986,112, SHA-256
`db8ee36170897f60791f713b7669c50a125e62c6ad775fda98466c85fe48e81e`). It is
not a DQIX text table, NAT string bank or MES font. Its header is a Level-5
DWC utility container with named UI/script entries (`char`, `move`, `msg`,
`sound` blocks and `.nsc/.ncg/.ncl/.nce/.sdat.l` filenames) and it contains
Nitro `RTFN` font data (first `RTFN` magic at offset 613,260); the existing
`Test-Dqix2D.ps1` explicitly expects the DWC utility container to remain
unresolved. No proved text-table layout exists for this container, and it is
one container row rather than text rows; it stays refused. Exact missing
evidence: a proved DWC/RTFN container text layout and its binding to the text
family.

### Regression test for the proved animation rule

`tests/coverage/Invoke-DqixCovGapsProof.ps1` now selects the stable 2,298-row
manifest target set independently of the rewritten ledger status, uses the
proved map BTA0 exporter for the 14 real clips, and asserts the real-ROM proof
summary has exactly 14 passing `BTA0` clips and 5 refused empty `BTP0` clips.
`tests/coverage/Verify-DqixCovGapsOutputs.py` now checks animation JSON frame
count, channel count, one stored value per channel per frame, and that no
`unsupported=true` channel is counted as a pass. No new root `Test-Dqix*.ps1`
script was added, so `tests/registry.json` is unchanged.

### Verification for this addendum

- `scripts/CompileAll2.ps1` -> `compile ok`.
- `Invoke-DqixCovGapsProof.ps1` -> exit 0, rows=2298 pass=1748 refused=550;
  Python verifier `python csv/json/png/struct checks pass: 4332 files`.
- `Measure-DqixConvertedExport.ps1 -RewriteLedger -UpdateSummary` -> exit 0,
  yes=95333 no=1235 not_run=0 not_applicable=7463 package_yes=8191
  package_preview_yes=8189.
- `Verify-DqixConvertedExportDefinition.ps1` -> PASS with updated expected
  counts.
- No exe build, GUI run, ROM write or ROM-derived asset commit.

## Addendum 2026-12-25: texture-member gaps (NCGR, BNCG, BNSC)

### Evidence checked

- `dqix-decomp` `Nitro2DCharacter` and `Nitro2D_LoadCharacterToVRAM`: NCGR
  `unknown_0`/`unknown_2` are `0xffff`, the tile mapping is 1D OBJ, and no
  sheet width/height is stored. Confirmed on all 224 NCGR gap rows: `u0=65535`,
  `u2=65535`, `fmt=3`, `flags=0`, `off=24`, mapping `0x10` (214 rows) or
  `0x200010` (10 rows).
- `dqix-decomp` `OBJSpriteSet::LoadFromPAC` / `LoadNCER`: one NCGR, one NCLR
  and one NCER in the same PAC are loaded sequentially into one sprite set;
  NCER OAM records give each cell's pixel bounds, tile index order and palette
  bank, and the NCLR supplies the palette banks.
- `dqix-decomp` `BGLayer` and Nitro SDK `Graphics2D`: BNCG header `+4` tile
  entries, `+6/+8` unused unknown values, `+a` 8bpp flag, `+c` length, `+10`
  tile data; BNCL is a separate file and the BNCG header carries no palette
  link. `palettesInUse=0xffff` does not settle a bank.
- `DQ9-Modern-3DS` format notes only describe NSBMD `TexturePairings`/
  `PalettePairings`; `DQ9Recompiled` has no BNCG/BNSC/NCGR pairing rule.
- No source gives a native NCGR sheet grid, a BNCG-to-BNCL binding, or a BNSC
  to BNCG pairing rule beyond the existing screen tile-index fit.

### NCGR 224 rows: proved OBJ sprite-cell rule

`DqixCovGapExports.TryExportNcgr` exports only a container-proved OBJ sprite
set: exactly one NCGR (the target), one NCLR and one NCER in the pool; the
NCER cell bank is fully decoded; NCLR bit depth matches NCGR; every OAM object
is supported (not affine), 8x8 aligned and in tile range; every OAM palette
bank is present in the NCLR; and the NCER OAM cells cover every NCGR tile.
Each NCER cell is rendered with `DqixNitroCellRaster.Compose` as its own PNG
(`cell-000.png`, ...); there is no guessed sheet grid. No NCER palette bank is
accepted unless the NCLR actually holds that bank ID.

- **101 rows pass** across 41 containers (`data/data/ani/*`, `data/data/menu/*`
  and loose `.pac` files), producing 1,809 cell PNGs covering 17,104 tiles.
- **123 rows stay refused**:
  - **95** ambiguous multi-NCGR containers: 85 `tf.gp2` rows are NCGR-only
    16-tile members inside an 85-NCGR package with no unique NCER/NCLR, and
    10 rows are `cell_cm.gp2` language PACs with two NCGR/NCLR/NCER sets.
    Missing evidence: per-NCGR NCER/NCLR member binding or a runtime load
    trace naming the sprite set.
  - **14** unsupported affine OAM objects (`obj_mm`, `oq2`, `oqmsg`). Missing
    evidence: a proved affine OAM decoder and matrix/order rule.
  - **10** partial tile coverage (`obj_bt3`, `orrb`): NCER cells reference only
    82-84 of 316-324 tiles or 210-231 of 716-800 tiles. Missing evidence: a
    consumer reference for the remaining tiles and their cell order/bank.
  - **4** missing sibling resources: `obj_loading.pac!obj_loading.NCGR` has no
    NCER, and `obj_minimap.NCGR`, `tmap_field_obj.NCGR`, `tmap_ufix_obj.NCGR`
    are loose with no NCLR/NCER. Missing evidence: a container-bound NCER/NCLR
    or a proved field/map consumer.

### BNCG 148 rows: screen evidence fix and 12 proved rows

The gap exporter compared a full member path with a leaf sibling name in
`AddPool` and `BoundScreensByFit`; that duplicated the target BNCG and
prevented valid screen references from matching. Both checks now compare leaf
names. With that fix, **12 rows pass** using the existing strict screen
evidence (a screen entry names the BNCG, tile fit is unique, one palette bank
is proved and all tile references fit):

- 5 rows `bg_jrs.gp2!bg_jrs_{de,es,fr,en,it}.pac!jr_sub_chara_*.bncg`
- 5 rows `bg_lid.gp2!bg_lid_{de,es,fr,en,it}.pac!luida_m_chara.bncg` plus
  `bg_luida.pac!luida_m_chara.bncg`
- 1 row `bg_smliti.pac!bg_sml_itiran.bncg`

**136 rows stay refused**:
- **41** bank not proved by screens: no single bank is evidenced.
- **56** missing or ambiguous BNCL palette pairing (including loose
  `windata3.bncg`, which names no container palette). Missing evidence: the
  unique BNCL binding and its runtime load.
- **29** unreferenced nontransparent tiles: screens leave opaque tiles with no
  evidenced palette. Missing evidence: a consumer covering every opaque tile.
- **10** multiple genuine palette-bank references for a source tile. Missing
  evidence: a proved screen/runtime rule that resolves the competing banks.

### BNSC 156 rows: no new rule

**0 rows move.** The existing rule still proves 135 pass rows and leaves 156
refused: **91** missing/ambiguous BNCL palette pairing, **50** ambiguous
two-BNCG tile-index fit, and **15** no sibling BNCG (the `bglii20/21/22.gp2`
containers hold only language PACs with the `.bnsc` and no BNCG/BNCL). Missing
evidence: one unique tileset/palette pair and, for `bglii*`, a container or
screen reference that supplies a BNCG/BNCL; cross-area binding is not guessed.

### Regression test and verification

`tests/coverage/Invoke-DqixCovGapsProof.ps1` now exports the proved NCGR OBJ
cell sets (multiple PNGs per row, combined SHA-256), records each cell PNG in
the independent verifier plan, and asserts on the real-ROM proof summary:
BNCG 12 pass / 136 refused, NCGR 101 pass / 123 refused, BNSC 135 pass / 156
refused. `tests/coverage/Verify-DqixCovGapsOutputs.py` checks every emitted
PNG independently. `Measure-DqixConvertedExport.ps1` and
`Verify-DqixConvertedExportDefinition.ps1` carry the updated totals; no new
root `Test-Dqix*.ps1` script was added, so `tests/registry.json` is unchanged.

- `scripts/CompileAll2.ps1` -> `compile ok`.
- `Invoke-DqixCovGapsProof.ps1` -> exit 0, rows=2298 pass=1861 refused=437;
  independent verifier `python csv/json/png/struct checks pass: 6153 files`.
- `Measure-DqixConvertedExport.ps1 -RewriteLedger -UpdateSummary` -> exit 0:
  ledger yes 95,333 -> **95,446**, no 1,235 -> **1,122**,
  not_applicable 7,463 unchanged; texture-member yes 5,081 -> **5,194**,
  no 528 -> **415**.
- `Verify-DqixConvertedExportDefinition.ps1` -> PASS, checks=131436
  rows=104031 yes=95446 no=1122 not_applicable=7463.
- No exe build, GUI run, ROM write or ROM-derived asset commit.

**Ledger before and after:** before 95,333 yes / 1,235 no / 0 not_run /
7,463 not_applicable (texture-member 5,081 yes / 528 no); after **95,446 yes /
1,122 no / 0 not_run / 7,463 not_applicable** (texture-member **5,194 yes /
415 no**). Moved rows: **113** (101 NCGR + 12 BNCG); remaining texture-member
refusals: **415** (123 NCGR + 136 BNCG + 156 BNSC).
