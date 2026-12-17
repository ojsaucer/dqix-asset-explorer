# Universal access raw-export audit, 2026-12-17

Agent 1 (Universal Accessibility and Raw Export), branch `work/agent1`, commit `189324c`.
Audit of original-byte access and raw export over the canonical 104,031-row inventory and the
real ROM. Identity:

- Inventory: `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
  (71,842,366 bytes, SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`, 104,031 rows, 27 families).
- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` (268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`).
- Workspace (read only; export destinations are outside it):
  `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`.

Probe: `tests/agent1/Measure-DqixUniversalRawExport.ps1` with helper
`tests/agent1/DqixUniversalAccessProbe.cs`; it compiles `DqixResourceAccess`, the All Files store
and route from source and does not build an exe. It runs two measurements:

1. **All rows, read only:** for every one of the 104,031 rows it calls `DqixResourceSession.Size`
   and streams the whole resource through `ReadRange` in 1 MiB chunks into SHA-256, comparing
   size and hash with the inventory row. Nothing is written for this step.
2. **Raw export to disk:** for a deterministic sample it calls
   `DqixAllFilesStore.ExtractSingle` (the same method behind All Files "Extract selected files"),
   then re-opens the saved file from disk with a fresh SHA-256 and compares it with the inventory
   SHA-256 and size. Sample files are written only under the system temp folder and deleted after
   hashing. The sample is one smallest row per stratum of
   `(family, format, layer, depth, identification status, parsing status, duplicate flag, detection confidence)`
   (154 strata), plus **every** non-gap row whose route has no specialized viewer (646 rows;
   after the generic-inspector fallback implementation these 646 rows route to `Generic inspector`).

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent1/Measure-DqixUniversalRawExport.ps1 `
  -Inventory C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json `
  -Rom C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds `
  -Workspace C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f `
  -OutSummary <temp>\raw-summary.json `
  -OutSamplesCsv docs\workbench\universal-access-raw-export-samples-2026-12-17.csv `
  -OutFamiliesCsv docs\workbench\universal-access-raw-export-families-2026-12-17.csv
```

Evidence files:

- `docs/workbench/universal-access-raw-export-families-2026-12-17.csv` (27 rows, SHA-256 `e94dc3eb468aac600e260f59e03af220649d03d80fd1cb976fcedc0b1ae28715`).
- `docs/workbench/universal-access-raw-export-samples-2026-12-17.csv` (154 rows, SHA-256 `8f4943054393e085ed94958fb10d9a97026a27c41db472d1af36c400da0b21b8`).
- No ROM bytes or extracted assets are committed.

## Result in one screen

| Measure | Rows | Result |
| --- | ---: | --- |
| Inventory rows | 104,031 | size matched 104,031 / 104,031; streamed read + SHA-256 matched 104,031 / 104,031; failures 0 |
| Total bytes streamed and hashed | — | 547,648,458 bytes (equals the sum of inventory `Size` for all rows) |
| Strata disk-export samples | 154 | 154 / 154 pass; saved-file disk SHA-256 equals inventory SHA-256; 16,616,117 bytes; 0 fail |
| Non-gap fallback rows (generic inspector; metadata + hex + disk export) | 646 | metadata 646 / 646, hex 646 / 646, disk export 646 / 646 with SHA-256 match; 2,558,762 bytes; 0 fail |
| Read failures / sample failures | 0 | none |
| Timings (this run) | — | all-row read/hash 17,448 ms; 154 disk extractions 1,839 ms; no-panel extraction folded into the run |

**Claim boundary:** every row is verified readable and byte-identical to its inventory SHA-256
in memory through the shared resource session; disk raw-export is measured on 154 strata samples
(covering all 27 families and 53 category-format groups) and on all 646 non-gap rows without a specialized viewer (all now `Generic inspector`).
This is **not** a claim that all 104,031 rows were written to disk in one sweep. The raw-export
method is the same single code path (`DqixAllFilesStore.ExtractSingle` -> `DqixResourceSession.Extract`)
for every row.

## Strata sample coverage (154 samples, 0 fail)

| Dimension | Coverage |
| --- | --- |
| Families | 27 / 27 |
| Category-format groups | 53 / 53 |
| Layers | rom 28, member 117, region 7, gap 2 |
| Nesting depth | 0: 37, 1: 72, 2: 35, 3: 10 |
| Parsing status | not-attempted 72, validated 65, parsed 12, refused 5 |
| Identification status | probable 73, identified 72, unknown 9 |
| Duplicates | duplicate row 61, unique row 93 |
| Detection confidence | probable 73, confirmed 72, none 7, wrapper-only 2 |
| Largest sample | `fat:7509` `data/data/sound/se_btl.sdat`, 15,284,000 bytes, SHA-256 `4c75d0ce37b58abcc2ad325cccfa0f5eabfa019a53a6ab35a1ff8aa16bb29348` |

Each sample row's saved filename, resource id, size, saved disk SHA-256 and inventory SHA-256
are in the samples CSV.

## Raw export per category (27 families)

| Family | Rows | Read + SHA-256 verified | Read failures | Strata samples | Samples passed | Sample bytes | Raw-export blocker |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| animation | 15,065 | 15,065 | 0 | 21 | 21 | 3,465 | none |
| audio | 3 | 3 | 0 | 1 | 1 | 15,284,000 | none |
| battle-action | 1,011 | 1,011 | 0 | 5 | 5 | 1,376 | none |
| cell | 138 | 138 | 0 | 5 | 5 | 767 | none |
| cell-animation | 108 | 108 | 0 | 5 | 5 | 543 | none |
| code | 42 | 42 | 0 | 8 | 8 | 957,393 | generic inspector (no specialized viewer; raw export works for all 42) |
| collision | 1,178 | 1,178 | 0 | 1 | 1 | 74 | none |
| data-table | 303 | 303 | 0 | 3 | 3 | 119 | none |
| effect-table | 107 | 107 | 0 | 4 | 4 | 1,720 | none |
| event-script | 736 | 736 | 0 | 3 | 3 | 12,728 | none |
| font | 25 | 25 | 0 | 1 | 1 | 16 | none |
| map | 667 | 667 | 0 | 2 | 2 | 189 | none |
| minimap | 268 | 268 | 0 | 2 | 2 | 7,026 | none |
| minimap-manifest | 3 | 3 | 0 | 2 | 2 | 96,087 | generic inspector (no specialized viewer; raw export works for all 3) |
| model | 8,822 | 8,822 | 0 | 6 | 6 | 30,415 | none |
| movie | 6 | 6 | 0 | 1 | 1 | 154,760 | none |
| package | 8,193 | 8,193 | 0 | 12 | 12 | 29,547 | none |
| rom-region | 1 | 1 | 0 | 1 | 1 | 2,112 | generic inspector (no specialized viewer; raw export works for the row) |
| screen-layer | 38 | 38 | 0 | 6 | 6 | 7,706 | none |
| script | 1,068 | 1,068 | 0 | 7 | 7 | 3,481 | none |
| sound-defines | 4 | 4 | 0 | 2 | 2 | 6,000 | none |
| sprite | 1,526 | 1,526 | 0 | 4 | 4 | 952 | none |
| text | 49,041 | 49,041 | 0 | 8 | 8 | 1,727 | none |
| texture | 1,495 | 1,495 | 0 | 2 | 2 | 504 | none |
| texture-member | 5,609 | 5,609 | 0 | 33 | 33 | 11,774 | none |
| unknown | 1,111 | 1,111 | 0 | 7 | 7 | 1,628 | generic inspector (including 600 fallback unknown rows; all 515 Unknown entry + 85 tdata section rows verified on disk) |
| unreferenced | 7,463 | 7,463 | 0 | 2 | 2 | 8 | none (all 7,463 gap rows read and hash-verified; 2 samples exported to disk) |
| **Total** | **104,031** | **104,031** | **0** | **154** | **154** | **16,616,117** | |

All 646 non-gap fallback rows were additionally measured one by one: metadata details 646/646,
bounded hex read 646/646, raw extraction to disk 646/646 with saved-file SHA-256 equal to the
inventory SHA-256 (2,558,762 bytes, 0 failures). The 646 rows are the 515 unknown (250
event-localization placeholders + 265 `.svn` leftovers), 85 tdata CountOffset sections, 42 code
rows, 3 minimap-manifest rows and 1 rom-region banner row.

## Raw export path and named blockers

**Path today:** All Files "Extract selected files" (`AllFilesPage.ExtractSelected` ->
`DqixAllFilesStore.ExtractSingle` / `ExtractBatch`) calls `DqixResourceSession.Extract`, which
streams the stored original bytes (no decode, no re-encode, no archive reconstruction) to a new
file outside protected locations and checks the saved file SHA-256 against the extracted stream
and the inventory `SHA256`. Each row keeps its own `ResourceId` path; duplicates export their own
original bytes; nested members and loose `.bin`/unknown/refused/wrapper-only rows use the same
path.

**Named blockers found for raw export: none per row or format.** The guards and limits below are
operational refusal rules, not format blockers:

- destination inside the ROM, data workspace, application folder or a prepared build is refused;
- an existing destination file is refused (no overwrite), and a batch folder holding
  `extraction-manifest.txt` is refused;
- a batch with duplicate relative paths, more than 500 rows (`MaxBatchFiles = 500`), or no rows
  is refused; single export has no row-count limit;
- a destination that is a file rather than a folder is refused;
- row size mismatch or saved-hash mismatch aborts and deletes the partial file (not triggered on
  real data: 0 failures here).

**Converted/preview export is separate.** Viewer exports (PNG, CSV, GLB, WAV, MP4, table PNGs,
etc.) are not raw export. The release-gate baseline for converted export stays as documented
elsewhere (18 families / 89,653 rows with converted-export evidence, 9 families / 14,378 rows
with none, 42 named typed refusals); this audit did not re-measure converted export and does not
claim raw-export coverage as converted-export coverage. Raw export makes every original resource
exportable even where no decoder, preview panel or converted exporter exists.

## Limits

- This is a headless probe against the real ROM and canonical inventory; no GUI window was
  opened, clicked or screenshotted. All Files extraction UI wiring was previously acceptance-
  tested on real data (11 single rows, 100-row batch; see
  `extraction-verification-2026-12-15.md`); this audit re-exercised the same store path on the
  current compiled sources.
- The all-row step reads and hashes in memory; only the 154 strata samples and the 646 non-gap
  no-panel rows were written to disk, re-read and hashed from disk. No full 104,031-file disk
  export was run or claimed.
- The workspace was read only; sample files went to the system temp folder and were deleted after
  hashing. No inventory schema, routing code or viewer code was changed in this audit.
