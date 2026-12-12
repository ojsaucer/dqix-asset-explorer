# `.bcfg`: what the bytes are and what is proved

640 census rows, all `unchecked`, family name `bcfg-config`. Nothing here is promoted: no field of a
`.bcfg` is named, and the family stays `unchecked` in the capability matrix.

## What the game says it is

The consumer is named in the decompiled symbols this project already indexes
(`data/reference-index/reference-index.json`):

    _ZN8Object3D25LoadFromCCHROrCMOTArchiveEP21ObjectArchiveLoadInfoPFiPN4BCFG15AnimationRecordEE
    Object3D::LoadFromCCHROrCMOTArchive(ObjectArchiveLoadInfo*, BCFG::AnimationRecord* (*)(...))

So a `.bcfg` is read by `Object3D` as a **BCFG animation record**, and the project's research note
`dqix-decomp-leads.json` already records the slot rule: a model's flag `0x10` selects `bcfg`. The
existing viewer evidence says the same: `.bcfg` "package/event state is not evaluated"
(`DqixAreaScenes.cs`).

That names the family. It does not decode a byte.

## What the bytes are, measured

All 640 rows were read from the ROM at their census offsets and classified by content:

| class | rows | rule used |
|---|---|---|
| contains the ASCII magic `BCA0` | **29** | Nitro `BCA0` animation, raw |
| first byte `0x01` | 40 | `01` head |
| first byte `0x00` | 39 | `00` head |
| none of the above | **532** | high-entropy bytes, no magic |

The u16 at offset 0 is not a length: 100 appears 37 times, `0x0301` 28 times, 10 fifteen times, and 9
rows hold `0xFFFF`. A length field would not repeat like that, so the first word stays unnamed.

Sizes cluster at 160 B (57 of 120 sampled), then 176, 96, 80, 192, 128 B. Three sampled heads:

    01 03 00 00 05 05 00 00 00 50 00 03 ...    (the shared head of many rows)
    02 37 0c 13 b7 63 e1 10 80 3e 36 0b ...    (high entropy)
    18 12 5b 84 00 e5 22 3f c1 50 9f 10 ...    (high entropy)

The high-entropy rows are consistent with a compressed or entropy-coded payload, or with sampled key
data. **I did not prove either.** No decompressor in this project opens them, and I did not try one.

## The one testable reading

The 29 rows that contain `BCA0` are the only rows where a standard layout can be tested at all:

> If a `.bcfg` payload is a raw Nitro `BCA0` file, then the file starts with the magic `BCA0`, and the
> Nitro BCA0 header fields (version, frame count, bone count) must agree with the file size.

That is the next test: read the magic, then compare the BCA0 header fields with the size on all 29 rows.
It proves those 29 or refutes the reading. It says nothing about the other 611, which need the
consumer function decompiled before any field is named.

## What a user gets today

Nothing yet. The rows are counted, named and given a refusal reason ("binary config, head not proved").
The next pass decides whether a `.bcfg` can be opened as an animation.

## The BCA0 test was run and the reading failed (2026-12-12)

The reading was: if a `.bcfg` payload is a raw Nitro `BCA0` file, the magic is at byte 0 and the header
must agree with the file size. All 3,714 census rows whose name ends `.bcfg` were read from the ROM:

| result | rows |
|---|---|
| `BCA0` at offset 0 | **0** |
| `BCA0` somewhere later in the file | 29 |
| no `BCA0` at all | 3,685 |

**The reading is refuted.** No `.bcfg` row starts with the magic, so none of them is a raw BCA0 file
that can be opened by a standard Nitro reader.

The 29 in-file hits do not rescue it. They sit at the same offsets in different files (25 and 65 appear
more than once), which means the bytes are copies of one another, not a per-file header. Over 3,714 small
files a four-byte match would also be far too frequent for chance. What they are is **not proved**.

Consequence: no field is named, the family stays `unchecked`, and the `.bcfg` rows carry the reason
"binary config, head not proved; not a raw BCA0 file". A user still cannot open one.

## Row count

3,714 census rows end in `.bcfg`: 640 of them are the `bcfg-config` family in the matrix, and the rest are
members already counted under other families (for example inside `.chr` model archives).