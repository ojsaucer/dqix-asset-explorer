# Coverage measurement reform: capability evidence, preview states and map units (Agent 1, 2026-12-26)

Purpose: report coverage per capability with honest evidence, not as one preview percentage. Definitions are in `docs/workbench/agent1-coverage-capability-definitions-2026-12-26.md`.

Files delivered by Agent 1 (no Agent 2 or Agent 3 file changed):

- `docs/workbench/agent1-coverage-capability-definitions-2026-12-26.md` — 12 capability definitions, preview state names, map unit, interface change request.
- `tests/agent1/Verify-DqixCoverageCapabilityEvidence.ps1` — evidence checker and PNG blank-pixel classifier.
- `tests/agent1/Test-DqixCoverageCapabilityEvidence.ps1` — self-test, 12 checks.
- `docs/workbench/agent1-coverage-capability-audit-2026-12-26.json` — machine-readable audit report from the real ledger.
- This report.

## Inputs

- Ledger: `docs/workbench/coverage-ledger.csv` (104,031 rows; 96,568 non-gap; 7,463 gap).
- Canonical preview manifest: `docs/workbench/manifests/agent2-preview-manifest.csv` (82,963 pass).
- Scoped completion manifest: `docs/workbench/manifests/preview-completion-scoped-2026-12-26.csv` (11,721 pass, 1,884 refused).
- Previous completion supplement: `docs/workbench/manifests/agent2-preview-completion-2026-12-25.csv` (11,724 pass, 1,881 refused).
- Relationship manifest: `docs/workbench/agent1-equipment-item-relationship-manifest-2026-12-26.json`.
- Map scene summary: `docs/workbench/map-scene-export-batch-2026-12-18/map-scene-export-summary.json`.

## Capability results from the real ledger

| Capability | Unit counted | Pass | Other measured states | Evidence |
| --- | --- | ---: | --- | --- |
| Resource discovery | occurrence | 104,031 | 0 | pinned inventory id, 64-hex hash, path |
| Raw extraction | non-gap occurrence | 96,568 (96,571 all rows) | 0 | Agent 1 per-row manifest, disk hash and byte match |
| Structural decoding | occurrence | 87,628 | 3,652 partial (not pass), 5,288 not run | reader proof yes or visible geometry proof yes |
| Geometry rendering | occurrence | 27,042 | 8,662 of them flat-shaded only | preview manifest geometry/sprite pass and visible pixels |
| Textured rendering | occurrence | 0 | 26,916 material no, 69,652 not verified, 7,463 not applicable | no verified material binding manifest |
| Animation compatibility | animation clip or entity | 0 | 23,816 still-frame no, 72,752 not verified, 7,463 not applicable | no animation playback manifest |
| Common-format export | non-gap occurrence | 93,585 | 2,983 no, 0 not run, 7,463 gap not applicable | per-row common-format export record and hash |
| Export fidelity | exported file | 0 | all 96,568 non-gap not run | no per-row fidelity comparison manifest |
| Production GUI accessibility | non-gap occurrence | 0 | 96,568 not verified (104,031 all rows) | headless proof is not a GUI check |
| Independent verification | evidence claim | 96,568 (96,571 all rows) | visual/export/GUI independence not run | independent raw-byte hash re-read; same producer alone is not independent |
| Semantic naming | semantic entity | equipment 944, items 1,178, monsters 438 definitions | 2,185 verified monster name entries; monster:0900 unresolved | committed relationship manifest for equipment/items; workspace semantic index doc for monsters |
| Resource relationship resolution | relationship edge | equipment 960 verified, items 2,138 verified | equipment 3,988 inferred, items 4,220 inferred, 3 ambiguous each; 244 equipment and 478 item entities unresolved | committed relationship manifest |

Notes:

- Verified name entries for equipment and items: (944 + 1,178) x 5 languages = 10,610. The generator total 12,795 includes 2,185 monster entries; the 2,185 is workspace evidence, not re-checked from the repository by the committed-file checker.
- Geometry rendering count 27,042 includes animation still frames and sprite/cell/collision/minimap renders. Flat-shaded native NSBMD geometry is 8,662 of them. None of these proves textured rendering.
- No row is reported as textured rendering, animation playback, export fidelity or production GUI pass.

## Before and after: the 9,347 preview=no rows

Before (current ledger, binary column): `preview=yes` 94,684; `preview=no` 9,347 (1,884 non-gap, 7,463 gap). The one "no" bucket does not say why.

After (named states computed by the checker from the real ledger and scoped manifest):

| State | Rows | Share of preview=no |
| --- | ---: | ---: |
| `gap_not_applicable` (unreferenced gap rows) | 7,463 | 79.84% |
| `assembled_area_unit` (map rows measured per assembled area) | 667 | 7.14% |
| `empty_geometry` | 160 | 1.71% |
| — zero-triangle NSBMD | 157 | |
| — rendered no visible pixels | 3 | |
| `blank_png` | 0 | 0.00% |
| `flat_shaded_only` | 0 | 0.00% |
| `other_named_refusal` | 1,057 | 11.31% |
| `unclassified` | 0 | 0.00% |
| Total | 9,347 | 100% |

- `other_named_refusal` breakdown: 265 `.svn` metadata (not a game resource), 250 unknown entries with no specialized viewer, 415 texture-member strict binding/pairing refusals, 42 code rows (no visual preview surface), 19 animation refusals, 16 zero-glyph MES text rows, 14 data-table layout refusals, 10 cell refusals, 10 tdata layout refusals, 6 movie rows (no per-row still), 3 minimap-manifest rows, 3 audio rows, 2 empty package rows, 1 sound-defines row, 1 text table block mismatch. Every row carries a named reason string in the scoped manifest or ledger.
- `flat_shaded_only` is 0 inside preview=no because flat-shaded previews are `preview=yes` in the current ledger. They are 8,662 inside preview=yes, and they prove geometry rendering only.
- The 3 revoked background-only PNG passes (`fat:6046!16`, `fat:6047!19`, `fat:6050!14`; `O00M9910`, `O01M9910`) were preview=yes in the 2026-12-25 supplement and are refused as no visible geometry in the 2026-12-26 scoped manifest. They are the 3 "no visible pixels" rows in the 160 empty-geometry bucket. Before the scoped manifest they were counted as visual passes; after it they are not.

## Blank PNG pixel detection

- The checker has a decoded-pixel classifier: a valid PNG is `blank_transparent` when every pixel has alpha 0, `blank_flat_colour` when every pixel has the same RGB, and `rendered` otherwise. The self-test proves all three cases on generated PNG files.
- A preview pass whose PNG path is supplied with `-PngEvidenceCsv` and decodes as blank fails as `blank_png`.
- On the real ledger, the pixel blank check was **not run** on the 94,684 preview-pass rows: the preview probe deletes each temporary PNG after hashing and the manifest stores no output path. The 8,662 flat-shaded model rows have a probe-side non-background pixel count greater than zero; the other 86,022 rows record only a PNG decode and dimension check. This is a named evidence gap, not a pass.
- The 9,347 preview=no rows have no PNG output: all 1,884 scoped refusals have `output_count=0` and empty `output_sha256`; the 7,463 gap rows have no file. So 0 preview=no rows have a retained blank PNG.

## Flat-shaded geometry is not textured rendering

- `geometry_only_flat_shaded`: 8,662 rows (96 x 96 native NSBMD, texturing off, `scope=visible_geometry`).
- `textured_rendering`: 0 rows pass. `proof_material_binding` is `no` for 26,916 rows, `not_verified` for 69,652 rows and `not_applicable` for 7,463 gap rows; there is no verified material binding manifest.
- The checker fails if a flat-shaded row claims `proof_material_binding=yes` or if any row claims material binding pass.

## Map assembled-unit rule

- Unit: one assembled map area = map scene + bound textures + linked 3D geometry.
- Evidence: `docs/workbench/map-scene-export-batch-2026-12-18/map-scene-export-summary.json` (669 areas surveyed; 661 supported, 8 blocked; 536 pass, 123 pass-missing, 10 fail; 659 exported areas; 185 missing components; 12 markers).
- Ledger map rows: 667 rows, 667 distinct areas, all `preview=no` with reason `map-scene-per-area-preview`. The checker classifies them as `assembled_area_unit` (667), not as failed rows.
- The 10 failed areas are named: 2 supported `no-visible-model-geometry` (M12M10, M12M11) and 8 blocked `missing-shared-texture-bank` (B01M73, B01M75, B02M02, B04M03, B08M03, D17M04, F21, H07). An assembled area that exports is not penalized because a child map row has no per-row still.
- Agent 2 preview refusals for map rows change no assembled area result; the area unit is measured by the map scene export manifest.

## Checks run

Commands (Windows PowerShell 5.1, headless; no exe build, no GUI):

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Verify-DqixCoverageCapabilityEvidence.ps1 -ReportPath docs\workbench\agent1-coverage-capability-audit-2026-12-26.json
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent1\Test-DqixCoverageCapabilityEvidence.ps1
```

- Verifier on the real ledger: PASS, 0 violations. It read 104,031 rows, 94,684 manifest pass rows, 1,884 scoped refusals and 13,605 scoped rows. It checked every preview=yes row against the preview manifest, proof state against manifest kind/scope, raw export hash match, common-format export token, no GUI pass, no material binding pass, no animation playback pass, relationship counts and map area counts.
- Self-test: PASS, 12 checks (valid ledger passes; rendered PNG passes; flat-colour PNG fails; all-transparent PNG fails; 7 evidence mutations fail with their named capability; fake preview id fails).
- No existing test or check was removed or relaxed. `-SyntheticSubset` exists only for the self-test synthetic ledgers; the real ledger check does not use it.

## Rows not classified

- Of the 9,347 preview=no rows, 0 are unclassified: each is gap-not-applicable, assembled-area-unit, empty-geometry or another named refusal.
- Of the 94,684 preview=yes rows, the blank-PNG pixel state from saved PNG pixels is not classified because no PNG output is retained and the manifest has no path. This needs the probe change in the definitions document (`output_path`, `pixel_state`, `preview_state`).
- Not measured at all: textured rendering pass (0), animation playback pass (0), export fidelity pass (0), production GUI pass (0), independent verification of rendered pixels/export fidelity/GUI (0). These read as not run / not verified, never as pass.
