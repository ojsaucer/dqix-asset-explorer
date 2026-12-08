# Asset coverage: DAE/native skeleton comparison

Status: research-only implementation design. This document changes no code, ROM,
archive, or extracted asset. It defines a read-only comparison report for clean
converted DAE joint reports against native NSBMD/BCA0 evidence.

## 1. Evidence boundary

The comparison has two independently identified inputs:

* **DAE report:** output from the pinned converter, with source NSBMD/BCA0
  hashes, mesh/skin state, ordered joint rows, parent rows, rest/local and
  inverse-bind transforms, influence summaries, attachment hints, and report
  version/hash.
* **Native report:** bounded BMD0/MDL0/SBC and BCA0/JNT0 inspection, retaining
  archive/member identity, decoded hash, model ordinal, raw names, numeric joint
  slots, parent/hierarchy evidence, track targets, and native block receipts.

Conversion proves what the converter emitted; it does not prove DS runtime
assignment or cross-file skeleton identity. A native parse proves structure, not
semantic slot meaning. Keep both reports and every rejected/unknown comparison.
Use exact decoded hashes and archive/member metadata; filename or stem matches
are only candidate evidence.

## 2. Canonical comparison row

Emit one row per DAE mesh-to-native model and, separately, per DAE clip-to-native
BCA0 candidate:

```json
{
  "source": {"daeHash":"", "nativeHash":"", "archiveHash":"",
    "memberName":"", "modelOrdinal":null, "converterVersion":""},
  "dae": {"meshKind":"rigid|skinned|unknown", "jointCount":null,
    "joints":[], "parents":[], "attachments":[], "influences":{}},
  "native": {"family":"NSBMD|BCA0", "jointCount":null,
    "joints":[], "parents":[], "trackTargets":[], "attachments":[]},
  "comparison": {"status":"proven|inferred|candidate|unknown|rejected",
    "confidence":"high|medium|low|unknown", "checks":[], "reasonCodes":[]}
}
```

Each joint entry should retain `ordinal`, `rawName`, `normalizedName`, parent
ordinal, source location, and any transform/slot evidence. Do not overwrite raw
names with normalized values. A comparison must identify whether the native row
is a model skeleton, an animation target skeleton, or only a numeric SBC slot
set.

## 3. Joint count and order

Run checks in this order:

1. Verify both source identities, native headers/block ranges, DAE report hash,
   and report schema/version. Missing or duplicate identity blocks comparison.
2. For a skinned DAE, compare the ordered skin-joint count with the native
   model’s usable joint/object count. For a DAE clip, compare its target-joint
   domain with BCA0/JNT0 targets, not with vertex count or animation track count.
3. Require equal counts for an exact skeleton claim. Every DAE ordinal must map
   to exactly one native ordinal; every native joint used by the model must be
   accounted for. A subset is a candidate mapping, never compatibility.
4. Compare parent ordinals after mapping. A reordered but otherwise identical
   list is not an exact match unless a complete, unambiguous permutation is
   recorded and all track/SBC references are remapped and rechecked.
5. Compare rest/local, bind, and inverse-bind transforms when both sides expose
   them. Use bounded finite numeric tolerances recorded in the report; never
   treat absent transforms as equal.

Native SBC joint slots are numeric object references. They are useful structural
 evidence but are not authoritative names or a canonical cross-model skeleton
 ID (see `ASSET-COVERAGE-NSB-MODEL-COMPATIBILITY-RESEARCH.md`).

## 4. Name normalization

Preserve each raw fixed-width native name, including bytes/length where available,
and the DAE XML name. Derive a display/compare key using only documented,
lossless operations:

1. decode the declared character representation, replacing invalid bytes with a
   diagnostic rather than silently guessing;
2. trim native NUL padding and surrounding ASCII whitespace;
3. apply Unicode invariant case folding only for the comparison key;
4. normalize separator spelling (`-`, `_`, and `.`) only into a separate alias
   key, never into the raw/display name;
5. remove a converter-only prefix/suffix only when the converter receipt defines
   it, retaining the pre-normalized key and rule name.

Exact raw-name equality is **high**-confidence name evidence. A unique
case-folded/trimmed match is **medium** evidence. Alias-only, generated, empty,
duplicate, or absent names are not name proof. If names disagree but ordinal,
parent, transforms, and all targets agree, label the skeleton `inferred` or
`candidate` and include `joint-name-mismatch`; do not silently rename native
joints. Duplicate normalized keys make the name check ambiguous and block
promotion.

## 5. Rigid versus skinned parts

Classify each DAE mesh independently:

* **Skinned:** skin controller exists, joint list and influence arrays are
  present, every vertex has bounded valid influences, and inverse-bind data is
  finite. Compare the full skeleton and all influence joint ordinals.
* **Rigid:** no skin controller and no joint influences; retain instance/world
  transform, geometry, material, and any explicit attachment metadata. A rigid
  mesh may be attached to a proven parent bone, but it does not establish a
  skeleton or become compatible merely because it is visually aligned.
* **Unknown/rejected:** skin is malformed, influences reference missing joints,
  a supposedly rigid mesh has partial skin fields, or multiple merged meshes
  have incompatible skeleton metadata. Do not coerce these into rigid parts.

For rigid parts, require an independently evidenced parent bone and transform.
For skinned parts, reject nonunit/unsupported weights and incomplete influence
domains; the current DAE pipeline explicitly does not support nonunit skinning.
Record geometry compatibility separately from skeleton compatibility.

## 6. Attachment bones and parts

Represent an attachment as `{partId, parentOrdinal, parentRawName,
transform, source, status}`. Compare in this order:

1. exact native runtime/object trace or a native attachment record;
2. exact mapped ordinal plus matching parent hierarchy;
3. exact raw/normalized name, only when native names are authoritative;
4. converter/report hint or visual alignment, which remains candidate evidence.

An attachment passes structural validation only when its parent resolves once,
its transform is finite and bounded, and the part’s required geometry/material
dependencies resolve. A part with no resolved parent is `unknown`, not root-
attached by default. Runtime evidence that objects query bone matrices proves
the mechanism, not the required bone for every part; preserve that distinction.

## 7. Confidence and promotion

Use two fields: `status` for evidence strength and `confidence` for completeness
of the checks. Suggested labels:

| Result | Required evidence |
|---|---|
| `proven/high` | exact hashes; bounded native/DAE reports; equal count/order or complete mapping; parent/transforms and targets pass; exact attachment or runtime application pass |
| `inferred/medium` | multiple independent structural checks agree, but names, runtime application, or semantic assignment is incomplete |
| `candidate/low` | parse succeeds, or filename/visual/same-container evidence suggests a relationship |
| `unknown/unknown` | required evidence is absent, ambiguous, stale, or not comparable |
| `rejected/low` | a deterministic incompatibility or malformed input is observed |

`proven` is reserved for the exact target after native application or an
equivalent bounded application test with no rejected joint/track target. A DAE
preview, same-container relationship, matching count, or visual similarity
cannot promote a row by itself.

## 8. Fail-closed rules

Reject or mark unknown, with a reason code, on any of the following:

* missing/mismatched source hash, converter receipt, archive/member identity, or
  native header/block bounds;
* DAE/native joint count mismatch, duplicate/ambiguous normalized names, missing
  parent, parent-cycle, order mismatch without a complete permutation, or
  non-finite/out-of-bound transforms;
* BCA0 track target outside the native joint domain, target-order mismatch,
  incompatible channel shape, or unverified frame bounds;
* partial skin data, invalid influence joint/weight, unsupported nonunit weight,
  missing required material/texture, or unresolved attachment parent;
* multiple native models or multiple candidate members when the pairing rule
  requires one exact target;
* stale/incomplete reports, conflicting evidence, or a parser that silently
  dropped a row.

Required reason codes include `identity-mismatch`, `invalid-native`,
`joint-count-mismatch`, `joint-order-mismatch`, `joint-name-mismatch`,
`ambiguous-joint-name`, `parent-mismatch`, `transform-mismatch`,
`track-target-mismatch`, `missing-bone`, `partial-skin`, `unsupported-weight`,
`attachment-unknown`, `association-unknown`, and `runtime-not-captured`.

Never invent a skeleton ID, root, bone name, transform, slot, or fallback mesh.
Keep rejected rows and unknown rows visible; absence of a row is not coverage.
