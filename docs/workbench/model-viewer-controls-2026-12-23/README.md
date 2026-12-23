# Model viewer controls, material reset and texture top band (2026-12-23)

Worktree: `work/q1g-viewer-controls` (Agent 1), base `release/v1.0-integration` at `f97c73904c17`.
Version stays 0.8.0. No "1.0" text was added.

Scope: visual and state work only. Viewer drawing, clip decoding, playback timing and the
menu structure are unchanged, except that the 2D menu gets one new submenu under a heading
(`Hide images used by`), as asked. Single-sided culling, `NativeAlpha` preview opacity,
non-posed thumbnails and the ignore-alpha fallback are unchanged.

## A. Textures dropped during playback or selection

Real cause, found on `data/effect/em1140.chr > em1140.nsbmd` (material + pattern tracks,
13 parts). Before the fix, 8 of the 13 parts were not at their base material right after
load, and 8 parts stayed dirty after `Rest pose` at frame 29. The "pixie dust" model had
lost its base texture on 8 parts.

1. `RestoreRestPose` restored positions only. The last pattern texture swap, UV transform,
   colour and alpha stayed on each part.
   Fix: `DqixModelSkin.RestoreMaterialBase(mesh)` restores the loaded base texture identity
   and hash, rest UVs, pattern identity and colour/alpha state. It is called at rest, at
   `PrepareAnimation`, on clip change and when material animation or the ambient tint is
   turned off.
2. `ApplyMaterialAnimation` never reset the colour fields, and no baseline was stored. A
   colour track that ends on alpha 0 left `NativeAlpha` at 0, so the model was invisible.
   Fix: `DqixModelGeometry.BaseNativeAlpha` (set in `DqixModelResources` at bind for flat and
   textured bindings) keeps the loaded alpha; `ResetMaterialFields` puts back that alpha and
   the neutral colour values before every frame.
3. `SelectClipIndex` did not reset `lastMaterialFrame`, so the next frame could reuse a
   stale material frame number. Fix: the shared `ResetAnimationForSelection` resets the
   frame, flags and controls, and calls `UpdateAnimationControls`.
4. `PresentSoftware` applied material frame 0 at load, so rest pose showed frame 0 colour
   and pattern. Fix: rest shows the base material until playback or a clip is selected.
5. `MaterialAnimation = false` and `SetAmbientTint` restored fields inline and incompletely.
   Fix: both call `RestoreMaterialBase`.

Binding rules and the pink rule are kept: no guessed texture names, no binding outside the
proved area chain (BTA0/BTP0/BMA0 on the part's own material name).

Regression check: `scripts/Test-DqixModelViewerControls.ps1` Part 1 (synthetic mesh, no
workspace) and Part 2 (real model): "Loaded model at rest shows the base material on every
part" and "Rest pose after a material-animated frame restores every part to its base".

## B. Button bugs: cause and fix

| Bug (before) | Cause | Fix |
| --- | --- | --- |
| `SStop`, `RRest pose` drawn on top of their labels | transport buttons were placed at fixed bounds while their text AutoSized | painted `DqixModelButton` with measured text, AutoSize, and a preferred size from the text |
| widths changed with the text, speeds crowded | each button sized by its own text | `DqixModelButtonGroup` gives one width per group from the widest measured label |
| Play/Stop wrong after clip end, new clip, new model, resize | label and enabled state were only updated on click | `UpdateAnimationControls` runs on every reset, clip change, model change, stop and resize; Pause only while running; Stop only when there is a frame to leave |
| speed/loop state did not match playback | no selected state; duplicate 1x readout; 0.25x not reachable | 0.5x, 1x, 2x, 4x choices fill only the factor playback uses (`SpeedMatches`); second 0.5x press gives 0.25x shown in the readout; readout hidden for standard speeds |
| Play stayed on for a one-frame or still clip | single-frame clip started the timer | `StartAnimation` stops a still clip at once and returns the label to Play |
| Retry, Cancel, Rebuild, Advanced stuck when they did not apply | enabled state set once at build time or after every event | `UpdateActionControls`: Retry only after a failed or cancelled load for the selected row, Cancel only while busy, Rebuild only with a selected row and no load, Advanced only with clips or material tracks |
| odd wrapping/scrolling | fixed row height and hand placed controls | FlowLayoutPanels with AutoSize rows; the status strip row is AutoSize (was Absolute 28, which clipped at DPI scale); transport strip re-laid out on resize |

## C. Redesign

- Groups in the model viewer, with space between them: model picking (Source hidden as
  before, Filter by, Selected image only, All models, Refresh, Areas, Retry, Cancel,
  Monster, Find), animation transport (Anim, clip picker, Play, Stop, Rest pose, Advanced,
  0.5x, 1x, 2x, 4x, speed readout, scrub), view (Fit, Reset, light angle, Rotate, +, -),
  export (Export preview, Export GIF; quiet muted style after a separator). No function was
  removed. Rebuild cache stays in Details.
- `DqixModelButton` kinds: Primary, Secondary, Quiet, Choice. Only the selected/on state is
  filled; the fill is the theme accent. Disabled is muted.
- The preview-only hierarchy tree, inspection box and status strip now use the preview
  palette (dark field, light text) in both themes instead of white blocks.
- The 2D texture window top band is compact: the "Hide images used by" row is gone from the
  band; the search row and the grid are adjacent. "Hide images used by" is now a submenu in
  the 2D menu with three check items: sprites, 3D models, maps. Each item shows and sets the
  current filter state, and is disabled outside the Textures section. The filter logic is
  unchanged.

## D. Menu change note

The new `TwoDHideImagesMenu` submenu is the only menu change. It maps to the existing
checkboxes (`ExcludeSpriteTextures`, `ExcludeModelTextures`, `ExcludeMapTextures`), which
stay hidden inside the TextureViewer so the filter code is untouched.

## Screenshots (`screenshots/`)

Model viewer, model np028a loaded with a clip selected:
- `model-viewer-100-before.png`, `model-viewer-100-after.png` - 100%, 1500x900.
- `model-viewer-150-before.png`, `model-viewer-150-after.png` - 150% (controls scaled 1.5,
  1920x1080 window = a 1080p screen at 150%).

Texture library top section:
- `texture-library-wide-before.png`, `texture-library-wide-after.png` - 1500x900.
- `texture-library-narrow-before.png`, `texture-library-narrow-after.png` - 980x650.

Before = base `f97c73904c17` (master worktree), after = this branch. The screenshots use
`PrintWindow` on the real viewer window from `scripts/Test-DqixModelViewerControls.ps1 -Shots`
so a 1920x1080 window fits on this 1280x720 screen.

Built exe self-test (`-SelfTest -Workspace ws-a2`), 1920x1080 and 1366x768:
- `screenshots/selftest-models-1920x1080-after.png` - Models tab, no model loaded, model picking
  row and grouped transport, dark tree/status.
- `screenshots/selftest-textures-1920x1080-after.png`,
  `screenshots/selftest-textures-1366x768-after.png` - texture library top section: one compact
  search row directly above the grid (no "Hide images used by" band).

`selftest-report.txt` is the matching report: 49 passed, 1 failed, 1 skipped. The failed row is
`Layout after restart` (the base viewer opens All Files and does not restore the saved section,
search or asset; the same row failed on the base in the previous piece). The skipped row is
`Models (texture binding)` (no `-Model` argument was given).

## Tests run

All results are on this branch unless noted. `ws-a2` is the prepared workspace
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`.

| Suite | Result | Notes |
| --- | --- | --- |
| Test-DqixModelViewerControls.ps1 (new) | PASS, 37 passed / 0 failed on the final run | before on master: 14 passed, 19 failed (see `controls-suite-before-master.txt`, `controls-suite-after.txt`) |
| Test-DqixModelAutoLoad.ps1 | PASS, 272 checks | caught a stuck Retry/After-Cancel state; fixed and re-run |
| Test-DqixModelGeometryPreview.ps1 | PASS, 47 checks | |
| Test-DqixViewerPolish.ps1 | PASS, 43 checks | |
| Test-DqixDarkMode.ps1 | PASS, 35 assertions | |
| Test-DqixNavigationDpi.ps1 | PASS, 31 assertions | |
| Test-DqixHelperDrift.ps1 | PASS, 65 checks | baseline regenerated for the edited helpers |
| Test-DqixTestRegistry.ps1 | PASS, 3181 checks (279 scripts, 145 gate suites) | new suite registered as real-checkpoint, not gate |
| Test-DqixModelPreview.ps1 | FAILED (not run to the end) | fails the same way on master with the same ws-a2 checkpoint (`CloneContext` row conversion, script line 171); not caused by this change |
| Test-DqixTextureViewer.ps1 | FAILED (not run to the end) | fails the same way on master with the ws-a2 checkpoint at the library "Characters" count (script line 44), before the UI part; the updated exclusion assertions were not reached. The default checkpoint path and the `v10-fresh` checkpoint are not usable on this machine |
| Test-DqixNavigation.ps1 | FAILED (not run to the end) | fails on master with the ws-a2 workspace too (after: search accelerator check; master: Models paging check); not caused by this change |
| Test-DqixUiSmoke.ps1 | not run as a suite | it needs `scripts/DQIX_DATA`; the same built exe was run with `-SelfTest` (see `selftest-report.txt`) |
| Test-DqixModelViewportResize.ps1, Test-DqixModelThumbnails.ps1 | not run | listed in the registry, but no script exists in this tree |

The 2D menu assertions from `Test-DqixTextureViewer.ps1` were not reached (suite fails before the UI
part on both trees). The same behaviour is covered by the new suite's 2D menu checks
(`TwoDHideImagesMenu`, `TwoDHideMaps`, `TwoDHideModels`, disabled outside Textures) on the ws-a2
library: all 4 checks pass on this branch. On ws-a2 the library holds no admitted `obg-tile`
map assets (`MapAssetIds` is empty), so the maps item check verifies the check mark and the
expected count (16026 - 0); the 3D-models item reduces the grid count and restores it.

Full logs for the runs are kept in the untracked worktree folder `q1g-work/suites/` and
`q1g-work/suites2/`. The other agent gate (`q3f-gate-honesty`) was running on this machine at
the same time and slowed the UI runs; the Play/Stop checks now read state right after the click
so the test does not depend on pumping messages while a clip plays.

## Outside the repository (temporary, removed)

`Test-DqixModelViewerControls.ps1` uses the model cache that the prepared workspace has in
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/.../VIEWER_USER_DATA/model-cache/<name>.json`
(the existing cache files are read, not changed) and creates one scratch folder
`VIEWER_USER_DATA/model-controls-<guid>` in that workspace; it removes the scratch folder
at the end. Four scratch folders left by test runs that were stopped partway were also
removed by hand after the runs. A temporary copy of the test script was placed in the master
worktree `scripts/` to take the "before" shots, and then deleted (master is clean again).
