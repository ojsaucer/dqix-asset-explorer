# Native bone-order proof for `d_b209`

**Scope.** Research-only result for the question “which native name does a
runtime bone index mean for `d_b209`?” No ROM, source, code, or asset was
modified. Status is **unknown / not promotable**: the current evidence proves
the two sides separately, but not their join.

## Evidence inspected

### Native Apicula report

Command: `apicula.exe info <d_b209.nsbmd>`.

* Input SHA-256: `07A68A21750D2CC423E0CB002E79CF92F03A7926F2792B90A22F33FC0E178DF4`.
* Report: `C:\Users\johnn\AppData\Local\Temp\opencode\d_b209-native-info.txt`.
* The report identifies one model named `d_b209`, two pieces, and **21
  objects** in this order:

```text
0 root       1 d_b209     2 waist      3 chest
4 arm1L      5 arm2L      6 arm3L      7 weaponL
8 arm1R      9 arm2R     10 arm3R     11 weaponR
12 head     13 manto1    14 leg1L    15 leg2L
16 leg3L    17 leg1R    18 leg2R    19 leg3R
20 skirt
```

* It reports two materials (`d_b209_00`, `d_b209_01`) and the embedded
  texture/palette. This establishes native model identity and named native
  object records, not the meaning of a debugger bone integer.
* The earlier workbench review summarizes the same fixture as 21 objects and
  11 joints: `docs/workbench/ASSET-COVERAGE-NSB-MODEL-COMPATIBILITY-RESEARCH.md:153-160`.
  The Apicula text itself does **not** print a compact 11-entry joint ordinal
  table. Do not silently equate “object order” with “bone order”.

### Decomp/static semantics

Pinned source: `ZevyaDev/dqix-decomp`, commit
`e40c44b35bc9583a8a0afaca2e8751f8da294533`.

* `src/Graphics/Model3D.cpp` (`GetBoneIndex`, approximately lines 194-198)
  zero-pads a requested name to the native 16-byte name width and calls
  `NSBXXNameList_SearchIndex(&rawInternalModel_->boneList_, ...)`. This proves
  that a native name lookup can produce an index, but no call site here proves
  the index for a particular `d_b209` object.
* The same file (`ProcessRawFile`, approximately lines 70-190) obtains the
  first MDL0/internal model and populates the render context. It proves model
  context ownership, not the address-to-asset identity of a captured context.
* `src/Graphics/NSBXX/JAC.cpp` (`InitializeModelAnimationFromJAC`, lines
  32-52) sets animation entry count from `model->numBoneMatrices_` and stores
  each JAC track target as `flagsAndTargetBoneMatrix_ >> 24`. This proves that
  JAC targets are numeric bone-matrix ordinals.
* `src/World/Object3D.cpp` (`MaybeUpdateBonePositions` and attachment/draw
  paths, approximately lines 1823-1847 and 870-878) proves that Object3D can
  render a model and query/update bone matrices. It does not name the target
  for this player/equipment run.

### ddebugging bone trace

Trace: `ddebugging/dqix-equipment-trace.log`; hook definition:
`ddebugging/dqix-equipment-trace.lua:183-185, 223`.

* The hook at native address `0x020B6C3C` records `context`, `boneIndex`, and
  output pointers. At log lines **14867252, 14867258, 14867268, 14867272**,
  context `0x022AD398` is queried for indices **2, 8, 5, 3**. Index 3 has
  nonzero matrix/direction output (`0x027E35E4` / `0x027E35C0`); the other
  three calls in that sample have null output pointers.
* Other contexts (`0x022CF934`, `0x022BE030`) receive the same index pattern.
  Thus the trace proves repeated numeric queries, not that any one context is
  `d_b209`.
* Object draw lines **1304747-1304748** show objects 29 and 28 drawing, but an
  object draw ID is not a bone index and does not identify the parent model.
  Existing controlled-load evidence proves object 28 is the sword and 29 the
  shield (`ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md:155-183`);
  that still does not prove a `d_b209` bone name.

## What is and is not proved

| Claim | Result | Why |
|---|---|---|
| `d_b209.nsbmd` has native names such as `waist`, `weaponL`, `weaponR`, `head` | **Proven** | Apicula report, exact model hash above |
| Runtime code uses numeric bone-matrix indices | **Proven** | JAC target extraction; `0x020B6C3C` trace |
| The trace’s index 2/3/5/8 belongs to `d_b209` | **Not proven** | No context-pointer → loaded NSBMD join |
| Index 2 means `waist` (or any other listed name) | **Candidate only** | Requires an unverified ordinal convention |
| Index 3 is the sword/hand attachment | **Not proven** | Nonzero output is not semantic identification |
| `weaponL`/`weaponR` are valid attachment names in the base model | **Proven as native names** | Not proof of which one the observed item uses |

## Candidate mapping (never promote as fact)

The only reproducible candidate is the **object-order hypothesis**: assume
Apicula’s displayed object ordinal equals the runtime `boneList_` ordinal.
Under that assumption, the queried values would be:

| Runtime index | Candidate name under object-order hypothesis | Status |
|---:|---|---|
| 2 | `waist` | `candidate/low` |
| 3 | `chest` | `candidate/low` |
| 5 | `arm2L` | `candidate/low` |
| 8 | `arm1R` | `candidate/low` |

This hypothesis is weak because the report lists 21 objects while the review
reports 11 joints, and because a render object list can contain non-bone
objects. A compact-joint-order alternative (for example, counting only the
11 joint records) cannot be enumerated from the retained report without
inventing which records were omitted. `weaponL`, `weaponR`, and `head` are
therefore plausible semantic targets, not mappings for 2/3/5/8.

## Required proof to promote a mapping

### Static proof

1. Preserve the exact NSBMD/member hash and emit the raw MDL0 `boneList_`:
   entry ordinal, 16 raw name bytes, parent ordinal, and the native model or
   render-context pointer used at load.
2. Disassemble/annotate the `0x020B6C3C` caller and the attachment caller.
   Show which pointer is the model/render context and where the numeric index
   is read, range-checked, and resolved into the bone matrix array.
3. Prove the model’s joint-to-matrix order from the MDL0 structures or from a
   complete JAC target table. Counts must agree; if a permutation exists, emit
   the complete permutation rather than assuming order.

### Runtime proof

1. In one hash-bound run, capture the model load of `d_b209.nsbmd`, its
   `Object3D`/`Model3D` pointer, render-context pointer, and the exact
   `0x020B6C3C` call. The context must equal the one carrying the queried
   index.
2. Capture the attachment call or a controlled one-item change that changes
   only the target part. Record index, parent object, matrix output, resource
   hash, frame, and before/after screenshots; repeat the run.
3. Demonstrate that the captured matrix corresponds to the named native entry
   (same ordinal/parent hierarchy and bounded transform), and that the visible
   rigid part follows that matrix. A visual match alone is insufficient.

## Fail-closed promotion rules

Promote `proven/high` only when exact identity, complete native order, unique
name resolution, parent hierarchy, finite transform, and repeated runtime
application all agree. Otherwise retain `candidate`, `unknown`, or `rejected`.

Fail closed on missing/stale reports; missing context-to-model join; model or
archive hash mismatch; 21-vs-11 count disagreement without a complete
permutation; duplicate/ambiguous names; out-of-range JAC/runtime targets;
missing parent or transform; null/unattributed matrix output; cache-hit origin
that cannot be identified; or conflicting static/runtime evidence. Use reason
codes `identity-mismatch`, `joint-count-mismatch`, `joint-order-mismatch`,
`ambiguous-joint-name`, `missing-bone`, `attachment-unknown`, and
`runtime-not-captured` as applicable. Never infer a hand, head, or equipment
slot from object ID, archive order, visual alignment, or numeric index alone.

## Additional derived-order evidence (2026-10-23)

The hash-bound clean conversion `DQIX_DATA/evidence/player-model-samples-full-pd-v2/dae/4a12bb78abbc0e26-d_b209/d_b209.dae` (SHA-256
`0ecca0ac656ac3a0d6e577f2233af1ebdcc232080574c1f27f718f2119659feb`)
contains 11 JOINT nodes in this order:
`root, waist, chest, manto1, arm1L, arm2L, arm1R, arm2R, head, leg1L, leg1R`.
This agrees with the independently reported 11-joint count and provides a
usable viewer-side canonical order for the converted DAE. It does **not** close
the native index proof: the DAE is converter output, and no retained artifact
binds its joint ordinal to the runtime `0x020B6C3C` context/index. Native
mapping therefore remains candidate/unknown.
