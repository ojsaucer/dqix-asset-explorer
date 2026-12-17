# Release-gate export evidence, 2026-12-16 (v1/22; v1/23 and v1/24 updates)

Branch `v1/22-export-refusal-review-and-gate-evidence` from `84a4144`. Feature freeze:
no new viewers, no new decoders, no exe build, no `accept:release`, no tag move, no merge,
no edits to main-window/routing files. No GUI screen was viewed. Real data was read only
from `ws-a2` (`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`).

Denominators used in this audit:

- Census inventory: **104,031 rows / 27 families** (`universal-inventory.json` SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`).
- Non-gap denominator: **96,568 rows** = 104,031 - 7,463 unreferenced gap rows.
- A skipped or refused row is never counted as a pass.

Evidence files checked:

- `docs/workbench/viewer-coverage-matrix-2026-12-16.csv` (53 rows / 27 families)
- `docs/workbench/viewer-export-closeout-2026-12-16.md`
- `docs/workbench/export-full-row-verification-2026-12-16.md`
- `docs/workbench/viewer-coverage-audit-2026-12-16.md` (measures/audit document)
- `docs/workbench/inventory-coverage-2026-12-15.md`
- `docs/workbench/export-full-row-manifest-2026-12-16.tsv` (6,026 rows)
- `docs/workbench/export-gap-closure-manifest-2026-12-16.tsv` (15,320 rows)
- `docs/workbench/export-font-full-manifest-2026-12-16.tsv` (539 entries)
- `docs/workbench/export-model-full-manifest-2026-12-16.tsv` (8,822 rows)
- `docs/workbench/export-data-table-manifest-2026-12-16.tsv` (303 rows; v1/22 update)
- `docs/workbench/export-typed-numeric-full-manifest-2026-12-16.tsv` (61 rows; v1/24 update)
- `docs/workbench/export-texture-full-manifest-2026-12-16.tsv` (1,495 rows; v1/23 update)
- `docs/workbench/export-no-evidence-family-verdicts-2026-12-16.md` (9 families / 14,378 rows; v1/24 update)
- `docs/workbench/named-limits-register-2026-12-16.md` (all named limits; v1/24 update)
- `docs/workbench/v1-consolidation-ledger-2026-12-16.md` section 8 (12 boxes)

## 1. Release-gate boxes: evidence today and missing evidence

### Box 1 - Complete inventory accounting traceable

- **Status: MET (accounting only).**
- Evidence today: 104,031 / 104,031 entries traceable; 7,516 FAT files + 89,044 archive
  members + 8 regions + 7,463 gaps; inventory SHA-256 `7087e312...`; 53/53 matrix rows and
  27/27 family totals match the inventory in the QA reconciliation
  (`viewer-coverage-audit-2026-12-16.md`); `inventory-coverage-2026-12-15.md` records
  100.000000% valid source locations (104,031 of 104,031 entries) and 0 unexplored ROM
  bytes (0.000000% of 268,435,456 ROM bytes); manifests account for every attempted
  export row; refusals are named and not counted as passes.
- Evidence missing: the 71 MB `universal-inventory.json` is an external workspace file
  (not committed; hash recorded), and the final published coverage report (box 12) is not
  published. Accounting does not claim support.

### Box 2 - Every entry documented routing outcome

- **Status: NOT MET.**
- Evidence today: the 53-row / 27-family matrix documents family-format preview host and
  gap text; `Test-DqixAllFilesPage.ps1` PASS 292 checks sends every one of the 53 matrix
  rows (27 families) and 28 inventory families through `DqixAllFilesRoute` and proves
  routing only, not viewer loading; `all-files-acceptance-2026-12-15.md` records old-exe
  All Files loading 104,031 entries.
- Evidence missing: per-entry routing outcome for all 104,031 entries (there is no
  per-entry outcome manifest); main-window/All Files routing for `script`, unknown
  `.bats`, `battle-action` and `event-script` panels; `.mes` route to Fonts; `.nat`/
  data-table route to Text; direct routes for map, package, collision and cell; a fresh
  GUI/clean-room navigation check. `v1/16-viewer-wiring` and v1/06 work are not merged or
  complete in this branch. Box 2 stays open.

### Box 3 - All 27 families evidence-backed classification

- **Status: PARTIAL.**
- Evidence today: after the v1/22 matrix status reconciliation, family-level classification
  is **4 proven / 3,295 rows (3.167325% of 104,031)**, **15 partial / 92,775 rows
  (89.180148%)**, **8 no-viewer / 7,961 rows (7.652527%)**; row-level CSV sums are
  **3,295 proven / 92,155 partial / 8,581 no-viewer**, total 104,031; the 620-row
  difference is 13 refused `script`/DAT rows + 607 unresolved `unknown` rows. Proven:
  texture, minimap, sprite, movie. No-viewer: data-table 303, effect-table 107,
  unreferenced 7,463, code 42, screen-layer 38, sound-defines 4, minimap-manifest 3,
  rom-region 1; 5 families / 455 rows still need a viewer (data-table, effect-table,
  screen-layer, sound-defines, minimap-manifest). Every family has matrix evidence text
  and `docs/workbench/viewer-coverage-audit-2026-12-16.md` has current status rows.
- Evidence missing: the directive's separate Fully supported / Export only / Unsupported /
  Unverified split with an export verdict is not applied to all 27 families; data-table
  has export CLI evidence but no viewer; historical audit rows still carry older evidence
  notes for some families (current per-format text is in the matrix); Master accepted the
  v1/22 status reconciliation in round 6. Box 3 stays partial.

### Box 4 - Claimed viewers verified preview

- **Status: NOT MET.**
- Evidence today: family-presence preview measures in closeout/verification:
  **6 families / 3,428 rows = 3.295172% of 104,031** full-resource-family preview proof
  (texture 1,495; sprite 1,526; minimap 268; font 25; cell-animation 108; movie 6);
  **8 families / 83,107 rows = 79.886765%** sample/partial (model 8,822; text 49,041;
  animation 15,065; package 8,193; collision 1,178; map 667; audio 3; cell 138);
  **4 families / 3,926 rows = 3.773875%** headless-only (script 1,068; unknown 1,111;
  battle-action 1,011; event-script 736); **9 families / 13,570 rows = 13.044189%** no
  preview evidence (texture-member 5,609; data-table 303; effect-table 107; screen-layer
  38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).
  Sum = 104,031 rows and 27 families. Supporting row evidence: font 25/25 `.mes` rows;
  movie 6/6 in-app preview; cell-animation 108/108; sprite 1,526/1,526; texture 2,226
  catalog; minimap 268/268. All six v1/22 checks passed (see section 4).
- Evidence missing: model preview first-frame (`load.model_preview_first_frame`) is
  unmeasured and needs a fresh exe/window look; headless panels for script, unknown,
  battle-action and event-script are not reachable in the main window; no dedicated
  viewer/preview for data-table or the other no-preview families; preview proof is spread
  across manifests/docs with no single per-row preview manifest; no GUI visual review or
  clean-room acceptance. Box 4 stays open.

### Box 5 - Claimed exports tested

- **Status: NOT MET (substantial per-family evidence exists; not all rows/families).**
- Evidence today: **8 families / 6,328 rows = 6.082802% of 104,031** full-resource-family
  verified converted export (texture 1,495; minimap 268; sprite 1,526; collision 1,178;
  battle-action 1,011; event-script 736; cell-animation 108; movie 6; non-gap view
  6,328 / 96,568 = 6.552895%); **18 families / 89,653 rows = 86.179120% of 104,031** have
  any verified converted export evidence (same 18 families as v1/18-v1/20; data-table
  was already among them); **9 families / 14,378 rows = 13.820880%** have none
  (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines
  4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).
  Manifests: v1/19 6,026 rows (minimap 268, script 1,055 pass/13 refused, battle-action
  1,011, event-script 736, collision 1,178, cell 120/10 refused, animation sample 100,
  sprite 1,526, movie 6, audio 3); v1/20 15,320 rows (animation 15,046/19 refused, cell
  128/10 refused, cell-animation 108, movie MP4 6, audio 3); v1/21 font 539 entries
  (537 PNG + 2 metadata-only, 61,285 ms) and model 8,821/8,822 pass / 1 named refusal;
  v1/22 data-table 224/303 pass / 79 named refusals / 0 fail (manifest updated);
  v1/23 texture 1,495/1,495 inventory rows pass, 0 refused (2,226/2,226 catalog rows
  accounted as 1,492 source + 734 derived; 46,146 PNG; 57,590,288 B; exact join 5,545
  pairs, 0 unmatched; manifest `export-texture-full-manifest-2026-12-16.tsv`); v1/24
  typed numeric data-table proof 19/61 pass / 42 named refusals
  (`export-typed-numeric-full-manifest-2026-12-16.tsv`; kept separate from data-table
  text 224/303 pass / 79 refusals; 18 text-layout refusals remain); v1/24 verdict table
  `export-no-evidence-family-verdicts-2026-12-16.md` covers the 9 families / 14,378 rows.
- v1/23 closes the texture per-row manifest gap; v1/24 adds typed numeric data-table
  proof kept separate from text. Evidence missing remains: no all-family 104,031-row
  export pass; remaining named refusals (data-table text 79, model 1, animation 19,
  cell 10, script 13) plus the 42 named typed numeric refusals are not closed;
  cell-animation 14 rows have extra sequences not
  exported; audio covers one complete sequence per archive, not all 1,982 sequences;
  texture-member and other no-evidence families have no converted export; no fresh exe
  export run and no main-window export buttons/All Files export routes (v1/06). Box 5
  stays open.

### Box 6 - No critical navigation defects (All Files/Preview claims)

- **Status: NOT VERIFIED.**
- Evidence today: `Test-DqixAllFilesPage.ps1` PASS 292 synthetic checks (routing only);
  `Test-DqixPreviewExport.ps1` PASS 4x4 smoke; `Test-DqixPreviewExportGuards.ps1` PASS 8
  protected-path checks; `tests/v1-01/Test-DqixExportBasket.ps1` PASS 90 checks;
  `all-files-acceptance-2026-12-15.md` and `release-checklist.md` record old-exe All Files
  loading 104,031 entries and historical navigation checks.
- Evidence missing: no fresh GUI or clean-room navigation acceptance on this branch;
  `.mes` All Files route goes to Text instead of Fonts; map, package, data-table,
  effect-table and several other families return no panel; script, unknown,
  battle-action and event-script panels are not routed in the main window; box 6 needs a
  fresh exe visual/navigation pass. Box 6 stays not verified.

### Boxes 7-12 - Related release-gate checks (not only export evidence)

| # | Box | Status today | Evidence today | Missing evidence |
| ---: | --- | --- | --- | --- |
| 7 | No unresolved critical regressions | PARTIAL | v1/22 checks in section 4 pass: CompileAll2, GameplayData 38, AllFilesPage 292, TestRegistry 2,973, PreviewExport 4x4, PreviewExportGuards 8, ExportBasket 90; v1/20/v1/21 checks passed on their heads. | Full synthetic gate not run this round; no fresh exe or clean-room regression run; `Test-DqixExportFamilies.ps1` blocked by missing built DLL; `Test-DqixMovieExport.ps1` not run without FFmpeg path. |
| 8 | GitLab CI required release jobs pass | NOT MET for current head | Ledger records pipeline `3209369039` green on `24f2be7` (139 suites, 14 skip reports); branch `v1/22` is pushed for review, not merged. | New pipeline result for the consolidated head and this branch; `accept:release` not run. |
| 9 | Portable exe builds | NOT MET | Feature freeze; latest exe remains old `6b50b5e5dd60`; no exe build this round. | Fresh portable exe build, hash and smoke on current head (Jay escalation). |
| 10 | Clean-environment Windows acceptance passes | NOT MET | Old clean-room headless steps 0-7 and 9 passed on old exe; step 8 was NOT TESTED. | Clean-room run on current portable exe. |
| 11 | Install and first-launch instructions complete | NOT VERIFIED | `release-checklist.md` has fresh-machine steps and old-build expected byte/hash; `release-notes-draft.md` is historical and not approved. | Re-audit instructions against fresh portable exe/current head. |
| 12 | Final coverage report and release notes published | NOT MET | Workbench matrix, closeout, verification doc, audit and this evidence doc exist; measures corrected in v1/22. | Final published coverage report for consolidated head; approved current release notes; formal family export verdict table. |

## 2. Coverage percentage audit and fixes

All percentages below were recomputed against the census counts and manifests. The
source counts for the measures come from the inventory categories and the manifests
listed above.

| Claim | Recomputed value | Denominator | Verdict |
| --- | ---: | --- | --- |
| Inventory coverage | 104,031 / 104,031 = 100.000000% | 104,031 entries | Matches inventory doc; denominator now explicit. |
| Extraction coverage | 104,031 / 104,031 = 100.000000% | 104,031 entries | Matches closeout/verification. |
| Preview full-resource-family proof | 3,428 / 104,031 = 3.295172%; 3,428 / 96,568 = 3.549830% | all / non-gap | Matches closeout/verification; 6 families sum 3,428. |
| Preview sample/partial | 83,107 / 104,031 = 79.886765% | all 104,031 | Matches; 8 families sum 83,107. |
| Preview headless-only | 3,926 / 104,031 = 3.773875% | all 104,031 | Matches; 4 families sum 3,926. |
| No preview evidence | 13,570 / 104,031 = 13.044189% | all 104,031 | Matches; 9 families sum 13,570; 3,428+83,107+3,926+13,570 = 104,031. |
| Full-resource-family converted export | 6,328 / 104,031 = 6.082802%; 6,328 / 96,568 = 6.552895% | all / non-gap | Arithmetic matches; v1/23 per-row texture manifest confirms 1,495/1,495 inventory rows pass, 0 refused, and accounts for 2,226/2,226 catalog rows (1,492 source + 734 derived) - texture Box 5 gap closed. |
| Any verified converted export evidence | 89,653 / 104,031 = 86.179120% | all 104,031 | **Fixed**: v1/21 wrote 19 families / 89,956 = 86.470379%, which double-counted data-table 303 rows; data-table was already in the 18 families / 89,653 rows since v1/18-v1/20. Restored in closeout and verification. |
| No converted export evidence | 14,378 / 104,031 = 13.820880% | all 104,031 | **Fixed**: v1/21 wrote 8 families / 14,075 = 13.529621% while its listed 9 families summed 14,378; restored to 9 families / 14,378. 89,653 + 14,378 = 104,031; 18 + 9 = 27. |
| Real-data verification evidence | 90,764 / 104,031 = 87.247071% | all 104,031 | Matches; 19 families. |
| No independent verification evidence | 13,267 / 104,031 = 12.752929% | all 104,031 | Matches; 8 families; 90,764 + 13,267 = 104,031. |
| Fully supported classification | 3,295 / 104,031 = 3.167325% | all 104,031 | Matches closeout; matrix statuses for sprite and movie changed from partial to proven so matrix matches 4 proven families / 3,295 rows. |
| Audit family-level proven | 3,295 / 104,031 = 3.167325%; 3,295 / 96,568 = 3.412103% | all / non-gap | **Fixed** in audit: previously 2 families / 1,763 = 1.69% / 1.83% before sprite and movie statuses reconciled. |
| Audit family-level partial | 92,775 / 104,031 = 89.180148%; 92,775 / 96,568 = 96.072198% | all / non-gap | **Fixed** in audit: previously 17 families / 94,307 = 90.65% / 97.66%. |
| Audit no-viewer | 7,961 / 104,031 = 7.652527%; 498 / 96,568 = 0.515699% non-gap | all / non-gap | **Fixed** in audit: old text said 7,961 rows = 0.52% non-gap without subtracting 7,463 gap rows; 7,961/96,568 is 8.243932%, while 498 non-gap rows / 96,568 = 0.515699%. |
| Audit row-level proven/partial/no-viewer | 3,295 / 92,155 / 8,581 rows | 53 category-format rows | **Fixed** in audit: previously 1,763 / 93,687 / 8,581; 92,775 - 13 - 607 = 92,155; 7,961 + 13 + 607 = 8,581; totals 104,031. |
| Data-table output bytes in verification table | 18,215,087 B | texts.csv 6,891,143 + texts.json 11,320,831 + summary 3,113 | **Fixed**: v1/21 wrote 16,654,040, which did not match its listed CSV/JSON sizes; v1/22 values match the actual files. |

Matrix CSV has no `%` text; its row counts (53 rows, 27 families, 104,031 rows) were
checked and its data-table row, sprite/movie status and evidence/gap text were updated.
The audit doc's time-split percentages are workload percentages, not coverage figures.
`inventory-coverage-2026-12-15.md` percentages were checked and their denominators made
explicit.

## 3. Data-table refusal review and v1/22 result

| Group | Count | Decision and exact reason for remaining refusals |
| --- | ---: | --- |
| duplicate `itemexpl` copies in `iteminfo_*.gp2` | 5 | **Cheap fix**: byte-identical to canonical `itemexpl.gp2` copies (same SHA-256 per language); `Special` accepts `iteminfo_*` containers and exports them with the same proved framing. All 5 now pass. |
| `itemdt*` numeric tables | 51 | Real format limit for text export: `no text column: numeric item table (itemdt fields raw; itemdt_def layout raw); not a string table`. |
| `itemplace2` / `itemdrop2` | 10 | Real format limit for text export: `no text column: numeric item side table (value, item id word); typed export in DqixItemSideExport`. |
| `mon_list` | 5 | No proved text framing: `no proved text framing: mon_list layout not proved (refused-families-2026-12-11)`. |
| `mon_data` | 5 | No proved text framing: `no proved text framing: mon_data layout not proved (refused-families-2026-12-11)`. |
| `enchab` | 5 | Real format limit: `no text framing: head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B; refused-families-2026-12-11)`. |
| `mon_btldata` | 1 | No proved text framing: `no proved text framing: mon_btldata layout not proved (refused-families-2026-12-11)`. |
| `mons_info2` | 1 | Real format limit: `no text framing: head count/text-size split does not apply; text starts 32,301 of 32,588 B (refused-families-2026-12-11)`. |
| `verinfo` | 1 | Real format limit: `no text framing: head count 27/text size 0 does not close at stride 2..64; text starts 164, count 20 vs 10 not proved`. |

Final v1/22 data-table pass: **303 attempted, 224 pass, 79 named refusals, 0 fail**;
39,201 strings, 1,834,439 UTF-8 bytes; 42/42 sampled strings verified; 28,150/28,150 rows
re-read from ROM over 46 members; itemexpl 11,780/11,780 joined; item_tmn 350 records,
350 ids in the name table; wall 11,455 ms. Outputs: texts.csv 6,891,143 B SHA-256
`a2d0c59c7f25fe27c85c324a98897fa125f9d308f0f9c74fd1478a5e38b04591`; texts.json
11,320,831 B SHA-256 `30f7ee88f30d845d30661f5aa9df3f008dada439dab3ab456debce62e1d47ad2`;
texts-summary.json 3,113 B SHA-256
`5232070f7e459349c37d81cc16e6e06aedd954d5567824905a62489ace914af3`; manifest
`docs/workbench/export-data-table-manifest-2026-12-16.tsv` SHA-256
`08ff4a445744dac37917ccababf0c5aedd9be3e027e84c5a5155394d5707e374`.

Code changes are limited to `tests/export/text/DqixTextExport.cs` (accept byte-identical
`itemexpl` copies in `iteminfo_*` containers; comment/method text) and the updated
docs/manifest. No new decoder was written; no product or main-window file changed.

### Typed numeric proof (v1/24; separate from text export)

- `docs/workbench/export-typed-numeric-full-manifest-2026-12-16.tsv`: 61 data rows, 37,098
  bytes, SHA-256 `68462dc95ca75ce5d2379e51721c30d6218cc0cb550a9e4d5ab0cefd5fdae8a6`.
- Result: **19 pass, 42 named refusals**. Pass = 9 English `itemdt` categories (8
  `item-prices+equipment-stats`, 1 `item-prices` for tools) + 10 `itemplace2`/`itemdrop2`
  (5 languages each). Refused = 36 non-English category rows + 5 `itemdt_<lang>` rows + 1
  `itemdt_def` row.
- Existing code only: `tests/tables/itemprices/DqixItemPrices.cs` run on ws-a2 `UNPACKED/data/data/prm`
  (1,178 rows, `item-prices.csv` 93,319 B SHA-256
  `1c627259f8a787624bd447769eea84afcaaf0bf1463d846bda6206d4e88ebec0`);
  `tests/tables/equipment/DqixEquipmentTable.cs` on real ROM/census (944 rows, `equipment.csv`
  72,510 B SHA-256 `dab4b65b731bf34d6eb102a80479c1efca888cc0ecbeb4f2fc20788b2048065d`);
  `tests/export/tables/DqixItemSideExport.cs` on real ROM/census (5,050 rows, `item-side-tables.csv`
  396,962 B SHA-256 `2a92cf5a9c3698f95c3e5deac9e7093f6e894821ef57a55f63959bf5f9d5eb3e`).
- Per-row proof CSVs (27 files under `%TEMP%/v124-typed/proofs`) and hashes are listed in the
  manifest; all 61 source package SHA-256 values match both ws-a2 and the census
  (`workspace_match=yes`). The text-export result is unchanged: **303 = 224 pass + 79 refused**,
  including the same 61 numeric text refusals; no typed pass is counted as a text pass.

## 4. Checks run (v1/22)

- `CompileAll2.ps1`: exit 0, compile ok.
- `Test-DqixGameplayData.ps1`: exit 0, PASS 38 gameplay-data checks.
- `Test-DqixAllFilesPage.ps1`: exit 0, PASS 292 checks (synthetic gate fixture; 53 matrix
  rows / 27 families routed).
- `Test-DqixTestRegistry.ps1`: exit 0, PASS 2,973 checks (257 scripts, 11 drivers,
  139 gate suites, 5 unverified).
- `Test-DqixPreviewExport.ps1`: exit 0, PASS 4x4 smoke test.
- `Test-DqixPreviewExportGuards.ps1`: exit 0, PASS 8 PNG/GIF protected-path checks.
- `tests/v1-01/Test-DqixExportBasket.ps1`: exit 0, PASS 90 export basket checks.
- `tests/v1-01/Test-DqixExportFamilies.ps1`: exit 1, blocked before assertions because
  the built `src/DqixDesktop/bin/Release/net10.0-windows/DQIXAssetExplorer.dll` is absent
  (no exe build allowed in this freeze).
- `tests/v1-01/Test-DqixMovieExport.ps1`: exit 2, NOT RUN because no FFmpeg path was
  named or found.
- Not run: `Test-DqixPublicReadiness.ps1` (full synthetic gate), clean-room gate, exe
  build, `accept:release`, tag move, GUI screen review.

## 5. Release-gate verdict from this audit

Box 1 is met for accounting. Boxes 3 and 7 are partial. Boxes 2, 4, 5, 8, 9, 10 and 12
are not met. Box 6 and 11 are not verified. This branch closes the data-table duplicate
`itemexpl` refusal defect and corrects unsupported percentages in the coverage docs, but
the 12-box release gate is **not closed** by export evidence alone. The next owner
actions are: Master merged v1/22 in round 6; v1/06/main-window routing and fresh exe
GUI check for boxes 2, 4 and 6; remaining export refusals and sequence limits for box 5;
fresh portable exe, clean-room acceptance, CI run and approved final
coverage report/release notes for boxes 8-12.

## 6. v1/23 update (2026-12-16)

Branch `v1/23-texture-export-manifest-and-limits` from `c23ac96`.

- `docs/workbench/export-texture-full-manifest-2026-12-16.tsv`: 1,495 rows, 507,058 bytes, SHA-256 `0297b216b40cc205d0eaa3ecce123c580867a9114d66a4f520e4c6c98f0fea68`. All 1,495 inventory rows pass, 0 refused; 23,585 PNG rows, 29,155,522 bytes row sum; per-row aggregate SHA-256 uses sorted UTF-8 lines `textureName<TAB>width<TAB>height<TAB>pngBytes<TAB>pngSHA256\n`.
- Exact join: 1,495 inventory rows (1,340 distinct SHA-256) to 1,492 catalog source rows (734 compressed-expanded + 758 nitro-input; 1,340 distinct SHA-256) = 5,545 pairs, 0 unmatched inventory, 0 unmatched source; 734 catalog derived rows (`decoded.nsbtx`, 719 distinct SHA-256) each have a source parent; 737 inventory rows link 769 derived row links. Catalog rows total 2,226. Corrected join CSV: 1,495 rows, 311,540 bytes, SHA-256 `657729873a981baf3f7a8f22cebac7d774bba69c6bdfd49f31d8953d903a759a`; `catalog_decoded_ids` is populated.
- Catalog export accounting from the same manifest: 1,492/1,492 source pass (23,452 PNG, 28,995,513 B) + 734/734 derived pass (22,694 PNG, 28,594,775 B) = 2,226/2,226 pass, 0 refused, 46,146 PNG, 57,590,288 B, matching the 2026-12-11 run. Unique decode files: 1,340 (719 derived + 621 plain), 22,843 PNG, 28,425,372 B, wall 219,027 ms, 8 threads, 0 refused. Existing `DqixNsbtx.Read`/`AttachMissing` and `DqixNsbmdExport.WritePng`; no new decoder.
- `docs/workbench/named-limits-register-2026-12-16.md` reconciles all named limits to the current CSV and evidence docs. Box 5 remains open for other limits (texture-member, text-layout and other refusals, sequence limits, fresh exe/routing), but the texture per-row manifest gap is closed. No exe build, no `accept:release`, no tag move, no merge.

## 7. v1/24 update (2026-12-16)

Branch `v1/24-typed-export-and-gap-verdicts` from `e8453b7`; no code changes.

- Typed numeric data-table manifest `docs/workbench/export-typed-numeric-full-manifest-2026-12-16.tsv`:
  61 rows, 37,098 bytes, SHA-256 `68462dc95ca75ce5d2379e51721c30d6218cc0cb550a9e4d5ab0cefd5fdae8a6`;
  **19 pass / 42 named refusals**, kept separate from text export (224/303 pass / 79 refused).
  Existing `DqixItemPrices`, `DqixEquipmentTable` and `DqixItemSideExport`; no new decoder.
- `docs/workbench/resource-failures.csv`: 37 `SPRITE-LANGUAGE-ADMITTED-WIDE-V4` rows changed from
  FAIL to PASS historical admitted entries with `DqixSpriteLayoutApproval.ApprovedHashes` in reason
  and evidence (class, paths and hashes kept); 0 FAIL rows remain in the class. File SHA-256
  `f56cca9655089c8212670702f4135ff254b1e21eee876d5b969a0439d8d8475f`; status counts PASS 81,
  FAIL 1,148, UNIMPLEMENTED 529, NOT_APPLICABLE 11. Register section 3.4 and citing docs agree.
- `docs/workbench/export-no-evidence-family-verdicts-2026-12-16.md`: one-line verdicts for the 9
  families / 14,378 rows: `texture-member` 5,609 (yes, partial: 149 BNSC screens via existing test
  helper; BCFG 3,778 need new decoder), `unknown` 1,111 (yes, partial: 504 `.bats` via existing
  `DqixScriptPreviewPanel.ExportDisplayed`; 259 `.svn-base` proven limit; 342 `.bin` + 6 ROM loose
  new format research), `effect-table` 107, `screen-layer` 38, `sound-defines` 4,
  `minimap-manifest` 3 (new format research/small decoder), `code` 42, `rom-region` 1 and
  `unreferenced` 7,463 (proven limits).
- Checks run (v1/24): `CompileAll2.ps1` exit 0 `compile ok` (12,589 ms); `Test-DqixGameplayData.ps1` exit 0 PASS 38 (11,876 ms); `Test-DqixAllFilesPage.ps1` exit 0 PASS 292 (20,095 ms); `Test-DqixTestRegistry.ps1` exit 0 PASS 2,973 (8,483 ms); `Test-DqixPreviewExport.ps1` exit 0 PASS 4x4 smoke (2,937 ms); `Test-DqixPreviewExportGuards.ps1` exit 0 PASS 8 guards (3,057 ms); `Test-DqixTextureExportIdentity.ps1` exit 0 32 assertions (4,311 ms); `tests/v1-01/Test-DqixExportBasket.ps1` exit 0 PASS 90 (59,871 ms); `tests/v1-01/Test-DqixExportFamilies.ps1` exit 1 blocked before assertions because built `DQIXAssetExplorer.dll` is absent (1,226 ms); `tests/v1-01/Test-DqixMovieExport.ps1` exit 2 NOT RUN because no FFmpeg path was named (10,607 ms).
- Box 5 remains open for remaining text/typed refusals, no-evidence families and fresh exe/routing;
  no exe build, no `accept:release`, no tag move, no merge.

## 8. Round 7 integration note (2026-12-16)

Round 7 merged `v1/22-navigation-gate-evidence` `44fedbb`, `v1/23-navigation-defect-fixes` `6ffda31`, `v1/23-texture-export-manifest-and-limits` `e8453b7`, `v1/24-typed-export-and-gap-verdicts` `6bb9361` and `v1/21-textures-first-render-fix` `4b6aa2e` into `release/v1.0-integration`. Coverage totals are unchanged: any verified converted export **18 families / 89,653 rows = 86.179120%**; no converted export evidence **9 families / 14,378 rows = 13.820880%** (texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463); full-resource-family **8 families / 6,328 rows = 6.082802%**; real-data verification **19 families / 90,764 rows = 87.247071%**. Data-table text stays 303 / 224 pass / 79 named refusals / 0 fail; typed numeric stays 61 / 19 pass / 42 named refusals. Release gate stays open exactly as before; no box improves without new evidence. The final-head pipeline result is in the final report.
