# Player viewer — Stage 1 head parts, idle pose and viewer background (2026-12-24)

Branch `work/v1-player-stage0`, commit on top of Stage 0 `c433b07` (base `5707c73`).
Stage 1 answers Jay's 2026-12-24 decisions on the Stage 0 renders:

1. **Head parts:** real head/face and hair parts added to the dressed base on both rigs.
2. **Sword in hand:** `chara_pd` keeps native `weaponR`; `chara_pc` keeps its Stage 0 wpnpos
   `arm1R` placement (the `pc-hand.png` Jay preferred).
3. **Default view:** `chara_pd` opens at its own standing idle clip (`md0201m.nsbca`,
   frame 1) for both In hand and On back; `chara_pc` stays in rest pose because its
   archive has no animation source.
4. **Background:** RGB **28,32,42**, the default background the other Asset Explorer
   preview viewers use (`DqixPlayerPreviewRenderAdapter.RenderRestPose` default).

Stage 0 features are kept: rig switch, In hand / On back switch, orbit and zoom
controls, blank background clear.

## Completed

- **Head parts on both rigs** (`src/DqixDesktop/Player/DqixPlayerStage1.cs`,
  `DqixPlayerStage1Catalog`):
  - `chara_pd`: face **`d_f004.nsbmd`** + hair **`d_h030c.nsbmd`** with hair texture
    **`d_h030a.nsbtx`** (texture `d_h030a_00`, 64×64, NSBTX format 3, 1 palette).
  - `chara_pc`: face **`p_f004.nsbmd`** + hair **`p_h030c.nsbmd`** with hair texture
    **`p_h030a.nsbtx`** (texture `p_h030a_00`, 32×32, NSBTX format 3, 1 palette).
  - Both parts are one-bone meshes placed on the rig's native **`head`** bone.
  - **Part identity evidence:** the converter manifests carry family counts with exact
    `d_`/`p_` pairs: `f` (face) 24 pairs, `h` (hair) 121 pairs, `m` (headgear) 142 pairs;
    the archive family rules and the research wiki assign `f` = faces, `h` = hair,
    `m` = headgear. The cold-start runtime batch trace (frame 1659) loaded `d_f004`,
    `d_h030c`, `d_h030a.nsbtx` and `d_m304` with the dressed figure. `d_f004`/`p_f004`
    is a one-bone head shell modelled around the head origin (pd bounds x −3.16..3.16,
    y −0.93..3.69, z −2.98..2.60); `d_h030c`/`p_h030c` is the hair shell on top
    (pd bounds x −3.46..3.46, y −0.72..4.19, z −3.96..2.91, material `d_h030a_00`).
  - **Inferred:** attaching these rigid one-bone parts to the native `head` bone is
    INFERRED from their head-local bounds and the wiki's "head attachment INFERRED" note;
    no bone name is stored in the converted DAE for these parts. Their own material and
    texture names (f/h families, NSBTX texture names) are ROM data.
  - **Headgear excluded:** the same cold-start batch also loaded `d_m304`/`p_m304`
    (family `m`, a tall pink/green/gold hat, pd bounds y −0.15..13.41, 290 verts both
    parts). It is headgear, not head/face/hair, and it hides the hair; it was rendered
    in a trial and is left out of the default Stage 1 assembly. Its identity as a hat is
    from the `m` family rule and its shape; it is not part of the requested head/face/hair
    set.
- **Idle pose on `chara_pd`** (`DqixPlayerStage1Assets`, `DqixPlayerStage1Animator`):
  - Extract and SHA-256 verify `md0201m.nsbca` (`e289faba90c994e4b02050749f4e8b86
    34e46736097043295081e2248e2a013a`, 1,812 bytes, 8 frames, 21 tracks targeting
    bones 0..20) and `md0201m.bcfg` (`10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b
    59cc47f078540e4c`, clip names `stand, stand_cm`) from `chara_pd.gp2`.
  - Frame 0 is the rest/bind key (all rotation entries are the identity pivot); frames
    1..6 sway and frame 7 repeats frame 1. **Default frame = 1.**
  - Base meshes are posed by mapping each DAE joint to its native rig bone name (DAE
    joint node `name` attribute: `root, waist, chest, arm1L/R, arm2L/R, arm3L/R, head`
    and `root, waist, leg1-3L/R`) and evaluating the clip's track for that bone over the
    DAE rest transform, then skinning through the existing `DqixModelSkin.Pose` path.
  - Rigid parts (head face/hair, sword) use the animated native bone world matrices
    (`head`, `weaponR` or `chest`) at the same frame.
  - Status line for `chara_pd` names the clip member, frame 1/8, clip name `stand`, and
    the head/weapon bone worlds.
- **`chara_pc` stays in rest pose:** measured `chara_pc.gp2` has 1,373 members,
  **0 `.nsbca` and 0 `.bcfg`** (Stage 1 `Load` fails closed if that ever changes). The
  panel status says "Rest pose (chara_pc.gp2 carries 0 NSBCA, 0 BCFG)" and the pose
  note says no proven `chara_pc` idle clip exists. Stage 1 did not find a proven idle
  source for `chara_pc`.
- **Viewer background:** `DqixPlayerStage0Panel.BackgroundR/G/B` changed from
  245/245/245 to public constants   **28/32/42** and the
  canvas BackColor, render clear colour and status text all use them.
- **Corrected NSBCA matrix expansion** (`src/DqixDesktop/DqixModelResources.cs`, shared
  `DqixNsbca.Matrices`, used by the existing clip export and Stage 1):
  - Pivot entry (`flags`, `a`, `sigma`, 1.12.4 fixed): `c = ±sigma` (flag `0x20` negates)
    and `d = ±a` (flag `0x40` negates); the old code had `c = ±a`, `d = ±sigma`. Matches
    decomp `NSBXX.h` `PivotMatrix` / `GetMatrixFromIndex`
    (`dqix-decomp/src/Combat/Main/020b8cf4.cpp`, `include/Graphics/NSBXX/NSBXX.h`).
  - Basis entry: five **signed** int16 words holding 13-bit 1.0.12 values. Rows 0 and 1
    take entries `[0][0], [0][1], [0][2], [1][0], [1][1]` from `data[0..4] >> 3`; the
    sixth entry `[1][2]` packs the five low 3-bit groups (`data[4]` first, then
    `data[0..3]`) as a signed 13-bit value; row 2 is the cross product of rows 0 and 1.
  - Verified on the real `md0201m.nsbca`: all pivot/basis matrices in frames 0..7 are
    orthonormal with determinant ≈ +1; frame 1 pose gives head world (−0.63, 16.98, 0.49),
    `arm2R` (−3.55, 10.94, −1.83), `weaponR` (−4.55, 8.08, 0.23), against rest worlds
    head (0, 17.12, 0.00) and `weaponR` (−10.33, 14.07, −0.39). The render shows the
    arms lowered in the natural standing idle pose.
- **Corrected NSBTX palette base** (`DqixModelResources.cs`, `ReadPalettes` and its caller
  `ReadTex0`): palette dictionary record offsets are 8-byte units from the palette data
  block (`TEX0 + paletteBlock`, TEX0+0x38), not from the TEX0 header. Real
  `d_h030a.nsbtx` has its first palette record = 0 with the palette block at TEX0+0x890;
  the old base (`TEX0 + 0`) decoded TEX0 header bytes as colours (black/red/green noise
  on the hair). With the fix the palette decodes the brown gradient `0443 0443 0864 ...
  2D8F` (RGB 24,16,8 → 120,96,88) and the hair renders brown. The synthetic BTX fixture
  in `Test-DqixModelAutoLoad.ps1` was updated to record offset 0 at the block base.
- **Hair NSBTX binding:** `DqixPlayerStage1HairTextureLoader` decodes palette 0 through
  `DqixNsbtxBankCache` (SHA-256 verified member), writes the PNG under the temp cache
  (`%TEMP%/dqix-player-stage1/<sha16>/<texture>.png`), and binds it to the hair part whose
  material name equals the texture name; a mismatch fails closed.
- **Stage 1 composition** (`DqixPlayerStage1Composer`): merges base parts (unchanged in
  posed space), head parts transformed by the head bone world, and the weapon transformed
  by the attachment bone world, keeping the Stage 0 hand/back rules. Head parts stay on
  the `head` bone (pd frame 1 world origin (−0.63, 16.98, 0.49); pc rest (0, 17.12, 0)).
- **Panel / viewer wiring:** `DqixPlayerStage0Panel.Configure(manifests, wpnpos,
  pdArchive, pcArchive)` verifies the archive SHA-256 against the manifests, loads the
  idle clip/BCFG and both hair banks, and fails closed on missing evidence. The 2-argument
  `Configure` still exists and now delegates to the 4-argument one (so the old panel
  fail-closed contract stays). `DqixTextureViewer.EnsurePlayerPreviewEvidenceLoaded`
  finds `chara_pd.gp2` / `chara_pc.gp2` in the workspace and passes them; the panel also
  derives them from the wpnpos path (`.../data/data/bin/wpnpos.bin` →
  `.../data/data/pack_lv5/chara_*.gp2`) when not supplied. `LastComposition` now exposes
  `DqixPlayerStage1Composition`; `Stage1Assets` exposes the loaded evidence.
- **Registration:** `src/DqixDesktop/Player/DqixPlayerStage1.cs` added to
  `scripts/CompileAll2.ps1`, `scripts/DqixHostCompile.ps1`,
  `scripts/DqixPreparationStages.ps1` application list, `scripts/DqixTestClosure.ps1`,
  `scripts/Initialize-DqixSymbolsHelpers.ps1`, `scripts/Initialize-DqixViewerStartup.ps1`,
  `src/DqixDesktop/Preparation/ApplicationFiles.cs`, `data/dqix-release-files.json`,
  `data/dqix-file-owners.json` (owner A3). `tests/workbench/helper-port-drift.json`
  refreshed with `Test-DqixHelperDrift.ps1 -EmitBaseline` for the `DqixModelResources.cs`
  and `DqixTextureViewer.cs` edits.
- **Tests / specs:** `scripts/Test-DqixPlayerStage0Assembly.ps1` extended from 52 to 86
  ROM-free checks; `tests/registry.json` entry stays `rom-free`, `Gate: true`, PASS
  2026-12-24. `docs/specs/nsbca.md` matrix rules and `docs/specs/nsbtx.md` palette rule
  updated to match the code and the measured ROM members.

## Verified

- **Headless real-evidence render** (worktree code, `DQIX_DATA` manifests, workspace
  `wpnpos.bin`, `chara_pd.gp2`, `chara_pc.gp2`; no app window): configured the panel and
  rendered all four selections at 512×512 into
  `C:\Users\johnn\Desktop\v1-acceptance\player-stage0-2026-12-24\` (Stage 0 files
  overwritten with the new default view):
  - `pd-hand.png` — `chara_pd`, **Idle** `md0201m.nsbca` frame 1/8, In hand → bone
    `weaponR`, sword origin (−4.55, 8.08, 0.23), 3 base + 2 head + 1 weapon = 6 parts.
  - `pd-back.png` — `chara_pd`, **Idle** `md0201m.nsbca` frame 1/8, On back → bone
    `chest`, sword origin (−5.87, 13.54, −3.25), 6 parts; blade vertical behind torso.
  - `pc-hand.png` — `chara_pc`, **Rest**, In hand → wpnpos `arm1R`, sword origin
    (−8.21, 13.09, −0.50), 4 base + 2 head + 1 weapon = 7 parts (placement identical to
    Stage 0 `pc-hand.png`).
  - `pc-back.png` — `chara_pc`, **Rest**, On back → bone `chest`, sword origin
    (−6.37, 11.99, −1.31), 7 parts.
  - Corner pixel of all four PNGs is **RGB 28,32,42**. I viewed the four PNGs: `pd-hand`
    shows the standing idle pose (arms lowered, sword in the right hand), a full face
    with eyes/brows and brown hair, navy top and blue shorts; `pd-back` shows the same
    idle pose with the sword hanging down behind the torso; `pc-hand`/`pc-back` show the
    rest T-pose with face, hair and the unchanged Stage 0 weapon placement.
- **ROM-free test** `scripts/Test-DqixPlayerStage0Assembly.ps1`: **86 checks PASS**
  (62 Stage 0 + 24 Stage 1): background constants 28/32/42; head catalog (face + hair on
  both rigs, bone `head`, attachment inferred, no headgear); idle/rest pose rules and
  status note; synthetic BCA0 pivot expansion (flags 0x24 → WPF rows [0,0,1; 0,1,0;−1,0,0]),
  signed 13-bit basis identity and 45° basis, orthonormal checks; DAE joint-name parsing
  and fail-closed cases; native rig self-parent root, animated child worlds, bad-parent
  fail-closed; DAE rest decomposition of the quantized leg rotation, DAE local/world
  frames and pose clip, missing-joint/mismatch fail-closed; hair NSBTX binding
  success/failure; Stage 1 composition counts, head world transform, `weaponR` origin and
  no-head failure.
- **Focused suites PASS** in the worktree: `Test-DqixModelAutoLoad.ps1` (272 checks;
  includes the updated palette fixture and real palette-base fix),
  `Test-DqixNsbcaClipExport.ps1` (27 BCA0 clip checks),
  `Test-DqixFileOwnership.ps1` (300 checks; 287 production files),
  `Test-DqixViewerStartup.ps1` (60 assertions), `Test-DqixTestRegistry.ps1` (3,277
  checks; 286 scripts, 14 drivers, 151 gate suites, 5 unverified),
  `Test-DqixHelperDrift.ps1` (65 checks; 6 helper files).
  `Test-DqixGltfExport.ps1` is classified `real-checkpoint`, `Gate: false`; it refused
  to start because the optional `scripts/TEXTURE_EFFECTS` fixture is not in this clean
  worktree, and is not part of the gate.
- **Full gate** `scripts/Test-DqixPublicReadiness.ps1`: **PASS, exit 0** — all 151 ROM-free
  readiness suites completed in 393 s; `Test-DqixPlayerStage0Assembly.ps1` ran with 0 skips
  in 5.7 s. The gate logged **14 skip reports from 12 skipped suites** (not passes, same
  suites as the Stage 0 baseline): `Test-DqixFontSealedExport.ps1`,
  `Test-DqixGpcVerifier.ps1`, `Test-DqixMapGeometryContract.ps1`, `Test-DqixObg.ps1`,
  `Test-DqixOptionalFonts.ps1`, `Test-DqixOverlayEvidence.ps1`,
  `Test-DqixPlayerPreviewRealSample.ps1`, `Test-DqixPlayerPreviewWorkspaceInventory.ps1`,
  `Test-DqixPreviewBackground.ps1`, `Test-DqixSymbolNativeAudit.ps1`,
  `Test-DqixTextureCoverage.ps1`, `Test-DqixTextureEvidence.ps1`.

## Remaining

- **`chara_pc` rest pose:** `chara_pc.gp2` has no NSBCA/BCFG members; no proven idle clip
  exists in that archive. It stays T-posed until a proven source is found.
- **Headgear:** the traced cold-start hat `d_m304`/`p_m304` is not shown. If Jay wants the
  hat (or a headgear switch) it can be added as an option; it hides the hair.
- **Only the traced cold-start defaults:** the viewer shows one face (`f004`), one hair
  (`h030c`) and the Stage 0 base/sword. Other `f`/`h` members and the equipment inventory
  are not selectable yet.
- **Idle is a single frame (frame 1), not playback.** The viewer samples the standing
  clip's idle key; no timer/animation loop was added.
- **App window not viewed:** no WinForms window was opened on the desktop and no exe was
  built; the panel was exercised headlessly and through the browser host contract. The
  full status line was checked as text from the headless run, not inside the live UI.
- **Stage 0 limits unchanged:** 233 items without a model, shields absent from
  `wpnpos.bin`, inferred wpnpos back/hand semantics, inferred head attachment.

## Measurements

- **Head parts:**
  - `d_f004.nsbmd` / `p_f004.nsbmd`: 24 exact `d_`/`p_` pairs (`f` family); one-bone head
    shell; pd bounds x −3.16..3.16, y −0.93..3.69, z −2.98..2.60; pc bounds x −3.12..3.14,
    y −0.32..4.00, z −1.41..2.43; DAE image `d_f004_03.png` / `p_f004_00.png`.
  - `d_h030c.nsbmd` / `p_h030c.nsbmd`: 121 exact pairs (`h` family); pd 120 verts, bounds
    x −3.46..3.46, y −0.72..4.19, z −3.96..2.91; pc 44 verts, bounds x −3.34..3.34,
    y 0.08..4.35, z −3.96..2.52; material `d_h030a_00` / `p_h030a_00`.
  - Hair banks: `d_h030a.nsbtx` 2,244 bytes, SHA-256
    `f4efd9bee9ade13402096602886b9bbc0d506d524571b0e1a8684163dc5860bb`, texture
    `d_h030a_00` 64×64 format 3, palette `d_h030a_00_pl` (16 entries, block at TEX0+0x890,
    record offset 0); `p_h030a.nsbtx` 708 bytes, SHA-256
    `a840289651427ad25209938e72dc4d149e29b7fb730a369dea1330b8a2de8f65`, texture
    `p_h030a_00` 32×32, 1 palette.
  - Excluded headgear (traced, not shown): `d_m304.nsbmd` / `p_m304.nsbmd`, 142 pairs
    (`m` family), pd 290 verts in 2 parts bounds x −6.0..6.0, y −0.15..13.41,
    z −6.5..5.9 (pc 73 verts, y −0.14..15.06).
- **Idle clip:** `md0201m.nsbca` SHA-256
  `e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a`, 1,812 bytes,
  8 frames, 21 tracks (targets 0..20), pivot/basis matrices orthonormal (det ≈ +1) frames
  0..7; `md0201m.bcfg` SHA-256
  `10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c`, 96 bytes, names
  `stand, stand_cm`; default frame 1, 60 Hz assumed.
- **Pose at frame 1 (chara_pd):** rest vs idle bone worlds: head (0, 17.12, 0.00) →
  (−0.63, 16.98, 0.49); `arm2R` → (−3.55, 10.94, −1.83); `weaponR` (−10.33, 14.07, −0.39)
  → (−4.55, 8.08, 0.23); `chest` world at frame 1 gives back sword origin
  (−5.87, 13.54, −3.25).
- **Archives:** `chara_pd.gp2` 1,385 members, 27 `.nsbca`, 28 `.bcfg`, SHA-256
  `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`; `chara_pc.gp2`
  1,373 members, 0 `.nsbca`, 0 `.bcfg`, SHA-256
  `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`.
- **Background:** viewer default 28,32,42; all acceptance PNG corners read 28,32,42.
- **Acceptance PNGs** (`C:\Users\johnn\Desktop\v1-acceptance\player-stage0-2026-12-24\`,
  512×512, overwritten Stage 0 names):

  | File | Mode | Parts (base/head/weapon) | Bytes | SHA-256 |
  |---|---|---|---|---|
  | `pd-hand.png` | Idle frame 1/8, `weaponR` (−4.55, 8.08, 0.23) | 6 (3/2/1) | 16,293 | `9c3b20da455b331c361591a289e4882262f17a8d208932e2a9fbb9149a56a87d` |
  | `pd-back.png` | Idle frame 1/8, `chest` (−5.87, 13.54, −3.25) | 6 (3/2/1) | 16,223 | `c2227ec0ab388b14f75ef1ca7eba03aa87a946df0c9294f3b205dcc25119549d` |
  | `pc-hand.png` | Rest, `arm1R` (−8.21, 13.09, −0.50) | 7 (4/2/1) | 8,658 | `99cf8caef8cc3b79e7fe7d3d9530fa9fbc9ab7c5ec15d3966fb4086c24fdb150` |
  | `pc-back.png` | Rest, `chest` (−6.37, 11.99, −1.31) | 7 (4/2/1) | 11,247 | `e14c8372d16f0f8bbe89552567ce72b05ee71df844a4b9c6b6d9110c7c85d00b` |

- **Synthetic NSBCA check example:** flags 0x24, shape 4, a=0, sigma=4096 → row-major
  `[0,0,-1; 0,1,0; 1,0,0]`, orthonormal; basis 45° identity/45° decode = 4095/4096 =
  0.999756 and 2896/4096 = 0.707031 (row 2 cross product 0.999786).
- **Assembly test:** 86 checks (was 52), ROM-free synthetic fixtures only.

## Defects

- `chara_pc` remains in rest pose (no NSBCA/BCFG in `chara_pc.gp2`); this is measured,
  not a render failure.
- The traced cold-start headgear `d_m304` is excluded; if Jay expected the hat from the
  cold-start set, it is not in the default render.
- Face/hair attachment to bone `head` is inferred (not stored in DAE); the parts share
  the head origin with the base neck but no explicit joint binding exists in the DAE.
- Hair uses palette 0 of the one palette in each bank (the only palette present); no
  hair colour variants.
- `pd-back` sword hangs behind the torso and is mostly edge-on from the default camera;
  it follows the animated `chest` bone at idle frame 1.
- `Test-DqixGltfExport.ps1` (non-gate real-checkpoint suite) could not run here because
  its `scripts/TEXTURE_EFFECTS` fixture is not present in this clean worktree; it was
  already outside the gate before Stage 1.
- The full WinForms UI (status line, rig/weapon switches, orbit/zoom in the real
  Player Preview tab) was not opened or viewed on the desktop; only headless renders
  and the hosted-panel contract were exercised.
- Stage 0 caveats remain: inferred wpnpos back/hand order, `chara_pd` uses `weaponR`
  instead of wpnpos `arm1R`, 233 items have no model, shields not attached.

## Integration

- **New runtime file:** `src/DqixDesktop/Player/DqixPlayerStage1.cs`.
- **Modified runtime files:** `src/DqixDesktop/Player/DqixPlayerStage0Panel.cs`,
  `src/DqixDesktop/DqixModelResources.cs` (NSBCA matrix expansion fix and NSBTX palette
  base fix), `src/DqixDesktop/DqixTextureViewer.cs` (passes both `chara_*.gp2` paths).
- **Registration edits:** `scripts/CompileAll2.ps1`, `scripts/DqixHostCompile.ps1`,
  `scripts/DqixPreparationStages.ps1`, `scripts/DqixTestClosure.ps1`,
  `scripts/Initialize-DqixSymbolsHelpers.ps1`, `scripts/Initialize-DqixViewerStartup.ps1`,
  `src/DqixDesktop/Preparation/ApplicationFiles.cs`, `data/dqix-release-files.json`,
  `data/dqix-file-owners.json`, `tests/workbench/helper-port-drift.json`.
- **Test/spec/doc edits:** `scripts/Test-DqixPlayerStage0Assembly.ps1` (86 checks),
  `scripts/Test-DqixModelAutoLoad.ps1` (synthetic BTX palette record offset 0),
  `docs/specs/nsbca.md`, `docs/specs/nsbtx.md`,
  `docs/workbench/v1-player-stage1-2026-12-24.md`.
- **Not merged:** commits stay on `work/v1-player-stage0` on top of `c433b07`; Master
  merges. No exe build was made. `gitlab-dqix` `work/v1-player-stage0` is updated after
  the commit.

## Next action

- Jay/Master: review the four fresh renders in
  `C:\Users\johnn\Desktop\v1-acceptance\player-stage0-2026-12-24\`, then merge
  `work/v1-player-stage0` to build the next test exe.
- Optional Stage 2 candidates: add an optional headgear slot (`d_m304`/`p_m304`),
  per-item face/hair selection from the equipment inventory, real-time idle clip
  playback instead of a single idle frame, and a proven idle clip for `chara_pc` if one
  is found outside `chara_pc.gp2`.

## Blockers

- None for Stage 1 as scoped. Open product choices for later: keep the hat off by
  default (current) or expose a headgear switch; accept `chara_pc` staying in rest pose
  until a proven clip exists; decide when to move from the single sampled idle frame to
  animation playback.
