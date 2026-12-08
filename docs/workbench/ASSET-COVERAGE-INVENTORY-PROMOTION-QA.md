# Asset coverage inventory: promotion and QA contract

Status: research/design only (2026-10-22). This document changes no code, ROM,
or extracted asset. It defines when an inventory row may move from `unknown` or
`candidate` to `proven` and `3d-compatible`.

## 1. Status model and invariants

- `semantic.status` and `rendering.threeDStatus` are independent. A proven
  item/slot relationship may still have unknown 3D compatibility; a valid model
  may still have unknown item semantics.
- Allowed rendering values are `unknown`, `non-3d`, `3d-incompatible`, and
  `3d-compatible`. `proven` is a claim status, not a substitute for a reason.
- Every discovered row remains visible, including missing, malformed,
  duplicate, unsupported, non-3D, and unjoined evidence. No row is dropped to
  improve coverage.
- Missing or conflicting evidence fails closed to `unknown` or
  `3d-incompatible`; it never promotes by filename, archive order, visual
  similarity, numeric kind, or user selection.

## 2. Deterministic identity and exact evidence

### Required inventory identity

1. The snapshot records `schemaVersion`, `indexId`, generation time,
   `sourceSetHash` (SHA-256), and complete source manifests.
2. `rowId` is `sha256:<canonical-source-key>`, where the canonical key contains
   source archive SHA-256, exact member name, decoded member SHA-256, native
   signature, and structural offset/length (or an explicit trace-only key).
   Canonical serialization, field order, encoding, and hex casing are fixed.
3. IDs are stable across runs with identical bytes, unique within the snapshot,
   and rows are sorted by `rowId`. A changed byte, archive, member, or offset
   produces a different identity; IDs are never hand-assigned or recycled.
4. Every hash is lowercase SHA-256 over the declared byte domain. Record whether
   it covers the archive, stored member, decoded member, trace/state capture, or
   exported evidence. A hash without its domain is invalid evidence.

### Required row evidence

- Preserve source path, archive hash, exact member name, member offset/length,
  decoded member hash, native signature, and parse result.
- Preserve all eight raw NAT words and the decoded NAT hash plus record offset
  and length when a NAT record exists. Do not label a word as an ID or category
  until the runtime lookup proves that meaning.
- Preserve each runtime trace ID, trace/state SHA-256, controlled before/after
  state, party index, lookup key/pointer, generated path, member hash, and
  written/drawn object index. Trace IDs are unique and immutable.
- Preserve model references, texture references, skeleton IDs, required bones,
  attachment evidence, parser/version, and a reason for every rejection or
  unresolved field.

## 3. Promotion ladder

### Unknown → candidate

Create or retain `candidate` when at least one real source observation exists
(inventory member, NAT structure, or runtime trace), but the join or meaning is
not proven. Candidate status requires a source hash, deterministic row ID, and
an explicit uncertainty/reason. A candidate may be rendered for diagnosis only;
it is not a proven asset, slot, model, or complete assembly.

### Candidate → proven 3D-compatible

Promote only after **all** gates below pass for the same row and source set:

1. The complete inventory is identified and hash-verified; no relevant source
   is missing, duplicate, stale, truncated, or unjoined without an explicit
   unjoined record.
2. The runtime trace is controlled and reproducible: one known change, stable
   trace/state hashes, exact lookup/key relationship, generated resource path,
   exact member hash, and resulting object/attachment slot are captured in the
   same run. Text labels and `kind` alone do not qualify.
3. The model parses as the claimed native model format with bounded, nonzero
   geometry and no parser warnings that affect rendering. All required model
   references resolve to exact hash-bound members.
4. Every material has a resolved texture/image and palette (or an explicitly
   proven native material path). Texture names, dimensions, formats, and hashes
   match the model request; an unresolved external texture blocks promotion.
5. The source skeleton and target skeleton are identified by deterministic
   skeleton IDs and compared by hierarchy, joint identity/order, bind/rest
   transforms, and required joint references. Required bones exist and the
   compatibility result is `yes`; unknown animation or skeleton data blocks.
6. Attachment is proven by runtime evidence: the part is loaded/drawn at the
   expected object or bone attachment, transforms are captured, and the
   attachment remains correct across the required controlled state change.
   Filename prefixes, object-count similarity, and visual resemblance do not
   prove attachment.
7. The evidence record has no unresolved required resource, conflicting trace,
   hash mismatch, unsupported feature, or unexplained fallback. A reviewer can
   reproduce every positive claim from the recorded hashes and trace IDs.

Promotion sets `rendering.threeDStatus=3d-compatible` and records a provenance
claim with evidence hashes, test run, reviewer, and timestamp. It does not
automatically promote `semantic.status`; item/slot semantics need their own
exact NAT/runtime/decomp correlation.

## 4. Classification and rejection rules

### Non-3D

Set `non-3d` only when the exact hash-bound resource is conclusively a declared
non-model type (for example BTX0-only texture, CHR/font, audio, map, or metadata)
and the inventory/parser confirms that no required model is part of the row.
Record the native signature, parser result, and reason. A texture-only member
can support a model row but cannot itself be promoted as a 3D model.

### 3D-incompatible

Use `3d-incompatible` for a valid 3D resource that cannot satisfy the target:
malformed geometry, missing material/texture, unsupported primitive/skin,
missing required bone, skeleton mismatch, invalid attachment, or rejected
runtime load. Record a stable reason code and all failing evidence. Do not
convert this to `unknown` merely because a better candidate may exist.

### Unknown / quarantine

Use `unknown` for absent or ambiguous identity, incomplete inventory, unverified
join, untested animation, unresolved external resource, or conflicting sources.
Quarantine malformed rows and reject the snapshot consumer if required fields
are absent. Keep the row and its counts in the report.

## 5. Full-inventory QA and promotion checklist

Before any promotion, the QA report must include:

- source-set hash and a count of every discovered source/member, NAT record,
  runtime trace, model, texture, skeleton, attachment, and row;
- counts by status: unknown, candidate, proven, non-3D, 3D-incompatible, and
  3D-compatible, plus joined, unjoined, duplicate, corrupt, unsupported, and
  assembly-required;
- reconciliation equations showing `all discovered = classified + unresolved`
  and `all evidence = joined + explicit unjoined`; zero is a reported count,
  not an omitted field;
- duplicate-ID and duplicate-trace checks; canonical re-run equality for IDs,
  ordering, hashes, and counts;
- exact archive/member/decoded hashes and byte lengths for every promoted row;
- runtime replay logs and state hashes, model/texture parse output, skeleton
  comparison, attachment capture, and reviewer sign-off for each gate;
- a list of every blocked promotion with row ID, status, reason code, and the
  missing evidence needed to retry.

`coverage.complete` is true only when every discovered input is classified or
listed in explicit unjoined evidence and all reconciliation checks pass. Any
count mismatch, stale source-set hash, missing row, nondeterministic ID, or
unexplained evidence loss keeps it false and blocks all-inventory claims.

## 6. Minimal reviewer decision

For each proposed promotion, record `PASS`/`FAIL` for hash identity, runtime
trace, model, texture, skeleton, attachment, classification, deterministic ID,
and count reconciliation. Only all-pass rows may become `3d-compatible`; a
failed or skipped check remains candidate/unknown or 3D-incompatible with its
reason. No code, ROM, or asset modification is part of this QA process.
