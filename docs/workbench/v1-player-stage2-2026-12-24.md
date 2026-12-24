# Player viewer — Stage 2 real `chara_pc` animation, clip picker and looping playback (2026-12-24)

Branch `work/v1-player-anim-research`, built on top of the research report `83273805` (which is
on top of Stage 1 merge `7c7001e`). Stage 2 answers Jay's 2026-12-24 animation decisions:

1. **`chara_pc` idle from the proven clip:** `chara_mp.gp2!mp0201n.chr!stand.nsbca`
   (9 frames, 14 tracks). The byte-identical nested copy inside `chara_pc.gp2` is also
   accepted when `chara_mp.gp2` is absent. `chara_pc` no longer opens in rest pose.
2. **Looping idle playback for both rigs:** `chara_pd` loops its own `md0201m.nsbca` standing
   idle and `chara_pc` loops the `chara_mp` `stand` clip. Playback uses the model viewer's
   inspect-v3 timing (`0.25` inspection scale, 60 Hz source), smooth on/off and speed
   multipliers `0.5x / 1x / 2x / 4x / 8x`.
3. **Per-rig clip picker:** built from the game's motion-pack files. `chara_pd` offers its
   own 27 clips. `chara_pc` offers 23 clips from `chara_mp.gp2` including the proved field
   `walk` (9 frames, `mp0201ne.chr`) and static-proved battle `attack1a` (19 frames,
   `mp0201be.chr`). Every picker entry is marked `[proved]` or `[inferred]`.
4. **Fail-closed rig guards:** `chara_mp` clips have 14 tracks and are never applied to the
   21-node `chara_pd` rig; a clip with the wrong track count is rejected in the status line
   (`track count mismatch`) and the previous valid selection stays usable.
5. **Stage 1 archive-count defect fixed:** `chara_pc.gp2` is now scanned for nested `.chr`
   motion packs. The measured archive reports **26 nested packs** holding **131 NSBCA** and
   **27 BCFG** members (0 top-level NSBCA/BCFG), not "0 NSBCA, 0 BCFG".

Stage 0/1 features are kept: face and hair on both rigs, `chara_pd` `weaponR` hand attachment,
the `chara_pd`/`chara_pc` switch, In hand / On back, camera controls, and background RGB 28,32,42.

## Completed

- **Stage 2 catalog and guards** (`src/DqixDesktop/Player/DqixPlayerStage1.cs`):
  - `DqixPlayerStage2Catalog` supplies per-rig default clip names/frames (`md0201m` frame 1
    for `chara_pd`, `stand` frame 0 for `chara_pc`) and `ValidateClipForRig`. Validation
    rejects a clip whose `RigId` differs from the viewed rig (message: `never apply ... the
    bone order differs from index 4`), a track-count mismatch (`track count mismatch`), a
    duplicate track target, an untracked rig node, an out-of-range target, or a catalog frame
    count that disagrees with the NSBCA.
  - `DqixPlayerStage2Archive.ScanCharaPc` reads `chara_pc.gp2` through `DqixGpcVerifier` and
    counts both flat top-level NSBCA/BCFG members and NSBCA/BCFG members inside every nested
    `.chr` NARC. `DqixPlayerStage1Assets.Load` stores the split counts and, for the measured
    `chara_pc.gp2` SHA-256, verifies exactly 26 nested packs and 131 nested NSBCA clips.
  - `DqixPlayerStage2Loader` builds the `chara_pd` catalog from every `chara_pd.gp2` NSBCA
    paired with its same-stem BCFG (`stand`/`stand_cm` check; frame counts and chain
    counts recorded). `md0201m` is marked proved; the other 25 `md*` clips and the 8-track
    accessory clip `d_hane` are marked inferred.
  - `chara_pc` clips are built from the four `chara_mp.gp2` motion packs:
    - `mp0201n.chr` (3 clips): `stand` **proved**, `run` **proved** (trace-selected in the
      field), `attack0a` inferred.
    - `mp0201ne.chr` (7 clips): `walk` **proved** (field pack, BCFG record `walk`); `takara`,
      `hirou`, `hasigo_in`, `hasigo_loop`, `hasigo_out`, `push_loop` inferred.
    - `mp0201be.chr` (2 clips): `attack1a` **proved** (static battle proof: BACT string
      table + BCFG/NSBCA name match); `attack1b` inferred.
    - `mp0201b.chr` (11 clips): `damage`, `death`, `guard`, `slip`, `smile`, `sleep`,
      `dance`, `sidestep`, `backstep`, `sake`, `counter` all inferred.
  - Every pack, clip and archive used by the loader is pinned by SHA-256; the `chara_pc.gp2`
    nested `mp0201n.chr` and its `stand.nsbca` are checked byte-identical to the
    `chara_mp.gp2` pack/clip.
  - **Nested fallback:** when `chara_mp.gp2` is not supplied or not found beside the
    `chara_pc.gp2` archive, `DqixPlayerStage2Loader` accepts the nested `mp0201n.chr` and
    `mp0201ne.chr` packs from `chara_pc.gp2` after the same pinned SHA-256 checks. Idle
    (`stand`) and `walk` remain available; `attack1a` is absent and the status/evidence say
    so.
- **Playback and smooth sampling** (`DqixPlayerStage1.cs`, `DqixModelRaster.cs`):
  - `DqixPlayerStage2Playback` wraps relative source time at the clip loop span and uses the
    model viewer helpers: `DqixPreviewTiming.ModelSourceSeconds` (0.25 inspection scale),
    `ModelWrapTime`, `ModelQuantizeFrame`, `ModelEffectiveRate`, `ModelPlaybackDuration`.
    At 1x the 60 Hz source advances 15 frames/s; at 4x it is 60 frames/s.
  - Loop spans skip duplicated/rest boundary frames: `chara_pd` `md0201m` starts at frame 1
    with span `(8-1-1)/60 = 0.1 s` (frame 0 is the bind key, frame 7 repeats frame 1);
    `chara_pc` `stand` starts at frame 0 with span `(9-1)/60 = 0.1333 s` (frame 8 repeats
    frame 0). Other `chara_pc` clips loop from frame 0 over `(Frames-1)/60`.
  - `DqixPlayerStage1Animator.NativeLocalFramesAt` / `NativeWorldsAt` sample native bones at
    fractional frame positions: authored integer frames are verbatim; smooth mode blends
    adjacent local matrices with `DqixModelSkin.InterpolateSmooth` (row-scaled decomposition
    + shortest-arc slerp, the same method the model viewer uses); step mode holds the lower
    key.
  - `DqixModelSkin.InterpolateSmooth(Matrix3D, Matrix3D, double)` is the new public
    single-pair form of that sampler, added in
    `src/DqixDesktop/Models/DqixModelRaster.cs`.
  - Base DAE meshes are posed through `DqixPlayerStage1Animator.DaeModelClip` (a full
    multi-key 60 Hz `DqixModelClip` per mesh) and `PoseDaeSampled`, which temporarily adds
    the clip and calls the existing `DqixModelSkin.Pose(mesh, ..., smooth)` path. Rigid face,
    hair and sword parts use `NativeWorldsAt` at the same fractional frame.
- **Panel playback and picker** (`src/DqixDesktop/Player/DqixPlayerStage0Panel.cs`):
  - Added controls: clip picker `Stage0Clip` (per rig, `[proved]`/`[inferred]` labels with
    frame/track counts and member path), `Stage0PlayPause`, `Stage0SmoothMotion`,
    `Stage0Speed` (`0.5x`..`8x`), all disabled until evidence is configured.
  - Added a 16 ms WinForms timer plus stopwatch that runs only while configured, playing,
    handle-created and visible; it advances with the inspect-v3 scale and loops the selected
    clip. Smooth mode redraws every tick; stepped mode redraws when the quantized frame
    changes. Pausing freezes source time; the button text switches Play/Pause.
  - Rig switches remember the selected clip per rig (default idle on first visit);
    weapon/camera changes keep the current clip and playback state. Background canvas and
    rendered clear remain RGB 28,32,42.
  - On a rejected pick (including the 8-track `d_hane` clip on the 21-node `chara_pd` rig),
    the status line states `Clip rejected (<rig>): ... track count mismatch; clip rejected.`
    and the picker/current clip reverts to the previous valid clip. `SetClipByName` on a clip
    outside the viewed rig's catalog also fails closed with a status reason (`"walk" is not in
    the chara_pd clip catalog.`).
  - `Configure(manifests, wpnpos, pdArchive, pcArchive, charaMpArchivePath = null)` keeps
    the 4-argument overload; when no `chara_mp.gp2` argument is given it resolves
    `chara_mp.gp2` beside the other archives from the `wpnpos.bin` path
    (`.../data/data/bin/wpnpos.bin` -> `.../data/data/pack_lv5/chara_mp.gp2`).
    `DqixTextureViewer.cs` needed no edit.
  - Headless helpers added for evidence and tests: `SelectedClip`, `Stage2Clips`,
    `PlaybackPlaying`, `SmoothMotionEnabled`, `PlaybackSpeed`, `PlaybackTimeSeconds`,
    `PlaybackFrame`, `SetPlaying`, `SetPlaybackSpeed`, `SetSmoothMotion`,
    `SetClipByName`, `SetClipFrame`, `AdvanceStage0Playback`, `RenderStage0ToFile`.
  - Status line now names the clip member, mode (`Idle` or `Clip`), `[proved]`/`[inferred]`,
    frame/frames, source seconds, `Smooth`/`Stepped`, speed, `Playing`/`Paused`, loop start,
    attachment bone/world, base/head/sword parts, hair evidence, background, wpnpos hash,
    proof note, clip evidence, archive counts (`26 nested pack(s), 27 BCFG; chara_mp.gp2
    loaded` or nested fallback) and rig idle evidence.
- **Stage 1 test defect fixed and Stage 2 tests** (`scripts/Test-DqixPlayerStage0Assembly.ps1`):
  - Replaced the old Stage 1 assertion that `chara_pc` stays in rest pose with idle-source
    assertions.
  - Added synthetic GPC1+NARC fixtures and 20 Stage 2 checks (86 -> 106 checks):
    catalog defaults/pins, nested pack counting vs flat top-level counting, validation
    pass/track-mismatch/cross-rig/untracked-node, native smooth vs stepped fractional worlds,
    integer verbatim frames, two-frame 60 Hz DAE model clip, playback start/wrap/scale/speed
    and duration, and panel control defaults/items.
- **Evidence:** fresh 512x512 headless renders written to
  `C:\Users\johnn\Desktop\v1-acceptance\player-stage0-2026-12-24\` with the real `DQIX_DATA`
  manifests, `wpnpos.bin`, `chara_pd.gp2`, `chara_pc.gp2` and `chara_mp.gp2` (no window, no
  exe): overwritten `pd-hand.png`, `pd-back.png`, `pc-hand.png`, `pc-back.png`; added
  `pc-walk.png`, `pc-attack1a.png`.

## Verified

- **ROM-free test** `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File
  scripts/Test-DqixPlayerStage0Assembly.ps1`: **106 checks PASS** (Stage 0 + 1 + 2, synthetic
  fixtures only):
  - Stage 2 catalog defaults (`md0201m` frame 1; `stand` frame 0); pinned `chara_mp` source
    names/frames/counts and SHA-256 values; nested scan counts one nested `.chr` NARC as
    1 pack / 1 NSBCA / 1 BCFG with `TopClips=0`, `TotalClips=1`, and still counts flat
    members; nested pack name/data retention.
  - `ValidateClipForRig` accepts a 3-track/3-node cover; rejects a 3-track clip on a 4-node
    rig with `track count mismatch` and `3 track(s)` / `4 node(s)`; rejects a `chara_pc`
    clip on `chara_pd` with `never apply` and `bone order differs from index 4`; rejects a
    duplicate-target clip leaving a node untracked.
  - Native step holds frame 0 at position 0.5 (head at (3,0,0)); smooth slerps to
    (±2.1213, 2.1213, 0); integer frame position 0 is verbatim under smooth.
  - DAE model clip has 2 joints, 2 keys at 0 and 1/60 s, duration 1/60 s.
  - Playback: loop start frame 1; relative 0.06 s -> absolute 4.6 / frame 4; relative 0.13 s
    wraps to absolute 2.8; wall 0.12 s at 1x -> 0.03 s source, at 4x -> 0.12 s wrapped to
    0.02 s in a 0.1 s span; effective rate 15 fps at 1x and 60 fps at 4x; playback duration
    0.4 s at 1x and 0.1 s at 4x for a 0.1 s clip.
  - Fresh panel exposes `Stage0Clip`, `Stage0PlayPause`, `Stage0SmoothMotion`, `Stage0Speed`
    with smooth checked, speed 1x and 5 speed entries (`0.5x`..`8x`).
- **Full gate** `scripts/Test-DqixPublicReadiness.ps1` (run on 2026-12-24): **PASS, exit 0**.
  All 151 ROM-free readiness suites completed in 305,866 ms (~306 s);
  `Test-DqixPlayerStage0Assembly.ps1` ran in 4,906 ms with **106 checks, 0 skips**. The gate
  logged 14 skip reports from 12 skipped suites (the same baseline as Stage 1):
  `Test-DqixPreviewBackground.ps1`, `Test-DqixSymbolNativeAudit.ps1`,
  `Test-DqixFontSealedExport.ps1`, `Test-DqixMapGeometryContract.ps1` (2 reports),
  `Test-DqixGpcVerifier.ps1`, `Test-DqixObg.ps1`, `Test-DqixOverlayEvidence.ps1`,
  `Test-DqixPlayerPreviewRealSample.ps1`, `Test-DqixPlayerPreviewWorkspaceInventory.ps1`,
  `Test-DqixTextureCoverage.ps1` (2 reports), `Test-DqixTextureEvidence.ps1`, and
  `Test-DqixOptionalFonts.ps1`. A skipped suite is not a pass; local-ROM clean-room
  validation remains a separate release gate.
- **Headless real-evidence run** (worktree code, real archives, STA, no window):
  - `Configure` returned `True` in 1,759 ms; `chara_mp.gp2` loaded (`ea1d0961...`).
  - `chara_pd`: 1,385 members, 27 NSBCA, 28 BCFG; picker 27 clips (1 proved, 26 inferred).
  - `chara_pc`: 1,373 members, 0 top-level NSBCA/BCFG, 26 nested packs, 131 nested NSBCA,
    27 nested BCFG (total 131 clips, 27 BCFG); catalog 50 clips overall; picker 23 clips
    (4 proved: `stand`, `run`, `walk`, `attack1a`; 19 inferred).
  - Defaults after configure/switch: `chara_pd` `md0201m` frame 1/8, loop start 1,
    duration 0.1 s, playing; `chara_pc` `stand` from
    `chara_mp.gp2!mp0201n.chr!stand.nsbca`, frame 0/9, 14 tracks, loop start 0, duration
    0.13333 s, `[proved]`, playing when switched (paused by the headless test before
    sampling frames).
  - All six 512x512 renders returned `True`; corner pixel RGB **28,32,42** on every PNG.
  - I viewed all six PNGs: `pd-hand`/`pd-back` show the `chara_pd` idle with face, brown
    hair, navy top, blue shorts and sword in hand / hanging behind the torso; `pc-hand`/
    `pc-back` show `chara_pc` in the relaxed lowered-arm `stand` idle (not rest/T-pose) with
    face, hair and sword in hand / standing behind the torso; `pc-walk` shows the walk stride
    with the sword lowered in the hand; `pc-attack1a` shows the lunge with the sword raised
    diagonally above the head.
  - Loop check (paused, deterministic wall steps, 1x): `chara_pc` `stand` frames
    `0,1,7,0` at source times `0,0.03,0.13,0.006667` s (wrapped past 0.13333 s);
    `chara_pd` `md0201m` frames `1,2,2,3` at source times `0,0.03,0.03,0.04` s (the +0.40 s
    wall step is +0.10 s source, exactly one 0.1 s loop, wrapping 0.13 -> 0.03).
  - Smooth vs stepped at the same fractional time (`0.005 s` wall -> `0.00125 s` source,
    frame position 0.075 on `chara_pc` `stand`): both render, PNG SHA-256 values differ
    (`7567863a...` smooth vs `adf1a4d9...` stepped), so the toggle changes the sampled pose.
  - Speed check: 0.12 s wall at 1x -> 0.03 s source, frame 1; at 4x -> 0.12 s source, frame 7
    on the 9-frame `stand` clip (frame span 0.13333 s).
  - Fail-closed checks on `chara_pd`: selecting `d_hane` returned `False` with status
    `Clip rejected (chara_pd): Clip "d_hane.nsbca" has 8 track(s) but the chara_pd rig has
    21 node(s): track count mismatch; clip rejected.`; selecting `walk` returned `False`
    with `"walk" is not in the chara_pd clip catalog.`; `currentClip` stayed `md0201m` and
    a render after the rejection returned `True`.
- **Nested fallback real check** (copy of `chara_pc.gp2` in a temp directory with no
  `chara_mp.gp2`): `DqixPlayerStage1Assets.Load` returned `CharaMpLoaded=False`, idle source
  `chara_pc.gp2!mp0201n.chr!stand.nsbca` (9 frames, 14 tracks), catalog 10 `chara_pc` clips
  (`stand`, `run`, `attack0a`, `takara`, `hirou`, `walk`, `hasigo_in`, `hasigo_loop`,
  `hasigo_out`, `push_loop`), `walk` present, `attack1a` absent, and the evidence text
  states that battle `attack1a` is unavailable until `chara_mp.gp2` is provided.

## Remaining

- **Live WinForms window not viewed:** no desktop window was opened and no exe was built.
  The timer, play/pause, smooth toggle, speed combo, clip picker, rig switch and status line
  were exercised headlessly through the panel's public API and control contract, not by
  clicking in the Player Preview tab. A live UI check by Jay/Master is still needed.
- **Proof gaps recorded by the research report:** `walk` is proved as the field pack's
  `walk` BCFG record/NSBCA and its pack is loaded at runtime, but the existing trace never
  logged a `walk` selection by name. `attack1a` is proved statically from the battle script
  strings, pack hashes, BCFG/NSBCA match and 14-track target set, but no battle was traced.
  The `[proved]` labels follow the report's conclusions; runtime confirmation of those two
  selection calls remains open.
- **`chara_pd` clips are standing/menu only:** all 27 are `stand`/`stand_cm` records; there
  is no `walk`, `run`, attack or damage clip in `chara_pd.gp2`. The 27th picker entry
  `d_hane` is an 8-track accessory clip and always fails closed on the 21-node rig.
- **Fallback picker is smaller:** without `chara_mp.gp2`, `chara_pc` has 10 clips (nested
  `mp0201n` + `mp0201ne` only); the 13 clips from `mp0201be`/`mp0201b` (including
  `attack1a` and `attack1b`) require `chara_mp.gp2`.
- **Stage 1 limits kept:** one traced face (`f004`), one hair (`h030c`), the default base
  and sword; no headgear switch; hair uses palette 0; face/hair-to-`head` attachment and
  wpnpos back/hand semantics remain inferred.
- **No clip blending:** switching clips or rigs restarts the new clip at its loop start
  (frame 0 or 1), with no cross-fade between clips.

## Measurements

- **Archives / counts (real USA workspace, measured in the evidence run):**
  - `chara_pd.gp2`: 1,385 members, 27 NSBCA, 28 BCFG; SHA-256
    `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`.
  - `chara_pc.gp2`: 1,373 members, 0 top-level NSBCA, 0 top-level BCFG, **26 nested `.chr`
    packs**, **131 nested NSBCA**, **27 nested BCFG**, total 131 NSBCA / 27 BCFG; SHA-256
    `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`.
  - `chara_mp.gp2`: SHA-256
    `ea1d09612b462d85e4b1cf3162aae7be1c42b74e642e1776fa391998ae956437`; 137 members;
    4 packs loaded for the picker (`mp0201n.chr`, `mp0201ne.chr`, `mp0201be.chr`,
    `mp0201b.chr`).
  - Loader catalog: 50 clips total = 27 `chara_pd` + 23 `chara_pc`.
- **Idle clips:**
  - `chara_pc` `stand`: `chara_mp.gp2!mp0201n.chr!stand.nsbca`, 712 bytes, 9 frames,
    14 tracks (targets 0..13), SHA-256
    `ebc79fec2acdd3c9c29218fd205da5bc4e72736295040ee3adbbbe72438c31c7`, BCFG record
    `stand:1:9:0.1`; loop start 0, duration 8/60 = 0.133333 s, speed-1x wall loop 0.533333 s.
  - `chara_pd` `md0201m`: `chara_pd.gp2!md0201m.nsbca`, 1,812 bytes, 8 frames, 21 tracks
    (targets 0..20), SHA-256
    `e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a`, BCFG names
    `stand, stand_cm`; loop start 1, duration 6/60 = 0.1 s, speed-1x wall loop 0.4 s.
  - Other proved `chara_pc` clips: `run` 13f/14t (`169480a4...`), `walk` 9f/14t
    (`9cd8fad8...`, `mp0201ne.chr`), `attack1a` 19f/14t (`e2b3bb0c...`, `mp0201be.chr`).
  - `d_hane`: 14 frames, 8 tracks, inferred accessory; selecting on `chara_pd` fails
    closed (8 tracks vs 21 nodes).
- **Picker labels and proof counts:** `chara_pd` = 27 clips (1 proved `md0201m`, 26
  inferred: 25 other `md*` + `d_hane`); `chara_pc` = 23 clips (4 proved `stand`, `run`,
  `walk`, `attack1a`; 19 inferred: `attack0a`, 6 `ne` clips, `attack1b`, 11 `mp0201b`
  reaction clips).
- **Playback math:** 60 Hz source, inspect-v3 0.25 scale; effective rate 15 fps at 1x,
  30 fps at 2x, 60 fps at 4x, 120 fps at 8x; 0.12 s wall advances 0.03 s source at 1x and
  0.12 s at 4x. `chara_pc` `stand` loop frames observed `0 -> 1 -> 7 -> 0` at times
  `0 -> 0.03 -> 0.13 -> 0.006667` s; `chara_pd` `md0201m` frames observed
  `1 -> 2 -> 2 -> 3` at times `0 -> 0.03 -> 0.03 -> 0.04` s.
- **Smooth vs step:** at t = 0.00125 s source on `chara_pc` `stand`, smooth render SHA-256
  `7567863a1c034adc12fff25869e4d98234cdae67aaa0cbf6d2a958186895dc41`, stepped render
  SHA-256 `adf1a4d9d8c244d6a55bb350e37debe8d05805309e93eca1fb208309aae113e2` (differ).
- **Headless timings:** `Configure` 1,759 ms including pinned archive verification, cache
  load and hair NSBTX decode; 512x512 render ~23-34 ms in the earlier warm-cache run.
- **Acceptance PNGs** in `C:\Users\johnn\Desktop\v1-acceptance\player-stage0-2026-12-24\`
  (all 512x512, corner RGB 28,32,42):

  | File | View / clip | Frame | Attachment bone and world origin | Parts (base/head/sword) | Bytes | SHA-256 |
  |---|---|---|---|---|---|---|
  | `pd-hand.png` | `chara_pd` Idle, `md0201m` `[proved]` | 2/8 | `weaponR` (-4.54, 8.03, 0.47) | 6 (3/2/1) | 16,292 | `6efd42d97cb351a33568098e2ef660e99ef32d5b0a7117446cea392fb333819a` |
  | `pd-back.png` | `chara_pd` Idle, `md0201m` `[proved]`, On back | 2/8 | `chest` (-5.97, 13.47, -2.96) | 6 (3/2/1) | 16,163 | `b80ed2341debb07c31af44e655db589cdf1e35cd198224ba853eac987211940d` |
  | `pc-hand.png` | `chara_pc` Idle, `stand` `[proved]` | 4/9 | `arm1R` (-3.86, 8.03, -0.16) | 7 (4/2/1) | 12,293 | `9d573e5df6a83d9d544c39f51bd886854de8ed4c830089dc63e7fb8df5d2758f` |
  | `pc-back.png` | `chara_pc` Idle, `stand` `[proved]`, On back | 4/9 | `chest` (-6.69, 12.00, -1.41) | 7 (4/2/1) | 13,503 | `efe138f471b93c82c8671e14b17233f80591166afe23b72be6a2aa28a1a64848` |
  | `pc-walk.png` | `chara_pc` `walk` `[proved]` | 4/9 | `arm1R` (-3.08, 8.06, 2.90) | 7 (4/2/1) | 11,775 | `998bd8f5c6190cac5c64be44e21de100e1c458c81f452621ad0158efb8c792df` |
  | `pc-attack1a.png` | `chara_pc` `attack1a` `[proved]` | 9/19 | `arm1R` (-2.75, 22.45, 0.04) | 7 (4/2/1) | 9,447 | `33cec1737b718ecfab52dc99d79607e79574a2bf4026c3f8d2bdf344ed2e1a2a` |

- **Rejection status lines (real run):**
  - `Clip rejected (chara_pd): Clip "d_hane.nsbca" has 8 track(s) but the chara_pd rig has
    21 node(s): track count mismatch; clip rejected.`
  - `Clip rejected (chara_pd): "walk" is not in the chara_pd clip catalog.`
- **Assembly test:** 86 -> **106** checks (20 new Stage 2 checks), ROM-free synthetic
  fixtures only.

## Defects

- **Stage 1 `chara_pc` rest-pose defect is fixed.** The old top-level-only check was wrong;
  `chara_pc.gp2` carries 26 nested motion packs with 131 NSBCA clips, and `chara_pc` now
  opens on `stand` idle from `chara_mp.gp2` (or the byte-identical nested copy).
- **`d_hane` picker entry cannot play on `chara_pd`:** it is an 8-track accessory clip
  included to show all 27 `chara_pd.gp2` NSBCA clips; selecting it is rejected with the
  track-count message and the previous clip stays active. Remapping it onto a sub-rig is not
  implemented.
- **Live UI not viewed:** the WinForms timer/redraw loop, clip combo layout and live status
  line performance were not visually checked on Jay's desktop (no window/exe per the task).
  Smooth mode redraws and rebuilds the status text on every tick (~16 ms timer, ~25-35 ms
  render measured headlessly); if live playback on a slow machine needs it, status updates
  and render frequency can be throttled separately.
- **Proof gaps:** no runtime battle trace for `attack1a`, and the existing trace did not log
  a `walk` selection by name. The `[proved]` labels reflect static/data proof per the
  research report, not a direct runtime selection log for those two clips.
- **No `chara_pd` field/battle clips exist in its archive;** only standing/menu clips are
  offered. `chara_pc` clips are not remapped onto `chara_pd` (guarded fail-closed).
- Stage 0/1 caveats remain: inferred `wpnpos` back/hand semantics, inferred face/hair
  attachment to bone `head`, hair palette 0 only, no headgear switch, 233 items without a
  model and shields absent from `wpnpos.bin`.

## Integration

- **Modified runtime files (no new runtime files, no registration edits):**
  - `src/DqixDesktop/Player/DqixPlayerStage1.cs` — Stage 2 clip catalog, nested-pack scan,
    loader, playback helpers, fractional native sampling and 60 Hz DAE clip sampling.
  - `src/DqixDesktop/Player/DqixPlayerStage0Panel.cs` — clip picker, play/pause, smooth
    toggle, speed control, timer playback, per-rig clip memory, headless helpers and status.
  - `src/DqixDesktop/Models/DqixModelRaster.cs` — public
    `DqixModelSkin.InterpolateSmooth` used by native bone smoothing.
  - `src/DqixDesktop/DqixTextureViewer.cs`, `src/DqixDesktop/DqixModelResources.cs` and the
    registration lists are unchanged; helper-port-drift baseline is not refreshed.
- **Test/doc edits:** `scripts/Test-DqixPlayerStage0Assembly.ps1` (106 checks) and
  `docs/workbench/v1-player-stage2-2026-12-24.md`. `tests/registry.json` entry is unchanged.
- **Evidence folder:** six fresh PNGs in
  `C:\Users\johnn\Desktop\v1-acceptance\player-stage0-2026-12-24\`; no ROM-derived file is
  committed.
- **Branch:** commit on `work/v1-player-anim-research` on top of `83273805`; pushed to
  `gitlab-dqix` without merging. Master merges.

## Next action

- Jay/Master: review the four updated default renders and the new `pc-walk.png` /
  `pc-attack1a.png` in the evidence folder, then merge `work/v1-player-anim-research` to
  build the next test exe and check live idle playback in the Player Preview tab.
- Optional follow-ups: runtime trace of a player battle to confirm `attack1a` selection, a
  runtime walk trace to confirm `walk` by name, a sub-rig remap for `d_hane` if accessory
  motion is wanted, and status/render throttling in smooth live playback if needed.

## Blockers

- None for Stage 2 as scoped. The live app window was intentionally not opened and no exe
  was built, so visual/UI acceptance on Jay's desktop is the remaining external check.
  Runtime trace gaps for `walk` selection and battle `attack1a` remain open evidence limits.
