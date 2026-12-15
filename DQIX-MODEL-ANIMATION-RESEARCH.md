# DQIX model animation research

> Historical research record from 2026-10. Current release state is in
> `docs/release/STATUS.md` and `docs/README.md`.

Research-only record. Nothing in this document changes production behavior. Its purpose:
establish what animation data exists for the 3D models the viewer already previews, how the
pinned converter handles it, how animations are (and are not) assigned to models, and exactly
where the current viewer blocks playback. A companion implementation plan is in
`DQIX-MODEL-ANIMATION-PHASE1-PLAN.md`.

## Evidence provenance

- Pinned converter: `apicula-latest-windows\apicula.exe`, SHA256
  `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`
  (GitHub `scurest/apicula` master `3d4e91e14045392a49c89e86dab8cb936225588c`).
  All converter facts below were produced by actually running this build.
- Inventory: `TEXTURE_EXPORT\files.csv` (63,656 rows) read on 2026-10-16. Counts are row
  occurrences; "unique" is distinct `SHA256`.
- Real conversions used extracted NARC members from `UNPACKED\data\data\...` in a scratch
  directory (`%TEMP%\opencode\bcfg_probe.py`, `narcextract.py`, `count_probe.py`,
  `glb_inspect.py`, scratch outputs under `%TEMP%\opencode\z077a_e3`, `s083`, `b018010`,
  `s224a`). No workspace asset was modified.
- The apicula pairing/material heuristics were verified against
  `src/connection.rs` at the pinned commit.

## 1. What animation data exists

| Signature | Format | Rows | Unique | Pairing evidence in the data |
| --- | --- | ---: | ---: | --- |
| BCA0 | NSBCA skeletal animation | 5,804 | 5,086 | 1,743 containers hold BCA0 next to a BMD0 model |
| BMA0 | NSBMA material animation | 1,602 | 1,583 | see §2 — not loadable by the pinned converter |
| BTA0 | NSBTA texture-SRT (material) animation | 691 | 691 | 683 containers hold BMD0 too; 3 are animation-only containers (5 rows are top-level members with no container) |
| BTP0 | NSBTP pattern (texture flipbook) animation | 46 | 43 | **46 of 46 containers hold BMD0** |
| BVA0 | NSBVA (vertex animation) | 0 | 0 | absent from this dump |

Models: BMD0 3,862 rows / 3,843 unique.

### Same-container binding (BCA0)

Counting `files.csv` by the container a member belongs to (`Parent` column):

- **1,743 containers hold both BMD0 and BCA0** — 2,860 models and 1,953 animations total.
- **1,741 of those containers hold exactly one model** (1,925 animations). The two
  exceptions are:
  - `data\chara_sub\s205.chr` (2 models, 1 animation),
  - `data\pack_lv5\chara_pd.gp2` (1,117 models, 27 animations).
- **897 containers hold animations but no model** (3,851 animations). These include
  shared libraries, e.g. the player-attack library `data\event_lv5\ev10500s047.chr`
  (38 animations: `cut01_lp` … `cut29kr`) and source-specific clips such as
  `data\enemy\b019a1.chr`, `data\chara\mp0200be.chr`.
- Player `pack_lv5` containers: `chara_pc.gp2` holds 796 models and **no** animations;
  `chara_pd.gp2` holds 1,117 models and 27 animations.
- Largest same-container animation bundle: 8 clips (`data\chara_sub\s083.chr`).
  Largest total NSBCA bytes in one single-model container: 64,228 bytes
  (`data\effect\ev010000500.chr`, 1 clip); median container total is 1,760 bytes.

## 2. What the pinned converter does with each format

Verified by real conversions (console receipts quoted):

| Input | Accepted | DAE (COLLADA) output | GLB output |
| --- | --- | --- | --- |
| NSBCA | yes | `<library_animations>`: one `<channel target="jointN/transform">` per joint, 16-float matrices sampled at 60 fps (`FRAME_LENGTH = 1/60` in `src/convert/collada/mod.rs`), plus `<library_animation_clips id="animN" name="<internal nitro name>" end=…>` | `animations[]` with the original clip name, per-joint TRS channels; channels with no motion are pruned to a single key |
| NSBMA | **no** — input is not loaded ("0 material animations") | — | — |
| NSBTA | yes, "Material animation support is experimental!" | **not written** (checked by source and by output) | emitted as an `EXT_property_animation` channel (`KHR_texture_transform` in `extensionsUsed`) |
| NSBTP | yes ("1 pattern animation") | **not written as animation**; pattern-frame textures are dumped as extra PNGs (`<name>_a1_1.png` …) | **not written as animation**; only the frame textures appear as images |

Receipts:

- `z077a_e3.chr` member set (model + 1 NSBCA + bcfg): static DAE 66 KB; animated DAE 411 KB;
  18 joints; clip `anim0` name `skill2`, 107 keys @60 fps = **1.7667 s**; conversion 145 ms.
  GLB: 69,204 bytes; animation name `skill2`, 36 channels over 18 joints, sampler input
  counts {1 (static channel), 107}.
- `s083.chr` (model + 8 NSBCA + bcfg): 8 named clips (`stand`, `walk`, `c03gu_in`, …).
- Hero `p_b000.nsbmd` + `cut05nk`: the default heuristic **rejects** the pairing;
  `--all-animations` attaches them (clips `anim0`, `anim1`).
- `b018010.chr` (model + NSBCA + NSBMA + NSBTA + NSBTP + bcfg):
  console `Got 1 model, 9 textures, 9 palettes, 1 animation, 1 pattern animation,
  1 material animation.` DAE contains exactly one clip (0.5 s, 18 joint channels) and no
  pattern/material tracks. GLB contains the joint animation (37 channels, sampler inputs
  {1, 31}) and the material SRT via `EXT_property_animation` (1 channel, path `scale`,
  no node target, 31 frames / 0.5 s). GLB-only cross-probes attributed each type:
  NSBCA alone → joint animation; NSBTA alone → property animation; NSBTP alone → zero
  animations in GLB, frame textures only.
- `s224a.chr` (model + NSBMA + NSBTP): `0 animations, 1 pattern animation`; the DAE has no
  clip at all — confirming pattern animations never reach the DAE.

## 3. Assignment: which animation belongs to which model

There is no data inside the Nitro files that says which animation applies to which model;
the game code supplies the right files to the right objects at runtime. Verified quote from
`src/connection.rs`:

> There is no data in the actual Nitro files (that I know of) that tells us which animation
> applies to which model or what texture to use … Presumably game code would just call
> supply the right files to the right calls.

Consequently the converter only offers heuristics:

- default: an animation applies to a model only when the animation animates **as many
  objects as the model has** (`num_anim_objs == num_model_objs`);
- `--all-animations`: apply every loaded animation to every loaded model;
- patterns and material animations: apply only when every track targets a valid material
  name in the model.

For this viewer, the strongest *verifiable* binding available offline is container
membership: a BCA0/BTA0/BTP0 that was extracted from the same archive that contains the
model, with SHA256 identity. That is evidence, not proof of game-time semantics (the
undecoded `.bcfg` files are the likely game-side table; see §4). Assignment tiers:

1. **Same-container, single-model** — 1,741 containers / 1,925 clips. Verifiable and
   non-ambiguous; safe to auto-attach with explicit labeling.
2. **Same-container, multi-model** — `s205.chr` (1 clip) and `chara_pd.gp2` (27 clips).
   Individual assignment cannot be derived; excluded unless a future rule proves it.
3. **Cross-container libraries** — 897 containers / 3,851 clips, e.g. the player attack
   library `ev10500s047.chr`, enemy `b019a1.chr`, `chara\mp0200be.chr`. Needs game-code
   evidence or an explicit user opt-in; the converter default rejects most of these.
4. **Unknown** — never auto-attach.

## 4. `.bcfg` probe (undecoded)

One `.bcfg` sits in each animation-bearing container (and in the two animation-only
containers sampled). Raw member bytes were read from the NARCs (no LZ10 decoding; the raw
first bytes are real headers, not wrappers):

| Container | .bcfg bytes | NSBCA | u32 @0 | @4 | @8 | @12 | @20 | bytes @16 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| `enemy\z077a_e3.chr` | 80 | 1 | 4 | 64 | 7 | 1 | 1 | `64 00 01 01` |
| `chara\ms00_bakuretsu.chr` | 80 | 1 | 4 | 64 | 6 | 1 | 1 | `64 00 01 01` |
| `effect\b018010.chr` | 80 | 1 | 4 | 64 | 2 | 1 | 1 | `64 00 01 01` |
| `chara\mp0200be.chr` | 112 | 2 | 5 | 80 | 18 | 2 | 2 | `64 00 01 01` |
| `enemy\b019a1.chr` | 192 | 2 | 8 | 160 | 32 | 4 | 4 | `64 00 01 01` |
| `chara_sub\s000.chr` | 304 | 4 | 12 | 224 | 74 | 9 | 9 | `64 00 01 01` |
| `chara_sub\s083.chr` | 400 | 8 | 16 | 304 | 96 | 13 | 13 | `64 00 01 01` |
| `event_lv5\ev10500s047.chr` | 1232 | 38 | 42 | 816 | 412 | 39 | 39 | `64 00 01 01` |

Observations: every sample shares the fixed `64 00 01 01` marker at offset 16 and repeats
the 4th u32 at offset 20; the 2nd u32 is an in-file offset (`u32[1] < size` in all samples;
the remainder `size − u32[1]` is 16/32/80/96/416 bytes). The header on `z077a_e3`/
`ms00_bakuretsu`/`b018010` (`04 00 00 00 40 00 00 00 …`) is not a character name; no count
matches the NSBCA count consistently, so the layout is structured but **not decoded**. The
pinned converter ignores `.bcfg` entirely, and it is not needed for display; decoding it is
deferred research (candidate source of the authoritative assignment/timing table).

## 5. Current viewer gaps (verified line references)

- `DqixModelGeometry.cs` (DAE reader, `Version = "dqix-static-dae-4-neutral-bind-planar-quads"`):
  - line 224–225: any `library_animations` element is **rejected as an unsupported feature**;
  - lines 296–348: skin data is parsed only to validate it — joint names counted (326),
    inverse-bind matrices checked then discarded (308–325), vertex weights checked then
    discarded (327–347); nonunit weights are a hard rejection (345);
  - line 245: exactly one geometry per file remains required;
  - lines 369–376: part positions are the geometry array transformed by the instance-node
    world matrix once, at parse time (no rest geometry or influences retained).
- `DqixModelResources.cs` (pipeline, `Version = "dqix-model-cache-3-source-material-srt-narc"`):
  - line 200: metadata rows are admitted only when the decoded member ends `.nsbmd`;
  - lines 242–251: the `files.csv` pass admits only `BMD0` rows;
  - lines 705–713: `ConvertBounded` invokes `apicula.exe convert "<source.nsbmd>" -o out` —
    a single input, no animation members, no `--all-animations`;
  - lines 851–873: only `source.nsbmd` is staged; progress text says "no animation inputs";
  - lines 855–856: the cache key covers library/code/converter/model/textures but not animations;
  - lines 747, 777–783: cache receipt shape allows one `converted` subdirectory, ≤513 files,
    ≤48 MB — animation members must fit that shape.
- `DqixModelRaster.cs`: renderer takes `IList<DqixModelPart>` (positions/UV/indices) and does
  not need changes if positions are posed per frame before rendering (entry point line 153).
- `DqixModelPreview.cs`: no animation UI; tools row lines 162–177; software render path
  lines 409–431; deterministic capture already exists (`CaptureFrame`, lines 550–566);
  status text at 334–335 says "Static approximation".
- `DqixTextureViewer.cs`: model tab title "3D models (static preview)" and placeholder text
  at lines 1813–1815; the sprite tab already has the Play/Pause/Slower/Faster/Advanced UX
  pattern to mirror (lines 1786–1808, 2502–2591).
- Tests/docs that assert the absence: `Test-DqixModelPreview.ps1` line 354
  (`DaeReject 'Unsupported animation rejects'`), limitations text line 469;
  `DQIX-VIEWER-README.md` lines 452, 612–616 and 787–789.

## 6. Risks and explicit non-claims

- **Nonunit skin weights** (`z000a`) remain a production rejection (inherited); animation
  preview inherits every static limitation plus this one.
- **Pattern/material animation cannot be exported through the DAE path at all**, and the
  software preview has no texture-swap or UV-transform playback yet; Phase 1 must not
  promise them. (Their data is same-container-friendly if wanted later: 683 BTA0 and 46
  BTP0 containers, 100% of BTP0 with their model.)
- **Assignment is heuristic, not certified**: same-container pairing is verifiable
  membership evidence, not proof of the game's intended pairing/timing; the UI must label
  it and never present it as authoritative.
- **Playback timing is approximate**: apicula samples at fixed 60 fps; the preview will
  step-sample (`Linear` matrix interpolation is not implemented or claimed) at the preview
  update rate, like the sprite tab's "approximate visual rate" wording.
- **Cache/size**: animated DAEs are larger (411 KB vs 66 KB for `z077a_e3`); the reader's
  8 MB DAE cap and the 16 MB `converted` directory cap stay unchanged — one effect container
  (`ev010000500.chr`, 64,228 animation bytes) is near the safe margin, everything else is
  far below.
- The legacy WPF debug renderer (`DQIX_MODEL_LEGACY_WPF=1`) is retained one release and is
  not expected to animate.

## 7. Open research items

1. Decode `.bcfg` (candidate authoritative per-container animation table; sizes/headers
   above). Would upgrade or replace the whole pairing tier system if decoded.
2. NSBMA material-animation decode (1,602 occurrences) — currently invisible to the pinned
   converter; would unlock material animation in both DAE and preview.
3. Same-container NSBTA/NSBTP playback in the software preview (texture SRT per frame;
   pattern frame swap), and GLB `EXT_property_animation` consumption as an external path.
4. Cross-container libraries (hero attack library, enemy animation tables): requires game
   code / decomp evidence; `--all-animations` labeling already gives a controlled opt-in
   prototype path.
5. Nonunit skin-weight investigation (`z000a`); fading/animation blending are out of scope
   entirely.
