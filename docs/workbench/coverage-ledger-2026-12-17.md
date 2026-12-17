# Canonical Per-Resource Coverage Ledger — 2026-12-17

Owner: Agent 3 (Coverage Ledger, Regression Testing, and CI).
Branch: `work/agent3`, based on canonical head `1ea3543`.
This is the baseline and design for the cycle "End-to-End Coverage and v1.0 Completion".

Updated 2026-12-17 to the current canonical routing after the Generic inspector merge (`80b22d7`):
95,922 specialized viewer rows + 646 Generic inspector rows + 7,463 gap rows named no-panel = 104,031;
non-gap no-panel 0; empty outcomes 0; 22 destination targets. The directive file
`directives/next-development-cycle-2026-12-17.md` is present in this worktree. No product code
was changed. No executable was built. Manual and automated acceptance states are kept separate.

Refreshed 2026-12-17 on canonical `1ea3543` after the `param.pac` inventory probe fix (`dc36186`): the
canonical inventory SHA-256 is now `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`
(71,842,366 bytes, 104,031 rows). Only the 13 `fat:7513!0..12` rows changed from refused to validated.
Routing counts are unchanged. The ledger CSV and summary JSON were regenerated.

## Files added

| File | Role |
| --- | --- |
| `ci/Build-DqixCoverageLedger.ps1` | Reproducible generator. Reads the pinned inventory and existing evidence, joins per-row evidence, writes the ledger CSV and summary JSON. Fails on every invariant, including duplicate, route and receipt counts. |
| `docs/workbench/coverage-ledger-2026-12-17.csv` | Baseline canonical ledger: one row per inventory occurrence, 104,031 data rows, 29 columns. |
| `docs/workbench/coverage-ledger-summary-2026-12-17.json` | Machine-generated summary: definitions, denominators, duplicate accounting, route accounting, 13 capability definitions and counts, 27 family summaries, source hashes, missing evidence, old-exe measurements, manual/automated separation and Agent 1/2 handoff requirements. |
| `tests/coverage/Verify-DqixCoverageLedger.ps1` | Recomputes every summary number from the ledger, enforces the baseline minimums, and supports baseline summary/ledger regression comparison. |

## Data sources that exist

All source paths and SHA-256 values are recorded in `summary.Sources` (18 records). The generator checks
the inventory pin before it reads any row.

| Source | Exists | Used for |
| --- | --- | --- |
| `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json` (SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`, 71,842,366 bytes, 104,031 rows, 27 families) | yes | Every ledger row: identity, path, family, format, layer, size, SHA-256, duplicate, gap, source range, workspace check, parsing refusal. |
| `C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\acceptance-run1\allfiles-acceptance-receipt.json` (old exe `915b7ac`, 670/670 checks) | yes | Per-row metadata (13), hex (11), raw export success/hash (101 distinct: 11 single + 100 batch, 10 rows in both), 11 hash comparisons, workspace load timing. |
| `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\TEXTURE_2D\files.csv` (79,365 data rows) | yes | Joins cell and cell-animation gap-closure manifest rows through package Id to inventory path. |
| `docs/workbench/universal-access-routing-audit-2026-12-17.csv` (56 outcome rows, 53 family/format groups) | yes | Derives one route outcome and target per row (case-insensitive family/format join), plus the unknown/unknown split: 4 `pack_lv5` font-bank rows to Game fonts, 3 loose BIN rows to Loose BIN, 85 tdata CountOffset rows and 515 other rows to Generic inspector with named reasons. |
| `docs/workbench/export-texture-full-manifest-2026-12-16.tsv` (1,495 rows) | yes | Per-row converted export. |
| `docs/workbench/export-model-full-manifest-2026-12-16.tsv` (8,822 rows) | yes | Per-row converted export. |
| `docs/workbench/export-full-row-manifest-2026-12-16.tsv` (6,026 rows) | yes | Per-row converted export for sprite, collision, script, battle-action, event-script and minimap; 239 cell/animation/movie/audio rows are superseded by the gap-closure manifest. |
| `docs/workbench/export-gap-closure-manifest-2026-12-16.tsv` (15,320 rows) | yes | Per-row converted export for animation, cell, cell-animation, movie and audio. |
| `docs/workbench/export-data-table-manifest-2026-12-16.tsv` (303 rows) | yes | Per-row text data-table converted export. |
| `docs/workbench/export-typed-numeric-full-manifest-2026-12-16.tsv` (61 rows) | yes | Per-row typed numeric converted export; separate from text. |
| `docs/workbench/export-font-full-manifest-2026-12-16.tsv` (539 glyph entries) | yes | Glyph-level only; no ResourceId mapping, so it is **not** applied to the 25 font rows. |
| `C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\perf-suite\performance.csv` (37 measures) | yes | Historical old-exe/workspace measurements recorded in the summary; not re-run in this turn. |
| Evidence docs: `release-gate-export-evidence-2026-12-16.md`, `viewer-export-closeout-2026-12-16.md`, `all-files-broken-viewer-associations-2026-12-16.md`, `export-full-row-verification-2026-12-16.md`, `named-limits-register-2026-12-16.md`, `universal-access-routing-audit-2026-12-17.md` | yes | Preview family presence (six full families + three named headless panel rows), four font-bank host proofs, named limits and current routing method. |

## Capabilities with no complete data source yet

- `viewer_opens`: no per-row viewer-open manifest. Only 13 named rows have explicit host proof (4 `pack_lv5` font-bank rows, 6 movie rows, 3 headless panel rows).
- `metadata_inspection`: sample only, 13 rows from the old-exe receipt. No full-row manifest.
- `hex_inspection`: sample only, 11 rows (10 non-gap). No full-row manifest.
- `raw_export_succeeds` and `raw_export_hash_match`: sample only, 101 distinct rows (100 non-gap). No full-row raw-export manifest.
- `source_hash_verified`: partial. 7,521 workspace rows are confirmed by inventory `WorkspaceCheck` (7,521 matched, 0 mismatched); the receipt adds 61 distinct rows (60 non-gap) for 7,582 total (7,581 non-gap). The other 88,987 non-gap rows are `not_measured`.
- `specialized_preview_succeeds`: per-row for six full resource families: texture 1,495, sprite 1,526, minimap 268, font 25, cell-animation 108, movie 6 (3,428 rows), plus three named headless panel rows = 3,431. Partial, sampled or headless families without a per-row manifest stay `not_measured`.
- `converted_export_succeeds`: per-row manifests cover 31,727 rows across 14 families (31,624 yes, 103 no); 64,841 non-gap rows have no per-row manifest. The family-level aggregate (18 families / 89,653 rows) includes package, text, font glyph-level and map evidence without per-row ResourceId joins and is not applied to individual rows.
- Route evidence is derived from the 56 outcome rows (53 family/format groups) in `universal-access-routing-audit-2026-12-17.csv`, not from a 104,031-row route manifest from Agent 1.
- `named_refusal_present`: 8,527 all rows / 1,064 non-gap rows. Specialized viewer rows that moved out of the old no-panel group no longer carry a no-panel reason; Generic inspector rows keep their named reasons, all 7,463 gap rows keep the `Unknown entry` reason, and parse/export refusals remain.
- No routing-stage performance measurement exists. No full-row raw-export or preview wall time exists.
- `gui_verification_status`: no per-row GUI verification manifest; every row is `not_verified`.

## Ledger format and stable identity

The ledger is a UTF-8 CSV (no BOM), 104,031 data rows and 29 columns. It is readable by Windows
PowerShell 5.1 (`Import-Csv` or `Microsoft.VisualBasic.FileIO.TextFieldParser`) and by C# CSV tooling.
The generator uses .NET streams; the verifier uses `TextFieldParser`.

Primary row identity: `resource_id` (`ResourceId` from the canonical inventory), unique for every row.
Content identity: `content_sha256`, the inventory source SHA-256. One row is one inventory occurrence;
multiple rows can share one `content_sha256` when they are duplicate occurrences. The summary's
`content_sha256` counts are distinct SHA-256 values and are never added to occurrence counts.

Columns:

`schema_version, resource_id, content_sha256, original_path, family, format, layer, size_bytes,
non_gap, duplicate_occurrence, duplicate_of, extraction_availability, inventory_accounted,
source_bytes_resolved, source_hash_verified, route_assigned, route_outcome, route_target, viewer_opens,
metadata_inspection, hex_inspection, raw_export_succeeds, raw_export_hash_match,
specialized_preview_succeeds, converted_export_succeeds, named_refusal_present, named_refusal_reason,
gui_verification_status, evidence_refs`

- `schema_version` = `1`.
- `non_gap` = `1` for the 96,568 non-gap occurrences and `0` for the 7,463 `unreferenced` gap rows.
- `duplicate_occurrence` = `1` when `duplicate_of` is non-empty; `duplicate_of` names the canonical duplicate-group resource id.
- `route_outcome` is `viewer` (specialized viewer), `generic-inspector` (Generic inspector) or `no-panel`; `route_target` is the specialized viewer target, `Generic inspector`, or the named no-panel reason. Generic inspector named reasons are stored in `named_refusal_reason`.
- Capability status tokens: `yes`, `no`, `not_measured`, `not_applicable`, `not_verified` (GUI only).
- `named_refusal_present` is `yes` or `not_applicable`; when `yes`, `named_refusal_reason` holds the reason text.
- `gui_verification_status` is `not_verified` for every row in this baseline.
- `evidence_refs` is a semicolon list of source tokens (`inv`, `route`, `inv-ws`, `receipt-hash`, `receipt`, `preview-proof`, `viewer-proof`, per-row export manifest tokens).

A capability with no evidence for a row is `not_measured`, never `yes` or `pass`. A synthetic test, sample,
family-level probe or automated headless proof is never a manual GUI pass.

## Capability definitions and baseline counts

Denominators: 104,031 all occurrences; 96,568 non-gap occurrences (104,031 minus 7,463 `unreferenced`);
55,471 unique content hashes all rows; 55,295 unique non-gap content hashes. Percentages are rounded to
6 decimal places: `100 * yes / denominator`. The primary requested percentages use 96,568. Unique-hash
percentages use 55,295 and are reported separately.

| Capability | Definition | yes all | yes non-gap | % non-gap | unique hashes yes (non-gap) | % unique non-gap |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| `inventory_accounted` | Present as one row in the canonical 104,031-row inventory. | 104,031 | 96,568 | 100.000000% | 55,295 | 100.000000% |
| `source_bytes_resolved` | Inventory row has a concrete source byte range and source SHA-256. | 104,031 | 96,568 | 100.000000% | 55,295 | 100.000000% |
| `source_hash_verified` | Inventory SHA-256 confirmed by independent re-read or WorkspaceCheck. | 7,582 | 7,581 | 7.850427% | 7,043 | 12.737137% |
| `route_assigned` | Explicit All Files router outcome: viewer target or named no-panel reason. | 104,031 | 96,568 | 100.000000% | 55,295 | 100.000000% |
| `viewer_opens` | Recorded per-row proof that the routed viewer opened the row. | 13 | 13 | 0.013462% | 13 | 0.023510% |
| `metadata_inspection` | Recorded per-row proof that All Files metadata showed row fields. | 13 | 12 | 0.012426% | 11 | 0.019893% |
| `hex_inspection` | Recorded per-row proof that All Files hex read and labeled bytes. | 11 | 10 | 0.010355% | 10 | 0.018085% |
| `raw_export_succeeds` | Recorded per-row proof that raw export wrote the original bytes. | 101 | 100 | 0.103554% | 95 | 0.171806% |
| `raw_export_hash_match` | Recorded per-row proof that exported SHA-256 equals inventory SHA-256. | 101 | 100 | 0.103554% | 95 | 0.171806% |
| `specialized_preview_succeeds` | Recorded proof that the specialized preview path produced the row preview. | 3,431 | 3,431 | 3.552937% | 3,121 | 5.644272% |
| `converted_export_succeeds` | Per-row converted export manifest records pass/no; no manifest = not_measured. | 31,624 | 31,624 | 32.747908% | 27,064 | 48.944751% |
| `named_refusal_present` | Named refusal or failure reason is recorded (reason text in the reason column). | 8,527 | 1,064 | 1.101814% | 585 | 1.057962% |
| `gui_verification_status` | Separate manual/GUI acceptance state; automated evidence is never a GUI pass. | 0 | 0 | 0.000000% | 0 | 0.000000% |

Notes:
- `source_hash_verified`: 7,521 workspace rows + 61 receipt-only rows (60 non-gap); the rest are `not_measured`.
- `raw_export_succeeds` / `raw_export_hash_match`: 101 distinct rows = 11 single + 100 batch with 10 rows in both sets. Counting 111 would double-count shared rows.
- `viewer_opens`: 13 named rows = 4 `pack_lv5` font banks + 6 movie rows + 3 named headless panel rows. Font 25/25 `OpenMes` preview is recorded under specialized preview, not as per-row GUI viewer-open proof.
- `converted_export_succeeds` by family (yes/no): animation 15,046/19; audio 3/0; battle-action 1,011/0; cell 128/10; cell-animation 108/0; collision 1,178/0; data-table 243/60; event-script 736/0; minimap 268/0; model 8,821/1; movie 6/0; script 1,055/13; sprite 1,526/0; texture 1,495/0. Total yes 31,624, no 103.
- `named_refusal_present`: 646 non-gap Generic inspector named reasons + 418 other non-gap parse/export refusal reasons (1,064 non-gap total), plus all 7,463 gap-row named no-panel reasons (8,527 all rows total). Non-gap no-panel rows are 0. Specialized viewer rows without a parse or export refusal have no refusal reason.

## Duplicate and gap accounting

- 104,031 inventory occurrences; 27 families.
- 55,471 distinct content hashes all rows; 55,295 distinct non-gap content hashes.
- 48,560 duplicate occurrences (`duplicate_of` non-empty), equal to 104,031 − 55,471.
- 7,499 duplicate groups (distinct `duplicate_of` targets); 56,059 occurrences in duplicate groups = 48,560 duplicate occurrences + 7,499 groups.
- 7,463 gap rows (`family=unreferenced`, `non_gap=0`); non-gap denominator = 104,031 − 7,463 = 96,568.
- Every percentage in the summary is recomputed by `tests/coverage/Verify-DqixCoverageLedger.ps1` from the ledger; duplicate occurrences are not added to unique content hashes.

## Route accounting

- Specialized viewer target: 95,922 all rows; 95,922 non-gap rows (99.331041% of non-gap rows).
- Generic inspector: 646 all rows; 646 non-gap rows (0.668959% of non-gap rows).
- Viewer targets together (`HasViewer=true`, specialized + Generic inspector): 96,568 all rows; 96,568 non-gap rows (100.000000% of non-gap rows).
- Named no-panel: 7,463 all rows, all `unreferenced` gap rows; 0 non-gap rows (0.000000% of non-gap rows).
- Empty or unexplained outcomes: 0.
- Destination targets: 21 specialized viewer targets + 1 Generic inspector target = 22.
- The unknown/unknown routing split is 4 `pack_lv5` fi/fd font-bank rows to Game fonts, 3 loose BIN rows (`mapname.bin`, `mons_dmy.bin`, `shipMPos.bin`) to Loose BIN, 85 tdata CountOffset sections and 515 other rows to Generic inspector with named reasons, and 0 no-panel rows.
- `route_assigned=yes` means a route outcome exists. It is not viewer-open proof or preview proof.

## Manual and automated separation

- Automated evidence: old-exe All Files receipt 670/670 checks (exe `915b7ac`); per-row converted export manifests recorded 2026-12-16; clean-room headless 14/14 on fresh exe `8250392` (2026-12-16/17) is acceptance evidence outside this per-row ledger.
- Manual evidence: per-row GUI status is `not_verified` for all 104,031 rows; no GUI screen was viewed for this baseline. Owner manual acceptance exists only for the old Movies cycle and is not per-row.
- Rule: automated, headless, synthetic and sample evidence never sets `gui_verification_status` to yes.

## Reproducibility and regression checks

Baseline artifacts (2026-12-17):

- Ledger: `docs/workbench/coverage-ledger-2026-12-17.csv`, 36,218,091 bytes (below the 52,428,800-byte tracked limit), SHA-256 `f1ee54a6e7bee6b590aa08f6c0b8156b375271f5cd09e19397bd81b4610b7880` (printed by the generator and stored in `summary.Ledger.SHA256`).
- Summary: `docs/workbench/coverage-ledger-summary-2026-12-17.json`, 211,778 bytes.
- Generator runtime on this machine: 163 s (2 min 43 s) for this routing refresh; 1 min 40 s to 2 min 36 s across earlier runs (Windows PowerShell 5.1, 71.8 MB inventory, all evidence files, 104,031 ledger rows).
- Verifier runtime on this machine: 83 s for this full 104,031-row scan and summary comparison; 33 s to 57 s on earlier runs.

Commands:

```powershell
# Regenerate the ledger and summary from the pinned inventory and evidence (needs the acceptance evidence root):
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Build-DqixCoverageLedger.ps1

# Verify the committed ledger and summary (no external evidence files needed):
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Verify-DqixCoverageLedger.ps1

# Verify a new ledger/summary pair and catch regressions against the baseline:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Verify-DqixCoverageLedger.ps1 `
  -LedgerPath <new.csv> -SummaryPath <new.json> `
  -BaselineSummaryPath .\docs\workbench\coverage-ledger-summary-2026-12-17.json `
  -BaselineLedgerPath .\docs\workbench\coverage-ledger-2026-12-17.csv

# Also verify source file SHA-256 values when the acceptance evidence root exists:
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Verify-DqixCoverageLedger.ps1 -CheckSourceFiles
```

The verifier fails when: row, non-gap, gap, unique-hash, duplicate or route counts drift; any percentage
is not reproducible; a capability drops below its 2026-12-17 baseline minimum; any baseline row that had
a capability `yes` loses it in a new ledger; a `gui_verification_status` row is `yes`; a refusal reason is
missing or present on the wrong status; a family summary disagrees with the ledger; or the ledger hash,
byte count or header changes unexpectedly.

## Test runtime findings and safe CI optimizations

Registry baseline: `tests/registry.json` lists 257 test scripts, 139 marked `Gate: true` (153 `rom-free`,
85 `real-checkpoint`, 7 dependency-blocked, 5 unverified, 4 retired, 3 fresh-rom). 133 entries record a
`DurationSeconds`; 108 gate entries do. The recorded gate durations sum to about 464 s, but the full gate
is run in fresh PowerShell processes with 4 workers and the 2026-12-15 pipeline gate took 510,546 ms
(about 8.5 min). The slowest recorded gate suites are `Test-DqixAllFilesPage.ps1` 24.4 s and
`Test-DqixWorkers.ps1` 24.0 s. The slowest non-gate real-checkpoint suites are outside the gate
(`Test-DqixTextureCandidates.ps1` 2,100 s, `Test-DqixLibraryStage.ps1` 475 s, `Test-DqixCheckpointStage.ps1`
366 s).

Safe optimizations identified (no assertion or coverage weakening):

1. Keep the 139 gate suites unchanged and keep the 4-worker sharding. Start the longest-recorded gate
   suites first in the work queue so the tail is not one 24 s suite after short suites finish; this only
   changes scheduling, not test content.
2. Do not add ledger regeneration to `test:rom-free-gate`. It needs the external acceptance evidence root
   and takes about 2.5 min. Verify the committed baseline ledger/summary with the ROM-free verifier and
   publish the JSON summary as an artifact instead.
3. When a CI runner has the acceptance evidence root, run the generator in a separate coverage job and
   pass the committed baseline ledger/summary to the verifier for row-level regression checking. On a
   clean checkout, run the verifier without `-CheckSourceFiles`.
4. Keep manual acceptance out of automated jobs. `accept:release` stays a manual tag job.
5. Do not skip slow suites or lower timeouts to improve runtime. The slow non-gate suites are already
   outside the gate; keep them out of the routine gate.

CI artifact change merged into canonical (Master approved option 1):
`test:rom-free-gate` runs the ROM-free coverage ledger verifier after the gate and uploads the
coverage summary JSON beside `gate-summary.txt`. The job keeps the same JUnit report and the same 139
suite gate; the verifier needs no acceptance evidence root.

```yaml
script:
  - powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Run-DqixPipeline.ps1 -Stage test
  - powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\coverage\Verify-DqixCoverageLedger.ps1
artifacts:
  when: always
  expire_in: 3 days
  paths:
    - "$CI_PROJECT_DIR/dist/gate-summary.txt"
    - "$CI_PROJECT_DIR/docs/workbench/coverage-ledger-summary-2026-12-17.json"
  reports:
    junit: "dist/gate-junit.xml"
```

The gate job timeout is 90 min. The pipeline gate measured 287.6 s before the verifier and 360.5 s
with the verifier (about +73 s); the local verifier measured 33 s to 83 s. The gate check still fits
well inside its time budget.

## Agent 1 handoff requirements

Agent 1 emits per-row manifests keyed by `resource_id` and `content_sha256`, joined against the canonical
inventory SHA-256 `8710c8d0...`, with `code_commit`, `exe_sha256`, `inventory_sha256`, `run_id` and
`elapsed_ms` on every row:

1. Route manifest for all 104,031 rows: `schema_version, resource_id, content_sha256, original_path,
   family, format, route_outcome (viewer/generic-inspector/no-panel), route_target, reason,
   main_window_hosted (true/false/unknown), inventory_sha256, code_commit, exe_sha256, run_id,
   elapsed_ms`.
   This replaces the derived join from the 53-group routing table.
2. Raw export manifest for every attempted row (target all 96,568 non-gap rows): `resource_id,
   content_sha256, original_path, status (pass/refused/fail), output_sha256, output_bytes,
   hash_matches_source (true/false), reason, inventory_sha256, code_commit, exe_sha256, workspace_build,
   run_id, elapsed_ms`. Raw copy must be byte-identical; no re-encode.
3. Metadata and hex inspection manifest for the same walk: `resource_id, content_sha256, status,
   fields_shown or bytes_read, first64_sha256, reason, code_commit, run_id`.
4. Per-row viewer-open manifest for routed rows: `resource_id, content_sha256, viewer_target, status
   (opens/refused/fail), reason, gui_or_headless, code_commit, run_id`.

## Agent 2 handoff requirements

Agent 2 emits per-row manifests keyed by `resource_id` and `content_sha256`:

1. Preview manifest: `schema_version, resource_id, content_sha256, original_path, family, viewer_target,
   scope (full_row/sample), status (pass/refused/fail), preview_kind, output_count, output_sha256,
   reason, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms`.
2. Converted export manifest: `schema_version, resource_id, source_sha256, original_path, family,
   export_kind, status (pass/refused/fail), output_count, output_bytes, output_sha256, verification_mode,
   reason, inventory_sha256, code_commit, exe_sha256, run_id, elapsed_ms`. Existing manifests need
   `resource_id` and `source_sha256` added; never join by leaf name alone.
3. If font glyph export or map/text/package family evidence is to count per row, emit a join table from
   each output or member to inventory `resource_id` and `content_sha256`; otherwise those rows stay
   `not_measured`.
4. Refused preview/export rows must carry the exact reason string and `status=refused`; skips and
   not-attempted rows must not be marked pass; sample runs must say `scope=sample`.

Shared rules for both: use inventory SHA-256 `8710c8d0...` and `ResourceId` + `content_sha256` as the
join key; record code commit, exe SHA-256, workspace build and run id on every manifest; do not change
the inventory schema; do not convert synthetic tests, samples, family-level probes or headless proofs into
per-row `yes` or into manual GUI acceptance.

## Performance measurements (existing baseline and this turn)

Existing measurements from `C:\Users\johnn\Desktop\v1-acceptance\a3-acceptance-2026-12-15\perf-suite\performance.csv`
(old exe/workspace, 2026-12-15; not re-run in this turn):

- Load/UI: workspace_open 13,868 ms; catalog_build 24,152 ms; inventory_build 47,307 ms; inventory_load
  3,908 ms; all_files_first_page 3,636 ms; page_change 9 ms; search 138 ms; filter 24 ms; nested_navigation
  47 ms; hex 27 ms; export_single 62 ms; export_batch 2,300 ms; hash_verify 82 ms; export 102 ms;
  export_verify 12 ms.
- Preview/convert: map_2d 3 ms; model 46 ms; movie 5 ms; audio 18 ms; archive_expand 15 ms.
- All Files receipt load (`915b7ac`): WallMs 6,451; PageLoadMs 5,912; UiTicks 146; UiMaxGapMs 505.3.
- Preparation stage timings are recorded in the summary; they are not per-row coverage evidence.
- Not measured in the existing baseline: window_cold_start, model_preview_first_frame, texture_page,
  area_3d (reparse-point path rejected); no separate routing-stage timing; no full-row raw-export or
  preview wall time.
- This turn: ledger generator 1 min 40 s to 2 min 36 s for 104,031 rows and 18 source records on Windows PowerShell 5.1; verifier 33 s on the same machine. The verifier prints rows, hashes and baseline enforcement on every run.

## Known limits and missing evidence

The full missing-evidence list is in `summary.MissingEvidence`. The main limits are: no full-row route,
viewer-open, metadata, hex or raw-export manifests; source-hash verification only for workspace and
receipt rows; per-row converted export only for manifest-covered rows; font 539 glyph entries have no
MES-row join; family-level aggregate export totals are not per-row; no per-row GUI verification; no
routing-stage timing; no full-row raw-export/preview timing. Every `not_measured` row stays
`not_measured` until Agent 1 or Agent 2 emits the required per-row record.
