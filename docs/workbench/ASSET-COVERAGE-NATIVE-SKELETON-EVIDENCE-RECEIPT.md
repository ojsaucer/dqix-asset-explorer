# Native skeleton / rigid-part evidence receipt

**Scope:** research-only reconciliation of the `DQIX_DATA` native-player-model-info
reports, the controlled equipment trace, and USA decomp symbols. No code, ROM, save,
or asset was modified. Statuses are `proven`, `candidate`, or `unknown`.

## Decision summary

The following can be promoted now:

* **Base native model:** `d_b209.nsbmd` is a proven native model fixture with exact
  report identity, two pieces, two materials, embedded texture/palette, and the
  reported named object list. This promotes native model/object evidence, not a
  runtime bone ordinal mapping.
* **Weapon rigid model/role:** `p_w024.nsbmd` is a proven one-object rigid native
  model with a matched material, texture, and palette. The controlled Rusty Sword
  run directly loads it into object 28 and records the visible sword draw; its
  **controlled runtime weapon role** is promotable.
* **Shield rigid model/role:** `p_s009.nsbmd` is the equivalent proven one-object
  rigid native model. The controlled Rusty Shield run directly loads it into object
  29 and records the visible shield draw; its **controlled runtime shield role** is
  promotable.
* **Rigid structure generally:** a one-object report can promote native identity,
  material resolution, and rigid/no-skin structure when the report is hash-bound.
  It cannot promote a semantic slot or attachment bone by itself.

## Evidence ledger

| Subject | What is proven now | What is not proven |
|---|---|---|
| `d_b209` base | `DQIX_DATA/evidence/native-player-model-info/4a12bb78abbc0e26-d_b209.info.txt`; model `d_b209`, 2 pieces, 21 named objects, 2 materials, embedded texture/palette. | The report’s 21 displayed objects are not a proven 11-entry runtime matrix order. | 
| Base names | `root`, `d_b209`, `waist`, `chest`, `arm1L/2L/3L`, `weaponL`, `arm1R/2R/3R`, `weaponR`, `head`, `manto1`, `leg1L/2L/3L`, `leg1R/2R/3R`, `skirt`. | Which numeric query is `weaponL`, `weaponR`, `head`, or any other name. |
| `p_w024` | `7e1e8d0a417dec53-p_w024.info.txt`; one object (`p_w024`), one resolved material/texture/palette; rigid native fixture. Direct trace load to object 28. | Its attachment target and transform. |
| `p_s009` | `7e1e8d0a417dec53-p_s009.info.txt`; one object (`p_s009`), one resolved material/texture/palette; rigid native fixture. Direct trace load to object 29. | Its attachment target and transform. |
| Other rigid samples | `p_h030b`, `d_f004`, `d_h030c`, `d_m304`, and `d_s190` reports establish one-object native fixtures; companion texture/model paths are separately observed. | Helm/face/other semantic slot assignment; attachment bone; visibility contribution. |
| `p_b162`, `p_b209` | Reports establish multi-object native models; controlled paths associate them with body/trouser-looking changes. | A complete “base” promotion or semantic body/leg slot claim. |

## Runtime role boundary

USA Overlay 17 static data proves the party-0 task/object arithmetic:

```text
kind 0..9 -> object 0,19,20,21,22,23,25,27,28,29
```

`BuildOffsetTable02072e34` proves this is a task-to-object mapping, not a slot
label. The controlled trace proves `p_w024` at kind 8/object 28 and `p_s009` at
kind 9/object 29. The direct `SetModelFromFile` capture and visible controlled
changes are sufficient to promote those two **observed runtime roles**.

Do not replace this with the local variable names in
`func_ov017_0218eafc.cpp`: the source calls object 28 `accessoryId`, object 29
`extraId`, and object 21 `shieldId`, while the controlled resources show sword,
shield, and helm paths respectively. The conflict makes those names unsuitable
as semantic evidence. The resource/object relationship is proven; the broader
kind/category table remains unresolved.

## Bone trace and decomp evidence

The trace hook at `0x020B6C3C` records a render context, numeric `boneIndex`, and
matrix/direction output pointers. The captured session repeatedly queries indices
`2`, `3`, `5`, and `8`; index 3 has nonzero output in the cited sample. This proves
runtime numeric bone queries, not their names or owning model. The contexts were
not joined to the loaded `d_b209` instance.

Relevant pinned decomp anchors:

* `Model3D::GetBoneIndex` searches the model `boneList_` by a zero-padded native
  name; this proves named lookup exists, not the `d_b209` ordinal.
* `NSBXX/JAC.cpp::InitializeModelAnimationFromJAC` takes JAC target bytes as
  numeric bone-matrix ordinals; numeric animation targets are therefore expected.
* `Object3D::MaybeUpdateBonePositions` and the attachment/draw paths query and
  apply bone matrices; attachment machinery is proven, target identity is not.
* USA symbols identify `Object3D::SetModelFromFile`/Overlay-17 task loading and
  `Object3D::ApplyAnimations`; symbols anchor the data flow but do not bind a
  particular archive member or context.

## Remaining status

| Claim | Status | Reason |
|---|---|---|
| `d_b209` is a valid named base/skeleton fixture | **proven** | Native report and exact model identity. |
| `d_b209` object names are attachment names available to lookup | **proven** | Names include `weaponL`, `weaponR`, and `head`. |
| `p_w024` is the observed Rusty Sword rigid model | **proven** | Hash-bound controlled path, direct load, object 28, draw evidence. |
| `p_s009` is the observed Rusty Shield rigid model | **proven** | Hash-bound controlled path, direct load, object 29, draw evidence. |
| `p_b162`/`p_b209` are promotable body/base slots | **candidate** | Resource changes are observed, but semantic/body joins are incomplete. |
| `p_h030b` and companion resources are a promotable head/helm slot | **candidate** | Controlled helm correlation, but multi-resource role and draw join remain. |
| Trace index 2/3/5/8 maps to a named `d_b209` object | **unknown** | No context-pointer → model → native-list join. |
| Sword uses `weaponL` or `weaponR`; shield uses a named target | **unknown** | Visible alignment and numeric index alone are insufficient. |

## Smallest proof still required for attachment bones

### Static minimum

1. For the exact hash-bound `d_b209.nsbmd`, emit the raw MDL0 bone-list entries:
   ordinal, 16-byte name, parent ordinal, and matrix-list ordinal. Resolve the
   21-object versus 11-joint count explicitly; emit a complete permutation if
   they differ.
2. Follow the caller of `0x020B6C3C` and the Overlay-17 attachment/draw path far
   enough to identify the render-context pointer, the numeric index source, and
   the model matrix array. A symbol/name or object ID alone is not sufficient.

### Runtime minimum

In one clean, hash-bound run, capture the `d_b209` load, its `Model3D`/context
pointer, the same context at `0x020B6C3C`, queried index, output matrix, and the
rigid child resource/object. Repeat with one controlled sword (then shield)
change. Promotion requires the named native entry, finite matrix, and visible
rigid part to agree across both runs; otherwise retain `candidate` or `unknown`.

Until that join exists, promote native structure and the two observed rigid
runtime roles only. Do not promote `weaponL`, `weaponR`, `head`, `waist`, or any
numeric bone mapping as an attachment contract.
