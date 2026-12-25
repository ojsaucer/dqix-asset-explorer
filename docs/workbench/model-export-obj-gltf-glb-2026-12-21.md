# Model export: textured OBJ, glTF and GLB (2026-12-21/22)

Agent 1, v1.0 User-Facing Quality and Completion. Branch `work/q1-model-viewer-export` from `d740c2c`.
This is the first piece of the model viewer scope: textured OBJ, glTF and GLB export. The rest of
the scope (preview accuracy audit, hierarchy/selection, animation controls, loading/thumbnails) is
unfinished and is listed at the end.

## What changed

- `src/DqixDesktop/DqixModelResources.cs`
  - `DqixGltfExport` now writes self-contained binary glTF 2.0 (`ExportGlb`, `GlbPath`, `GlbBytes`).
    One `.glb` holds the JSON chunk (space padded), the BIN chunk (zero padded), all accessors, the
    skeleton and the embedded PNG images in 4-byte-aligned bufferViews. No external URI is written.
    A `<stem>.bundle.json` manifest (`dqix-glb-bundle/1`) pins the GLB hash and each embedded image hash.
  - Untextured and flat-colour glTF/GLB materials are no longer dropped. Each gets a named material
    with its native `baseColorFactor` and `extras` status/reason/provenance; textured materials are unchanged.
  - An unskinned shape (no SBC skin or empty blend expression) is bound rigidly to the root joint
    instead of refusing the whole glTF/GLB export. A model with no nodes still refuses.
  - `DqixNsbmdExport.PngBytes` is now shared with GLB embedding; OBJ output is unchanged.
- `DqixModelPreview.cs`
  - `ExportGlb(destinationDirectory)`, `ExportObj(destinationDirectory)` and `SelectedClipPath()` use
    the same resolved production bindings as the preview and the loaded clip selection.
- `src/DqixDesktop/DqixTextureViewer.cs`
  - Models section gets Export OBJ... and Export GLB... buttons beside Export glTF..., plus
    `Model as OBJ...` and `Model as GLB...` in the toolbar Export menu. All three start disabled and
    enable only when a loaded model can be exported. Error dialogs go through the existing path.
- `tests/workbench/blender/Export-DqixModelSamples.ps1`
  - Reproducible exporter for representative real models from a read-only workspace.
- `tests/workbench/blender/Validate-DqixModelExports.py`
  - Independent Blender validation: imports OBJ/MTL/PNG, glTF + external files, and an isolated copy
    of each GLB (in an empty folder), then checks geometry, materials, image pixels, skin, animation
    and bounds and writes a JSON report.
- `tests/workbench/helper-port-drift.json`
  - Source hash/size/line record regenerated with `Test-DqixHelperDrift.ps1 -EmitBaseline` after review,
    because `DqixModelResources.cs` and `DqixTextureViewer.cs` changed. Only those six fields changed.

## Tests added or extended

- `Test-DqixGltfExternalTexture.ps1` (+22 checks, now 57): GLB header/chunk structure, buffers/images
  with no URI, embedded PNG signature and SHA-256 equality with the glTF image, BIN prefix equality
  with the glTF buffer, bundle manifest, re-export refusal, untextured and flat-colour GLB material
  preservation, transform-fixture GLB parity, OBJ usemtl/MTL linkage and OBJ/glTF image byte equality.
- `Test-DqixModelAutoLoad.ps1` (+3 checks, now 265): `DqixModelBrowser.ExportObj` writes `.obj`,
  `.mtl` and manifest; `ExportGlb` writes `.glb` (unskinned fixture now exports); empty preview
  refuses with the clear reason.
- `Test-DqixDarkMode.ps1` (+2 checks, now 35): viewer has Export glTF/OBJ/GLB buttons and menu items,
  in order, disabled until a model is ready.

## Tests executed (windowed/STA PowerShell 5.1, shared PC; no timings recorded)

| Suite | Result |
| --- | --- |
| `Test-DqixGltfExternalTexture.ps1` | PASS, 57 checks |
| `Test-DqixModelAutoLoad.ps1` | PASS, 265 checks |
| `Test-DqixDarkMode.ps1` | PASS, 35 assertions |
| `Test-DqixModelViewportResize.ps1` | PASS, 56 checks |
| `Test-DqixExportSafety.ps1` | PASS, 22 assertions |
| `Test-DqixHelperDrift.ps1` | PASS, 65 checks |
| `Test-DqixGltfExport.ps1` | NOT RUN: needs the real `TEXTURE_EFFECTS` checkpoint tree, which is absent in this worktree (real-checkpoint suite, not ROM-free gate) |

## Independent verification: Blender 5.3.1

Exact version: **Blender 5.3.1**, build date 2026-12-08, build time 02:50:58 (`blender.exe --version`).

Models came read-only from `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
via `TEXTURE_EXPORT\files.csv` BMD0 rows. Map models `B01M1601` and `S04M0003` use their decoded
`decoded.nsbmd` BMD0 file; the compressed wrapper is not readable by the model reader.

| Model | OBJ (triangles / materials / PNG / skeleton nodes) | glTF / GLB (nodes / meshes / joints / images / materials) | Animation | Blender |
| --- | --- | --- | --- | --- |
| T00GDS01 | 10 / 1 / 1 / 1 | 2 / 1 / 1 / 1 / 1 | none | PASS, 13 checks |
| ev155000800 | 1321 / 28 / 7 / 23 | 51 / 28 / 23 / 7 / 28 | 1 clip, 29 channels | PASS, 15 checks |
| s106 | 236 / 2 / 2 / 1 | 3 / 2 / 1 / 2 / 2 | none | PASS, 13 checks |
| eb0000 | 24 / 3 / 2 / 4 | 7 / 3 / 4 / 2 / 3 | 1 clip, 4 channels | PASS, 15 checks |
| B01M1601 (untextured) | 16 / 1 / 0 / 1 | 2 / 1 / 1 / 0 / 1 | none | PASS, 13 checks |
| S04M0003 (1 textured, 2 untextured) | 104 / 3 / 1 / 1 | 4 / 3 / 1 / 1 / 3 | none | PASS, 13 checks |

Total: **6 models, 82 Blender checks, 0 failures** (`blender-model-exports.json`). Blender resolved
every exported image (no unresolved images), bound every textured material to an image node, kept
every untextured material without an image, imported the skin/armature and imported both animation
tracks. The isolated GLB imported with the same triangles, vertices, mesh object count, material
count and bounds as the glTF bundle. Blender 5.x adds an `Icosphere` custom bone-shape helper to
imported armatures; the validator excludes that helper from asset counts.

Blender command (from the worktree, after running the export script):
```
blender.exe --background --factory-startup --python-exit-code 1 --python tests/workbench/blender/Validate-DqixModelExports.py -- <samples-dir> <report-dir>
```

Evidence files: `samples.json` (source and output hashes, summaries, file lists) and
`blender-model-exports.json` (per-model Blender checks and measurements) in this directory.

## Known limitations

- Unskinned shapes bind rigidly to joint 0. This is valid glTF and matches the rest-pose preview, but
  such models have no per-bone deformation.
- Flat-colour material coverage is synthetic in unit tests; the real samples cover textured and
  untextured materials only.
- `Test-DqixGltfExport.ps1` was not run because its real `TEXTURE_EFFECTS` fixture is not present.
- No GUI click-through was done for the new export dialogs; the wrapper methods and enabled/disabled
  controls are covered by tests, and exports were exercised through the production binding functions
  in the export script.
- Timings were not recorded, so no speed claim is made.
- No exe was built.

## Remaining scope (unfinished, plainly)

1. Model preview accuracy audit and fixes for incorrect or missing previews.
2. Hierarchy presentation and mesh selection improvements.
3. Animation selection and playback control improvements.
4. Loading behavior, thumbnail presentation and navigation improvements.

No changes were made for these four items in this commit.

## Potential conflicts with other agents

- `src/DqixDesktop/DqixTextureViewer.cs`: shared main viewer/helper. Changes touch only the Models
  export buttons/menu items and `UpdateGltfExportState`; Agent 2 map-viewer work in the same file or
  the toolbar/menu region could conflict.
- `src/DqixDesktop/DqixModelResources.cs`: shared helper; `DqixGltfExport` is also called by
  `Program.cs -Gltf`. Any other change to either helper requires regenerating
  `tests/workbench/helper-port-drift.json` with `-EmitBaseline`.
- `DqixModelPreview.cs`: Agent 1 Models-tab file; no map-viewer code changed.

## Re-check on 2026-12-25 (Agent 3, branch `work/v1-viewer-fidelity`)

Formats named and checked, on freshly exported samples from the same prepared workspace
(`ws-a2/.../b-0cf8eb52468f`, read-only): **Wavefront OBJ + MTL + PNG**, **glTF 2.0 + external
BIN/PNG and `.bundle.json`**, and **GLB 2.0** (self-contained binary).

Tool: **Blender 5.3.1** (unrelated third-party editor), run headless from
`C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe` with `--background
--factory-startup --python-exit-code 1`. The exporter command was:

```
Export-DqixModelSamples.ps1 -Workspace <ws-a2 checkpoint workspace> -OutputRoot <empty temp dir>
blender.exe --background --factory-startup --python-exit-code 1 --python tests/workbench/blender/Validate-DqixModelExports.py -- <samples dir> <report dir>
```

Result: **6 models, 100 Blender checks, 0 failures** (`blender-model-exports-2026-12-25.json`).
Models: T00GDS01, ev155000800, s106, eb0000, B01M1601, S04M0003. All three formats imported:
geometry, materials, skin/armature and animation channels matched the export manifests; every
image resolved and every textured material was bound to its image node; the isolated GLB (copied
alone into an empty folder) matched the glTF geometry and bounds. The validator now also checks
UV coordinates: every textured mesh imported with a UV layer and finite, non-zero UV coordinates
across OBJ, glTF and isolated GLB. Untextured/flat-colour meshes carry no UV layer or image, as
expected; they are not claimed as textured.

Limits: no interactive UI click-through was done for these exports; formats not listed above
(for example FBX, DAE, USD) were not checked by this run and are not claimed.
