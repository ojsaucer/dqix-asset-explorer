# Agent 3 follow-up: container file-count evidence and section 8 ledger columns (2026-12-26)

## 1. Container workspace file count (Part 1)

The independent container verifier is `tests/agent4/Verify-DqixContainerIndependent.ps1`.
The explicit Agent 3 rule for this task forbids edits under `tests/agent4/**`, so this branch
does not edit that file. At `ca7d16e` the old exact 7,521 check is already gone (it was
removed at `b9caa2f`), but line 333 still only checks
`$allFiles.Count -ge $candidateCount` plus fixed candidate counts 5,928 / 5,797 / 131. That
does not prove the workspace is complete, and it still hard-codes candidate totals.

Agent 3 added `tests/agent3/Verify-DqixUnpackedFileCount.ps1`. It derives the expected
unpacked file set from one source-evidence input, never from the directory output it checks:

- `-InventoryPath`: unique `WorkspacePath` values on rows whose `ExtractionAvailability` is
  `workspace` (the real accepted inventory gives 7,521 unique paths).
- `-ManifestPath`: unique workspace paths in a manifest CSV, skipping refused/failed rows.
- `-PreparationRecordPath`: file list in a preparation record (`Files`, `WorkspaceFiles`,
  `UnpackedFiles`, `FilesInWorkspaceUnpacked` or `Paths`).

It compares the actual `UNPACKED` file set with the expected set. A different valid workspace
whose own evidence names its file set passes. A missing or extra file fails. The failure
message names the evidence source and counts, for example:
`FAIL unpacked file count/set mismatch: expected=3 actual=2 missing=1 extra=0; evidence=inventory <inventory path> (ExtractionAvailability=workspace / WorkspacePath rows, 3 unique paths); first_missing=data/c.bin`.

`tests/agent3/Test-DqixUnpackedFileCount.ps1` proves six cases: 3-file synthetic workspace
passes, incomplete 2-file workspace fails, extra-file workspace fails, 2-file manifest
workspace passes, 2-file preparation-record workspace passes, and the real accepted workspace
passes against the real inventory with count 7,521.

Integration needed in `tests/agent4/Verify-DqixContainerIndependent.ps1` (owner/Agent 4):
replace the line 333 file-count assertion with a call to this evidence-based check (or the
same inventory/manifest/preparation-record derivation), then remove the hard-coded 5,928 /
5,797 / 131 candidate totals in favor of expected kind evidence. This branch did not touch the
forbidden file. Two other hard-coded 7,521 checks remain outside Agent 3 ownership and were
not edited: `scripts/Test-DqixUniversalInventoryReal.ps1:767` and
`tests/qa/Invoke-DqixAllFilesAcceptance.ps1:896`. Both need the same evidence-based rule in
their owner commits.

## 2. Section 8 ledger columns (Part 3)

Read `tests/coverage/DqixPreviewCompletionProbe.cs` at release head `06c2937` first. Its
manifest header now carries `output_path`, `pixel_state`, `non_background_pixels`,
`image_width`, `image_height`, `preview_state`, `unit_kind`, `unit_id`,
`child_resource_ids`; `PreviewStateFor` emits the five render states plus `blank_png` and
`empty_geometry`; `RefusedPreviewState` emits `empty_geometry` or `refused_named`.

`ci/Build-DqixCoverageLedger.ps1` now adds these CSV columns after the proof columns:

- `preview_state`, `pixel_state`, `preview_unit`, `preview_unit_id`.
- `geometry_rendering`, `textured_rendering`, `export_fidelity`, `semantic_naming`,
  `relationship_resolution`, `independent_verification`.

Rules implemented:

- `preview=yes` covers only `rendered_textured`, `rendered_visible_geometry`,
  `geometry_only_flat_shaded`, `reader_only` and `reader_partial`.
- `blank_png` and `empty_geometry` never count as a render. A manifest pass that names one of
  them is rejected as a refusal with a named reason. A blank pixel state also rejects a render
  pass.
- Existing manifests without the new fields fall back to the recorded scope/kind:
  visible geometry and native NSBMD flat geometry become `geometry_only_flat_shaded`, parsed
  reader kinds become `reader_only`, partial BCFG becomes `reader_partial`, other bitmap
  renders become `rendered_visible_geometry`; missing pixel state is `not_recorded`; unit is
  `occurrence` with `resource_id` unless the manifest says `assembled_area`.
- `pixel_state`, `unit_kind` and `unit_id` are passed through when present.
- Capability columns use `yes`, `no`, `not_run`, `not_verified`, `not_applicable`. Textured
  rendering is yes only with `proof_material_binding=yes`, `pixel_state=rendered` and
  `preview_state=rendered_textured`. `export_fidelity` stays `not_run` without a per-row
  fidelity proof. `semantic_naming` and `relationship_resolution` are entity/edge capabilities
  and stay `not_run` in the occurrence CSV; the summary block records their unit and rules.
  `independent_verification` is yes only when `hash_verification`, `raw_export` and
  `raw_export_hash_match` are all yes.
- Summary JSON (`coverage-ledger-summary.json`) now has a `CapabilityDefinitions` block that
  points to `docs/workbench/agent1-coverage-capability-definitions-2026-12-26.md` and records
  column, unit, evidence rule, pass rule and counts for each new capability plus preview-state
  counts and the render-state count rule. The Markdown summary has a matching section.

### Manifest staleness and ledger status

The committed manifest is not current for a regeneration:

- `docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv` still reads 8,665 model
  rows, while the semantic index and scoped manifest use 8,662 models. The scoped overlay
  `preview-completion-scoped-2026-12-26.csv` has 11,721 pass / 1,884 refused and 8,662 model
  rows, and the committed ledger has 8,662 model preview=yes rows.
- Neither committed manifest has the new probe columns from `06c2937`.

Therefore `docs/workbench/coverage-ledger.csv`, `coverage-ledger-summary.json` and
`coverage-ledger-summary.md` were **not regenerated or committed** from stale input. The
committed ledger remains 104,031 data rows and 38 columns; existing verifier and expected
values stay unchanged and honest. When Agent 2/owner provides a current manifest with the new
probe columns, the builder will emit 48 columns and the 20 new summary fields; that
regeneration commit must update `tests/coverage/Verify-DqixCoverageLedger.ps1` column/header
expectations and baseline counts in the same commit.

### Proof

`tests/agent3/Invoke-DqixLedgerSection8Proof.ps1` extracts the exact new helper functions
from the builder and proves 29 checks: all five render states, `blank_png`/`empty_geometry`
rejection, blank pixel rejection, refused fallback, capability values, the 10 new CSV column
names, the definitions-document pointer, and the existing committed manifests under the new
fallback. Existing-manifest result: 94,684 preview passes, 0 rejected; state counts
`rendered_textured=0`, `rendered_visible_geometry=21,658`,
`geometry_only_flat_shaded=8,662`, `reader_only=60,586`, `reader_partial=3,778`.
