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
