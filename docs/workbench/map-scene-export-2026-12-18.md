# Assembled 3D map scenes and glTF export (Agent 2, 2026-12-18)

Branch: `work/agent2-map` off `release/v1.0-integration`. No exe was built; no ROM or workspace
source file was changed. Raw-export hash verification (96,568/96,568) was not touched.

## What was audited and improved

Existing functions improved:

- `DqixAreaScenes.Load` (preview loader) keeps structured scene data: every BMBL `0x65` group,
  every BMDJ `0x6C` resource record and `0x6F` placement (key, resource, parent, instance name,
  position, scale, rotation, flags, visibility, world matrix, kind, script index), every declared
  collision instance with its world matrix and script index, and an explicit `Missing` list. It
  also copies `DqixModelPart.DoubleSided` into scene parts, records the texture/palette donor for
  every bound frame, and uses the verified zone-chain donor order: model's own TEX0 first, then
  the area's stored `.nsbtx` members in reverse NARC index order (last loaded bank is the chain
  head; first donor carrying the stored name wins). No bank outside the area archive is consulted.
  Declared BMBL banks the area does not store still refuse the area explicitly.
- `DqixMapGeometryExport.Export` (existing OBJ export) writes `<id>.model.mtl`, `images/*.png` and
  `usemtl`/`map_Kd`/`Kd` materials for placed models, and writes `<id>.collision.obj` from placed
  `.col2` instances (hierarchy transform applied) instead of raw local meshes.
- New `DqixMapGeometryExport.ExportScene` writes a self-contained glTF 2.0 environment
  (`<id>.gltf`, `<id>.bin`, `images/*.png`) plus `<id>.scene.json`.
- New `-MapScene <mapId> -Workspace <ws> -Out <dir>` headless switch (with optional
  `-NoCollision`) in `src/DqixDesktop/Program.cs`, and an `Export glTF scene...` button wired in
  the Maps panel (`DqixAreaScenes.cs` panel + `src/DqixDesktop/DqixTextureViewer.cs`).
- `tests/readers/map/Invoke-DqixMapSceneExport.ps1` now runs in-process
  (`-InProcess DqixMapGeometryExport.ExportScene`), supports `-AllManifest`, deterministic
  sharding (`-ShardIndex/-ShardCount`), `-Resume`, and `-MergeOnly`. It writes one result JSON per
  area, a deterministic per-area CSV (counts, missing summary, failure cause, report/glTF/bin
  SHA-256), and a summary JSON with a deterministic digest (timing excluded), missing-by-kind
  counts, and failure causes.

Defects found by the full batch and fixed:

1. **Textureless material null name** (`DqixAreaScenes.cs`): `DisplayName` received a null texture
   name for materials with no texture-list reference, threw inside the per-material try, and
   dropped the whole model. Materials with no texture now export their native flat colour.
   Evidence: `D13M0202` (`D13M02`, 54 model parts, 1 missing marker) and `C01M0000` (`C01`,
   132 model parts, 2 named missing entries) now export.
2. **Non-finite optional normals** (`DqixModelGeometry.cs`): the pinned converter emits NaN
   normals for degenerate faces; the geometry reader rejected them as `Invalid finite COLLADA
   number`. Only the optional `NORMAL` source now permits non-finite values, and the whole normal
   set is dropped if any value is non-finite. Positions, UVs, colours and matrices stay strict.
   Evidence: 23/23 affected models were verified as NaN-normal-only; `B06M06` and `B07M02` now
   pass, `F02M0300` exports in `F02` (304 parts, 0 missing), and `D17M01D4` now passes.
3. **No-visible-geometry error context** (`DqixMapGeometryExport.cs`): the `ExportScene` error now
   includes the transformed placement flags, for example
   `The map decoded no visible model geometry in any day phase (111 state(s), inst=4, flags=127,127,127,127).`
4. **Script-local placement keys collide across BMDJ scripts** (`DqixAreaScenes.cs`,
   `DqixMapGeometryExport.cs`): `Z01M01`–`Z05M01` have one BMDJ script per group, each starting at
   placement keys 0 and 1. The exporter keyed nodes, visible states and meshes by key alone, so
   multiple groups shared one node and Blender rejected the hierarchy
   (`assert gltf.vnodes[child].parent is None`). Placement nodes, parent lookup, collision
   attachment and mesh sharing are now keyed by `(scriptIndex, key)` or by placement identity.
   Evidence: `Z05M01` now has 53 nodes, 33 meshes (18 model + 15 collision), 15 collision nodes,
   0 markers; Blender 5.3.1 imports it and passes 9/9 checks. In the final full batch, 664 of 669
   areas are byte-identical to the pre-fix full batch; only `Z01M01`–`Z05M01` changed (mesh
   counts 16/17/17/17/16 → 33/33/34/34/33). All 659 exported glTF hierarchies now have one parent
   per child, no duplicate child entries, no cycles, and every node reachable from the root.

## Scene structure exported to glTF

```
area_<mapId>                         root (extras: mapId, timeOfDay)
  group_<BMBL group name>            translation = BMBL 0x65 group position
    p<key>_<resource or instance>    BMDJ 0x6F placement: translation = Position, scale = Scale
      p<childKey>_<...>              child placement (parent chain preserved within its script)
      collision_<name>               M-stem collision child (when no direct placement)
  Collision                          collision group (unplaced / unreferenced members)
    collision_unplaced_<name>        explicit origin, no guessed placement
  Missing                            magenta octahedron markers for missing components
    MISSING_<kind>_<name>[_p<key>]   extras: kind, detail, model, material, placementKey
```

- Models are decoded through the same pinned apicula converter and `DqixModelGeometry` reader
  used by the preview; meshes are shared per BMDJ script and resource; each material maps to a
  texture or flat colour. Untextured parts get a magenta `MISSING_TEXTURE_<model>_<material>`
  material and a `missing-texture` entry in the report.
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
  at the translation-only position. An earlier scan of all 669 `.amdj` archives in the prepared
  workspace found 0 placements with a nonzero rotation, 0 unplaced collision records, 0 missing
  `.col2` members, and every collision record referenced by a direct `0x6F` placement. The
  M-stem and unplaced branches are implemented from the documented rule but are not exercised by
  current real data.

## Full 669-area batch (prepared workspace `a5bbe96f.../b-251d452f2153`)

Command used (in-process, 3 shards, then merge):

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/readers/map/Invoke-DqixMapSceneExport.ps1 -InProcess -AllManifest -Workspace <workspace> -Out <dir> -ShardIndex <0|1|2> -ShardCount 3
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/readers/map/Invoke-DqixMapSceneExport.ps1 -MergeOnly -Out <dir> -ManifestPath <workspace>/a5bbe96f.../b-251d452f2153/AREA_MODEL_MANIFEST/dqix-area-model-manifest.json
```

Manifest: 669 areas surveyed, 661 supported, 8 blocked; manifest SHA-256
`dfc3bcfd256ec4b055d95eac8ee565af1298226eae9c7c45e3eb369f6c2b68ad`.

Final result (`batch-final2-2026-12-18`):

| Measure | Count |
|---|---:|
| Areas surveyed | 669 |
| Supported areas | 661 |
| Blocked areas | 8 |
| `pass` | 536 |
| `pass-missing` | 123 |
| `fail` | 10 |
| Supported failures | 2 |
| Blocked failures with exact manifest blocker | 8 |
| Blocked unexpected errors | 0 |
| Missing components | 185 |
| Missing markers | 12 |
| Total model parts / vertices / triangles | 28,513 / 24,866,810 / 685,532 |
| Total collision nodes / triangles | 1,340 / 108,463 |
| Total images | 18,321 |
| Total scene bytes | 676,780,520 (645.4 MB) |

Result table and hash record are committed under
`docs/workbench/map-scene-export-batch-2026-12-18/`:

- `map-scene-export.csv` — per-area table (area, status, cause/error, counts, missing summary,
  report/glTF/bin SHA-256, seconds); SHA-256
  `de93e3cad62911a16bce390cd0f8e044cab2e78b3577037855e67046e39d4228`.
- `map-scene-export-summary.json` — summary and all missing entries; file SHA-256
  `c597fed1cb5475da88051836878a8a91a1e4d3d20849e35f27fdc44d2ea0eaf5`;
  deterministic digest SHA-256
  `5da1a15d6cf90e6c9559eb459a6b62eda86bdc6542a80966cb136c36f47e097e`.
- `blender-sample-summary.csv` — 30-area Blender validation counts; SHA-256
  `c7468db470563d2c6ae478dbc4fbb3d14b4a0215fe2756880ad7bcfd70bac048`.

Determinism: the `Seconds` column varies between runs, so the deterministic digest excludes
timing and includes per-area statuses, normalized cause/error, counts, missing summary, and
report/glTF/bin hashes. Two `-MergeOnly` runs produced byte-identical summary JSON and the same
CSV SHA-256. Re-exporting `Z01M01` and `Z05M01` into a fresh folder produced identical
report/glTF/bin hashes. Comparing the final full batch with the pre-script-fix full batch gives
664 areas with identical report/glTF/bin hashes and only the 5 `Z*M01` areas changed.

Statuses by area prefix:

| Prefix | pass | pass-missing | fail |
|---|---:|---:|---:|
| B | 160 | 9 | 5 |
| C | 31 | 20 | 0 |
| D | 72 | 12 | 1 |
| E | 7 | 3 | 0 |
| F | 57 | 6 | 1 |
| H | 14 | 5 | 1 |
| M | 71 | 37 | 2 |
| O | 4 | 0 | 0 |
| R | 17 | 8 | 0 |
| S | 29 | 10 | 0 |
| T | 18 | 1 | 0 |
| X | 48 | 10 | 0 |
| Z | 8 | 2 | 0 |

### Failure causes

| Cause | Areas | Detail |
|---|---|---|
| `no-visible-model-geometry` (supported) | `M12M10`, `M12M11` | All placements have transformed flags `127` (raw `79` = `0x4F`), hidden in every day phase by the verified visibility rule (`(flags & 0x10) != 0` is hidden). Not fixed by guessing visibility. M12M10: 111 states, inst=4; M12M11: 60 states, inst=5. |
| `missing-shared-texture-bank` (blocked, expected) | `B01M73`, `B01M75`, `B02M02`, `B04M03`, `B08M03`, `D17M04`, `F21`, `H07` | Exact manifest blockers: `B07M73T1`, `B01M61T1`, `B02M0200`, `B04M04T1`, `B08M01T3`, `D1704T1`, `F201M00T1`, `H07M01T1`. Each fails with `Missing BMBL shared texture bank: <bank>` and `ExpectedBlocked=true`. |

### Missing components by cause (185 total, 12 markers)

| Kind | Entries | Areas | Marker | Cause / areas |
|---|---:|---:|---|---|
| `package-state` | 112 | 74 | no | BCFG package/event state is not evaluated; the package resource and placement are listed, but event-driven contents/state are not part of this static scene. |
| `missing-texture` | 47 | 33 | no | 42 `Missing/ambiguous scene-scoped texture or palette` (texture/palette absent or ambiguous in the model TEX0/area banks; zone-chain donor rules unchanged), 4 `Unresolved scene texture/palette pairing: material-has-no-palette-list-reference` (`H05`, `H11`, `M09M12`, `X01M05`), 1 `Native texture rotation is not enabled in the bounded SRT proof.` (`S14M04`). All named in the summary; no donor was relaxed. |
| `missing-pattern` | 14 | 14 | no | Declared NSBTP member absent; rest frame used. `B02M33:B02M3300`, `C01:C01M00N1`, `C01M20:C01M2000`, `C02M02:C02M0200`, `C02M05:C02M0500`, `C02M06:C02M0600`, `C02M07:C02M0700`, `F44:F44M0000`, `M05M01:M05M0100`, `M05M02:M05M0200`, `M09M01:M09M0100`, `M09M07:M09M0700`, `M09M08:M09M0800`, `S07M03:S07M0300`. |
| `missing-geometry` | 10 | 10 | yes | 7 self-intersecting concave quads (`B03M02:B03M0200`, `B06M04:B06M0400`, `F07M02:F07M02G2`, `S01M01:S01M01E2`, `X03M01:X03M0105`, `X04:X04M0006`, `X05M10:X05M10E8`); 3 empty converter geometry (`F06:F06M0000`, `F07:F07M5200`, `Z02M01:Z02MO01A`). |
| `missing-model` | 2 | 2 | yes | `D13M02:D13M0203` (archive stores no `D13M0203.nsbmd`); `M08M06:m08M0600` (case-only mismatch: BMDJ declares lowercase `m08M0600.imd`, archive stores `M08M0600.nsbmd`; exact-name policy kept). |

The 12 marker areas are `B03M02`, `B06M04`, `D13M02`, `F06`, `F07`, `F07M02`, `M08M06`,
`S01M01`, `X03M01`, `X04`, `X05M10`, `Z02M01` (one marker each).

## Per-area measurements for the earlier focus areas and Z05M01

| Area | Status | glTF nodes / meshes / materials / images | Model parts / verts / tris | Collision nodes / tris | Missing components / markers | Time |
|---|---|---|---|---|---|---|
| C01M14 | pass-missing | 30 / 27 / 147 / 77 | 146 / 90,010 / 2,377 | 9 / 512 | 2 (BCFG package-state) / 0 | 11.0 s |
| F02 | pass | 31 / 28 / 305 / 46 | 304 / 133,670 / 5,096 | 1 / 850 | 0 / 0 | 18.4 s |
| B01M05 | pass | 12 / 4 / 16 / 16 | 16 / 12,114 / 636 | 0 / 0 | 0 / 0 | 6.3 s |
| S03 | pass | 17 / 11 / 46 / 40 | 45 / 45,000 / 974 | 4 / 100 | 0 / 0 | 5.9 s |
| C01 | pass-missing | 41 / 32 / 132 / 75 | 132 / 66,142 / 1,887 | 13 / 457 | 2 (1 missing-pattern `C01M00N1`, 1 missing-texture `c01m00grd02`) / 0 | 16.8 s |
| D13M02 | pass-missing | 23 / 18 / 56 / 41 | 54 / 74,525 / 1,397 | 4 / 257 | 5 (4 package-state, missing-model `D13M0203`) / 1 | 7.8 s |
| D17M03 | pass | 49 / 40 / 105 / 50 | 113 / 36,212 / 1,531 | 17 / 399 | 0 / 0 | 13.7 s |
| Z05M01 | pass-missing | 53 / 33 / 67 / 15 | 66 / 7,709 / 1,018 | 15 / 252 | 1 (missing-texture `z01ds02`) / 0 | 6.8 s |

Before/after on C01M14 (unchanged geometry, new materials/collision/scene):

- Before (`9e7e095` exe `-MapGeometry`): 146 parts, 90,010 vertices, 2,377 triangles; model OBJ
  untextured; collision OBJ held raw `.col2` meshes at local coordinates; no glTF scene.
- After: same model counts/bounds (`-17.3613 -1.3496 -30.2227 / 17.3613 2.499 14.5508`) plus
  `<id>.model.mtl`, 77 PNG images, placed `C01M14.collision.obj` (9 parts, 1,536 vertices, 512
  triangles, bounds `-20.1377 -4 -30.4688 / 17.207 3.5488 15.9307`), and a glTF scene with 30
  nodes, 27 meshes, 147 materials, 77 images, 9 collision nodes, and 2 explicit package-state
  entries. Source archive hashes are unchanged by the export; the test verifies byte-identical
  source archives.

## Blender validation (2026-12-18, Blender 5.3.1)

Blender 5.3.1 at `C:/Program Files (x86)/Steam/steamapps/common/Blender/blender.exe` was run
headless with factory startup:

```
blender.exe --background --factory-startup --python tests/workbench/blender/Validate-DqixMapScene.py -- <scene.gltf> <outdir>
```

Each run imports the glTF, checks root name, mesh/materials/images with pixels, model and
collision world bounds against the scene report, missing marker count, and a collision placement
origin; then writes `<area>.blender.json`, `<area>.hierarchy.txt` and renders
`<area>.blender.png`. Blender exits 0 even when its Python script raises an exception, so a run
counts only when its log contains `BLENDER_RESULT ... failed=0` and the JSON exists.

Final 30-area sample (`blender-final2-2026-12-18`, committed summary
`docs/workbench/map-scene-export-batch-2026-12-18/blender-sample-summary.csv`): **30/30 PASS,
261/261 checks, 0 failed checks, 0 unresolved images, 6 markers as reported**. It keeps the
earlier 5 areas (`C01M14`, `F02`, `B01M05`, `D13M02`, `D17M03`) and adds towns, dungeons/interiors,
exteriors, multi-room areas, lowercase/shared-AMBL areas, flat-colour materials, no-collision
areas, NaN-normal fixes, pattern animation, and every missing-resource kind except the two hidden
M12 failures and the 8 blocked areas.

| Area | Result | Blender checks | Objects / mesh objects / empties | Materials / images (unresolved) | Markers |
|---|---|---|---|---|---|
| C01M14 | PASS | 9/9 | 30 / 27 / 3 | 147 / 77 (0) | 0 |
| F02 | PASS | 9/9 | 31 / 28 / 3 | 305 / 46 (0) | 0 |
| B01M05 | PASS | 8/8 | 12 / 4 / 8 | 16 / 16 (0) | 0 |
| D13M02 | PASS | 9/9 | 23 / 18 / 5 | 56 / 41 (0) | 1 |
| D17M03 | PASS | 9/9 | 49 / 46 / 3 | 105 / 50 (0) | 0 |
| S03 | PASS | 9/9 | 17 / 11 / 6 | 46 / 40 (0) | 0 |
| C01 | PASS | 9/9 | 41 / 35 / 6 | 132 / 75 (0) | 0 |
| M08M06 | PASS | 9/9 | 10 / 4 / 6 | 5 / 3 (0) | 1 |
| B03M02 | PASS | 8/8 | 8 / 3 / 5 | 12 / 8 (0) | 1 |
| F06 | PASS | 9/9 | 34 / 29 / 5 | 173 / 30 (0) | 1 |
| F01M02 | PASS | 8/8 | 5 / 1 / 4 | 20 / 20 (0) | 0 |
| C04M09 | PASS | 9/9 | 15 / 4 / 11 | 49 / 40 (0) | 0 |
| B06M06 | PASS | 8/8 | 4 / 1 / 3 | 18 / 18 (0) | 0 |
| B07M02 | PASS | 8/8 | 4 / 1 / 3 | 12 / 12 (0) | 0 |
| B06M04 | PASS | 8/8 | 7 / 2 / 5 | 2 / 1 (0) | 1 |
| O00a | PASS | 8/8 | 18 / 14 / 4 | 208 / 84 (0) | 0 |
| m03m05 | PASS | 9/9 | 9 / 5 / 4 | 21 / 19 (0) | 0 |
| M02M02 | PASS | 9/9 | 16 / 12 / 4 | 32 / 26 (0) | 0 |
| R04M03 | PASS | 9/9 | 23 / 19 / 4 | 43 / 37 (0) | 0 |
| D04M02 | PASS | 9/9 | 47 / 40 / 7 | 307 / 44 (0) | 0 |
| X05M01 | PASS | 9/9 | 19 / 16 / 3 | 109 / 34 (0) | 0 |
| Z05M01 | PASS | 9/9 | 53 / 33 / 20 | 67 / 15 (0) | 0 |
| C02M06 | PASS | 9/9 | 14 / 11 / 3 | 40 / 35 (0) | 0 |
| F07M02 | PASS | 9/9 | 20 / 15 / 5 | 89 / 67 (0) | 1 |
| S15 | PASS | 9/9 | 11 / 5 / 6 | 34 / 31 (0) | 0 |
| D17M01 | PASS | 9/9 | 13 / 10 / 3 | 35 / 29 (0) | 0 |
| B01M08 | PASS | 8/8 | 13 / 5 / 8 | 21 / 21 (0) | 0 |
| C02M07 | PASS | 9/9 | 7 / 4 / 3 | 17 / 16 (0) | 0 |
| F44 | PASS | 9/9 | 12 / 9 / 3 | 35 / 33 (0) | 0 |
| B02M33 | PASS | 8/8 | 5 / 2 / 3 | 22 / 22 (0) | 0 |

Blender's glTF importer splits/merges mesh storage, so its stored vertex count is lower than the
accessor count; bounds match the report to 0.05 and triangle counts match the exported model +
collision geometry (for example C01M14 2,889 = 2,377 + 512; Z05M01 1,270 = 1,018 + 252).

Visual review in the earlier pass compared in-app preview stills (same yaw 0.6, pitch 0.9 camera)
with Blender renders for C01M14, D17M03, D13M02, F02 and B01M05; the layouts, placements and
texture appearance matched. That visual review was not repeated for the 25 newly added areas.

## Tests and checks run (2026-12-18)

- `tests/v1-01/Test-DqixMapSceneExport.ps1 -Workspace <workspace>` — PASS, **50 checks**
  (C01M14 town/OBJ, F02 NaN-normal and geometry counts, D13M02 flat-colour/missing model,
  Z05M01 script-scoped hierarchy and counts, source archive hashes unchanged).
- `Test-DqixModelGeometryPreview.ps1` — PASS, **44 checks** (includes non-finite optional normals
  dropped without rejecting valid geometry).
- `Test-DqixMapGeometryContract.ps1` — PASS, **20 guard checks** plus 2 named SKIPs (resource
  lacks real map assets in a ROM-free run).
- `Test-DqixAreaScenesReal.ps1 -Workspace <workspace> -SkipUI` — PASS, **56 area scene checks**
  (F02, S03, B01M05; F02M0300 now exports).
- `Test-DqixAreaScenes.ps1 -SkipRealAreas -SkipUI` — PASS, **11 synthetic checks**.
- `Test-DqixHelperDrift.ps1` — PASS, **18 checks**; the 5 tracked helper pairs still match the
  reviewed record (no port helper needed a drift refresh).
- `Test-DqixTestRegistry.ps1` — PASS, **3053 checks** (268 scripts, 13 drivers, 139 gate suites,
  5 unverified).
- Full 669-area in-process batch — 659 exported scenes (536 pass, 123 pass-missing), 2 supported
  fails, 8 expected blocked fails, 0 blocked unexpected errors; all 659 glTF hierarchies pass a
  one-parent/no-cycle/root-reachability scan.

Not run because no exe was built and no build was approved: the `-MapScene` CLI path
(`src/DqixDesktop/Program.cs`) and the Maps-panel button were not compiled or clicked through an
exe. Raw-export hash verification remains at 96,568/96,568; no raw-export file was changed.

## Remaining incomplete areas (explicit)

- **Supported failures (2):** `M12M10`, `M12M11` — all placements have flags `127` and are hidden
  in every day phase under the verified visibility rule. They are exported as explicit failures
  with `flags=127,...`, not guessed geometry.
- **Blocked areas (8):** `B01M73`, `B01M75`, `B02M02`, `B04M03`, `B08M03`, `D17M04`, `F21`,
  `H07` — each fails with its exact missing shared BMBL texture bank named above.
- **Pass with named missing resources (123 areas, 185 entries):** these export the verified
  geometry that exists, but are not complete scenes: 112 package-state, 47 missing-texture,
  14 missing-pattern, 10 missing-geometry, 2 missing-model entries (all named in the CSV/summary).
  No missing texture, model, pattern or geometry was replaced with a guess, and zone-chain donor
  rules were not relaxed.
- **Blender coverage:** 30 of the 659 exported areas were Blender-validated in the final sample;
  the other 629 exported areas were not Blender-run.

## Other known limitations

- Nonzero placement rotations are not applied (convention unproven); current data scan found no
  nonzero rotation placements. The M-stem collision fallback and unplaced/unreferenced collision
  branches are implemented from the documented rule but not exercised by current data.
- BCFG package/event state is not evaluated; package records are listed as placements with
  `package-state` report entries (no event-driven contents).
- Scene is static at frame 0 of the first visible day phase; other day phases and animation
  timing are in the preview but not exported as animation tracks.
- Skeletal skinned geometry is exported at frame 0 (first explicitly bound clip), not as a rig.
- Textures use nearest sampling in glTF; UV rotation callback type 3 uses the existing
  approximate 2D rotation for rotating tracks only.
- Blender Workbench renders the collision material more opaque than the intended 55% alpha; this
  is a viewer shading choice, not a geometry change.
- `M08M06` keeps its case-only missing model `m08M0600` under the exact-name policy; the archive
  stores `M08M0600.nsbmd`.

## Path to extend further

1. Build the exe from a commit on this branch (not approved here); `-MapScene` needs the same
   startup helper binding as `-MapGeometry`.
2. Run `tests/readers/map/Invoke-DqixMapSceneExport.ps1 -Exe <new exe> -Workspace <ws> -Out <dir> -AllManifest`
   or use `-InProcess` for a no-exe batch, with `-ShardIndex/-ShardCount` and `-MergeOnly`.
3. Run `Validate-DqixMapScene.py` on new or changed areas and require the
   `BLENDER_RESULT ... failed=0` line; compare bounds with each `.scene.json` and check `Missing`.
4. Fix `M12M10`/`M12M11` only if a verified visibility/state rule justifies it; do not relax the
   zone-chain donor rules or exact-name policy to reduce the named missing list.
