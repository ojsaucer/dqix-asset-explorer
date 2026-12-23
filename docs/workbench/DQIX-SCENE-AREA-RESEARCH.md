# DQIX areas, scene assembly, and area animation

> Updated 2026-12-15: the area model manifest is now built automatically in C#
> during preparation and startup (commit `bd7d3d8`); the F20 bank alias is recorded
> and blocked areas are 8. See
> [docs/workbench/area-model-manifest-2026-12-15.md](../../workbench/area-model-manifest-2026-12-15.md).
> The rest of this research note keeps its earlier evidence and limits.

Research date: 2026-10-16. **The geometry and animation data are present. The
missing abstraction is a zone resource/scene loader that connects compressed
models, shared texture banks, placements, and material animation tracks.**

## Evidence and reproduction

- Reference: [dqix-decomp, decomp-matching at
  0b28ea8118a11dec15116562829e2c09aa3bcc5f](https://github.com/ZevyaDev/dqix-decomp/tree/0b28ea8118a11dec15116562829e2c09aa3bcc5f).
  Source paths below are relative to that commit; addresses are USA addresses.
- Local extraction inventory: `TEXTURE_EXPORT/files.csv`, SHA256
  `17bec81a675609352a8975a6b8a94485786a97f892ba493dada67d67cf1b1f5b`.
- `Research-DqixScenes.py` reads inventory members, checks their stored hashes,
  decodes LZ10, verifies Nitro file lengths, disassembles script parameters, and
  decodes NSBTP material/texture/palette/frame keys. It does not execute scripts.
- Run with normal Python (not `-O`, which disables research assertions):

  ```powershell
  .venv\Scripts\python.exe Research-DqixScenes.py --output "$env:TEMP\opencode\dqix-scene-reproduction"
  ```

  Output must be a new directory. It contains `evidence.json` and decoded pilots
  `B01M05`, `F02`, `S03`. Inventory paths must still refer to the local extraction.
  Existing extraction/viewer assets are read only.
- Successful research run: `%LOCALAPPDATA%\Temp\opencode\dqix-scene-probe-v3`.
  Earlier v2 contains B01M05/F02 conversion receipts; v3 contains S03 conversion.
- The first script probe incorrectly required instructions to touch the string
  section. Real files can have an intervening padding region (e.g. 8 or 12 bytes
  of FF). The corrected probe preserves that region as `gapHex`.
- The probe validates extracted members against the inventory, not their entire
  original NARC ancestry; production integration should retain archive/member/
  compression-chain hashes as the existing viewer does.

## 1. What is actually in the area archives

`UNPACKED/data/data/map` has **681 AMBL archives and 669 AMDJ archives**.
AMBL includes shared `ats_*` atmospheric archives; these totals are not a count
of distinct playable areas.

The probe read all 11,142 inventory members in these two archive families with
**zero failures**. Counts are occurrences, not unique hashes:

| Member | Count | Role |
| --- | ---: | --- |
| NSBMD / BMD0 | 4,321 | Renderable model resources |
| NSBTX / BTX0 | 734 | Shared texture/palette banks |
| BMDJ | 754 | Resource declarations and scene placements |
| BMBL | 664 | Area metadata, including which BMDJ groups to instantiate |
| NSBCA / BCA0 | 299 | Skeletal animation |
| NSBMA / BMA0 | 509 | Material-property animation |
| NSBTA / BTA0 | 872 | Texture-coordinate scale/rotation/translation animation |
| NSBTP / BTP0 | 522 | Texture/palette pattern animation |
| BCFG | 126 | Object animation packages |
| COL2 | 1,178 | Collision resources, not visible scene meshes |
| BATS / DAT / BPOS | 504 / 654 / 5 | Lighting / other area scripts / placement-feature data |

The raw inventory signature filter obscures compressed geometry: for example,
`B01M0500.nsbmd` starts `10 0c 52 00` (LZ10), then decodes to a 21,004-byte
`BMD0`. Likewise, its `.bmdj` and shared `.nsbtx` are compressed.
These counts do **not** establish that all 4,321 are absent from existing recovered
metadata: that requires comparing decoded identities with the active checkpoint.

## 2. Game-side load chain

1. **Choose the zone and archives.** `include/World/Zone3D.h:14-23,96-115,187-198`
   identifies map short names, `maplist9.bin`, AMBL, AMDJ, and ATS loading.
2. **Load shared textures before metadata.**
   `src/Combat/Main/_ZN6Zone3D13UnpackMapAMBLEv.cpp:53-88` performs two passes:
   NSBTX first, then BMBL, other buffered script data, and BPOS.
3. **Select scene groups using area metadata.**
   `src/Combat/Main/UnpackMapAMDJ.cpp:47-90` enumerates NARC members and compares
   BMDJ member paths with `ZoneFeatures::Opcode64Entry.string_10` using `strstr`.
   It instantiates matching scripts, then initializes each node's resources.
   Merely concatenating every model in an archive is not game-equivalent.
4. **Instantiate each BMDJ group.**
   `AllocateAndRunScript02014900.cpp:13-25` initializes a script node, copies
   group ID and group position from BMBL-derived metadata, decompresses the BMDJ,
   executes it, and adds the node to the zone list.
5. **Resolve resources by name and type.**
   `src/World/InitializeZoneResourceNode.cpp:14-29` dispatches:
   fourth name character `A` → collision path; flag `0x10` → Object3D/package
   loader; otherwise → ordinary Model3D loader.
   `FormatFilenameAndSetExtension02014d18.cpp` builds `ARC:/<name>.<extension>`;
   the script's `.imd` extension is replaced with `.nsbmd`, `.col2`, etc.
6. **Bind shared texture banks and animations.**
   `func_02014d80.cpp:48-128` handles resource alternatives for time of day,
   decompresses the model, applies zone texture donors, and attaches animations
   selected by resource flags. Its texture-mask bits refer to BMDJ string-table
   entries; matching donors are passed to animation `CreateData`, crucial for
   texture-pattern animation using a separate NSBTX bank.
7. **Build instances and hierarchy.**
   `src/World/InitializeZoneResourceTree.cpp:16-87` resolves parents by key,
   assigns resource trackers, adds the group's position to root instances, and
   selects visibility by time of day. `Object3D` resources may be shallow-cloned
   per instance.

`ZoneTerrainGrid` and `COL2` are useful for collision/navigation, but visible
terrain can already be recovered from the ordinary NSBMD resources. A terrain
collision decoder is not a prerequisite for the first area preview.

## 3. BMDJ is tractable: a small declarative opcode set

`include/Resource/Script.h:36-53` and `src/Resource/Script.cpp:82-90,105-197,222-240`
provide the framing: 16-byte header; u16 opcode and u8 argument count; packed
two-bit argument types; four-byte alignment; 32-bit string offsets/int/float
arguments. Strings are relative to the header's data section. The probe parsed
all 754 BMDJ files, plus all BMBL/BATS/DAT/BPOS files in scope.

The USA ARM9 opcode table at `0x020ef418` was read after stripping the 12-byte
ARM9 trailer and using existing `DqixOverlayEvidence.DecodeBlz`. Decoded ARM9
SHA256: `1b6261a3775c70671d799446fbd3e2c673ff24f89420339d73f03b70312feac3`.
Pointer targets also match `config/usa/arm9/relocs.txt:27402-27409`.

| Opcode | Handler | Meaning supported by source |
| --- | --- | --- |
| 0x6a | 0x0201ebc4 | Resource-list setup (follow before implementation) |
| 0x6b | 0x0201ebf8 | Resource-list terminator/no-op candidate |
| 0x6c | 0x0201ec00 | Resource key, filename, animation/lighting flags, texture-bank mask |
| 0x6d | 0x0201edc0 | Allocate placement list |
| 0x6e | 0x0201ede8 | Returns true |
| 0x6f | 0x0201edf0 | Placement: key, resource key, XYZ, parent key, string, optional scale/rotation/flags |
| 0x70 | 0x0201eff0 | Append texture-bank name |
| 0x72 | 0x0201ecd4 | Append alternative resource to current resource's linked list |

Important details:

- `func_0201ec00.cpp:43-61` masks resource flags to six bits.
- `func_0201edf0.cpp:52-106` quantizes position/rotation/scale values by 4096.
  It **toggles bits 0x10 and 0x20** of supplied placement flags before storing.
  Raw BMDJ flags must not be passed straight into runtime visibility logic.
- Transform rotation units/order and parent composition should be traced through
  the runtime matrix/render functions before claiming game-exact placement.
- **0x71 occurs in 745 scripts but is absent from this opcode table.** The pilot
  argument is 1.2; do not assume this is animation speed. The generic executor
  skips unhandled opcodes when there is no fallback handler.
- Same numeric opcodes in BMBL/BATS have different handlers. Use per-format
  dispatch tables, not a global opcode dictionary.

## 4. Animation: frame textures have explicit evidence

The resource flag table at USA `0x020e6fa8`, verified from decoded ARM9:

| Flag | Extension | Preview behavior needed |
| --- | --- | --- |
| 0x01 | nsbca | Pose joints |
| 0x02 | nsbma | Animate material properties |
| 0x04 | nsbta | Animate material UV transforms |
| 0x08 | nsbtp | Step texture **and palette** bindings at keyed frames |

Object3D's `0x10` package path can load BCFG. Its slot layout and the ordinary
Model3D tracker's array layout are different implementation details; resolve by
resource type and extension rather than copying one slot index everywhere.

All **522 NSBTP files** decoded successfully: **522 clips, 649 material tracks,
25,007 texture/palette keys**. Decoder layout was cross-checked against pinned
[apicula pattern.rs](https://github.com/scurest/apicula/blob/3d4e91e14045392a49c89e86dab8cb936225588c/src/nitro/pattern.rs),
`info_block.rs`, and `container.rs`.

### Concrete field example: F02

`F02M0000.bmdj` declares:

- resource 24: `F02M9998.imd`, animation flags **8**, texture-bank mask **1**;
- texture-bank entry: `F02M00T1`;
- placement key 40 references resource 24.

`F02M9998.nsbtp` contains clip `F02M9998`, **360 source frames**, targeting
material **`f02fir_scr`**. Its first switches are:

| Frame | Texture | Palette |
| ---: | --- | --- |
| 0 | f02fir01 | f02fir01_pl |
| 5 | f02fir02 | f02fir02_pl |
| 11 | f02fir03 | f02fir03_pl |
| 17 | f02fir04 | f02fir04_pl |
| 23 | f02fir05 | f02fir05_pl |
| 29 | f02fir06 | f02fir06_pl |
| 35 | f02fir01 | f02fir01_pl |

Thus these six textures are demonstrably animation frames. Their durations are
not uniformly spaced, so alphabetical cycling at an invented rate loses data.
Exact wall-clock speed and loop policy still require the runtime update chain.

### Combined material/pattern example: S03

`S03M00N1.imd` has flags **42 / 0x2a**: NSBMA + NSBTP + the `0x20` lighting
exception, texture mask 1 selecting `S03M00T1`. Its NSBTP has **73 source frames**,
material `Mat_s03m00fir-`, textures `s03m00fir01` through `s03m00fir06`, with
keys at 1, 7, 13, 19, 25, 31, then again at 37 through 67.
This is a useful pilot because showing the texture cycle alone still omits its
NSBMA behavior. The first key is frame 1: boundary behavior deserves a test.

Other similar-looking textures may instead be day/night alternatives, UV-scrolled
materials, or unused assets. The scripts and tracks distinguish those cases.

## 5. Real converter experiments

Using the existing pinned `apicula-latest-windows/apicula.exe`, passing the decoded
NSBMD files and the corresponding AMBL NSBTX bank as explicit inputs:

| Pilot | Converted models | PNGs written | Notes |
| --- | ---: | ---: | --- |
| B01M05 | 9 DAEs | 19 | Includes separate light/time-of-day resources |
| F02 | 27 DAEs | 46 | 28 script resources, one is COL2 rather than a model |
| S03 | 10 DAEs | 42 | 14 script resources, four are COL2; converter warns `texture matrix is unimplemented` |

Separately, F02M9998 NSBMD + NSBTP + shared bank gives **1 pattern animation,
1 DAE, 6 PNGs**. This proves the converter can identify its frame images, but its
DAE output does not preserve the playback track (see existing
`DQIX-MODEL-ANIMATION-RESEARCH.md` for converter-format experiments).
Conversion success is not a verified in-viewer scene preview or proof of all
material bindings/visual fidelity.

## 6. Current viewer integration gaps

- `DqixModelResources.cs:227,276`: index admission uses recovered `.nsbmd`
  metadata or raw BMD0 inventory signatures. Compressed models lacking a texture
  occurrence need an independent model-resource index.
- `DqixModelResources.cs:827`: the ordinary texture resolver requires same-source
  admitted bindings. Areas need explicit **cross-archive, scene-scoped** bank
  associations from AMBL/BMDJ, preserving raw texture/palette names and hashes.
- `DqixModelGeometry.cs:276-277,324-325`: one geometry/instance per DAE. Keep this
  useful resource-level parser and compose multiple loaded resources above it.
- Current skeletal support stages NSBCA and uses same-container heuristics.
  Scene scripts can supply stronger resource-specific bindings, especially in
  archives holding many models. Texture-pattern/SRT/material tracks need their
  own playback data; they cannot be reconstructed from a static DAE.
- `DqixModelRaster.cs` already consumes lists of model parts. Add instance world
  transforms and per-instance material state at the scene layer; share immutable
  source meshes/textures rather than duplicating them for each animation frame.

## 7. Recommended implementation sequence

1. **Zone inventory and explicit bindings.** Index AMBL/AMDJ members independently
   of texture admission. Preserve NARC indices/names, wrapper chains and hashes.
   Build a zone manifest containing shared banks, BMBL-selected groups, resource
   declarations, animation associations, and placement records. Show unresolved
   references as evidence, including valid collision-only resources.
   Implemented in `DqixAreaModelManifest.cs`; `DqixAreaModelManifestBuilder.Ensure`
   builds `AREA_MODEL_MANIFEST` during preparation and startup (merged at
   `bd7d3d8`), and `Get-DqixAreaModelManifest.ps1` remains an optional manual
   wrapper (test: `Test-DqixAreaModelManifest.ps1`). Association
   is declaration-only: a stored `.nsbmd` belongs to its `.amdj` when a BMBL-matched
   BMDJ script declares it through a `0x6c` record; stored members no declaration
   reaches are reported as unattached. Output is per-area detail plus an inverted
   decoded-SHA256 model index and a summary; every surveyed archive is re-hashed
   before the manifest is declared complete (`INCOMPLETE.txt` marks rejected or
   aborted runs). The 669-archive survey (5341 declarations, 4328 stored models,
   122 unattached, eight blocked) surfaced retail anomalies that read like
   zone-resource-tree (`ARC:/`) semantics: nine areas declare shared banks under
   names the AMBL does not store. B01M75 declares `B01M61T1`, B01M73 declares
   `B07M73T1`, and F20 declares `F020M00T1` while its AMBL stores
   `F20M00T1.nsbtx`; the unique leading-zero alias resolves F20 and is recorded
   in the manifest with `StoredName` and `Aliased: true`, leaving 8 blocked areas.
   C04M10 is a duplicate copy of B06M03 (`files.csv` canonicalizes it), which
   explains 4328 manifest member rows against 4321 inventory member rows.
   The separate area viewer now has a read-only **Model associations** inspector:
   the generator emits hash-receipted per-area slices for bounded navigation,
   and the viewer rechecks each slice and the selected original archives before
   showing declared, unattached, missing and blocked records. This is metadata
   inspection only; the loader now selects original O00/O01 shared AMBLs when their
   BMBL groups name the requested `a`/`b` AMDJ variant exactly. All four variants
   assemble 3D scenes; other cross-archive texture-bank resolution is still
   unchanged.
   The Maps tab links the 244 location OBGs in the 268-source index through an
   exact six-character zone key + BMBL `...00` group (for example `C01M0001.obg`
   -> `C01M0000` in C01) or pinned retail exceptions (`D01M0101_MG`, F38's
   extra-zero group, O00's two shared-AMBL variants). Two maps require an explicit
   choice (O00a/b and S07/S07M07); two are evidence-only because their declared
   banks cannot be resolved from their AMBL archives (D17M04, F21). F20 is a
   supported 3D link through the recorded bank alias. The
   other 24 OBGs are UI graphics, not standalone location maps. Each click
   rechecks the original OBG and target area archives; this does not prove a
   runtime location-name assignment or associate models by similar filenames.
2. **First assembled area plus pattern playback.** Use F02 and S03 as pilots:
   convert each visible model once; resolve shared textures; apply placement/
   hierarchy and a selectable time-of-day state; evaluate NSBTP directly from
   native data. Provide play/pause/scrub and source-frame stepping. Show incomplete
   NSBMA/SRT effects explicitly rather than labeling the whole scene complete.
3. **Complete material animation.** Implement NSBTA UV transforms and NSBMA
   material channels, retaining material identity through conversion. The pinned
   converter does not read NSBMA; its GLB SRT extension does not solve DAE playback.
   Verify texture matrices, wrapping, alpha, and combination with pattern swaps.
4. **Skeletal/package and runtime behavior.** Bind NSBCA/BCFG by script resource
   flags/names, then reproduce update timing, looping and per-instance state.
   Trace scene events/doors and dynamic resource alternatives separately from
   static placement. Generated grotto tile assembly is a later distinct case.

Acceptance evidence should include: F02's shared-bank six-frame texture/palette
sequence at exact source keys; S03's translated door resources and collision
children; time-of-day alternatives without simultaneous duplicate layers;
combined NSBMA+NSBTP behavior; and stable deterministic captures at selected
frames. A game/emulator comparison is still needed for coordinate conventions,
visual accuracy, and wall-clock timing.

**Practical first milestone:** a scene-aware F02/S03 preview with correct shared
textures, resource placements, and native NSBTP frame stepping. This addresses
both the missing area geometry and the visibly related animation-frame textures.
