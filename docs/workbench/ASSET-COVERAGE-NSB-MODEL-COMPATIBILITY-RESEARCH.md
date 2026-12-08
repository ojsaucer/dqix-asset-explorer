# NSB model compatibility research

Date: 2026-10-22. Scope is read-only inspection of local decomp, extracted
archives, and existing workbench readers. Status labels are **proven**,
**inferred**, **candidate**, and **unknown**; a parser pass is not a semantic
slot assignment.

## Evidence sources

- Local decomp leads and citations: `docs/workbench/ASSET-COVERAGE-DECOMP-RESEARCH-2026-10-22.md`.
- Extracted USA player archives are recorded outside the source tree under
  `%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022`; the inventory
  identifies `files/data/pack_lv5/chara_pc.gp2` and `chara_pd.gp2`.
- Proven archive hashes/counts: `chara_pc.gp2` =
  `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`,
  1,373 members (796 NSBMD, 551 NSBTX, 26 CHR); `chara_pd.gp2` =
  `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`,
  1,385 members (1,117 NSBMD, 207 NSBTX, 28 BCFG, 27 NSBCA, 6 CHR).
- Runtime/decomp evidence: `Model3D.cpp`, `Object3D.cpp`, `BCFG.h`,
  `Overlay_17/func_ov017_0218eafc.cpp`, and the USA symbol anchors listed in
  the decomp research note. These prove loader paths, not per-member joins.

## Existing local readers and tools

| Tool/file | Current evidence | Boundary |
|---|---|---|
| `DqixGpcVerifier.cs` | **Proven:** reads GPC1/GPC2, decompresses members, validates CRC/name, records index/offset/length/compression and SHA-256. | No NSB structure or semantic meaning. |
| `DqixArchiveExtraction.cs`, `DqixAssetContainers.cs` | **Proven:** bounded GPC/NARC extraction, LZ10, exact NARC member matching, source hashes. | Numbered/NARC names may be absent; extraction does not establish pairing. |
| `Inspect-DqixPlayerArchives.ps1` | **Proven:** emits archive/member hash, size, name, native signature; marks semantic status `unknown`. | It only recognizes the first four bytes and does not parse MDL0/TEX0/JNT0/BCFG records. |
| `DqixTextureEvidence.cs` | **Proven:** validates BMD0/BTX0 headers, block ranges, MDL0 model/material dictionaries, 16-byte raw names, TEX0 texture/palette index lists and exact material bindings. | It does not expose full mesh, joint hierarchy, skin weights, or an external model-to-NSBTX archive relationship. |
| `Test-DqixNativeGeometryEvidence.cs` | **Proven:** parses BMD0 MDL0 model/shape counts, geometry commands, vertices/polygons, and SBC skin commands with joint-slot bounds/weights. | Joint slots are numeric object references; no authoritative joint names or cross-file skeleton ID. |
| `DqixModelResources.cs` | **Proven:** inventories BMD0/BCA0/BTA0/BMA0/BTP0; stages same-container animation; reads BCFG clip count/name table; validates exact source hashes. | BCFG is only a basic name extractor; cross-container attachment is explicitly tentative. |
| `DqixAreaScenes.cs` / `DqixCoverage.cs` | **Proven:** structural checks for BTA0/BMA0/BTP0 and broad native signatures. | Recognition/format validity is not compatibility or complete decoding. |
| `apicula-latest-windows\apicula.exe` via `DqixModelResources.cs` | **Proven:** pinned converter produces DAE geometry/joints and same-container skeletal clips; output is hash/version checked. | Converter identity/output is derived evidence, not proof of game-time assignment or DS rendering equivalence. |
| `DqixModelGeometry.cs`, `DqixModelRaster.cs` | **Proven:** consumes converted positions, indices, UVs, parent/rest/inverse-bind arrays and renders a deterministic preview. | It cannot promote a model to a compatible player part by itself. |
| `Invoke-DqixModelValidation.ps1` | **Proven:** hash-bound, bounded model validation/preview workflow. | It validates selected contexts; it does not infer item categories or attachment semantics. |

## Native inspection procedure

1. Preserve archive SHA-256, member name/index, stored and decoded bytes, and
   every wrapper step. Extract a member without renaming it; hash the decoded
   leaf. **Proven** identity requires exact bytes, not a matching stem.
2. Check the 16-byte Nitro header: expected magic is BMD0 (NSBMD), BTX0
   (NSBTX), BCA0 (NSBCA), BTA0 (NSBTA), BMA0 (NSBMA), or BTP0 (NSBTP);
   version/declared length/block table must be in bounds. A signature-only row
   is **proven format candidate**, not a usable asset.
3. For NSBMD, enumerate MDL0 blocks and model ordinals, fixed-width model and
   material names, shape/primitive counts, bounds, SBC commands, joint slots,
   weights, and material dictionaries. Record raw 16-byte names as well as
   trimmed display names. The local material reader proves MDL0-to-TEX0
   name/index evidence when the binding is in the same native payload.
4. For NSBTX, enumerate TEX0 image/palette dictionaries, raw names, dimensions,
   format, offsets, and hashes. Join to a model only on an exact material name
   and compatible raw-name/index evidence; missing or ambiguous entries reject
   the binding. Runtime `ApplyTexturesFromModel`/`NSBXX_LinkTEX0ToMDL0` proves
   that external TEX0 attachment exists, but not that arbitrary archive members
   are the intended pair.
5. For NSBCA, validate JNT0 and enumerate track target indices, frame count,
   key times, and referenced joint ordinals. Compare joint count/order and
   rest/bind transforms with the target NSBMD. A successful parse alone is
   **candidate**; a clip applied to the exact target with no rejected targets
   is the minimum **proven compatible** result.
6. For BTA0/BMA0/BTP0, record material/UV, colour, and pattern track targets,
   frame counts, material names, and texture/palette names. Require target
   material/name and texture/palette resolution. `DqixAreaScenes` and
   `DqixModelResources` provide native structural/track handling; BCFG event
   selection and game-time behavior remain separate.
7. For BCFG, read the existing header/name extractor, then retain raw bytes and
   offsets. The local reader proves clip count/name-table strings only. Start/end
   timing, frame rate, extension search, and association to a particular model
   require the decomp runtime path and a parsed fixture; do not invent them from
   filenames.

## Compatibility dimensions

| Dimension | Status and acceptance rule |
|---|---|
| Container/member identity | **Proven** when archive/member hashes, offsets, wrapper chain, and decoded bytes are retained. |
| Native family/header | **Proven** only after bounded header, declared length, block table, and expected block signatures validate. |
| Geometry | **Proven** when MDL0/shape/SBC bounds and geometry parse; vertex/polygon counts and bounds are evidence fields. |
| Material | **Proven** for each material only with a valid material dictionary and stable model/material ordinal/name; unsupported/conflicting index lists reject. |
| Texture/palette | **Proven** for a binding only when exact raw names and source bytes resolve to one TEX0 entry/palette; same-name-only joins are **candidate**. |
| Skeleton | **Inferred** from numeric SBC joint slots and converted parent/rest/inverse-bind arrays. A canonical skeleton ID, joint names, and cross-model equivalence are **unknown**. |
| Bone attachment | **Proven** that runtime attaches by numeric or named parent bone and queries matrices; required bone per player part and transform are **unknown** until captured. |
| NSBCA skeletal clip | **Candidate** after parse and joint-target comparison; **proven compatible** only after exact target application and frame sampling pass. |
| BTA/BMA/BTP | **Candidate** after native track parse; promote only when every target material and texture/palette resolves on the selected model. |
| BCFG package | **Proven** as a package-name/count source; clip-to-model and timing compatibility are **unknown** until package members and runtime lookup are joined. |
| Player slot/category | Runtime object indices for weapon/shield/head/accessory/extra are **proven**; archive prefix, item category, armor/foot/hand semantic mapping is **unknown/candidate**, never filename-proven. |

## Exact evidence gaps

- No local report currently emits one unified NSBMD record containing model name,
  material list, joint names/order, skin weights, and all external dependencies.
- `DqixTextureEvidence` proves material/name relationships but not the complete
  NSBMD geometry-to-skeleton correspondence or an NSBMD-to-NSBTX archive join.
- `Test-DqixNativeGeometryEvidence` exposes numeric joint slots, not a stable
  skeleton identity; converted DAE joint names cannot be assumed native names.
- NSBTX external texture selection, palette compatibility, and many-to-one reuse
  need a per-model fixture with exact raw-name and hash citations.
- BCFG timing/loop fields, extension resolution, and player package association
  are not fully decoded; existing BCFG output is insufficient for animation
  coverage claims.
- Runtime bone matrix attachment is decomp-proven, but target bone names,
  per-part transforms, and rejection behavior need debugger/runtime capture.
- The 11-object party offset table and numeric equipment mapping are known, but
  semantic categories and archive members are not proven; no “complete every
  item” claim is justified.

## Minimal compatibility report schema

One JSON row per proposed model/texture/animation/attachment relationship:

```json
{
  "schemaVersion": 1,
  "source": {"archivePath":"", "archiveSHA256":"", "memberName":"",
    "memberIndex":0, "memberOffset":0, "storedBytes":0, "decodedBytes":0,
    "decodedSHA256":"", "wrapperChain":[]},
  "native": {"family":"NSBMD|NSBTX|NSBCA|NSBTA|NSBMA|NSBTP|BCFG",
    "signature":"", "declaredBytes":0, "blocks":[]},
  "identity": {"modelOrdinal":null, "modelRawName":"", "materialOrdinal":null,
    "materialRawName":"", "textureRawName":"", "paletteRawName":""},
  "structure": {"vertices":null, "polygons":null, "joints":null,
    "jointOrder":[], "parentIndices":[], "trackTargets":[], "bounds":null},
  "compatibility": {"targetModelSHA256":"", "targetSkeletonId":"",
    "sourceSkeletonId":"", "textureStatus":"", "materialStatus":"",
    "boneStatus":"", "attachmentStatus":"", "animationStatus":"",
    "reasonCodes":[]},
  "evidence": {"status":"proven|inferred|candidate|unknown",
    "confidence":"high|medium|low", "runtimeValidated":false,
    "citations":[]}
}
```

Required reason codes include `invalid-header`, `missing-mdl0`,
`missing-texture`, `ambiguous-raw-name`, `joint-count-mismatch`,
`joint-order-mismatch`, `missing-bone`, `track-target-mismatch`,
`bcfg-association-unknown`, `runtime-not-captured`, and
`semantic-slot-unknown`. A report must preserve rejected and unknown rows;
absence of a row is not evidence of compatibility.

## Minimum promotion rule

Promote a relationship to **proven** only when exact source hashes, native
structure, dependency resolution, and the relevant runtime/application test
are all present. Keep converter previews, filename joins, archive order,
numeric object roles, and visually similar geometry as **inferred** or
**candidate**. Until the listed gaps are closed, expose rest-pose or
provenance-labelled previews and explicit rejection/unknown states only.

## Native skeleton/object evidence

Apicula native `info` reports now cover the traced sample models. The candidate
base `d_b209.nsbmd` exposes named native objects including `root`, `waist`,
`chest`, `head`, `weaponL`, `weaponR`, `leg1L`, `leg1R`, `skirt`, and other
limb nodes (21 objects, 11 joints). The sword `p_w024.nsbmd` is a rigid one-object
model with no skin terms; its native object is `p_w024`. This proves useful
attachment targets exist in the base, but does not by itself prove which hand
bone the sword uses. The required next native check is to trace the attachment
matrix/bone query while object 28 draws.

## Native bone-query evidence

The DeSmuME trace now captures calls to the native bone-matrix helper
`0x020B6C3C`. The player scene repeatedly queries bone indices `2`, `3`, `5`,
and `8`; at least the index-3 calls provide nonzero position/direction output
buffers in the captured session. These are **proven runtime bone-query indices**.

The mapping from these numeric indices to native names (`head`, `weaponL`,
`weaponR`, etc.) still requires joining each render context pointer to its
NSBMD model and comparing native object/joint tables. No user-facing bone name
is promoted from the numeric index alone.
