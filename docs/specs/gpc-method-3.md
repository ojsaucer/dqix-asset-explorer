# GPC2 compression method 3 (Huffman)

Proved on the retail USA ROM, 2026-12-11, by
`tests/readers/refused/Invoke-DqixGpcMethod3.ps1` (exit 0, **12 of 12 checks**).

## What was wrong before

`iteminfo_en.gp2` was refused as a whole, which left English without `itemplace2` and `itemdrop2`.
The refusal message said "Only GPC methods 0 and 1 are read here, saw 3". The method-3 stream is
**not** in the container metadata: it is one member, `itm_mob_en.nat`. The old reader decoded every
member eagerly and threw on that one, so the other four members were lost with it.

## Header of `iteminfo_en.gp2` (57,144 B)

`47504332 0530 0500 1500 2400 0F00 1300 AA370000`

| Offset | Size | Field | Value |
|---:|---:|---|---|
| 0x00 | 4 | signature | `GPC2` |
| 0x04 | 2 | member count in bits 0-11 | 5 |
| 0x06 | 2 | table offset / 4 | 5 (20) |
| 0x08 | 2 | names offset / 4 | 21 (84) |
| 0x0A | 2 | data offset / 4 | 36 (144) |
| 0x0C | 2 | table bytes / 4 | 15 (60) |
| 0x0E | 2 | names bytes / 4 | 19 (76) |
| 0x10 | 4 | flags | `0x000037AA` |

The payload closes on the file: `(0x37AA) x 4 = 57,000`, and `57,144 - 144 = 57,000`. Bit 28
(`0x10000000`) is clear, so the members are stored compressed.

## The two metadata blocks

| Block | Prefix | Method | Decoded | Declared |
|---|---|---:|---:|---:|
| member table (at 20) | `0x000001E0` | 0 | 60 | 60 (u16@0x0C x 4) |
| member names (at 84) | `0x00000261` | 1 | 76 | 76 (u16@0x0E x 4) |

So the metadata uses methods 0 and 1, as everywhere else. Both decoded sizes equal the declared
sizes, which is what the product reader requires before it reads a single entry.

## How the body is walked

Every member starts with a 4-byte prefix: method in the low 3 bits, decoded size in the 29 bits
above it. For method 3 the body is:

1. `bytes[0] + 1` tree bytes, each holding two 6-bit child deltas and two leaf flags (bit 7 for the
   zero branch, bit 6 for the one branch);
2. a bit stream read as a 32-bit big-endian word at a time, one bit per branch, until the decoded
   count reaches the declared size;
3. at most three bytes left over.

| Member | Stored | Prefix | Method | Declared | Decoded | Consumed | Left over |
|---|---:|---|---:|---:|---:|---:|---:|
| itm_mob_en.nat | 4,220 | `0x0000BC43` | 3 | 6,024 | 6,024 | 4,220 | 0 |
| itemexpl_en.nat | 36,971 | — | 1 | 75,233 | 75,233 | 36,971 | 0 |
| fldstr_en.nat | 931 | — | 1 | 1,394 | 1,394 | 931 | 0 |
| itemdrop2.nat | 5,424 | — | 1 | 9,628 | 9,628 | 5,424 | 0 |
| itemplace2.nat | 9,440 | — | 1 | 17,566 | 17,566 | 9,440 | 0 |

`0x0000BC43 >> 3 = 6,024`; `0x43 & 7 = 3`. The walk consumes exactly the stored bytes and leaves
nothing behind, so the length is not a coincidence: the tree and the bit stream are read to the last
byte.

The decoded `itm_mob_en.nat` is also corroborated by a second framing: the tag/offset reader walks
it as a data table and closes on its string table, which gave the 306 `itm_mob` rows the text export
already holds for English.

## One product path

`tests/readers/refused/DqixRefusedFamilies.GpcDecode` no longer carries a decoder. It calls
`DqixGpcVerifier.Decode`, the viewer's own reader, which handles method 0 (stored), 1 (LZ10), 2 and 3
(Huffman) and 4 (RLE). The test drivers compile `DqixExportRules.cs` and `DqixGpcVerifier.cs` with
it, so there is one decoder in the workspace.

## The English copy against the German one

The census gives both item members the same SHA-256 in every language. The decoded English bytes
confirm it:

| Member | English | German | Bytes equal | SHA-256 equal |
|---|---:|---:|---|---|
| itemplace2.nat | 17,566 | 17,566 | yes | yes |
| itemdrop2.nat | 9,628 | 9,628 | yes | yes |

Re-run of the side export with the product decoder: **5,050 rows** (was 4,040), **+1,010 English
rows** (747 `itemplace2` + 263 `itemdrop2`), all 5,050 in range and in their own language column, 0
failures. Cell by cell, the 1,010 English rows match the German rows on `item_id`, `raw_value` and
`raw_id_word`: **0 disagreements**.
