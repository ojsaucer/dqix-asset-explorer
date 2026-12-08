# Skeleton attachment promotion skeleton

Status: research-only contract. This adds no ROM, extracted asset, or UI
behavior. It is intentionally small: it defines the evidence boundary before
an inventory row can claim a player-part attachment.

## Evidence baseline

The native-player-model-info receipt identifies the exact `d_b209.nsbmd`
fixture and its native names: `root`, `waist`, `chest`, `weaponL`, `weaponR`,
`head`, and the remaining listed objects. Those names are real native names,
not a proven runtime ordinal table. The report describes 21 objects while the
retained review describes 11 joints; object order must therefore not be used as
bone order.

The ddebugging bone trace at `0x020B6C3C` proves repeated numeric queries
(2, 3, 5, and 8), but does not join a context pointer to the loaded `d_b209`
instance or resolve an index to a name. A non-null matrix is not semantic
proof. Thus `weaponL`, `weaponR`, `head`, and every 2/3/5/8 mapping remain
`candidate` or `unknown` until the missing join is captured.

The controlled direct-load evidence is stronger for rigid runtime rows:
`p_w024.nsbmd` (Rusty Sword) loads/draws at object 28 and
`p_s009.nsbmd` (Rusty Shield) loads/draws at object 29, with exact native
reports and resolved material/texture/palette. This promotes the observed
runtime object/role attachment, not a named bone or a general item category.

## Row contract

The validator consumes rows with these fields (extra fields are retained):

```json
{
  "rowId":"stable source key",
  "baseModel":"d_b209",
  "nativeInfo":{"exact":true,"names":["weaponL","weaponR","head"]},
  "boneTrace":{"contextJoined":false,"index":3,"name":null},
  "child":{"member":"p_w024.nsbmd","exactHash":true,"loaded":true,
    "drawn":true,"object":28},
  "controlledChange":true
}
```

Promotion is allowed only when base identity, native report identity, exact
child identity/load, direct draw/object evidence, and a controlled change all
pass. The resulting `attachmentStatus` is `proven` and records `object-28` or
`object-29`; it must not invent a bone. A missing or unjoined bone trace is
`unknown`; a name/index hypothesis backed by native names but lacking the
runtime join is `candidate`. Conflicting, stale, or incomplete evidence stays
`unknown` (or is rejected by the caller), never promoted by filename, visual
alignment, object order, or numeric index.

## Required output and review gates

The output keeps every input row and adds `promotionStatus`,
`attachmentStatus`, `boneStatus`, `reasonCodes`, and `evidence`. A proven
attachment may have `boneStatus=unknown`; these statuses are independent.
The validator must specifically reject a row that claims `weaponL`/`weaponR`
from index 2/3/5/8 without a context-to-model and native bone-list join.

Minimum future bone proof: hash-bound `d_b209` MDL0 bone-list entries (raw
name, parent, matrix ordinal), the trace context/model pointer join, finite
matrix output, and repeated controlled sword/shield application. Until all
agree, preserve candidate/unknown mappings and report the missing evidence.

References: `ASSET-COVERAGE-NATIVE-SKELETON-EVIDENCE-RECEIPT.md`,
`ASSET-COVERAGE-NATIVE-BONE-ORDER-PROOF.md`,
`ASSET-COVERAGE-PLAYER-EQUIPMENT-SEMANTICS-RESEARCH.md`, and
`ddebugging/dqix-equipment-trace.log`/`.lua`.
