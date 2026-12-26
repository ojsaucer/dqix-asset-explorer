# Agent 2 coverage completion, integration and release readiness (2026-12-25)

Branch: `work/coverage-completion`, started from `5d6b3dd5cf8f36e9f021d4e548126e4798c333f8` on `release/v1.0-integration`.
Commit/tip: `work/coverage-completion` HEAD (the commit that adds this report).
Inventory pin: `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee` (104,031 rows).
ROM: `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.

## Completed

### Phase A - remaining gaps and proved routes

- Wired the proved NAT data-table reader into the shared dispatch entry point
  `DqixCovGapExports.ResolveExportRoute` / `ExportConvertedRow`:
  `family=data-table`, `format=NAT` -> converter `nat-table`, output kind `csv+json`.
  It uses the existing production `DqixNatPreview.Read` and `ExportCsvTo` / `ExportJsonTo`;
  no new decoder and no guessed layout. A refused NAT layout returns
  `NAT data table refused: <reader reason>`.
- Proved the shared dispatch on all 303 data-table NAT inventory rows from real ROM bytes:
  289 pass with `table.csv`, `table.json` and `provenance.json`; 14 refuse with the exact
  measured baseline reasons. Evidence:
  `docs/workbench/export-data-table-dispatch-manifest-2026-12-25.tsv` and
  `docs/workbench/export-data-table-dispatch-proof-2026-12-25.tsv`.
- No other gap family had a proved new reader in this pass. Every one of the 739
  `converted_export_common_format=no` non-gap rows keeps a named refusal reason in the
  ledger; no route was invented and no unproved layout was wired. The existing
  proof-backed readers for the uncovered families remain the recorded evidence
  (models, texture members, maps, code, animation, movies, audio, minimap, sound defines,
  cell, package, unknown/tdata).

### Phase B - non-applicable proof

- Added the checkable structural reason for the 265 non-gap `unknown` rows that are
  Subversion metadata inside archive containers:
  `Subversion administrative metadata path (.svn) inside an archive container; version-control working copy with .svn-base payload, not a game resource`.
- The ledger builder writes this reason into `not_applicable_reason`; the verifier
  enforces that the only non-gap `not_applicable` rows are these 265 `.svn` rows and
  requires their exact reason. The original 7,463 gap rows keep their structural proof
  (all-`0xFF` padding/end alignment plus the DSi slot gap).
- `tests/coverage/Invoke-DqixNonApplicableProof.ps1` proves all 7,728 `not_applicable`
  rows from real data: the 7,463 gap rows from ROM bytes/SHA and alignment, and the 265
  `.svn` rows by materializing each row and checking the Subversion bytes/layout against
  the recorded reason. Evidence is written to
  `docs/workbench/non-applicable-proof-2026-12-25.tsv`,
  `docs/workbench/non-applicable-proof-2026-12-25-summary.tsv`.

### Phase C - 13,605 recorded previews or named reasons

- Added the supplemental manifest
  `docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv` for exactly the
  13,605 non-gap ledger rows that were `preview=no` in the canonical 2026-12-18 preview
  manifest. It was produced by a whole-inventory run over real ROM resources / the pinned
  prepared workspace; the canonical 35 MB preview manifest was not rewritten.
- Result: 11,724 pass previews and 1,881 named refusals. Supplemental SHA-256:
  `88ced38fbd051b890d2601522bd2e312ee03eb3f8a034f31d6f45eeb17606b58`.
- Pass previews added by family/kind:
  - model: 8,665 `native-nsbmd-geometry-render` (native NSBMD geometry, flat-shaded;
    LZ10-compressed NSBMD decoded before `DqixNsbmd.Read`; no guessed textures, palettes,
    names or bindings; apicula not used);
  - texture-member: 1,542 via production/strict rules
    (126 BCFG clip/name table partial, 135 BNSC screen tile-fit, 12 BNCG tile-fit,
    101 NCGR OBJ cell, 509 palette swatch, 399 texture-member screen, 260 tile sheet);
  - text: 1,435 (657 parsed `.dat` table, 488 `.mes` glyph mask sheet, 290 `.nat` string bank);
  - unknown: 79 (75 parsed tdata table, 4 game-font sheet PNG);
  - rom-region: 1 (NDS banner PNG);
  - package: 2 (GPC1 member list, packed GP1 decoded to GPC1 before `DqixPackage.Read`).
- Every remaining row has a named reason in the supplement: model 157 (native NSBMD
  geometry holds no triangles to render), map 667 (per-assembled-area scene preview, not
  per-row still), texture-member 415 (strict texture binding/pairing refusals), unknown 525
  (265 `.svn` metadata rows, 250 generic unknown entries, 10 tdata sections without a
  proved layout), text 17 (16 zero-glyph MES, 1 text-table block mismatch), code 42,
  animation 19, data-table 14, cell 10, movie 6, audio 3, minimap-manifest 3,
  package 2 (zero-member GPC2), sound-defines 1.
- The 183 pink texture exceptions (117 models) stay exceptions; no texture binding rule was
  relaxed and no ASCII names or palettes were guessed.
- Builder loads the supplement after the canonical preview manifest, validates inventory
  SHA/pin/scope/output SHA/status and applies pass rows to the ledger `preview` column;
  refused rows keep their named reason. README contract updated at
  `docs/workbench/manifests/README.md`.

## Verified

Commands actually run on the final tree:

- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File ci/Build-DqixCoverageLedger.ps1 -InventoryPath <pinned inventory> -EvidenceRoot C:/Users/johnn/Desktop/v1-acceptance` -> ledger/summary rebuilt.
- `py -3 tests/coverage/Verify-DqixPreviewCompletionManifest.py docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv <inventory> docs/workbench/manifests/agent2-preview-manifest.csv` -> PASS rows=13605 pass=11724 refused=1881, manifest SHA matches, all selected IDs/SHAs/paths/pins/scopes checked, feasible family pass counts checked.
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/coverage/Invoke-DqixDataTableDispatchProof.ps1` -> PASS rows=303 pass=289 refused=14, exact refusal reasons, CSV/JSON/provenance present.
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/coverage/Invoke-DqixNonApplicableProof.ps1` -> PASS rows=7728 gap=7463 svn=265; output `docs/workbench/non-applicable-proof-2026-12-25.tsv` and summary TSV.
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/coverage/Verify-DqixCoverageLedger.ps1` -> PASS coverage ledger verify elapsed_ms=140800.
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/coverage/Verify-DqixConvertedExportDefinition.ps1` -> PASS converted export definition and ledger column verified checks=132552 rows=104031 yes=95564 no=739 not_run=0 not_applicable=7728 package_yes=8191 package_preview_yes=8191.
- Project compile was checked by the proof scripts (`compile ok`); the NAT route smoke was checked earlier on `fat:6468!1` (supported `nat-table`, refused with exact reader reason).

## Remaining

- 739 non-gap rows remain `converted_export_common_format=no` with named reasons; all are
  recorded, none are `not_run`.
- 1,881 non-gap rows remain `preview=no` with named reasons from the supplement (listed
  above). No row is left without a reason.
- 157 NSBMD model rows have zero renderable triangles and keep their named geometry
  refusal; 667 map rows are previewed per assembled area, not per row; 415 texture-member
  rows keep strict binding refusals; movies, audio, code, animation, minimap, sound-defines
  and cell rows without a product preview surface keep named refusals.
- GUI verification is still `not_verified` as a capability (no desktop visual review in this
  pass); the shared export dispatch remains the single entry point for the packaged app.

## Measurements

| Metric | Before | After |
| --- | ---: | ---: |
| Ledger rows | 104,031 | 104,031 |
| `converted_export_common_format=yes` | 95,564 | 95,564 |
| `converted_export_common_format=no` | 739 | 739 |
| `converted_export_common_format=not_applicable` | 7,728 | 7,728 |
| `converted_export_common_format=not_run` | 0 | 0 |
| `preview=yes` | 82,963 | 94,687 |
| `preview=no` | 13,605 | 1,881 |
| `preview_family_run=yes` | 3,428 | 3,428 |

> Update 2026-12-26: the current ledger count is `preview=yes` 94,684 and `preview=no` 1,884 non-gap after the scoped-refusal policy. The table row above (94,687 / 1,881) stays as the dated 2026-12-25 record.

Supplement whole-inventory measurements: rows 13,605; pass 11,724; refused 1,881;
manifest SHA-256 `88ced38fbd051b890d2601522bd2e312ee03eb3f8a034f31d6f45eeb17606b58`.
All numbers are from whole-inventory runs on real resources; no partial scan is used as a
count.

## Defects

- No regression found in the existing proved routes; the canonical preview manifest and
  converted-export common-format counts stay unchanged except the intentional preview
  completion and `.svn` not-applicable reason.
- Residual limitations are named refusals, not silent passes: 157 zero-geometry NSBMD
  models; 667 per-area map rows; 415 strict texture-member refusals; 265 `.svn` metadata
  rows; 2 zero-member GPC2 packages; unproved tdata sections/layouts; and file families
  without a visual preview surface. The 183 pink exceptions (117 models) remain.

## Integration

- Source changes are limited to `src/DqixDesktop/Export/DqixCovGapExports.cs` (NAT route),
  `ci/Build-DqixCoverageLedger.ps1`, coverage verifiers/tests, manifests and evidence docs.
- `src/DqixDesktop/Shell/AllFilesPage.cs` export methods,
  `src/DqixDesktop/DqixTextureViewer.cs` export menu entries and
  `src/DqixDesktop/Data/DqixGameplayData.cs` were not edited.
- No ROM/BIOS writes; no ROM-derived assets committed; temp scripts/outputs removed;
  no force push.

## Next action

- Jay/Master can merge `work/coverage-completion` into `release/v1.0-integration` and run
  the release acceptance pass. Optional future coverage can target the 157 zero-geometry
  models and per-area map previews if Jay wants row-level stills; none is required for
  release readiness under the current definitions.

## Blockers

- None. The only limits are the named refusals listed under Remaining.

## Not run

- Desktop GUI click-through / visual review was not run (no screenshot or viewer GUI
  verification); all checks are compile, headless whole-inventory proof and ledger
  verification.
- Per-row map scene rendering was not run (maps are previewed per assembled area).
- Movie MODS playback, audio playback, code/animation frame rendering, minimap/sound-defines
  previews were not run; those rows carry named refusal reasons.
- Textured apicula model previews were not run; model previews are native flat-shaded
  NSBMD geometry renders.
- Nintendo DS hardware/emulator playback and BIOS checks were not run; no ROM/BIOS writes.
