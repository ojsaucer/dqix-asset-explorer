# Texture-member conversions and mode-2 addressing fix (Agent 1, 2026-12-26)

Scope: section 7 of the workbench directive, the 415 refused `texture-member` rows in
`docs/workbench/manifests/preview-completion-scoped-2026-12-26.csv` (baseline commit `5f313d9`).
Branch: `work/agent1-equipment-item-naming-2026-12-26`, pushed to `gitlab-dqix` only.
No exe build, no GUI check, no ROM-derived asset committed, no rule relaxed.

Verifier: `tests/agent1/Verify-DqixTextureMemberConversions.ps1` (independent parser, matcher,
rasterizer and evidence generator). It reads the manifest and the prepared workspace copy, resolves
every refused row's bytes, applies the strict rules, and writes optional evidence JSON to
`-EvidenceOutPath`. The evidence JSON is generated on demand (it is ~0.9 MB because it holds per-cell
hashes for the 10 mode-2 packs); it is not committed. The committed record is this report.

## Before and after table

| Item | Before | After | Basis |
| --- | ---: | ---: | --- |
| Rows attempted (refused texture-member rows) | 415 | 415 | manifest count |
| Converted | 0 | 13 | 3 R1 loose same-stem OBJ sets + 10 R2 `cell_cm` NCGR rows |
| Still refused with named cause | 415 | 402 | group table below |
| Texture-member pass / refused (1,957 total) | 1,542 / 415 | 1,555 / 402 projected | arithmetic projection; after probe not measured |
| Scoped pass / refused (13,605 rows) | 11,721 / 1,884 | 11,734 / 1,871 projected | arithmetic projection; after probe not measured |
| Ledger preview=yes / preview=no | 94,684 / 9,347 | 94,697 / 9,334 projected | arithmetic projection; after probe not measured |
| Ledger `other_named_refusal` | 1,057 | 1,044 projected | arithmetic projection; after probe not measured |

The "after" ledger and manifest states are **not measured**. The committed ledger and scoped
manifest are stale until Agent 2 runs a fresh full probe and Agent 3 rebuilds the ledger. All
after-ledger numbers above are arithmetic projections only.

### Refusal groups after this turn (402 rows)

| Group | Before | Converted | Refused after | Containers | Named cause |
| --- | ---: | ---: | ---: | ---: | --- |
| `BNSC_palette_pairing` | 91 | 0 | 91 | 25 | Two or more 16-bank BNCL candidates fit every screen palette bank; no exact-basename, unique-in-pack or loader rule selects one (e.g. `_pltt.bncl` vs `_npc_pltt.bncl`). |
| `BNCG_palette_pairing` | 56 | 0 | 56 | 26 | 55 container rows hold two or more bank-fitting BNCL candidates; 1 loose row (`windata3.bncg`) has no sibling BNCL/BNSC. Tile-index-fit screens bind 0 palette candidates under the strict rule. |
| `TF_NCGR_85` | 85 | 0 | 85 | 1 | `tf.gp2` holds 85 NCGR and no NCLR or NCER member; no palette or cell layout exists in that package. |
| `BNCG_palette_bank` | 80 | 0 | 80 | 62 | BNCG needs screen evidence to prove a palette bank per tile; 41 rows have no uniquely bound screen, 39 rows have unreferenced nontransparent tiles with no evidenced palette bank. |
| `BNSC_tileindex_ambiguous` | 50 | 0 | 50 | 22 | Two BNCG candidates cover every SCRN tile index; which BNCG a two-BNCG pack's screen uses is not established. |
| `BNSC_no_bncg` | 15 | 0 | 15 | 15 | No BNCG or BNCL member exists in the pack (BNSC plus optional `.lia` only); `.lia` does not name a tileset. |
| `NCGR_unreferenced_tiles` (mode 2) | 10 | 0 | 10 | 10 | NCER mode 2 addresses 4 tiles per OAM tile number; corrected coverage leaves 149 unreferenced tiles, all inside partially used 4-tile blocks. Strict full-tile coverage is kept. Mode-2 addressing is fixed in this branch. |
| `NCGR_affine` | 14 | 0 | 14 | 14 | NCER contains an affine object; the reference says the affine rotation matrix is set at run time, not stored in the file. |
| `CELL_CM_NCGR_2` | 10 | 10 | 0 | 5 | Converted by R2 unique structural matching. |
| `NCGR_no_siblings` | 3 | 3 | 0 | 3 | Converted by R1 loose same-directory exact-stem companions. |
| `NCGR_loading_no_ncer` | 1 | 0 | 1 | 1 | `obj_loading.pac` holds one NCGR and one NCLR but zero NCER members; no cell layout exists to draw. |
| **Total** | **415** | **13** | **402** | — | — |

## The 13 kept conversions and their second source

Rules kept strict: one NCGR, one NCLR and one NCER in the resolved set; exact bit depth; NCGR OBJ
mapping matches NCER mapping mode; non-affine, non-linear, non-VRAM; every referenced tile inside
the NCGR; 100% of NCGR tiles covered; palette banks present in the NCLR.

- **R1** (3 rows): loose NCGR uses same-directory exact-stem `.NCER` and `.NCLR` companions, then the
  existing strict checks.
- **R2** (10 rows): `cell_cm` packs hold 2 NCGR, 2 NCLR and 2 NCER. The NCER→NCGR matching is unique
  by full tile coverage (main NCER covers 24/24 main tiles and is outside the 216+ sub tiles; sub
  NCER is outside main); the NCER→NCLR matching is unique by palette-bank slots (main bank `[2]`
  fits both main and sub; sub banks `5..13` fit only sub). Unique perfect matching counts are
  1 NCER→NCGR and 1 NCER→NCLR for all 5 packs.

For every row, decoded bytes are checked against a second source: the independent parser's NCGR
tile count, bit depth, mapping word, NCLR bank count and NCER cell count equal the production
readers (`DqixGraphics.ReadNcgr`, `DqixGraphics.ReadNclr`, `DqixNitroResource.Read`), and the
independent renderer equals production `DqixNitroCellRaster.Compose` pixel-for-pixel on all cells
(208 cell comparisons for the 13 rows). Reference: `references/wiki/2D-Graphics.md`
(NitroPaint/GBATEK rules: NCER OAM tile order and palette bank; NCGR mode tracks NCER mapping
130/130), revision in the workspace `references/wiki`. Resulting function for every row:
`DqixCovGapExports.TryExportNcgr`, with the strict one-each pairing and full-tile-coverage checks
kept; the pairing is resolved before the call.

| Source record (`resource_id`, `original_path`) | Rule | Pairing (NCGR / NCLR / NCER) | Cells | Tiles covered | Second source / identity note |
| --- | --- | --- | ---: | ---: | --- |
| `fat:102!0!0` `data/data/ani/cell_cm.gp2!cell_cm_fr.pac!cm_cellobj_mainscr_chara.NCGR` | R2 | mainscr_chara / mainscr_pltt / mainscr | 6 | 24/24 | independent = production structure + pixels; same NCGR bytes appear in pass row `fat:1396!2` with different companions and output hash (byte reuse, not output identity) |
| `fat:102!0!4` `...cell_cm_fr.pac!cm_cellobj_subscr_chara_fr.NCGR` | R2 | subscr_chara_fr / subscr_pltt / subscr_fr | 25 | 216/216 | independent = production structure + pixels; no pass row carries these NCGR bytes |
| `fat:102!1!0` `...cell_cm_en.pac!cm_cellobj_mainscr_chara.NCGR` | R2 | mainscr_chara / mainscr_pltt / mainscr | 6 | 24/24 | independent = production structure + pixels; same byte-reuse note as `fat:102!0!0` |
| `fat:102!1!4` `...cell_cm_en.pac!cm_cellobj_subscr_chara_en.NCGR` | R2 | subscr_chara_en / subscr_pltt / subscr_en | 25 | 216/216 | independent = production structure + pixels; no pass row |
| `fat:102!2!0` `...cell_cm_it.pac!cm_cellobj_mainscr_chara.NCGR` | R2 | mainscr_chara / mainscr_pltt / mainscr | 6 | 24/24 | independent = production structure + pixels; same byte-reuse note |
| `fat:102!2!4` `...cell_cm_it.pac!cm_cellobj_subscr_chara_it.NCGR` | R2 | subscr_chara_it / subscr_pltt / subscr_it | 25 | 222/222 | independent = production structure + pixels; no pass row |
| `fat:102!3!0` `...cell_cm_de.pac!cm_cellobj_mainscr_chara.NCGR` | R2 | mainscr_chara / mainscr_pltt / mainscr | 6 | 24/24 | independent = production structure + pixels; same byte-reuse note |
| `fat:102!3!4` `...cell_cm_de.pac!cm_cellobj_subscr_chara_de.NCGR` | R2 | subscr_chara_de / subscr_pltt / subscr_de | 25 | 216/216 | independent = production structure + pixels; no pass row |
| `fat:102!4!0` `...cell_cm_es.pac!cm_cellobj_mainscr_chara.NCGR` | R2 | mainscr_chara / mainscr_pltt / mainscr | 6 | 24/24 | independent = production structure + pixels; same byte-reuse note |
| `fat:102!4!4` `...cell_cm_es.pac!cm_cellobj_subscr_chara_es.NCGR` | R2 | subscr_chara_es / subscr_pltt / subscr_es | 25 | 220/220 | independent = production structure + pixels; no pass row |
| `fat:1404` `data/data/ani/obj_minimap.NCGR` | R1 | obj_minimap | 44 | 209/209 | independent = production structure + pixels; no pass row |
| `fat:1447` `data/data/ani/tmap_field_obj.NCGR` | R1 | tmap_field_obj | 7 | 48/48 | independent = production structure + pixels; no pass row |
| `fat:1452` `data/data/ani/tmap_ufix_obj.NCGR` | R1 | tmap_ufix_obj | 2 | 77/77 | independent = production structure + pixels; cell-0 PNG sha256 `5b69932ec749ec7ce50e09f684836e839c3c293871b523a64bd8003223f2bec2` equals pass row `fat:1454!2` |

All 13 rows have mapping mode 0, 4bpp, non-affine cells, and full tile coverage. The 10 `cell_cm`
rows are converted by structural matching; the NCGR bytes reused in `fat:1396!2` do not have the
same NCER/NCLR companions there, so that pass row is not used as output identity.

## Mode-2 tile-addressing defect: fix and pixel proof

Defect found in this turn: NCER mapping mode 2 addresses `1 << 2 = 4` NCGR tiles per OAM tile
number (`references/wiki/2D-Graphics.md`: a tile number counts 32 bytes shifted left by the mapping).
Production `DqixNitroCellRaster.Compose` used `baseTile = o.TileIndex` (stride 1). Production
`DqixCovGapExports.TryExportNcgr` used the same unit stride for bounds and coverage. As a result,
mode-2 cell previews were drawn with the wrong tile offsets, and the 10 refused rows reported
82–231 covered tiles instead of 296–769.

Fix in this branch:
- `src/DqixDesktop/Graphics/DqixNitroCell.cs`: `Compose` reads the OBJ mapping mode from the NCGR
  `tiles.Mapping` word (bits 20–21; valid encodings `0x10`, `0x100010`, `0x200010`, `0x300010`) and
  uses `baseTile = o.TileIndex * (1 << mappingMode)`.
- `src/DqixDesktop/Export/DqixCovGapExports.cs`: `TryExportNcgr` rejects a mismatch between the NCER
  mapping mode and the NCGR mapping word, and uses the same `1 << mode` stride for the tile bounds
  check and the 100%-coverage map.

Before-and-after pixel evidence on the 10 named rows (headless; before = legacy unit-stride
renderer with the same bytes, after = production `DqixNitroCellRaster.Compose` after the fix,
reference = independent renderer; hashes are SHA-256 over the concatenated per-cell pixel buffers,
per-cell hashes are in the generated evidence JSON):

| Row | Path | Tiles (covered/total) | Cells | Before cells / pixels differing | After cells / pixels differing | Before pixels sha256 | After = reference pixels sha256 |
| --- | --- | ---: | ---: | ---: | ---: | --- | --- |
| `fat:1395!0!1` | `obj_bt3_fr.pac!obj_bt.NCGR` | 300/320 | 40 | 39 / 14,249 | 0 / 0 | `b073d0f3f4b6d3b3d1deeccdbebba9fa026bd29470a492038b78a36c883fa530` | `168e00d4a3cbd210710fb60da6e9e2dce9ecd840a8c67b82f3290fd42d8223ee` |
| `fat:1395!1!1` | `obj_bt3_en.pac!obj_bt.NCGR` | 300/320 | 40 | 39 / 14,386 | 0 / 0 | `ed7e0735aef4e94c0a67108a61c83eb2b8396e8c2610160cf9842252f4fe69f6` | `5dfc133eb661a8c39ef19d642633ea6ce57154db6f1a237e0ec0088a472cb71b` |
| `fat:1395!2!1` | `obj_bt3_it.pac!obj_bt.NCGR` | 300/320 | 40 | 39 / 14,342 | 0 / 0 | `b073d0f3f4b6d3b3d1deeccdbebba9fa026bd29470a492038b78a36c883fa530` | `2213a70988cad50c3d6470c739ac3214da0ec40008422df0b4b7560327bba39d` |
| `fat:1395!3!1` | `obj_bt3_de.pac!obj_bt.NCGR` | 296/316 | 40 | 39 / 14,187 | 0 / 0 | `941297d0f52290aa4ad65e2b819cb97e9442ff84ca2afb3881adc0ebb23f5b7d` | `2204fb06322c19fadbd081ef6364d506116ed336e662a9816c8fa16977fdedd9` |
| `fat:1395!4!1` | `obj_bt3_es.pac!obj_bt.NCGR` | 302/324 | 40 | 39 / 14,499 | 0 / 0 | `dc2f1d387b266506249a9845cdbe7b32a540720ef4a4f5ef2037a8a9d3bf5bf6` | `ac1504f496d2ef7b4246d651c83bd2966ed3455fd934c80eec155ab678067bfb` |
| `fat:1430!0!2` | `orrb_en.pac!obj_renkin.NCGR` | 708/716 | 29 | 28 / 39,631 | 0 / 0 | `77cfb53c70bf29023054373e950b532f72b745db0782091845e4bb7de8939871` | `51189a355ad1b0b29746ba03b90be695e91a5b7cebae922b348939584a03269c` |
| `fat:1430!1!2` | `orrb_fr.pac!obj_renkin.NCGR` | 788/800 | 29 | 28 / 40,535 | 0 / 0 | `e6c3125acf807ff47edfbaacaddb49f9b09c781dbe55b06b1295811bf4d9c795` | `6230b5214f0965fd2946dccbdb9122875e3ef2d586b5b8fa7e2ff14773b6c569` |
| `fat:1430!2!2` | `orrb_it.pac!obj_renkin.NCGR` | 769/780 | 29 | 28 / 42,144 | 0 / 0 | `2619670883e48be523c30c25e53575a97d901193af2a33d087900b43fdf98b6b` | `5c1625f8f721a6f42c978ea5ca6ba8c0b923c6fd92b1b15149ab445a5b19dd9c` |
| `fat:1430!3!2` | `orrb_es.pac!obj_renkin.NCGR` | 740/748 | 29 | 28 / 42,102 | 0 / 0 | `9f7969d1b56db268f5cb73627317f6358a3732d03290ba841280a9efd1c64565` | `e8bb84315a978a89aa587c3ec93e3bf2e3c03fb58692bfc6771ea5a2416d6550` |
| `fat:1430!4!2` | `orrb_de.pac!obj_renkin.NCGR` | 708/716 | 29 | 28 / 38,301 | 0 / 0 | `184903573c76bc2e548e58d3da667b1e7b89aab0dd89deb0f220034fad37b382` | `ccd63ade5fca544148deaf8eb191d67d2c01d61e25bc4bc5f5d9e89361573853` |

Totals: 345 cells compared; before 335 cells and 274,376 pixels differ from the reference; after
0 cells and 0 pixels differ. The furthest part end matches the reference rule for 10/10 packs
(tile count exactly for the 5 `obj_bt` packs; tile count minus 2 for the 5 `orrb` packs). The 10
rows stay refused because strict 100% tile coverage is kept: 149 unreferenced tiles remain, all in
partially used 4-tile blocks (0 unused blocks). This is headless pixel evidence, not a GUI check.

## Checks run (Windows PowerShell 5.1, headless; no exe build)

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Verify-DqixTextureMemberConversions.ps1 -WorkspacePath J:\q4-coverage\ws-copy\b-0cf8eb52468f -EvidenceOutPath <temp>\evidence-final.json
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Verify-DqixCoverageCapabilityEvidence.ps1 -ReportPath <temp>\cap-audit-final.json
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Test-DqixCoverageCapabilityEvidence.ps1
```

- New independent verifier: PASS, **checks passed 1,014 / failed 0**. Checks cover: manifest count;
  415 source-byte hash matches (one per refused row); 13 conversion structure checks; 10 R2 unique
  matching checks; 208 converted-cell independent-vs-production pixel equality checks; 10 mode-2
  before-fix packs with differing pixels; 345 mode-2 after-fix per-cell matches; 10 mode-2
  furthest-end rule checks; converted/refused count checks.
- Existing coverage capability verifier: PASS, 0 violations; it reports 104,031 ledger rows,
  94,684 preview=yes, 9,347 preview=no (1,884 non-gap, 7,463 gap), 1,057 other named refusals.
- Existing coverage capability self-test: PASS, 12 checks.

## Defects, limits and not measured

- Mode-2 addressing is fixed in the two production files above and proven headless; the production
  GUI path was not opened or viewed. Headless results are not a GUI check.
- The 183 pink material exceptions / missing map textures are unchanged. No pink fix is claimed.
- No binding rule was relaxed, no check removed, no ASCII name guessed.
- Existing canonical NCER preview hashes (128 pass rows, 32 distinct output hashes; all 10
  `cell_cm` NCER rows share `67cc1ea2424f...`) were not re-probed. The old preview rows have no
  retained PNG path, so those pixels are not claimed wrong or verified. In this audit the
  independent cell-0 hash for the 10 `cell_cm` NCGR rows is also `67cc1ea2424f...`, which is
  consistent with a shared cell 0, but this does not verify the old previews. A fresh probe with
  `output_path` / `pixel_state` is needed.
- Not measured: after-ledger and after-manifest states (need Agent 2 fresh full probe and Agent 3
  ledger rebuild); production GUI accessibility; export fidelity for the 13 rows through the full
  probe; the 402 remaining refusals have no evidence-holding conversion rule yet.
- `windata3.bncg` is a loose BNCG with no sibling BNCL/BNSC; its refusal is "0 candidates", not
  "two fit".

## Integration for Agent 2 / Agent 3

- Agent 2 probe (`tests/coverage/DqixPreviewCompletionProbe.cs`, not edited by Agent 1): resolve
  (a) loose NCGR rows by same-directory exact-stem `.NCER`/`.NCLR` companions and (b) `cell_cm`-like
  containers with 2 NCGR/2 NCLR/2 NCER by unique structural perfect matching (NCER-NCGR full tile
  coverage and NCER-NCLR palette banks), then call the existing strict
  `DqixCovGapExports.TryExportNcgr`. Add `output_path` / `pixel_state` fields to the probe as
  requested in `agent1-coverage-capability-definitions-2026-12-26.md`.
- Agent 3: rebuild the ledger from the fresh probe. Do not use this report's projected after
  numbers as measured ledger counts.
- Merge: this branch is based on `5f313d9` and includes
  `docs/workbench/agent1-coverage-capability-definitions-2026-12-26.md` (created at `5f313d9`,
  absent on base `ca7d16e`). Agent 2 merges; Agent 1 does not merge into the release branch.
- Files touched by this turn: `src/DqixDesktop/Graphics/DqixNitroCell.cs`,
  `src/DqixDesktop/Export/DqixCovGapExports.cs`,
  `tests/agent1/DqixTextureMemberPairingAudit.cs`,
  `tests/agent1/Verify-DqixTextureMemberConversions.ps1`, this report. No edits to
  `tests/coverage/DqixPreviewCompletionProbe.cs`, `ci/Build-DqixCoverageLedger.ps1`,
  `docs/workbench/coverage-ledger.csv`, `tests/agent2/**`, `tests/agent3/**` or `tests/agent4/**`.
