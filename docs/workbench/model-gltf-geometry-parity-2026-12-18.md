# glTF geometry parity evidence (2026-12-18)

Branch: `work/agent1-gltf-geometry` (base `16e7239`; rebased onto canonical `release/v1.0-integration` `cfd8004`, which includes merged `work/agent1`).
Follow-up to `docs/workbench/model-export-fidelity-2026-12-18.md`.

## Change

- `DqixNsbmdExport.RestWorld`, `ShapeMatrix` and `EvaluatePreviewSkin` are now shared with glTF export; `ScalePreviewMatrix` is the single preview matrix scaling helper used by OBJ and glTF.
- glTF `POSITION` and `NORMAL` are baked in preview space using the same rules as OBJ: preview rest-pose skinning, render-script scale, and per-vertex GPU `MTX_RESTORE` / `MTX_SCALE` slot expressions.
- glTF `JOINTS_0` / `WEIGHTS_0` are computed per vertex from the effective expression: the restored slot expression when present and valid, otherwise the shape skin expression. Top-4 normalized weights are preserved.
- Existing glTF node hierarchy, inverse bind matrices, skin, and animation channels are unchanged. Rest-pose skinning is identity on the baked positions, so Blender rest geometry matches preview and OBJ while the skeleton and animation data remain usable.
- Production binding rules and the 117 pink exceptions are untouched; no textures were guessed.

## Validation

### Export and preview

- Compile: `COMPILE_OK`.
- 8-case OBJ + glTF export: 8/8 OK (`cases-gltf.log`; per-file SHA-256 recorded there).
- Preview rerun (`preview-gltfgeom.log`): exit 0, 8,804 contexts from cache in 5,849 ms; all 8 cases rendered; preview bounds unchanged; OBJ bundle content/status matches GUI bindings (only provenance wording differs).

### Blender 5.3.1

- Blender: `C:/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe` (5.3.1).
- Script: `TEXTURE_LIBRARY_V2.work/agent1-obj-2026-12-18/blender_validate_models.py`; matrix runner `run_blender3.sh`; log `blender6.log`.
- Engine: EEVEE with sun/world lighting. Workbench texture mode was not used for final texture comparison because it misrepresented the alpha-blended `ev155000800` texture.
- Matrix: 8 cases x OBJ + glTF = 16 imports/renders, **16/16 exit 0**, `BLENDER3_DONE`.
- `compare_blender.js`: all 8 OBJ and glTF Blender bounds match preview within 0.01; vertex/triangle counts match; all images resolve; **0 failed checks**.

| Case | Preview bounds min -> max | OBJ verts/tris | glTF verts/tris | OBJ bounds delta | glTF bounds delta | OBJ vs glTF delta | Materials OBJ/glTF | Images | Bones |
|---|---|---|---|---|---|---|---|---|---|
| `eb0000` | `[-16.773,-15.489,1.535] -> [14.889,14.271,1.764]` | 48/24 | 48/24 | 0.0003/0.0004 | 0.0003/0.0004 | 0.0000/0.0000 | 3/3 | 2 | 4 |
| `s106` | `[-11.414,-139.477,-41.179] -> [11.414,122.453,41.203]` | 356/236 | 356/236 | 0.0004/0.0004 | 0.0004/0.0004 | 0.0000/0.0000 | 2/2 | 2 | 1 |
| `B01M05N1` | `[-140,10.001,-138.133] -> [140,60.626,138.133]` | 80/40 | 80/40 | 0.0005/0.0005 | 0.0005/0.0005 | 0.0000/0.0000 | 2/2 | 2 | 2 |
| `B01M1601` | `[-103.636,1,-103.636] -> [103.636,27,103.636]` | 32/16 | 32/16 | 0.0002/0.0002 | 0.0002/0.0002 | 0.0000/0.0000 | 0/0 | 0 | 1 |
| `z017b` | `[-4.923,-2.156,-5.131] -> [5.888,11.486,9.657]` | 279/149 | 279/149 | 0.0003/0.0004 | 0.0008/0.0006 | 0.0005/0.0005 | 3/3 | 3 | 13 |
| `z013010` | `[-0.5,-0.5,0] -> [0.5,0.5,0]` | 4/2 | 4/2 | 0.0000/0.0000 | 0.0000/0.0000 | 0.0000/0.0000 | 1/1 | 1 | 1 |
| `S04M0003` | `[-9.283,6,-10.96] -> [-2.245,12.534,-5.664]` | 208/104 | 208/104 | 0.0005/0.0004 | 0.0005/0.0004 | 0.0000/0.0000 | 1/1 | 1 | 1 |
| `ev155000800` | `[-70.605,1.685,-70.763] -> [70.78,57.099,70.23]` | 1669/1321 | 1669/1321 | 0.0004/0.0004 | 0.0095/0.0082 | 0.0093/0.0083 | 28/28 | 7 | 23 |

- `z017b`: glTF 279 vertices, 149 triangles, 13 bones; 17 distinct per-vertex joint sets; bounds delta 0.0008/0.0006; rendered geometry and textures match preview and OBJ.
- `ev155000800`: glTF bounds delta 0.0095/0.0082 (within 0.01; OBJ delta 0.0004; OBJ-vs-glTF 0.0093/0.0083, consistent with float32 glTF positions). EEVEE render matches the preview pink gradient and rocks.
- Visual checks: `z017b` bag/ball/tongue/arrows match preview; `s106` sword matches; `B01M05N1` purple ring matches; `z013010` pink square matches; `S04M0003` grey shards plus textured bottom match preview convention; `B01M1601` untextured ring is grey in Blender versus the preview pink indicator convention; `eb0000` matches preview geometry/texture.
- `check_gltf_geometry.js`: glTF positions/normals match OBJ exactly (0.0000 delta), normals normalized, weights sum to 1, 0 bad normals/weights; `z017b` has 17 joint sets and `ev155000800` has 21.

### Tests

- `Test-DqixGltfExternalTexture.ps1`: **41 checks** (was 35). New synthetic `New-TransformModel` fixture covers 2 nodes with rest TRS, render-script x32 scale, GPU `MTX_RESTORE` slot 1 + `MTX_SCALE` 2, normals, per-vertex weights, skeleton/TRS preservation, and OBJ parity.
- `Test-DqixGltfExport.ps1`: 38 assertions.
- `Test-DqixExportSafety.ps1`: 22 assertions.
- `Test-DqixModelAutoLoad.ps1`: 259 checks.
- `Test-DqixHelperDrift.ps1`: 18 checks.
- `Test-DqixTestRegistry.ps1`: 3053 checks (268 scripts, 13 drivers, 139 gate suites, 5 unverified).

## Remaining limitations

- Raw-export hash verification (96,568) was not rerun; the raw export path was not changed.
- The GUI exe/window was not launched; preview was rendered headlessly through the production cached index, `LoadThumbnail`, and `DqixModelRasterizer`.
- Animation playback was not visually checked in Blender. Animation channels, skeleton hierarchy and inverse bind matrices are unchanged; `Test-DqixGltfExport.ps1` still asserts the animated model's channels and joints. Direct-bone animation matches the preview scaling; blended-skin animation remains standard linear-blend skinning on the baked rest positions.
- Untextured parts render grey in Blender while the app preview uses its pink indicator convention; no textures were guessed.
