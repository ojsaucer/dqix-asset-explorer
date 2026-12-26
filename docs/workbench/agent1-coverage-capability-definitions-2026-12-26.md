# Coverage capability definitions (Agent 1, 2026-12-26)

Purpose: define coverage per capability instead of one preview percentage. Each capability has its own counted unit, its evidence, and what a pass means. A capability with no per-row evidence is `not_run` or `not_measured`. It is never `pass`.

Checker: `tests/agent1/Verify-DqixCoverageCapabilityEvidence.ps1`.
Self-test: `tests/agent1/Test-DqixCoverageCapabilityEvidence.ps1`.
Measured report: `docs/workbench/agent1-coverage-measurement-2026-12-26.md`.

The current ledger (`docs/workbench/coverage-ledger.csv`, 104,031 rows, 96,568 non-gap rows) is owned by Agent 3. The preview probe (`tests/coverage/DqixPreviewCompletionProbe.cs`) is Agent 2's. This document and the checker read those files. They do not change them.

## Units

- Occurrence unit: one inventory row (`resource_id`). Used for discovery, extraction, decoding, rendering, export and GUI capabilities.
- Entity unit: one semantic definition (`monster:*`, `equipment:*`, `item:*`). Used for semantic naming.
- Relationship unit: one verified link or binding between two entities or assets. Used for relationship resolution.
- Assembled area unit: one map area: its map scene plus its bound textures plus its linked 3D geometry. A map area is one unit. It is not one ledger row.

## State rules

- `pass` needs a recorded evidence row for the same unit. The checker fails if a pass has no evidence.
- `partial` is not `pass`.
- `no` means a named refusal has a recorded reason.
- `not_run` / `not_measured` means no evidence exists. It never counts as pass.
- `not_verified` means the claim is unproven. It never counts as pass.
- `not_applicable` means the row has no asset to measure (for example an unreferenced gap row). It is not a pass and not a failure.
- Headless verification is not a GUI check. `gui_verification` stays `not_verified` until a per-row production GUI manifest exists.

## Preview states

The current ledger has one binary `preview` column. The states below replace the ambiguous "preview pass" reading. Names marked NEW are not in the ledger yet; the checker computes them from the existing ledger and manifests.

| State | Meaning | Counts as visual render? |
| --- | --- | --- |
| `reader_only` | Parsed table, list, string bank or package listing; no rendered pixels. | No. Proves structural decoding only. |
| `reader_partial` | Partial reader result (BCFG clip-name table). | No. `partial` is not pass. |
| `geometry_only_flat_shaded` | Visible geometry or sprite pixels rendered with texturing off or flat colours. | Proves geometry rendering only. Not textured rendering. |
| `rendered_visible_geometry` | Visible non-background geometry or sprite pixels with recorded output hash. | Proves geometry rendering. Not textured rendering unless material binding is verified. |
| `rendered_textured` (NEW) | Decoded pixels are non-blank, and a verified material/texture binding manifest proves the bound textures were applied. | Yes, textured rendering. |
| `blank_png` (NEW) | A valid PNG exists, but decoded pixels are all alpha 0, or one flat colour covers the whole image where content is expected. | No. Named state `blank`, separate from rendered. |
| `empty_geometry` (NEW) | NSBMD has zero triangles, or the render has zero visible non-background pixels. | No. |
| `refused_named` | A named refusal reason is recorded. | No. |
| `assembled_area_unit` (NEW) | Map row measured through its assembled area unit, not a per-row still. | No per-row result. Area result is recorded on the area unit. |
| `gap_not_applicable` | Unreferenced gap row with structural reason. | No. |

## Capability 1: Resource discovery

- Unit counted: inventory occurrence (all rows).
- Evidence that proves it: the pinned universal inventory row with a stable `resource_id`, the 64-hex `content_sha256`, and `original_path`.
- Pass means: the occurrence is listed in the pinned inventory with those three fields.
- Current measured: 104,031 of 104,031 rows `yes` (96,568 non-gap).

## Capability 2: Raw extraction

- Unit counted: non-gap occurrence.
- Evidence that proves it: Agent 1 per-row raw-export manifest row with `status=PASS`, and exported byte size and SHA-256 equal to the inventory row. For the ledger this is `raw_export=yes` plus `raw_export_hash_match=yes`.
- Pass means: the stored source bytes were written to disk and match the inventory hash and byte size.
- Current measured: 96,568 of 96,568 non-gap rows `yes` (96,571 all rows).

## Capability 3: Structural decoding

- Unit counted: occurrence.
- Evidence that proves it: a per-row parsed reader/table/list/string-bank proof (`proof_reader_evidence=yes`) or a decoded geometry/sprite/cell render (`proof_visible_geometry=yes`). Partial reader evidence is `partial`, not pass.
- Pass means: the source structure decoded into fields, records or geometry with recorded output. Guessed layouts do not pass.
- Current measured: 87,628 non-gap rows pass (60,586 reader `yes` plus 27,042 visible geometry `yes`, no overlap). 3,778 rows are `partial` (not pass). Remaining non-gap rows are `not_run`.

## Capability 4: Geometry rendering

- Unit counted: occurrence with renderable geometry or sprite pixels.
- Evidence that proves it: a preview manifest pass with a geometry/sprite preview kind, or scope `visible_geometry`, with recorded output hash and non-background visible pixels (`proof_visible_geometry=yes`). Flat-shaded renders count here only.
- Pass means: visible non-background pixels rendered from decoded geometry or sprite data. This does not prove textured rendering, material binding or animation playback.
- Current measured: 27,042 non-gap rows `yes`. Of these, 8,662 are `geometry_only_flat_shaded` (96 x 96 native NSBMD, texturing off).

## Capability 5: Textured rendering

- Unit counted: occurrence with geometry or surface that has a material/texture binding.
- Evidence that proves it: verified material/texture binding (`proof_material_binding=yes`) plus decoded output pixels classified as non-blank (`rendered`), with the binding and pixel evidence recorded for the same row.
- Pass means: the bound texture was applied to the geometry or surface and the resulting pixels are not blank. A flat-shaded render never passes this capability.
- Current measured: 0 rows `yes`. `proof_material_binding`: 26,916 `no`, 69,652 `not_verified`, 7,463 `not_applicable`. Status: `not_run` / `not_verified`.

## Capability 6: Animation compatibility

- Unit counted: animation clip or animated entity (ledger evidence is per row; clip identity is the unit once a clip manifest exists).
- Evidence that proves it: a per-row animation playback manifest with the clip identity, frame sequence count, decoded frame hashes, and playback result. A still frame is not playback.
- Pass means: the clip plays through its frames with the recorded binding. A rendered still frame does not pass.
- Current measured: 0 rows `yes`. `proof_animation_playback`: 23,816 `no` (still frames only), 72,752 `not_verified`, 7,463 `not_applicable`. Status: `not_run` / `not_verified`.

## Capability 7: Common-format export

- Unit counted: non-gap occurrence.
- Evidence that proves it: a per-row export manifest record for a file a separate third-party tool can open (images PNG; models glTF/GLB/OBJ; audio WAV/MIDI; movies MP4; tables/text CSV/JSON/TXT), with output SHA-256 and non-negative byte size, plus the ledger `converted_export_common_format=yes` and an export evidence token in `evidence_refs`. Raw byte copy is never this capability.
- Pass means: the app wrote a common-format file with recorded hash. It does not prove export fidelity or GUI access.
- Current measured: 93,585 non-gap rows `yes`, 2,983 `no`, 0 `not_run`, 7,463 gap `not_applicable`.

## Capability 8: Export fidelity

- Unit counted: exported common-format file.
- Evidence that proves it: a per-row fidelity check that decodes the exported file and compares it to the source (pixel compare, record compare or round-trip hash) with the result recorded.
- Pass means: the decoded exported content matches the source within the stated rule. File existence and SHA-256 of the exported file do not prove fidelity.
- Current measured: 0 rows have this evidence. Status: `not_run` for all 96,568 non-gap rows. No per-row export fidelity manifest exists.

## Capability 9: Production GUI accessibility

- Unit counted: non-gap occurrence.
- Evidence that proves it: a per-row manifest from the production GUI that records the row opened in the shipped interface, with the build identity and screen result. Headless panel tests and rendered PNGs are not GUI opens.
- Pass means: the production GUI opened the row. Until then the state is `not_verified`.
- Current measured: 0 rows `yes`; 96,568 non-gap rows `not_verified` (104,031 all rows). The checker fails if `gui_verification=yes` or `proof_gui_opening=yes` appears without a GUI manifest.

## Capability 10: Independent verification

- Unit counted: evidence claim (row-level or family-level).
- Evidence that proves it: a second check re-reads the source or exported bytes and recomputes the hash/parse. The producer's own manifest alone is not independent.
- Pass means: the independent re-read matches the recorded hash or decoded content. For raw bytes, `hash_verification=yes` requires `raw_export=yes` and `raw_export_hash_match=yes`.
- Current measured: 96,568 non-gap rows `yes` for raw-byte hash verification. Independent verification of rendered pixels, export fidelity and GUI claims is `not_run`.

## Capability 11: Semantic naming

- Unit counted: semantic definition entity (`monster:*`, `equipment:*`, `item:*`).
- Evidence that proves it: the semantic index manifest entry with the five language names resolved from native records (equipment and item gameplay records; monster `mon_data` members), with source input hashes and counts. Point-in-time workspace output is not committed.
- Pass means: the entity has verified names in all five languages from native records. Inferred or unresolved names do not pass.
- Current measured (from committed `docs/workbench/agent1-equipment-item-relationship-manifest-2026-12-26.json` and `docs/workbench/semantic-index-2026-12-26.md`): equipment 944/944 definitions with 944 verified names in each of de/en/es/fr/it; items 1,178/1,178 definitions with 1,178 verified names in each language; monsters 438 definitions, 437 with five verified names (2,185 entries), 1 definition (`monster:0900`) unresolved with 5 explicit reasons. Total verified name entries 12,795 across 2,560 entities. Checker verifies the committed equipment/item counts; monster count is workspace evidence, not re-checked from the repository.

## Capability 12: Resource relationship resolution

- Unit counted: relationship edge between entity and asset or entity and entity.
- Evidence that proves it: the relationship manifest count by relation type and confidence, bound to source input hashes. `verified` edges have a native-record or exact package/name proof. `inferred` and `ambiguous` are not passes.
- Pass means: the edge is `verified`.
- Current measured (equipment/item relationship manifest): equipment verified edges 960 (944 gameplay-record + 5 model + 11 texture); items verified edges 2,138 (1,178 gameplay-record + 944 equipment link + 5 model + 11 texture). Inferred: equipment 3,988 (753 icon + 1,268 model + 1,967 texture); items 4,220 (985 icon + 1,268 model + 1,967 texture). Ambiguous: 3 per set. Unresolved entities with at least one unresolved relation: 244 equipment, 478 items. Monsters: 438 verified gameplay-record, 438 model, 438 package, 1,205 texture, 678 variant edges; 5,419 inferred animation edges; 0 ambiguous.

## Assembled map unit

- Unit counted: map area (assembled scene + bound textures + linked 3D geometry). A row is not the unit.
- Evidence that proves it: `docs/workbench/map-scene-export-batch-2026-12-18/map-scene-export-summary.json` and its per-area CSV. 669 areas surveyed: 661 supported, 8 blocked; 536 `pass`, 123 `pass-missing` (659 areas with exported glTF), 10 `fail` (2 supported `no-visible-model-geometry`, 8 blocked `missing-shared-texture-bank`). 185 missing components and 12 markers are recorded; they are not hidden.
- Pass means: the assembled area exported with its scene, bound textures and geometry. A map row with `preview=no` and reason `map-scene-per-area-preview` is state `assembled_area_unit`, not a per-row failure. The checker classifies these 667 map rows as assembled-area units and does not count them as failed rows.
- Current measured: 667 map ledger rows map to 667 distinct areas; those 667 rows are `assembled_area_unit`. The area evidence covers 669 areas (2 surveyed areas have no ledger map row).

## Interface change request (owners: Agent 2 probe, Agent 3 ledger builder)

These fields are required for the ledger to report the new states directly. Agent 1 does not edit those files.

1. Preview probe manifest (`tests/coverage/DqixPreviewCompletionProbe.cs`, Agent 2) adds per pass row:
   - `output_path`: relative path of the retained output file, or empty when the output is not retained. Required to re-check pixels later.
   - `pixel_state`: `rendered`, `blank_transparent`, `blank_flat_colour`, or `not_png`. Value comes from decoding the saved PNG pixels, not from file size or dimensions.
   - `non_background_pixels` and `image_width`, `image_height`: from the decoded pixels.
   - `preview_state`: `rendered_textured`, `rendered_visible_geometry`, `geometry_only_flat_shaded`, `blank_png`, `empty_geometry`, `reader_only`, `reader_partial`, `refused_named`.
   - Blank PNG rule: a pass row with `pixel_state=blank_transparent` or `blank_flat_colour` gets `preview_state=blank_png`, `status=refused` and a named reason. It never counts as `preview=yes`.
   - Map rows: emit `unit_kind=assembled_area`, `unit_id=<area id>`, `child_resource_ids=...` so one area result covers its rows and missing per-row stills do not penalize the area.
2. Ledger builder (`ci/Build-DqixCoverageLedger.ps1`, Agent 3) adds CSV columns and summary fields:
   - `preview_state` (values above), `pixel_state` (values above), `preview_unit` (`occurrence` or `assembled_area`), `preview_unit_id`.
   - Capability columns: `geometry_rendering` and `textured_rendering`, each `yes/no/not_run/not_verified/not_applicable`, derived from the manifest scope and material binding evidence.
   - `export_fidelity` (`yes/no/not_run`), `semantic_naming` and `relationship_resolution` (entity/edge rows or summary blocks with evidence paths), `independent_verification` (`yes/no/not_run`).
   - Summary block `CapabilityDefinitions` that points to this document and records each capability's unit, evidence rule and pass rule.
   - `preview=yes` counts only `rendered_textured`, `rendered_visible_geometry`, `geometry_only_flat_shaded`, `reader_only` and `reader_partial`; `blank_png` and `empty_geometry` never count as a preview render.
```
