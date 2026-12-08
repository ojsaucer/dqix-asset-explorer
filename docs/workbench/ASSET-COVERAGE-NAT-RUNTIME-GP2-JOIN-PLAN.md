# Asset coverage: NAT → runtime → GP2 join plan

Status: research/design only, 2026-10-22. This plan changes no code, ROM, or
asset. It defines the evidence joins needed before an equipment candidate can
be promoted to an item/slot/resource claim.

## Evidence set

| Evidence | Identity/use |
|---|---|
| Structural NAT inventory | `itemdt_en.nat`; 3,170 inferred `0x20` record slices after a `0x3c` prefix; preserve all eight little-endian words and byte offset. |
| Runtime trace | `%LOCALAPPDATA%\\Temp\\opencode\\asset-coverage-runtime-validation-20261022\\all-equipment-runtime.json`; seven controlled changes, generated paths, entry `+0x18`, party-0 object index. |
| Player GP2 inventory | `chara_pc.gp2` SHA-256 `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5` (1,373 members) and `chara_pd.gp2` SHA-256 `4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26` (1,385 members); detailed report is `player-archive-inventory.json`. |
| Decomp loader | `func_0201099c` / `0x0201099c`: extracts localized NAT from `data/prm/itemdt.gp2`, then calls `func_020dea64` with entry count 8; keyed lookup uses `FindElementByKey020dedd0`. `ExtractFileFromGP2` is `0x0207568c`. |
| Runtime/object evidence | Overlay 17 object table and `BuildOffsetTable02072e34`; party-0 expected indices include weapon `0x1c` (decimal 28), shield `0x1d` (29), and other offsets. These are object roles, not NAT-field semantics. |

The generated index reports 3,170 NAT records, seven traces, and 2,758 GP2
members, but `coverage.complete` is false. It is a candidate index, not a
proof set.

## Join keys and order

Use the following staged joins. Every row retains its source hash, source
offset, trace ID/state, and raw values. A failed or ambiguous join remains
visible as `unknown`/`unjoined`.

### 1. NAT container/member identity

1. Verify archive path `files/data/prm/itemdt.gp2`, archive SHA-256
   `7c574b4358f4bb4f85dad366896a505fdac6211fba97306a9c08d455f34eb54a`.
2. Verify member name `itemdt_en.nat`, GPC member index 0, stored offset
   `0xb7f8`, stored length `0xb73e`, and decoded length 101,500.
3. Hash the decoded bytes and use `(decodedMemberHash, recordByteOffset,
   recordLength=0x20)` as the structural NAT row key. `recordIndex` alone is
   not sufficient across source sets.
4. Resolve the generic container/remapping path (`func_020de888` and
   `ComputeOffsetFromFields`) before naming any word as key, category, model,
   or ID. The 3,170 slices are structural boundaries only.

Integrity stop: the research note gives decoded NAT hash
`23c2ae9a7231cc126cdd81f7bc48e93d60b576f241a8a79df91a6935ab3355f4`, while
`equipment-inventory-index.json` uses `16a67c6bb3f1c67877d8a8b6f55be0f7ad208cdf0719d914a61cc395f683dbb4`.
Do not join those inventories until the bytes and generation source are
reconciled. This is a source mismatch, not evidence of two item tables.

### 2. NAT ↔ runtime trace

The authoritative join is the loader's actual keyed lookup:

`runtime selected key` → `FindElementByKey020dedd0` → `NAT element pointer`
→ `(decoded NAT hash, record offset)`.

The next trace must capture, at the lookup/copy boundary, the key argument,
returned element pointer, the eight copied words, and the destination. Match
the pointer to `recordByteOffset` only within the same run and verified NAT
image; then compare all eight words. Do not use visible item text, numeric
`kind`, record order, or a coincidental word value as the join key.

Current runtime rows are not yet NAT-joined. They record:

| Visible item | kind | entry `+0x18` | generated member | object index |
|---|---:|---:|---|---:|
| Rusty Sword | 8 | `0x4E38` | `chara_pc.gp2:p_w024.nsbmd` | 28 |
| Rusty Shield | 9 | `0x5211` | `chara_pc.gp2:p_s009.nsbmd` | 29 |
| Alefgard helm | 3/4/7 | `0x232B` / secondary | `p_h030b.nsbmd`, `p_h030a.nsbtx`, `p_m193.nsbmd` | 21 |
| Dragon warrior armour | 0 | `0x336A` | `p_b162.nsbmd` | 0 |
| Dragon warrior gloves | 5 | `0x3BB6` | `p_g286.nsbtx` | 23 |
| Dragon warrior trousers | 0/1 | `0x3399` / secondary | `p_b209.nsbmd`, `p_p256.nsbmd` | 0 |
| Celestial shoes | 6 | `0x42E0` | `p_r120.nsbtx` | 25 |

These are controlled correlations, not proven NAT record identities.

### 3. Runtime resource ↔ player GP2

Join only on the tuple `(archive SHA-256, exact member name, decoded member
SHA-256, native signature)`. For example, Rusty Sword joins to
`chara_pc.gp2/p_w024.nsbmd` only with archive hash
`7e1e8d0a…791df5`, member hash
`d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c`, and
`BMD0`. A same-named member in `chara_pd.gp2` is a different row.

Do not infer a model/texture relationship from prefix, archive order, visual
similarity, or extension. A trace may legitimately join one item to multiple
members; retain each member and its role as observed. Parse model material
and texture references separately before calling the resource renderable.

### 4. Runtime kind/object/semantic slot

Join the trace's `partyIndex`, `kind`, and resulting object index to the
decomp object-table calculation. For party member `n`, the eleven base values
are `n, 12n+19, +20, +21, +22, +23, +25, +27, +28, +29` (then `-1`).
Object indices 28 and 29 are consistent with the proven weapon/shield object
roles, but the current trace does not prove that kinds 8 and 9 are the
corresponding semantic categories. Promotion requires the same run to show
the changed item, generated resource, and written/drawn object slot.

## Why `+0x18` is not an item ID yet

- The trace calls these values `candidateEntryPlus0x18`; no decomp field
  declaration identifies offset `0x18` as an ID.
- The structural NAT scanner observes repeated candidate values in the raw
  stream. A unique stable ID should not be assumed from repetition or from a
  plausible numeric range.
- NAT records are returned through a keyed container with packed
  offset/count/remapping fields. A record slice offset is not necessarily the
  external key used by `FindElementByKey020dedd0`.
- `+0x18` may be a resource/model key, remapped descriptor value, or another
  runtime field; generated filenames demonstrate consumption, not identity.
- A visible menu label and a matching `p_*.nsbmd` path establish a candidate
  item-to-resource correlation only. They do not establish NAT key offset,
  category word, or kind-to-slot semantics.

Therefore store `entryOffset18` as an observed field and keep `itemId`,
`keyWordOffset`, `categoryWordOffset`, and semantic slot null until correlation
passes the promotion test below.

## Smallest runtime correlation needed

Use one clean state and change exactly one known item. At the item loader or
Overlay 9 seven-copy loop, capture: localized NAT bytes/hash; lookup key;
returned pointer; all eight words; destination; and the resulting runtime
resource path/member hash. At Overlay 17, capture party index, kind, object
index, and the resource load call. Repeat for Rusty Sword and Rusty Shield.

Promotion is allowed only if both probes show the same key-to-record mapping,
the record's copied words include the observed `+0x18` value at a stable,
validated offset, and the generated member hash is exact. Promote a category
or slot only after the changed object index is independently reconciled with
the decomp object table. Repeat one controlled probe for armor, hand, foot,
and head before naming those slots.

## Validation checklist

- [ ] Confirm ROM/decomp revision, archive hashes, member hashes, and decoded NAT hash.
- [ ] Resolve the `23c2…` versus `16a67…` NAT hash mismatch; block joins until resolved.
- [ ] Preserve all eight NAT words, byte offsets, record length, and raw pointer.
- [ ] Verify generic NAT remapping/key lookup rather than assuming `0x3c+index*0x20` is semantic.
- [ ] Capture lookup key, returned pointer, copied record, destination, and trace state hash.
- [ ] Require exact `(archive hash, member name, member hash, signature)` GP2 joins.
- [ ] Verify every generated path against the inventory; quarantine missing/duplicate/hash-conflicting members.
- [ ] Reconcile `kind` with party object index and the decomp loader in the same run.
- [ ] Keep `+0x18`, category, item ID, and slot labels candidate/unknown when any step is absent.
- [ ] Test at least one weapon and shield; add one controlled probe per unresolved equipment slot.
- [ ] Record non-3D, incompatible, and unresolved resources separately from semantic status.
- [ ] Require unique trace IDs, deterministic row IDs, explicit unjoined evidence, and `coverage.complete=false` until all gates pass.
