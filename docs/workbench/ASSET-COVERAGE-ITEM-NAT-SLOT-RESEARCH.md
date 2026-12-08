# USA item NAT / equipment-slot research

Date: 2026-10-22  
Scope: isolated USA extraction and decomp at
`%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022`. Research only;
no ROM, asset, or code files were modified. Status labels are **proven**,
**inferred**, **candidate**, and **unknown**.

## Source identities and hashes

| Source | Exact identity |
|---|---|
| USA ARM9 | `dqix-usa-extract/arm9/arm9.bin`, 994,912 bytes, SHA-256 `8aa0ec16841c77584511fece37293a66895356b5af1491ad6b62633706199ae0` |
| USA Overlay 9 | `dqix-usa-extract/arm9_overlays/ov009.bin`, 27,328 bytes, SHA-256 `a2db883cfb9e0431a4f00d125391d21fd389b296058f01835d9af80aaf77e13e` |
| GP2 archive | `files/data/prm/itemdt.gp2`, 235,128 bytes, SHA-256 `7c574b4358f4bb4f85dad366896a505fdac6211fba97306a9c08d455f34eb54a` |
| English NAT member | decoded `itemdt_en.nat`, 101,500 bytes, SHA-256 `23c2ae9a7231cc126cdd81f7bc48e93d60b576f241a8a79df91a6935ab3355f4` |

`itemdt.gp2` is GPC2. Its table is at file offset `0x14`; names metadata
starts at `0x54`; payload starts at `0x80`; member count is 5. The physical
member entry for `itemdt_en.nat` is table index 0, stored offset `0xb7f8`,
stored length `46,910` (`0xb73e`). Its first four stored bytes are
`e1 63 0c 00`, a method-1 stream declaring 101,500 decoded bytes. The
decoded member hash above is over the NAT bytes, not the compressed member.

## Loader chain (proven)

`src/Combat/Main/func_0201099c.cpp` is the USA implementation at
`0x0201099c`, symbol size `0x9a0` (`symbols.txt`). At lines 414-436 it:

1. allocates an item container;
2. calls `ExtractFileFromGP2(data_020f2a38, data_020f2a30, &itemSize)`;
3. passes the decoded bytes to `func_020dea64(..., data_020e6d6c, 8)`.

`ExtractFileFromGP2` is `0x0207568c` (size `0x128`), and its source
(`src/Combat/Main/ExtractFileFromGP2.cpp:25-52`) proves language-tag
replacement and named GPC extraction. Existing symbol/data references prove
`data_020f2a38` is `data/prm/itemdt.gp2` and `data_020f2a30` is
`itemdt_<LG>.nat`; the decoded USA member is therefore `itemdt_en.nat`.

The loader does not expose field names in the reviewed source. It gives the
container an entry descriptor and entry count 8; it does not prove that the
eight descriptor fields are item categories, model IDs, or UI labels.

## NAT record structure evidence

**Proven:** `Element020de650` in `func_0201099c.cpp:112-114` is eight
`unsigned int` values, hence 32 bytes (`0x20`) per returned item element.
`Container020dedd0` stores a count and a pointer to these elements
(`:116-122`), and `FindElementByKey020dedd0` is used for keyed lookup.

**Inferred, high confidence:** the decoded English NAT has a `0x3c`-byte
prefix followed by exactly 3,170 contiguous `0x20`-byte units:

```text
101,500 - 0x3c = 101,440 = 3,170 * 0x20
```

This is consistent with the runtime element stride and the exact decoded
length. It is not proof that every prefix field or every 32-bit word has a
particular meaning. The first decoded bytes are:

```text
8f 05 a5 84 00 00 00 00 98 45 00 00 4c 04 00 00
ff ff ff ff eb 03 00 00 00 00 00 00 5a 68 21 07
00 00 00 00 e2 03 00 00 00 00 00 00 4f 04 00 00
```

Treat `0x00..0x3b` as **candidate header**, and records at `0x3c + n*0x20`
as **inferred record boundaries**, until one record is correlated with a
known item key in a runtime capture. No field offsets are safely decoded here.

## USA main slot table at `0x020e6d74`

**Proven:** `SlotMap0201099c` is exactly two bytes:
`appearanceIndex` followed by `recordIndex` (`func_0201099c.cpp:154-157`).
`GetSlotMap0201099c` indexes `data_020e6d74` (`:227-232`). The USA ARM9
file offset is `0xe6d74` (ARM9 load base `0x02000000`). Bytes at that offset:

```text
00 00  01 01  04 05  05 06  06 07  07 08  08 09  00 00
```

Thus the eight proven numeric pairs are:

| entry | appearanceIndex | recordIndex | status |
|---:|---:|---:|---|
| 0 | 0 | 0 | proven numeric; semantic name unknown |
| 1 | 1 | 1 | proven numeric; semantic name unknown |
| 2 | 4 | 5 | proven numeric; semantic name unknown |
| 3 | 5 | 6 | proven numeric; semantic name unknown |
| 4 | 6 | 7 | proven numeric; semantic name unknown |
| 5 | 7 | 8 | proven numeric; semantic name unknown |
| 6 | 8 | 9 | proven numeric; semantic name unknown |
| 7 | 0 | 0 | proven duplicate; purpose unknown |

The table is not a proof of `weapon`, `shield`, `armor`, `foot`, `hand`, or
`accessory` labels. `appearanceIndex` is an index into the ten-short
appearance equipment array; `recordIndex` is a destination/index used by the
item/character path, but its exact copy semantics need runtime confirmation.

## Overlay 9 `EquipmentMapping` at `0x0218aac8`

**Proven:** `EquipmentMapping0218742c` is seven bytes: byte 0
`keyIndex`, byte 1 `destination`, and five uninterpreted bytes
(`src/Combat/Overlay_9/func_ov009_0218742c.cpp:79`). At USA Overlay 9 load
base `0x021842a0`, the address is file offset `0x6828`. The first 49 bytes
are seven 7-byte records; the meaningful pairs are:

```text
keyIndex -> destination
0 -> 0
1 -> 1
4 -> 5
5 -> 6
6 -> 7
7 -> 8
8 -> 9
```

Raw bytes begin:

```text
00 00 00 00 00 00 00  01 01 00 00 00 00 00
04 05 00 00 00 00 00  05 06 00 00 00 00 00
06 07 00 00 00 00 00  07 08 00 00 00 00 00
08 09 00 00 00 00 00
```

At `func_ov009_0218742c.cpp:207-211` and `:267-271`, USA code reads
`character->equipmentKeys[keyIndex]`, looks up that key in the equipment
container, then copies 32 bytes to `character->equipment[destination]`.
Therefore the seven pair values and the 32-byte copy are **proven**. Their
semantic equipment names are **unknown**. The five padding bytes per entry
are also **unknown**, not assumed zero flags.

The Overlay 9 destinations correspond numerically to the first seven main
table destinations (`0,1,5,6,7,8,9`), which is a **proven numeric
relationship**, not semantic proof. The main table's final `(0,0)` has no
matching seventh copy entry and remains unexplained.

## Safe conclusions / non-conclusions

- **Proven:** USA loads localized item data from `itemdt.gp2`, keyed by NAT
  records, and copies 32-byte item elements through numeric mappings.
- **Inferred:** the English NAT is a 60-byte header plus 3,170 32-byte
  records. This is structural arithmetic, not field decoding.
- **Candidate:** the two-byte slot pairs are an appearance-to-record bridge;
  this is suggested by names/types and use, but category labels are absent.
- **Unknown:** item ID/key word offset, category word, model/resource key,
  record flags, meaning of NAT header, semantic names of all slots, and the
  final duplicate pair.
- Do not classify archive prefixes, record order, or numeric destinations as
  body/weapon/shield/armor without runtime correlation.

## Smallest next experiment

Use one controlled USA character-creation/equipment state. Capture one known
item key before and after changing only that item. Break at
`func_ov009_0218742c` immediately before the seven-copy loop and record:
`equipmentKeys[0..0x70]`, the matching 32-byte element, destination, and
resulting rendered object. Repeat once with a known weapon (then shield if
the first pass is clean). This single-item probe can identify the NAT key
word and one destination without guessing; repeat per unresolved destination
before assigning semantic slot names.

## Current static-analysis result

The structural scanner now emits all 3,170 records and records the raw words,
the candidate `+0x18` key value, and candidate category/kind bitfields. The
`+0x18` value is intentionally not promoted to an item ID: repeated values in
the raw record stream show that the NAT record must pass through the decomp's
descriptor/remapping stage before its fields can be interpreted semantically.
The scanner output is retained outside the source tree and is suitable as input
for the later runtime correlation step.

The generic decomp container loader (`func_020de888`, with
`ComputeOffsetFromFields`) shows that the NAT header contains packed
offset/count fields and may use a variable layout. The first bytes do not safely
match the simple inferred `0x3c + 0x20*n` model as a fully decoded container
header. The current record slicing is therefore structural only; a complete
NAT parser must implement the generic container/remapping path before field
names are promoted.
