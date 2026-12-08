# Equipment Inventory Index Design

Status: design-only; this document does not assert that unresolved numeric
values have semantic meanings. The index is a read-only, hash-bound catalog of
every player-equipment candidate discovered from item data, runtime traces, or
player GP2 archives.

## Goals and invariants

- Emit one stable row per candidate, including candidates that are non-3D,
  malformed, missing, or not yet semantically classified.
- Preserve raw evidence alongside derived labels; never replace unknown with a
  guessed slot, model, category, or compatibility result.
- Join evidence by exact source/member hashes and offsets, not by filename,
  archive order, visual similarity, or prefix (`p_w`, `p_b`, etc.).
- The index is a snapshot. `indexId` and `sourceSetHash` identify the complete
  input set; row IDs are deterministic from source identity and structural
  location.

## Top-level format

The canonical artifact is UTF-8 JSON, with stable object keys and arrays sorted
by `rowId`. Unknown scalar values are `null`; unknown status is explicit.

```json
{
  "schemaVersion": 1,
  "indexId": "equipment-<date>-<sourceSetHash>",
  "sourceSetHash": "sha256:<hash>",
  "generatedAt": "<RFC3339>",
  "coverage": {"candidateCount": 0, "traceCount": 0, "natRecordCount": 0,
               "gp2MemberCount": 0, "complete": false},
  "rows": [],
  "sources": []
}
```

`complete` is true only when all discovered NAT records, all runtime trace
rows, and all relevant members of `chara_pc.gp2` and `chara_pd.gp2` are either
joined to a row or listed in an explicit `unjoinedEvidence` report.

## Candidate row schema

Each `rows[]` object MUST contain the following shape (additional namespaced
fields are allowed):

```json
{
  "rowId": "sha256:<canonical-source-key>",
  "displayName": null,
  "candidateKind": "item|appearance|resource|trace-only|unknown",
  "semantic": {
    "slot": "body|face|hair|weapon|shield|head|armor|hand|foot|accessory|extra|unknown",
    "status": "proven|inferred|candidate|unknown",
    "numericKind": null,
    "appearanceIndex": null,
    "recordIndex": null,
    "confidence": "high|medium|low|unknown"
  },
  "nat": {
    "archivePath": "files/data/prm/itemdt.gp2",
    "memberName": "itemdt_en.nat",
    "memberSha256": "sha256:<decoded-member-hash>",
    "recordIndex": null,
    "recordOffset": null,
    "recordLength": 32,
    "rawWordsLE": [],
    "keyWordOffset": null,
    "categoryWordOffset": null,
    "structuralStatus": "record-boundary|header|unresolved|absent"
  },
  "runtime": [{
    "traceId": "",
    "stateHash": "sha256:<state-or-capture>",
    "itemLabel": null,
    "partyIndex": null,
    "kind": null,
    "entryPointer": null,
    "entryOffset18": null,
    "generatedResourcePath": null,
    "objectIndex": null,
    "beforeAfter": "changed|unchanged|unknown",
    "traceStatus": "observed|candidate|unresolved"
  }],
  "gp2": [{
    "archivePath": "files/data/pack_lv5/chara_pc.gp2",
    "archiveSha256": "sha256:<archive-hash>",
    "memberName": "p_w024.nsbmd",
    "memberSha256": "sha256:<decoded-member-hash>",
    "nativeSignature": "BMD0|BTX0|CHR0|BCFG|unknown",
    "memberOffset": null,
    "memberLength": null
  }],
  "rendering": {
    "threeDStatus": "3d-compatible|3d-incompatible|non-3d|unknown",
    "nativeSignature": "BMD0|BTX0|unknown",
    "modelReferences": [],
    "textureReferences": [],
    "skeletonId": null,
    "requiredBones": [],
    "rejectionReason": null
  },
  "compatibility": [{
    "targetSkeletonId": null,
    "sourceSkeletonId": null,
    "compatible": "yes|no|unknown",
    "reason": "",
    "confidence": "high|medium|low|unknown"
  }],
  "provenance": [{
    "type": "runtime-trace|nat-structure|gp2-member|decomp|user-selection",
    "sourceRef": "",
    "sourceSha256": null,
    "observedAt": null,
    "claim": "",
    "status": "proven|inferred|candidate|unknown"
  }]
}
```

`rawWordsLE` MUST preserve all eight 32-bit words when a 0x20-byte NAT record
is available. `keyWordOffset` and `categoryWordOffset` remain null until
runtime correlation proves them. A runtime row may create a candidate without
a NAT row; a NAT row may exist without a resource; both cases are visible.

## Joining and status rules

1. Join NAT to runtime only on a proven key/record relationship, retaining the
   trace ID and exact pointer/offset. Do not join on item text alone.
2. Join runtime resources to GP2 only by archive hash plus member name and
   decoded member hash. A matching filename in another archive is a separate
   member.
3. `semantic.status` is independent of `rendering.threeDStatus`: a proven
   weapon mapping can still be 3D-unknown, and a valid BMD can have unknown
   slot semantics.
4. `3d-compatible` requires a parsed model, resolved required resources, and a
   compatibility entry of `yes`; otherwise use `unknown` or `incompatible`.
5. User selection is provenance, never promotion to `proven`.

## Filtering, scrolling, and presentation contract

- Filtering operates over normalized fields: semantic slot/status, numeric
  kind, 3D status, compatibility, archive/member, native signature,
  provenance type/status, trace ID, and free-text name/path/hash.
- Filters combine with AND; multiple values within one field combine with OR.
  `unknown` is a selectable value, not an empty value.
- Search must be exact for hashes/IDs and case-insensitive substring for names
  and paths. Show the matching row count and active filters.
- Use virtualized scrolling with a stable 1-based position, deterministic
  `rowId` key, keyboard focus retention, and page/cursor loading. Loading the
  next page must not reorder already visible rows.
- A row detail view must expose raw NAT words, every runtime trace, every GP2
  hash, compatibility decisions, and provenance before any friendly label.
- Exporting a filtered view must include the full rows plus the filter and
  `sourceSetHash`, never a lossy display projection.

## Fail-closed rules

- Missing, duplicate, mismatched, truncated, decompression-failed, or
  differently hashed evidence yields `unknown`/`incompatible` with a reason;
  it never yields an inferred success.
- Do not invent an empty model, fallback slot, skeleton, transform, texture,
  category label, or item name. Do not infer semantics from ordering or
  filename prefixes.
- A row with unresolved required resources is not selectable for assembly or
  export as a valid 3D asset. It may remain visible as a candidate.
- Conflicting traces or sources produce `conflict` in a namespaced diagnostic
  field and block semantic promotion until resolved.
- If the index is incomplete, stale, or its `sourceSetHash` cannot be checked,
  show a blocking incomplete banner and disable “all covered” claims.
- Malformed rows fail validation and are quarantined; consumers must reject
  the index rather than silently dropping them.

## Minimum acceptance checks

Validate JSON/schema, deterministic row IDs, source hashes, complete raw NAT
records, unique trace IDs, hash-bound GP2 joins, explicit unknown values, and
the coverage/unjoined counts. A release may claim complete inventory only when
all checks pass and `coverage.complete` is true.
