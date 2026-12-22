# Map viewer presentation, direct-colour scene textures and scene selection (Agent 2, 2026-12-22)

Branch: `work/q2-map-viewer` off `release/v1.0-integration` `d740c2c`. No exe was built. No ROM,
accepted workspace, archive snapshot or tag was changed. All real-data runs used a temporary copy of
ten area archives (`F02`, `S03`, `B01M05`, `C01M14`, `D13M02`, `Z05M01`, `H05`, `H11`, `M09M12`,
`X01M05`) taken from `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
into `%TEMP%\dqix-a2-ws`.

## What changed

All product changes are in `DqixAreaScenes.cs`; no shared renderer file was edited, so Agent 1's
model viewer and export code is untouched.

### 1. Missing map textures: palette-less direct-colour (format 7) materials

`H05`, `H11`, `M09M12` and `X01M05` each had one scene material flagged
`material-has-no-palette-list-reference`. Direct inspection of the area archives showed the named
donor textures are DS direct-colour (format 7): `h05m01gds09` 64x64, `h11m01gds09` 64x64,
`m09m12wal01` 64x64 and `x01m05flw01` 32x32, each in that area's own `.nsbtx` bank. The model
viewer already accepts format 7 without a palette (`DirectColourTexture` in
`src/DqixDesktop/DqixModelResources.cs`); the map scene loader refused it and called
`DisplayName` on the null palette field.

- `DqixAreaScenes.Load` now accepts `material-has-no-palette-list-reference` as a candidate and
  passes an empty palette name.
- `DqixAreaScenes.DirectColourSceneTexture(paletteName, textureFormat)` is the exact rule: no
  palette name and donor texture format 7. Any other palette-less format is still refused with the
  named reason; no palette is invented.
- `BuildFrame` decodes format 7 with `palette = null` and records `PaletteSource` as
  `direct colour (format 7)`. Texture provenance is preserved (`model TEX0` first, then the area
  chain in reverse index order).
- Missing-texture diagnostics now say whether the texture, the palette, or a non-format-7
  palette-less material was refused, and how many donors were searched. The old prefix
  `Missing/ambiguous scene-scoped texture or palette` is kept, so the batch classifier in
  `tests/readers/map/Invoke-DqixMapSceneExport.ps1` still maps it to `missing-texture-or-palette`.

Effect on the 2026-12-18 669-area batch results (not rerun; only these four materials were in this
class): missing-texture entries fall from 47 to 43; affected areas fall from 33 to 30; total missing
components fall from 185 to 181; `H05` and `X01M05` become complete (`pass`), `H11` and `M09M12`
still list their other documented gaps (`package-state`, and for `M09M12` also missing
`m09m01wal01`, which is absent from the archive). The other 42 missing-texture entries name
textures that are not present in the model TEX0 or any area bank of that archive; `M09M01wal01`
was spot-checked the same way. Those stay named, not guessed.

### 2. Maps tab: camera, framing, day phase, hierarchy and selection

`DqixMapViewPanel` (the Maps tab 3D view) previously drew one fixed 768x768 still at day phase 0
with no controls. It now has:

- **Camera**: left-drag orbits, right-drag pans, mouse wheel zooms, double-click or **Fit** frames
  the whole map; the camera uses the canvas aspect. **Focus selected** frames the selected object's
  part bounds, or its explicit world origin when it has no model geometry (collision placement,
  missing model, hidden or omitted placement). The view renders on a worker with cancellation;
  drags render fast without supersampling and a 160 ms settle renders full quality.
- **Day phase**: a `Day phase 0..3` selector defaults to `Scene.FirstVisibleTimeOfDay()`, the same
  first phase with visible geometry that `DqixMapGeometryExport` exports. A map whose phase 0 is
  empty can now be inspected and matches its export. When no phase draws geometry the status says
  `no visible model geometry in any day phase`.
- **Scene hierarchy and selection**: an object tree (`MapObjects`) lists BMBL groups, placed
  objects with their parent chain (scoped per BMDJ script, like the glTF export), collision
  placements, and a `Missing or incomplete (N)` root. Selecting a node highlights it in the view:
  a bounding box for model geometry (`BoundsLines`), or an explicit origin cross for a collision
  placement or missing component. The status line names the object kind, group, script, key,
  parent and world origin. `SelectPlacement(scriptIndex, key)` and `SelectMissing(kind, name)`
  drive the same path headlessly.
- **Status and counts**: the status no longer prints the false `Markers: 0 (the .bmbl script carries
  no decoded positions)` text. It reports placed objects, placements, resources, missing or
  incomplete count and markers, load time or cache hit, part/triangle/untextured counts, current
  day phase and selection. `MarkerCount` and the new `MissingCount` report the scene's real
  `Missing` data.
- **Loading and responsiveness**: the last three maps stay resident (keyed by area id, helper
  hashes and both archive hashes), so switching back to a map does not decode and convert it
  again. `SceneLoadCount`, `RenderCount` and `LastLoadSource` expose this for tests. Scene scratch
  is disposed when a cached scene is evicted, on `ClearSelection`, and on panel dispose.

### 3. Scene helpers

`DqixAreaScenes.Scene` now exposes `FirstVisibleTimeOfDay()` and `BoundsOfPlacement(placement)`
used by the panel and available to tests. No durable format, manifest or database schema changed.

## Verification and evidence

Real-data tests ran on the temporary workspace copy described above.

| Command | Result |
|---|---|
| `Test-DqixAreaScenes.ps1 -SkipRealAreas -SkipUI` | PASS, 20 synthetic checks (3 new direct-colour rule checks, 6 new map panel control/camera checks) |
| `Test-DqixAreaScenes.ps1 -Workspace %TEMP%\dqix-a2-ws -OutputDirectory TEST_AREA_SCENES\q2-a2-run1` | PASS, 92 checks including F02/S03/B01M05 real scenes, H05 direct-colour binding, placement bounds, first visible phase, and 17 new Maps panel UI checks (load, tree, selection, focus, orbit, zoom, pan, fit, day phase, missing selection, resident cache, scratch cleanup) |
| `tests/v1-01/Test-DqixMapSceneExport.ps1 -Workspace %TEMP%\dqix-a2-ws` | PASS, 58 checks (was 50); 8 new checks prove H05 and X01M05 export the direct-colour texture into glTF and PNG, with no missing-texture entry |
| `Test-DqixMapGeometryContract.ps1` | PASS, 20 guard checks; 2 named SKIPs unchanged (ROM-free) |
| `Test-DqixMapAreaAutoSelect.ps1` | PASS, 25 assertions |
| `Test-DqixAllFilesPage.ps1` | PASS, 360 checks |
| `Test-DqixDarkMode.ps1` | PASS, 33 assertions |
| `Test-DqixHelperDrift.ps1` | PASS, 65 checks |
| `Test-DqixTestRegistry.ps1` | PASS, 3175 checks (278 scripts, 14 drivers, 145 gate suites, 5 unverified) |

Direct-colour evidence from the real loader (temporary workspace): `H05`, `H11` and `X01M05` now
bind their palette-less texture (`Rest != null`, `PaletteSource = direct colour (format 7)`, no
`untextured:` evidence line); `M09M12` binds `m09m12wal01` and keeps `m09m01wal01` named as
missing. The scene export for `H05` and `X01M05` writes the material as a textured glTF material
with `baseColorTexture` and a PNG in `images/` (image counts 16 and 40 respectively on those
archives), and both scenes report 0 missing components.

Measured on the temporary workspace (PC shared with other agents; load state not isolated):
`F02` scene load in the Maps panel took 7,844 ms on the first load, 304 parts / 5,096 triangles /
0 untextured; map switch back to `F02` after `Z05M01` was a cache hit with 0 new scene loads.
A rendered `F02` still from the new panel was inspected and matches the existing scene preview
(terrain, textures and placements). Keyboard/mouse gestures and the new toolbar were exercised
through the public panel methods and the shown control in the UI test, not by clicking an exe;
no exe was built, as instructed.

## Known limitations and unfinished items

- The Maps panel preview is still a still image at frame 0 of the chosen day phase. Pattern, UV
  and material animation playback stays in the standalone Area browser (`DqixAreaBrowser`).
- No exe was built, so the compiled `-MapScene` CLI and the live Maps tab in the release exe were
  not run; the headless and WinForms test paths were.
- The object tree shows placements and missing components; collision meshes render only through
  the existing `.col2` collision wireframe selection, not as 3D geometry in the scene view.
- Nonzero placement rotations remain unsupported and unrendered (documented rule; current data
  had none).
- Remaining missing textures (43 entries, 30 areas) are absent from their area archive or refused
  by a documented rule (native rotation, one S12/S14 case); 14 missing-pattern, 10 missing-geometry,
  2 missing-model, 112 package-state and the 2 hidden-only areas (`M12M10`, `M12M11`) are unchanged.
- The full 669-area batch result table was not regenerated; the expected delta is stated above
  from the four affected materials and verified individually on all four archives.
- No tests were added for the 160 ms settle timer's visual quality step; the render-count and
  camera assertions cover the control paths.
