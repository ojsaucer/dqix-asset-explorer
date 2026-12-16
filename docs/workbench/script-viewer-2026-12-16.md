# Script family viewer and unknown `.bats` proof, 2026-12-16

Branch `v1/14-script-viewer`, base `7317d19` (our `v1/10-viewer-frame-previews` commit that Agent 1
is merging into canonical; remote `release/v1.0-integration` was fetched at `3685d08` and did not
contain `7317d19` yet, so the merged-commit base was used). Real workspace:
`C:/Users/johnn/Desktop/dqix-ws-nops2/a5bbe96f69256d97/b-7cba6c682658`, read-only. Inventory:
`universal-inventory.json`, 104,031 rows. No exe was built or packaged. No GUI window was opened;
panel and image proof are headless.

## 1. Family selection: unknown (1,111) vs script (1,068)

Inventory breakdown measured from the 104,031-row JSON:

| Family | Formats / rows | What the rows are |
| --- | --- | --- |
| `unknown` 1,111 | LZ10 504, unknown 607 | 504 `.bats` (LZ10 wrapper, decoded `ats_*.ambl` members), 342 `.bin`, 259 `.svn-base`, 6 ROM loose |
| `script` 1,068 | BMDJ 755, BMMP 283, DAT 13, BMED 12, BPOS 5 | all are package members, none has a loose `WorkspacePath` |

- `unknown` non-`.bats`: `.svn-base` 259 are version-control metadata, not game resources (probe
  of `btarc.nsarc!.svn/entries` shows `8\n\ndir\n17098\nsvn...`); 342 `.bin` and 6 ROM loose rows
  have no single proved layout. The 504 `.bats` are covered below with the same tagged-table reader
  after wrapper decode.
- `script`: reads as the tagged data table proved in `docs/specs/script-family.md`; existing
  `DqixAreaScenes.ReadScript` already parses that framing. Chosen as the first family because the
  decode path is already proved and can be wrapped in a preview panel without a new format guess.

## 2. Reader and preview panel added

Added to existing `DqixGameplayData.cs` (already in `CompileAll2.ps1` and
`dqix-release-files.json`; no new runtime file):

- `DqixScriptPreview.Read(byte[] storedBytes, string name)`: decodes a plausible LZ10/LZ11 wrapper
  with `DqixLzDecompressor`, reads the 16-byte header, calls `DqixAreaScenes.ReadScript`, and keeps
  every instruction as index, hex opcode, argument count and resolved arguments. Opcode meanings
  are not proved and are never named. A refused file carries the reader sentence and zero rows.
- `DqixScriptPreview.RenderTableBitmap(width, height, maxRows)`: renders the decoded instruction
  rows to a real bitmap (opcode as hex, argument values as stored). Refused input renders its
  refusal sentence instead of an invented table.
- `DqixScriptPreviewPanel : UserControl`: `ScriptPreviewGrid` (ListView), `ScriptPreviewSummary`
  and `ScriptPreviewStatus`. `ShowScript(bytes, name)` and `ShowMember(archivePath, memberName)`
  fill the panel and return the preview. `ControlReport()` reports all three controls and
  `MissingControls()` is empty.

Panel controls output:
`ScriptPreviewGrid,ScriptPreviewStatus,ScriptPreviewSummary; Renderer=DqixScriptPreview.RenderTableBitmap; Reader=DqixAreaScenes.ReadScript`.

## 3. Real-data result on the script family (all 1,068 inventory rows)

Resolution: each row's top archive under `UNPACKED/<SourceContainer>` was opened with
`DqixArchiveView.Read`; the member with the exact `OriginalFilename` was selected (BMDJ in
`.amdj`, BMMP in `pack_lv5/minimap.gp2`, BMED in `.mse`, BPOS in `.ambl`, DAT in `tmap/param.pac`).

| Format | Rows | Parsed | Refused | Instructions | Table bitmaps rendered |
| --- | ---: | ---: | ---: | ---: | ---: |
| BMDJ | 755 | 755 | 0 | 15,290 | 755 |
| BMMP | 283 | 283 | 0 | 2,899 | 283 |
| BMED | 12 | 12 | 0 | 111 | 12 |
| BPOS | 5 | 5 | 0 | 95 | 5 |
| DAT | 13 | 0 | 13 | 0 | 0 |
| **Total** | **1,068** | **1,055** | **13** | **18,395** | **1,055** |

- Rendered bitmaps: 1,055, render failures 0, distinct PNG SHA-256 **1,052** (three duplicate
  contents share images). Probe wall time 16.7 s.
- Refused rows: all 13 are `data/data/tmap/param.pac!p_50x.dat`. The tagged-table reader refuses
  each because the declared scene count does not fit in 2,417 bytes; e.g.
  `raw: Declared scene count 7500 does not fit in 2417 bytes (largest fitting count 600).`
  Across the 13 rows the declared count is 6,000–8,500 and the largest fitting count is 600.
  This matches `docs/specs/script-family.md` naming the 13 `p_50x.dat` files as not tagged tables.
- BMDJ and BPOS are stored as LZ10 in their containers and `DqixArchiveView.Read` returns the
  decoded member bytes; the inventory SHA-256 for those two formats is over the stored wrapper, so
  it does not equal the hash of the decoded member bytes. BMMP, BMED and DAT are stored raw and
  their member-data SHA-256 matches the inventory hash for all 308 rows.
- Panel sample proof (headless, real members):
  - `B01M0500.bmdj`: parsed, 23 panel rows, 23 header count, pool 0x330 (816), 23 instructions.
  - `D09M06.bmmp`: parsed, 9 rows, 9 instructions.
  - `D04M02E1.bmed`: parsed, 11 rows, 11 instructions.
  - `Z01M0100.bpos`: parsed, 19 rows, 19 instructions.
  - `p_500.dat`: refused, 0 rows, exact boundary reason in summary/status.
- Honesty: the table bitmap is an image rendered from decoded rows, not a screenshot of the WinForms
  panel. The panel was constructed headless and its row/control counts checked; GUI layout was not
  viewed. Main-window routing is still a v1/06 handoff.

## 4. Unknown `.bats` real-data result (504 of 1,111 rows)

All 504 inventory `unknown` rows named `*.bats` were resolved from their `ats_*.ambl` packages.
`DqixArchiveView.Read` decodes the LZ10 wrapper (for example `B00M0000.bats` stored 144 B ->
decoded 560 B, `B00M0100.bats` stored 226 B -> decoded 1,072 B). The decoded bytes carry the script
header shape (count, string-pool offset at end, zero-length pool) and parse with
`DqixScriptPreview`:

- **504 parsed, 0 refused, 0 missing, 6,400 instructions, 504 table bitmaps rendered, 0 failures,
  504 distinct PNG SHA-256**.

The remaining 607 `unknown` rows: 259 `.svn-base` version-control metadata (not game resources),
342 `.bin`, and 6 ROM loose rows. They have no proved common layout and remain no-viewer.

## 5. Coverage matrix and audit update

Updated `docs/workbench/viewer-coverage-matrix-2026-12-16.csv` and
`docs/workbench/viewer-coverage-audit-2026-12-16.md`:

- Family-level counts (one status per family) after merging the battle-action and event-script viewer panels: Proven **2 families / 1,763 rows = 1.69% of 104,031 / 1.83% of 96,568 non-gap rows**; Partial **17 families / 94,307 rows = 90.65% all / 97.66% non-gap**; No-viewer **8 families / 7,961 rows = 7.65% all / 0.52% non-gap** (includes `unreferenced` 7,463 gap rows that are not game assets).
- Row-level CSV sum (different from family-level because of mixed-status families): Proven **1,763 rows**; Partial **93,687 rows**; No-viewer **8,581 rows**. The 620-row difference is exactly the 13 refused `script`/DAT rows and the 607 unresolved `unknown` rows. Both levels total 104,031 rows. See the reconciliation table in `viewer-coverage-audit-2026-12-16.md`.
- `script` family moved no-viewer -> partial: 1,055/1,068 parsed and rendered, 13 DAT refused.
  `unknown` family moved no-viewer -> partial at the component level: 504/1,111 `.bats` parsed and
  rendered, 607 unresolved. Both still need the v1/06 main-window host and have no GUI view checked.

## 6. Defects, checks, and handoff

- `Test-DqixSpritePreview.ps1` failed to start (exit 1) because
  `TEXTURE_LIBRARY_V2.work/context-refinement-20261012/research/Sprites.md` is outside the repo.
  Exact lines in `Test-DqixSpritePreview.ps1`: line 152 sets
  `$research = Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\research'`
  and line 155 adds `(Join-Path $research 'Sprites.md')` to the input paths resolved by
  `Resolve-Path`; line 167 also imports `...\evidence\source-context-evidence.csv` from the same
  external work folder. These are generated research artifacts excluded by `.gitignore`, so a clean
  worktree cannot run this suite without an external evidence checkout. It is not passed here.
- Checks run: `CompileAll2.ps1` exit 0 (`compile ok`); `Test-DqixGameplayData.ps1` exit 0 PASS 38;
  `Test-DqixWorkers.ps1` exit 0 PASS 32; `Test-DqixModelAutoLoad.ps1` exit 0 PASS 258.
- Not run: full ROM-free gate, exe build/package, GUI window clicks/screenshots.
- v1/06 handoff: host `DqixScriptPreviewPanel` for `script` rows (BMDJ/BMMP/BMED/BPOS) and for
  `unknown` `.bats` rows; call `ShowScript` with the member bytes or `ShowMember(archivePath,
  memberName)`. Keep the refusal text for the 13 `p_50x.dat` rows. Do not route the 342 unclassified
  `.bin`, 6 ROM loose or 259 `.svn-base` rows to a guessed preview.
- No shared test suite was edited. No v1/06-owned file was edited.
