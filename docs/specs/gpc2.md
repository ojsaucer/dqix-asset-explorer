# GPC2 container and Level-5 compression

Format spec, written to be read outside this C# tree. Status: implemented and verified on one real
archive of the supported ROM (2026-12-11). Owner: Agent 01. Evidence: independent public readers at
pinned commits, then one measured case from the owner's ROM.

All multi-byte values are little-endian. "Word" means 4 bytes. Offsets and lengths in the header are
counted in words; lengths in the entry table are counted in bytes.

## 1. Sources used

| Source | Commit | File | Licence |
| --- | --- | --- | --- |
| birabittoh/DQ9Recompiled | `96034110232421c8af8136cb1141ba2be06808df` | `scripts/l5_archive.py` | MIT |
| recompsmith/Dragon-Quest-IX-Modern | `052943b8ee519cea23e8d48d0baac214b489c8f3` | `tools/npc3d/level5.py` | GPL-3.0-or-later (facts only, no code copied) |
| DQIX/dqix-decomp | `6bc290369117830e839bd363ca1536858c89d98b` | `include/Filesystem/GPC.h` | The Unlicense |
| ZevyaDev/dqix-decomp | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | `include/Filesystem/GPC.h` (identical to the file above) | The Unlicense |
| ojsaucer/DQIX-3DS | `7cfe34ae18d55dcc9a65ace70448f823bbf3dc3d` | `docs/re/ASSET_FORMATS.md`, GPC2 section | no licence file in that repository |

The four sources agree on the header, the entry table and the LZ10 bit rules. They disagree only in
how much they validate, which is section 5.

## 2. Header (0x14 bytes)

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | ASCII `GPC2` (`GPC1` is the older, uncompressed sibling). |
| 0x04 | 2 | Low 12 bits: member count. High 4 bits: binary-search step count. Not a flag to reject. |
| 0x06 | 2 | Word offset of the member table. A GPC2 has 5 here, so the table starts at 0x14. |
| 0x08 | 2 | Word offset of the name block. |
| 0x0A | 2 | Word offset of the member data. |
| 0x0C | 2 | Decoded length of the member table, in words. Equals `memberCount * 3`. |
| 0x0E | 2 | Decoded length of the name block, in words. |
| 0x10 | 4 | Bit 28 set: members are stored as they are (no per-member block header). Bits 0-27: total payload length in words, counted from the data offset to the end of the file. |

The table and the name block are themselves stored as one compressed block each (section 3). The data
block starts at the next word boundary after the compressed name block.

`TotalFileSize` (bits 0-27) is a length, not an offset: `dataOffset + 4 * TotalFileSize == file length`.

## 3. Member table

12 bytes per member, in the order the decoder returns them:

| Offset | Size | Meaning |
| --- | --- | --- |
| +0 | 4 | CRC-32 (reflected, polynomial `0xEDB88320`, initial `0xFFFFFFFF`, final XOR) of the member name bytes, CP932/ASCII, without a terminator. |
| +4 | 4 | Bits 0-23: member data offset in words, counted from the data offset. Bits 24-31: high 4 bits of the name byte offset. |
| +8 | 4 | Bits 0-23: stored length of the member in bytes (compressed length, or raw length when bit 28 is set). Bits 24-31: low 8 bits of the name byte offset. |

Name byte offset = `((word2 >> 24) << 8) | (word1 >> 24)`, a 12-bit offset into the decoded name
block. Names are NUL-terminated CP932 strings; the block ends with NUL padding.

Member data is a block (section 4) when bit 28 of the header is clear; when it is set, the bytes are
the member itself.

## 4. Level-5 compression block

Each block starts with one 32-bit word:

```
method = word & 7        storedLength = word >> 3     (bytes of decoded output)
```

| Method | Name | Payload |
| --- | --- | --- |
| 0 | stored | `storedLength` bytes follow as they are. |
| 1 | LZ10 (LZ77) | flag groups of 8 tokens, see below. |
| 2 | Huffman, 4-bit symbols | 1 byte `N`, then `(N+1)*2` tree bytes, then bit stream. |
| 3 | Huffman, 8-bit symbols | same shape, one byte per symbol. |
| 4 | RLE | control byte: bit 7 clear = literal run of `(byte & 0x7F) + 1` bytes; bit 7 set = one byte repeated `(byte & 0x7F) + 3` times. |

Methods 2 and 3 are the GBA BIOS Huffman shapes without their own headers; method 4 is the GBA BIOS
RLE shape.

### LZ10 rules

- One flag byte per 8 tokens, read most significant bit first. A 0 bit is one literal byte. A 1 bit is
  a back-reference of two bytes.
- Back-reference: `length = (byte0 >> 4) + 3` (3 to 18), `distance = (((byte0 & 0x0F) << 8) | byte1) + 1`
  (1 to 4096).
- Copy byte by byte, so a copy that overlaps its own output repeats correctly.
- There is no end-of-stream marker. Decoding stops when `storedLength` bytes are written.
- A distance larger than the bytes written so far is invalid.

## 5. What our reader does that the public readers do not

`DqixGpcVerifier.Read` keeps every check and adds:

- the header boundaries (`table == 0x14`, `names >= table`, `data >= names`, `data <= length`);
- the declared payload length checked against the real file length;
- the compressed metadata prefix length checked against the decoded lengths at 0x0C and 0x0E;
- the table CRC strictly increasing, so a reordered table is refused, not silently misnamed;
- the name CRC recomputed and compared, and the CP932 byte round trip checked;
- member names refused when rooted, when they hold `:`, or when a part is `.` or `..`;
- member extents refused when they overlap, and the bytes not covered by any member reported as
  `UnreferencedPayloadBytes`;
- a bounded total decoded size, and the trailing compressed bytes of a block limited to at most 3.

Two behaviours to know, both narrower than the public readers:

1. Names are read in physical member order, not at the 12-bit name offset stored in each entry. An
   archive whose names are not stored in physical order would be refused. No archive of the supported
   ROM has shown this.
2. The CRC is verified, where DQ9Recompiled ignores it and Dragon-Quest-IX-Modern only keys by it. An
   archive with a CRC that does not match its name would be refused.

Decision: keep this reader. It checks strictly more than the alternatives, and the alternatives offer
no concrete benefit that would justify replacing verified code.

## 6. Reproducible case

File: `<workspace>\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\pack_lv5\chara_pc.gp2`
ROM: `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (USA, game code `YDQE`).

| Measure | Value |
| --- | --- |
| File length | 1,765,772 bytes |
| SHA-256 | `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5` |
| Magic | `GPC2` |
| Member count | 1,373 (0x55D); binary-search steps 11 |
| Table offset | 0x14 (word 5) |
| Name block offset | 0x3D04 (word 0x0F41) |
| Data offset | 0x4EC4 (word 0x13B1) |
| Decoded table length | 0x1017 words = 16,476 bytes = 1,373 × 12 |
| Decoded name length | 0x11C4 words = 18,192 bytes |
| Header bits 0-27 | 0x6A8B2 words = 1,745,608 bytes; 20,164 + 1,745,608 = file length |
| Bit 28 | clear: members are compressed blocks |

Reader result (`DqixGpcVerifier.Read`, 231 ms):

| Measure | Value |
| --- | --- |
| Members | 1,373, all named |
| Compression methods | 1,362 LZ10, 1 method 2 (4-bit Huffman), 10 method 4 (RLE) |
| First member | `p_h175a.nsbtx`, name CRC `339705`, data offset 1,070,556, stored 892, decoded 1,220 |
| Last member | `p_b178.nsbmd`, stored 4,475, decoded 8,008 |
| Decoded total | 3,245,152 bytes |
| Unreferenced payload bytes | 3,375 |

Reproduce with Windows PowerShell 5.1 in the repository root:

```powershell
. .\scripts\CompileAll2.ps1
$path = '<workspace>\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data\pack_lv5\chara_pc.gp2'
$a = [DqixGpcVerifier]::Read([IO.File]::ReadAllBytes($path))
$a.Members.Count; $a.Members[0].Name; $a.Members[0].CompressionType; $a.UnreferencedPayloadBytes
```

Expected: `1373`, `p_h175a.nsbtx`, `1`, `3375`.

## 7. Open questions

- The 3,375 unreferenced bytes: no compact explanation yet. They are counted, never hidden.
- Two `0x1C`-byte GPC2 archives elsewhere in the ROM are legitimately empty; they are not failures.
- Method 2 appears once in this archive and is decoded by our reader; a second method-2 case has not
  been found to cross-check.

## For the port

A native implementation must decode every member to its declared length, keep member order and names,
and treat a short or a long decode as an error. The app reads whole members into memory and refuses a
mismatch; it does not stream.
