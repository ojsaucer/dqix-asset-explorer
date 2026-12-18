# Assembled 3D map scenes and glTF export (Agent 2, 2026-12-18)

Branch: `work/agent2-map` off `release/v1.0-integration` at `9e7e0957d728c99dba0b3d8c1fc8f0529f2ae28d`.
No exe was built; no ROM or workspace source file was changed. Raw-export hash verification
(96,568/96,568) was not touched.

## What was audited and improved

Existing functions improved:

- `DqixAreaScenes.Load` (preview loader) now keeps structured scene data: every BMBL `0x65` group,
  every BMDJ `0x6C` resource record and `0x6F` placement (key, resource, parent, instance name,
  position, scale, rotation, flags, visibility, world matrix, kind), every declared collision
  instance with its world matrix, and an explicit `Missing` list. It also copies
  `DqixModelPart.DoubleSided` into scene parts, records the texture/palette donor for every bound
  frame, and uses the verified zone-chain donor order instead of the old bank-mask/global-bank
  fallback: model's own TEX0 first, then the area's stored `.nsbtx` members in reverse NARC index
  order (last loaded bank is the chain head; first donor carrying the stored name wins). No bank
  outside the area archive is consulted. Declared BMBL banks the area does not store still refuse
  the area explicitly.
- `DqixMapGeometryExport.Export` (existing OBJ export) now writes `<id>.model.mtl`,
  `images/*.png` and `usemtl`/`map_Kd`/`Kd` materials for the placed models, and writes
  `<id>.collision.obj` from placed `.col2` instances (hierarchy transform applied) instead of raw
  local meshes. The stale UI message "collision is not decoded yet" was replaced.
- New `DqixMapGeometryExport.ExportScene` writes a self-contained glTF 2.0 environment
  (`<id>.gltf`, `<id>.bin`, `images/*.png`) plus `<id>.scene.json`.
- New `-MapScene <mapId> -Workspace <ws> -Out <dir>` headless switch (with optional
  `-NoCollision`) in `src/DqixDesktop/Program.cs`, and an `Export glTF scene...` button wired in
  the Maps panel (`DqixAreaScenes.cs` panel + `src/DqixDesktop/DqixTextureViewer.cs`).

## Scene structure exported to glTF

```
area_<mapId>                         root (extras: mapId, timeOfDay)
  group_<BMBL group name>            translation = BMBL 0x65 group position
    p<key>_<resource or instance>    BMDJ 0x6F placement: translation = Position, scale = Scale
      p<childKey>_<...>              child placement (parent chain preserved)
      collision_<name>               M-stem collision child (when no direct placement)
  Collision                          collision group (unplaced / unreferenced members)
    collision_unplaced_<name>        explicit origin, no guessed placement
  Missing                            magenta octahedron markers for missing components
    MISSING_<kind>_<name>[_p<key>]   extras: kind, detail, model, material, placementKey
```

- Models are decoded through the same pinned apicula converter and `DqixModelGeometry` reader
  used by the preview; meshes are shared per BMDJ resource; each material maps to a texture or
  flat colour. Untextured parts get a magenta `MISSING_TEXTURE_<model>_<material>` material and a
  `missing-texture` entry in the report.
- Textures use the scene preview's own bound PNGs and the verified zone-chain donor order.
  `TextureSources` in the report names `Texture`/`Palette`/`TextureSource`/`PaletteSource` for
  each model/material. glTF samplers use the model's repeat/mirror/clamp addressing, alpha mode
  follows `HasAlpha`/native alpha, and `doubleSided` follows polygon attribute bit 6.
- Collision `.col2` meshes are local model space (DqixCollision reader) and are placed by their
  `0x6F` instance (direct collision resource placement, or the placement whose instance name is
  the collision stem with index 3 `A`→`M`, per `docs/specs/map-extent.md`). Multiple instances of
  one collision member become separate placement nodes sharing the mesh. Collision that is
  declared but has no instance, or `.col2` members no record references, are written explicitly
  at the origin with extras and report entries — no guessed position. Missing `.col2` members get
  a named missing marker.
- Scene evaluation: first day phase that draws geometry, frame 0 (same choice as the OBJ export).
  Visibility flags are on each placement node (`extras.visibleAtTimeOfDay`); placements hidden at
  that time of day remain in the tree as empty nodes.
- Nonzero placement rotations: not applied (convention still unproven); such placements are
  omitted from geometry, counted (`OmittedRotations`), and become `unsupported-rotation` markers
  at the translation-only position. A scan of all 669 `.amdj` archives in the prepared workspace
  found 0 placements with a nonzero rotation, 0 unplaced collision records, 0 missing `.col2`
  members, and every collision record referenced by a direct `0x6F` placement. The M-stem and
  unplaced branches are implemented from the documented rule but are not exercised by current
  real data.

## Measured export results (prepared workspace `a5bbe96f.../b-251d452f2153`)

| Area | Type | glTF nodes / meshes / materials / images | Model parts / verts / tris | Collision nodes / tris | Missing components / markers | Time |
|---|---|---|---|---|---|---|
| C01M14 | town + props | 30 / 27 / 147 / 77 | 146 / 90,010 / 2,377 | 9 / 512 | 2 (BCFG package-state) / 0 | 9.5 s scene (in-process) |
| F02 | large outdoor area, missing model | 33 / 28 / 298 / 46 | 296 / 132,446 / 5,015 | 1 / 850 | 1 (missing-geometry `F02M0300`) / 1 | 13.1 s |
| B01M05 | exterior island | 12 / 4 / 16 / 16 | 16 / 12,114 / 636 | 0 / 0 | 0 / 0 | 3.2 s |
| S03 | interior | 17 / 11 / 46 / 40 | 45 / 45,000 / 974 | 4 / 100 | 0 / 0 | 4.8 s |
| C01 | heavy placement (53 placements) | 43 / 32 / 105 / 66 | 104 / 25,766 / 1,141 | 13 / 457 | 2 (1 missing-geometry `C01M0000`, 1 missing-pattern) / 1 | 13.9 s |
| D13M02 | missing model member | 24 / 17 / 53 / 41 | 51 / 74,084 / 1,314 | 4 / 257 | 6 (4 package-state, missing-model `D13M0203`, missing-geometry `D13M0202`) / 2 | 7.3 s |
| D17M03 | large multi-room area | 51 / 40 / 89 / 43 | 96 / 23,462 / 1,135 | 17 / 399 | 1 / 1 | 13.5 s |

Before/after on C01M14:

- Before (`9e7e095` exe `-MapGeometry`): 146 parts, 90,010 vertices, 2,377 triangles; model OBJ
  untextured (no MTL/images); collision OBJ held raw `.col2` meshes at local coordinates; no glTF
  scene; rotations skipped; textures selected with record mask and cross-area global bank fallback.
- After: same model counts/bounds (`-17.3613 -1.3496 -30.2227 / 17.3613 2.499 14.5508`) plus
  `<id>.model.mtl`, 77 PNG images, placed `C01M14.collision.obj` (9 parts, 1,536 vertices, 512
  triangles, bounds `-20.1377 -4 -30.4688 / 17.207 3.5488 15.9307`), and a glTF scene with 30
  nodes, 27 meshes, 147 materials, 77 images, 9 collision nodes, and 2 explicit package-state
  entries. `C01M14D1` placement `p7` translation `(-0.8115, 0.0999, -10.45)` with collision node
  `p8_C01A14D1` as its child; collision mesh local bounds `0..0.875 x 0..1.882 y`. Source archive
  hashes unchanged (`ambl a22384a4...`, `amdj d9e50ad8...` in baseline; verified byte-identical by
  hash before/after in the test).

## Blender validation (2026-12-18)

Blender 5.3.1 at `C:/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe` was run
headless with factory startup:

```
blender.exe --background --factory-startup --python tests/workbench/blender/Validate-DqixMapScene.py -- <scene.gltf> <outdir>
```

Each run imports the glTF, checks root name, mesh/materials/images with pixels, model and
collision world bounds against the scene report, missing marker count, and a collision placement
origin; then writes `<area>.blender.json`, `<area>.hierarchy.txt` and renders
`<area>.blender.png` from the same yaw/pitch as the in-app preview camera.

| Area | Result | Blender checks | Imported objects / mesh objs / empties | Materials / images (unresolved) | Model bounds match | Collision bounds match | Markers |
|---|---|---|---|---|---|---|---|
| C01M14 | PASS | 9/9 | 30 / 27 / 3 | 147 / 77 (0) | yes (tol 0.05) | yes (-20.1377 -4 -30.4688 / 17.207 3.5488 15.9307) | 0/0 |
| F02 | PASS | 9/9 | 33 / 28 / 5 | 298 / 46 (0) | yes (-128 -2.1016 -103 / 128 6.625 85) | yes (-122 -2 -103 / 69 8 85) | 1/1 |
| B01M05 | PASS | 8/8 | 12 / 4 / 8 | 16 / 16 (0) | yes (-140 -4.8516 -138.1328 / 140 60.625 138.1328) | empty as reported | 0/0 |
| D13M02 | PASS | 9/9 | 24 / 18 / 6 | 53 / 41 (0) | yes (-13.9248 -0.5449 -18.5615 / 20.1455 3.6987 15.2925) | yes (-13.6533 -1 -18.5615 / 20.001 4 15) | 2/2 |
| D17M03 | PASS | 9/9 | 51 / 46 / 5 | 89 / 43 (0) | yes (-14.1494 -0.2998 -14.4629 / 13.9165 2.5596 29.6094) | yes (-12.752 -1 -13.9307 / 13.7244 4 30.5703) | 1/1 |

Blender's glTF importer splits/merges mesh storage, so its vertex count is lower than the accessor
count; triangle counts equal model+collision triangles (e.g. C01M14 2,889 = 2,377 + 512) and
bounds match to 0.05.

Visual comparison: in-app preview stills (same yaw 0.6, pitch 0.9 camera) were rendered with
`DqixAreaScenes.Load` + `DqixModelRasterizer.Render` and compared by eye with the Blender renders:
C01M14 (red-carpet room, fountain, round rooms), D17M03 (four-pad room block, corridors, stairs),
D13M02 (stone courtyard, building, magenta pools, stair ramp), F02 (river, bridges, central town,
yellow beach) and B01M05 (octagonal island with outer wall) have the same layout, placement and
texture appearance. The Blender Workbench render shows the collision layer semi-transparent cyan
over the models; hide the `Collision` group or use `-NoCollision` to inspect the models alone.

## Tests and commands

- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixMapGeometryContract.ps1`
  — PASS, 20 guard checks (10 geometry + 10 scene), named SKIP for the real-asset part.
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/v1-01/Test-DqixMapSceneExport.ps1 -Workspace <prepared workspace>`
  — PASS, 43 checks (C01M14 glTF hierarchy/transforms/textures/collision, second-export refusal,
  OBJ MTL+textures+placed collision, F02 missing marker, D13M02 missing model+geometry markers,
  source archive hashes unchanged).
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixAreaScenesReal.ps1 -Workspace <prepared workspace> -SkipUI`
  — PASS, 56 area scene checks (synthetic checks plus F02, S03, B01M05 real areas after the
  zone-chain donor-order change).
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixHelperDrift.ps1`
  — PASS, 18 checks after refreshing `tests/workbench/helper-port-drift.json` for the new
  `MapView.SceneAction` wiring line in `src/DqixDesktop/DqixTextureViewer.cs` (reviewed line count
  6469 in 265 hunks).
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixTestRegistry.ps1`
  — PASS, 3035 checks (265 scripts, 13 drivers, 139 gate suites, 5 unverified).

Not run because no exe was built: the `-MapScene` CLI path (`src/DqixDesktop/Program.cs`) and the
new Maps-panel button have compile-checked helper sources only via the helper test build; the
`src/DqixDesktop` project itself was not built and the new button/CLI were not clicked or executed
through an exe.

## Known limitations

- Nonzero placement rotations are not applied (convention unproven); they become explicit
  `unsupported-rotation` markers using declared translations only. Current 669-archive scan has
  no nonzero rotation placements.
- BCFG package/event state is not evaluated; package records are listed as placements with
  `package-state` report entries (no event-driven contents).
- Scene is static at frame 0 of the first visible day phase; other day phases and animation
  timing are in the preview but not exported as animation tracks.
- Skeletal skinned geometry is exported at frame 0 (first explicitly bound clip), not as a rig.
- Textures use nearest sampling in glTF (matching native pixel look); UV rotation callback type 3
  uses the existing approximate 2D rotation for rotating tracks only.
- Blender Workbench renders collision material more opaque than the intended 55% alpha; this is a
  viewer shading choice, not a geometry change.
- M-stem collision fallback and unplaced/unreferenced collision branches are implemented from the
  documented rule but do not occur in the current 669-area data scan.

## Path to extend to the remaining supported areas

1. Build the exe from a commit on this branch (not done here); `-MapScene` needs the same startup
   helper binding as `-MapGeometry`.
2. Run `tests/readers/map/Invoke-DqixMapSceneExport.ps1 -Exe <new exe> -Workspace <ws> -Out <dir> -Areas "<comma list>"`
   — it writes one glTF scene per area and `map-scene-export.csv` with counts and missing markers.
3. Use the manifest (`AREA_MODEL_MANIFEST`, 661 supported / 8 blocked areas) to drive batches;
   blocked areas are refused by `DqixAreaScenes.Load` with the missing bank/member named, and
   unsupported areas stay explicit rather than exporting a partial guessed environment.
4. Validate new area families with `Validate-DqixMapScene.py`; compare its bounds to each
   `.scene.json` and check `Missing` entries for named missing models/geometry.
