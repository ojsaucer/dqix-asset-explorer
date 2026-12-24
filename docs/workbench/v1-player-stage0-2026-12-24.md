# Player viewer — Stage 0 assembled preview (2026-12-24)

Branch `work/v1-player-stage0`, based on `release/v1.0-integration` head `5707c73` (rebased from `f6977af`; the newer base only changes preview playback timing).
Research input: `docs/workbench/v1-player-assembly-research-2026-12-23.md`
(branch `work/v1-player-assembly-research`, `0f73cb5`).

Stage 0 shows a dressed base body from the `chara_pd` archive with the Rusty Sword
(`d_w024`) attached, a switch for the sword in the hand or on the back, and a switch
between the `chara_pd` and matching `chara_pc` sets. All bone names, offsets and turns
come from USA ROM evidence.

## Completed

- **Stage 0 core** (`src/DqixDesktop/Player/DqixPlayerStage0.cs`):
  - `DqixWeaponPositionTable`: parses `wpnpos.bin` (832 bytes, 12 kind records × 2
    placements, 68-byte records at `16 + 68*r`, 8-byte tag-100 prefix
    `64 00 0f a5 aa a9 2a ff`, 15 little-endian dwords). `LoadVerified` requires the
    pinned USA SHA-256 `7215342746f9915c12d27bb78bcf08a1ab57655a54867fcd54cf37ab948c183d`.
    The seven slot names come from `FillNameBytes02053e10` (USA ARM9 strings
    `0x020f048a..0x020f04ad`): `head, waist, chest, arm1L, arm1R, leg1L, leg1R`.
  - `DqixNativeBoneRig`: reads the native NSBMD node table through the existing
    `DqixNsbmd.Read` and composes rest-pose world matrices (`DqixNativeBoneRig.FromModel`).
    This is needed because the converted DAEs keep only skin-weighted joints and rename
    them `joint0..N`; `d_b090.dae` has 8 joints and no `arm3R`/`weaponR`, while the native
    `d_b090.nsbmd` has all 21 named nodes.
  - `DqixPlayerStage0Catalog`, `DqixPlayerStage0Attachments`, `DqixPlayerStage0Composer`:
    base sets, hand/back attachment rules, and rest-pose mesh composition.
  - `DqixPlayerStage0Pairs`: exact member pairing `d_<rest>` ↔ `p_<rest>` only when both
    members exist.
- **Stage 0 panel** (`src/DqixDesktop/Player/DqixPlayerStage0Panel.cs`):
  - `DqixPlayerStage0Sources` loads the two v2 converter manifests, keeps each member's
    hash, DAE path and native NSBMD member path (with manifest-relative fallback), resolves
    meshes through the existing `DqixExplicitMeshProvider`, and verifies the native member
    SHA-256 against the manifest before reading the rig.
  - Binds the converter-declared co-located PNG when the material name differs from the
    image name (`p_a090_00` material → `p_a000_00.png` arms texture on `chara_pc`).
  - UI: `Stage0Rig` switch (`chara_pd` / `chara_pc`), `Stage0WeaponPosition` switch
    (`In hand` / `On back`), Render, orbit/zoom controls, `Stage0Canvas`,
    `Stage0CameraState`, `Stage0Status`. It never opens a dialog on load.
- **Reference adapter** (`src/DqixDesktop/Player/DqixPlayerPreviewRenderAdapter.cs`):
  added `RenderRestPose(..., backgroundR, backgroundG, backgroundB, token)` with the
  existing overload delegating to the old default background (28/32/42). Stage 0 clears
  to plain RGB 245/245/245.
- **Player Preview tab wiring**:
  - `DqixPlayerPreviewBrowser` gained `Stage0Host` + `SetStage0Panel(Control)`; all
    existing diagnostic controls and text are unchanged.
  - `DqixTextureViewer.EnsurePlayerPreviewEvidenceLoaded` creates `PlayerStage0Panel`,
    finds the v2 manifests and the workspace `wpnpos.bin`
    (`<workspace>/UNPACKED/data/data/bin/wpnpos.bin`), and configures Stage 0. Failure
    only changes the Stage 0 status line; the existing tab keeps working.
- **Build/release/test registration**: both new source files are in
  `scripts/CompileAll2.ps1`, `scripts/DqixHostCompile.ps1`,
  `scripts/DqixPreparationStages.ps1` (application-only list),
  `src/DqixDesktop/Preparation/ApplicationFiles.cs`, `data/dqix-release-files.json`,
  `scripts/DqixTestClosure.ps1`, `scripts/Initialize-DqixSymbolsHelpers.ps1`,
  `scripts/Initialize-DqixViewerStartup.ps1` helper list, `data/dqix-file-owners.json`
  (owner A3). New test
  `scripts/Test-DqixPlayerStage0Assembly.ps1` is registered in `tests/registry.json`
  (`rom-free`, `Gate: true`, PASS evidence) and in the `Test-DqixPublicReadiness.ps1` gate.

### What is shown (traced base body)

- `chara_pd`: `d_b090.nsbmd` (body armour) + `d_p090.nsbmd` (legwear) + `d_a090.nsbmd`
  (bare arms) + `d_w024.nsbmd` (Rusty Sword), on a plain solid background.
- `chara_pc`: `p_b090.nsbmd` (body with body + arms materials) + `p_p090.nsbmd`
  (legwear with legwear + footwear materials) + `p_w024.nsbmd` (Rusty Sword).
- **Correction to the task labels:** `d_p090` is not a face and `d_a090` is not hair.
  ROM evidence: `d_p090` spans the hips and legs (y 1.09..10.91, bones `leg1-3L/R`);
  `d_a090` spans the arms (y 13.81..15.56, bones `arm1-3L/R`); the `p` family is legwear
  and the `a` family is arms; faces are `f` and hair is `h`. Stage 0 therefore shows the
  body/legwear/arms base as the task's file names literally specify, with **no head**.
  The first rough look is a headless, T-posed, sleeveless body in navy top and blue
  shorts with bare arms and legs; `chara_pd` has bare leg ends (no footwear part),
  `chara_pc` has boots from the `p_r000_00.png` texture. The Rusty Sword is a dark,
  slender blade.

### Weapon placement

`wpnpos.bin` record 0 (swords) was read from the USA workspace file (SHA-256 verified):

| placement | bone slot | bone | offset | turn (rad) | Stage 0 use |
|---|---|---|---|---|---|
| 1 (first) | 2 | `chest` | (−4.5, 4.7, −3.0) | (1.57, 0, 1.01) | **Back** on both rigs |
| 2 (second) | 4 | `arm1R` | (−2.4, −0.4, 0.0) | (0, 0, 0) | **Hand** on `chara_pc` |

- **There is a ROM back offset.** The first placement carries the chest slot, offset
  and turn; the first-is-back / second-is-hand reading is INFERRED (from the chest and
  forearm slots and the reference `Weapon-Positions.md`), while the offset and turn
  values themselves are ROM data. Attachment order is translate, then turn about z, y, x
  (reference `Object3D::Draw` COMPOSE_TRANSFORM).
- **Hand on `chara_pd`:** wpnpos's second placement names `arm1R`, which on the 21-bone
  `chara_pd` rig is the **shoulder** (world x −2.75), not the hand. Applying its offset
  there would strap the sword to the upper arm. The native rig has the real hand weapon
  bone `weaponR` at world (−10.330, 14.071, −0.392); the menu-figure draw
  `func_ov023_021e5628` resolves the name `weaponR` (and `weaponL`) on the `chara_pd`
  figure. Stage 0 therefore mounts the sword on `weaponR` with zero local offset for
  `chara_pd` "In hand", and uses wpnpos's arm1R placement verbatim for `chara_pc`.

### `chara_pd` ↔ `chara_pc`

- Pairing is member-name exact: `d_<rest>.nsbmd` pairs with `p_<rest>.nsbmd` only when
  both rows exist in the two v2 manifests. Measured on the USA manifests:
  **768 exact BMD0 pairs** — `b` 192, `w` 175, `m` 142, `h` 121, `p` 79, `s` 35, `f` 24.
- Stage 0 base pairs: `d_b090↔p_b090`, `d_p090↔p_p090`, `d_w024↔p_w024` (3 of 4
  `chara_pd` members). `d_a090` is `chara_pd`-only: `chara_pc` has no `p_a090.nsbmd`;
  its `p_b090` body carries the arms as material `p_a090_00` → `p_a000_00.png`.
  `chara_pc` also carries gloves/footwear as textures instead of models
  (`chara_pd` has 1,117 BMD0 / 207 BTX0; `chara_pc` has 796 BMD0 / 551 BTX0; the 344
  extra BTX0 = 192 arms + 63 gloves + 89 footwear).
- Unmatched BMD0 members: `chara_pd`-only 349 (`a` 192, `r` 89, `g` 63, `w` 3, plus
  non-item `d_hane` and `d_kanoke`); `chara_pc`-only 28 (25 `p_w300a`-style weapons and
  3 `p_test*` half-scale test figures). The 233 equipment items with no model at all
  remain outside Stage 0.

### Jay's `chara_pd` = equip screen / `chara_pc` = overworld question

What the data proves:

- **`chara_pc` is the moving/overworld rig.** Every motion in `chara_mp.gp2` (walk, run,
  event poses) drives 14 bones, which is the `chara_pc` rig. Motion packs are named
  `mp%02d%02d` (body set + weapon set from item stats). Overlay 17's
  `func_ov017_021917f0` attaches a weapon to the 7 named wpnpos slots on the character.
- **`chara_pd` is the standing menu figure rig.** The only code found loading
  `chara_pd.gp2` is menu overlay 23: `func_ov023_021e5974` formats `d_%c%03d%s.%s`,
  `md%02d%02d%c.nsbca`/`.bcfg`, and `data/pack_lv5/chara_pd.gp2`; overlay 23's draw
  `func_ov023_021e5628` resolves the named bones `head`, `arm2R`, `arm2L`, `weaponR`,
  `weaponL`, `chest` on a `chara_pd` figure and draws the menu/creation figure with the
  outline colour. `chara_pd` has only standing loops (28 packs `md0200`..`md0213`, `m`/`w`,
  no walk).
- **Not proven:** that this menu figure is used by the *equipment screen* specifically.
  The reference wiki infers "equipment screen" from the standing-only motions; the figure
  code is menu/creation-side. The safe statement is: proven `chara_pc` = walking/
  overworld/battle rig and `chara_pd` = menu/creation standing figure rig; equipment
  screen attribution is INFERRED. No screenshot/runtime UI trace was made in this pass.

## Verified

- **Headless real-evidence check** (no app window; worktree code, `DQIX_DATA` manifests
  and workspace `wpnpos.bin`): Stage 0 configured with both v2 manifests and the USA
  `wpnpos.bin` (SHA-256 verified), found 768 exact pairs, and rendered all four cases to
  PNG: `chara_pd` hand/back and `chara_pc` hand/back. Pixel (2,2) of the output is
  RGB 245,245,245; all members resolved with textures:
  - `chara_pd` hand: bone `weaponR`, sword origin (−10.33, 14.07, −0.39); 3 base parts + 1 weapon part.
  - `chara_pd` back: bone `chest`, sword origin (−6.37, 13.82, −1.31); blade turned downward behind the torso.
  - `chara_pc` hand: bone `arm1R`, sword origin (−8.21, 13.09, −0.50); 4 base parts (body, arms, legwear, footwear) + 1 weapon part; `p_a090_00` material bound to `p_a000_00.png`.
  - `chara_pc` back: bone `chest`, sword origin (−6.37, 11.99, −1.31).
  - I viewed the four PNGs: the base body and sword render on the blank background as described above.
- **ROM-free gate test** `scripts/Test-DqixPlayerStage0Assembly.ps1`: 52 checks PASS
  (synthetic fixtures, no ROM/workspace): wpnpos parse/reject cases and verified load,
  native rig positions/rotation/missing-bone failure, base sets, pair map, hand/back
  attachment rules, composition, default vs blank background render, declared texture
  binding, manifest-relative fallback, panel controls, Stage0Host add/remove.
- **Focused suites PASS** in the worktree: `Test-DqixTestRegistry` (3,277 checks;
  286 scripts, 14 drivers, 151 gate suites), `Test-DqixPlayerPreviewUiContract` (19
  checks), `Test-DqixPlayerPreviewRenderAdapter`, `Test-DqixPlayerPreviewRenderService`,
  `Test-DqixReleaseSafety` (134 checks), `Test-DqixPreparationIncremental` (692 checks),
  `Test-DqixHelperDrift` (65 checks), `Test-DqixFileOwnership` (299 checks, 286
  production files), `Test-DqixViewerStartup` (60 assertions).
  `Test-DqixPlayerPreviewRealSample` reports its documented SKIP because the clean
  worktree has no `DQIX_DATA` bundle.
- **Full gate** (`Test-DqixPublicReadiness.ps1`): PASS, exit 0 — all 151 ROM-free
  readiness suites completed; `Test-DqixPlayerStage0Assembly.ps1` ran with 0 skips in
  4.3 s. The gate logged 14 skip reports from 12 suites that need local ROM/fixture
  files absent from this clean checkout (not passes): `Test-DqixFontSealedExport.ps1`,
  `Test-DqixGpcVerifier.ps1`, `Test-DqixMapGeometryContract.ps1`, `Test-DqixObg.ps1`,
  `Test-DqixOptionalFonts.ps1`, `Test-DqixOverlayEvidence.ps1`,
  `Test-DqixPlayerPreviewRealSample.ps1`, `Test-DqixPlayerPreviewWorkspaceInventory.ps1`,
  `Test-DqixPreviewBackground.ps1`, `Test-DqixSymbolNativeAudit.ps1`,
  `Test-DqixTextureCoverage.ps1`, `Test-DqixTextureEvidence.ps1`.
- **Not verified:** opening the real app window/Player Preview tab and viewing Stage 0
  docked in the WinForms app (rule: never open the app window on Jay's desktop), and no
  exe build was made. The panel was exercised headlessly through
  `DqixPlayerStage0Panel.Configure`/`RenderStage0ToFile` and the browser host/removal
  contract.

## Remaining

- **No head in the base.** The task names `d_p090`/`d_a090` as face/hair but they are
  legwear/arms; Stage 0 has no face (`f`), hair (`h`), or headgear (`m`) part. First look
  is headless.
- **Rest pose only, T-pose.** No NSBCA playback. The in-hand sword points straight
  forward (+z) from the hand bone, so in the 3/4 view it reads as a thin extension of the
  right arm; the back sword hangs vertically behind the torso. The game's standing loop
  (`chara_pd`: `md0200..md0213` `m`/`w` loops, e.g. `md0201m.nsbca`) and weapon motion
  set are not wired yet.
- **Generic joint names / skinning.** Converted DAEs use `joint0..N`; native names live
  in the NSBMD node table (Stage 0 reads that). Any animated/skinned assembly must map
  DAE joints to native names through the scene node `name` attribute.
- **233 unmatched items** (items with no own 3D model) still need a mapping policy; the
  768 exact pairs cover only items that have both `d_` and `p_` BMD0 members.
- **Shields** are not in `wpnpos.bin`; only the sword is attached in Stage 0.
- **Other surfaces:** the diagnostic Player Preview list still only promotes the two
  runtime-proven samples; Stage 0 does not yet use the equipment inventory index or a
  full equipment picker.

## Measurements

- `wpnpos.bin`: 832 bytes, SHA-256 `7215342746f9915c12d27bb78bcf08a1ab57655a54867fcd54cf37ab948c183d`;
  header `(12, 832, 0, 0)`; record 0 = kind 0, chest (−4.5, 4.7, −3.0) / turn (1.57, 0, 1.01),
  arm1R (−2.4, −0.4, 0) / turn (0, 0, 0).
- Native rig rest world positions: `chara_pd` `d_b090`: waist y 10.8223, chest (0, 10.8223, 0),
  arm1R (−2.75, 14.8208, −0.3916), weaponR (−10.3301, 14.0708, −0.3916);
  `chara_pc` `p_b090`: waist y 8.9919, chest (0, 8.9919, 0), arm1R (−5.8091, 13.4919, −0.4963).
- Converted DAE joint counts: `d_b090` 8 joints (no arm3R/weaponR), `d_p090` 8, `d_a090` 9
  (includes arm3L/R), `p_b090` 8, `p_p090` 6; native `d_b090`/`p_b090` node counts 21/14.
- Archives: `chara_pd.gp2` SHA-256 `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`
  (1,385 members: 1,117 BMD0, 207 BTX0, 27 BCA0, 28 BCFG, 6 NARC);
  `chara_pc.gp2` SHA-256 `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`
  (1,373 members: 796 BMD0, 551 BTX0, 26 NARC).
- Pair counts: 768 exact BMD0 pairs (b 192, f 24, h 121, m 142, p 79, s 35, w 175);
  `chara_pd`-only 349 (a 192, g 63, r 89, w 3, hane 1, kanoke 1); `chara_pc`-only 28
  (25 weapon + 3 test).
- Stage 0 test: 52 checks, ~7.4 s. Renders 512×512 PNG; Stage 0 canvas background
  RGB 245,245,245; base part counts `chara_pd` 3, `chara_pc` 4; weapon part count 1.

## Defects

- Task labels `d_p090`="face" and `d_a090`="hair" are wrong (legwear and arms on ROM
  evidence). Stage 0 follows the named files and leaves the head empty; report/status
  state this.
- `chara_pd` in-hand does not use wpnpos's hand offset, because wpnpos's `arm1R` is the
  shoulder on the 21-bone rig; it uses native `weaponR`. If the literal wpnpos hand
  offset is required for `chara_pd`, it lands on the upper arm.
- First-and-second = back-and-hand, and wpnpos kind = item subtype, are INFERRED in the
  reference and not runtime-traced; the ROM offset/turn values are proven bytes.
- In-hand rest pose points the blade straight forward (+z) from the hand; no standing
  pose or wrist rotation is applied yet.
- `chara_pc` arm texture needs DAE-declared image-name binding; this was implemented in
  Stage 0 sources only, not in the shared `DqixExplicitMeshProvider` (existing preview
  behavior left unchanged).
- Stage 0 requires the workspace `UNPACKED/data/data/bin/wpnpos.bin` and the `members/`
  NSBMD files next to the converter manifests; with missing evidence the panel fails
  closed with the missing names in `Stage0Status` instead of rendering a partial model.
- 233 items with no model are not addressed by Stage 0.

## Integration

- New runtime files: `src/DqixDesktop/Player/DqixPlayerStage0.cs`,
  `src/DqixDesktop/Player/DqixPlayerStage0Panel.cs`.
- Modified runtime files: `src/DqixDesktop/Player/DqixPlayerPreviewRenderAdapter.cs`,
  `src/DqixDesktop/Player/DqixPlayerPreviewBrowser.cs`,
  `src/DqixDesktop/DqixTextureViewer.cs`.
- Registration edits listed under Completed (compile, host compile, application list,
  `ApplicationFiles.cs`, release files, test closure, symbols helpers, viewer startup
  helper list, file owners, test registry, gate suite).
- Existing diagnostic Player Preview controls, provider wiring, samples and tests are
  unchanged and still pass the focused suites; Stage 0 lives in its own hosted panel
  in the Player Preview tab.
- Commit and push status: committed on `work/v1-player-stage0` (base `5707c73`) and
  pushed to `gitlab-dqix` `work/v1-player-stage0`; not merged into
  `release/v1.0-integration`.

## Next action

- Jay to review the four renders (in a prepared workspace: Player Preview tab → Stage 0
  assembled preview; or run the headless check) and confirm:
  1. the base-set correction (legwear/arms, no face/hair — should real face/hair parts be
     added next?),
  2. the `chara_pd` in-hand choice (native `weaponR`, zero offset vs literal wpnpos
     `arm1R` placement),
  3. whether the plain RGB 245 background and 3/4 rest view are the wanted first look.
- Next stage candidates: wire the `chara_pd` standing NSBCA loops (`md0200..md0213`) so
  the in-hand sword hangs from a posed arm, add face/hair/headgear slots and the
  remaining paired equipment, then decide the 233 no-model items and shields.

## Blockers

- None for Stage 0 as scoped. Decisions needed from Jay for the next stage (head/face/
  hair defaults, `chara_pd` hand attachment ruling, animation wiring). The app-window UI
  walkthrough was not performed (rule), and the wpnpos back/hand semantic remains an
  inference from the slot names plus the reference.
