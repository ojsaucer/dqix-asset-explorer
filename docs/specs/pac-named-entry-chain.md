# Spec: PAC named-entry chain (`.pac`)

Status: proved on the USA ROM (`YDQE`) by a read-only run on 2026-12-11. Language-independent; use it
to write a reader in any codebase (the 3DS port included).
Owner ROM: SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`,
268,435,456 bytes.

## What a PAC is

A flat, named, little-endian chain of records. It is not a NARC and has no magic word. It is one file
whose members are images and screen data: `.bncg` (tiles), `.bncl` (palette), `.bnsc` (screen), plus
`.ncer`/`.nscr`/`.nsbmd` in other files. Each member is stored uncompressed and wrapped in its own
80-byte header.

This is the same container the application already reads with `DqixGraphics.ReadPac`, and the same
one `TwoDStage` extracts in preparation. 127 PAC files exist in the ROM.

## Record layout (one record per member)

All fields are little-endian unsigned 32-bit unless stated.

| Offset | Size | Meaning |
| --- | --- | --- |
| 0 | 64 | Member name, ASCII/CP932, NUL-terminated. Bytes after the NUL up to 64 are usually zero. |
| 64 | 4 | Header size. Must be 80. |
| 68 | 4 | Data size in bytes. |
| 72 | 4 | Stride: distance to the next record. Must equal `(80 + size + 15) & ~15`. |
| 76 | 4 | Unidentified. Values such as `0x438C48` repeat; treat as opaque and preserve it. |
| 80 | size | Member bytes. |
| 80+size | up to 15 | Zero padding to a 16-byte boundary. |

## End of the chain

The chain ends at the first record whose first 80 bytes are all zero. Any bytes after that terminator
must be zero padding to the end of the file. A file may also end with `size = step = 0xFFFFFFFF`.

**The padding rule is the one an existing reader misses.** `DqixGraphics.ReadPac` requires
`offset + 80 == data.Length` after the terminator, so a file with zero padding after the terminator
is refused. Real files have that padding (1,392 bytes in the case below).

## Reproducible case: `data/data/ani/bg_btl3.pac`

- ROM offset `0x0444B800` (71,600,640), file size 14,720 bytes, SHA-256 recorded in the census
  (`data/data/ani/bg_btl3.pac`).
- Record 1 at `+0`: name `bg_bt.bncg`, size 10,256, stride 10,336, unknown `0x00438C48`.
- Record 2 at `+10,336`: name `bg_bt.bncl`, size 524, stride 608. First data bytes `PALT`.
- Record 3 at `+10,944`: name `bg_bt.bnsc`, size 1,552, stride 1,632.
- Record 4 at `+12,576`: name `bg_bt_large.bnsc`, size 592, stride 672.
- Terminator at `+13,248`: 80 zero bytes. Zero padding runs to `+14,720` (1,392 bytes).

A correct reader returns 4 members with those names and sizes and consumes the whole file.

## What the run proved across the ROM

- 127 PAC files. 117 open with this spec (504 members). 10 are refused by the application's reader and
  keep their own layout: `bg_qm.pac`, `bg_lv5.pac`, and the `tdata_<language>.pac` language packs
  (the app already names these as unsupported).
- Members found inside PACs: texture-member, cell (`.NCER`), screen-layer, model (`.nsbmd`), sprite.
  Their bytes are the member's own bytes; the PAC adds no compression.
- The browser's structural check does not know PAC. It reports all 127 as "refused: no NARC or
  GPC1/GPC2 magic", so the archive panel offers no member list for them even though a reader exists.

## Reader implementation rules

1. Validate every record before reading: NUL inside the 64-byte name field, header size 80, stride
   equal to the padded size, data inside the file.
2. Do not strip or rewrite the unknown word at +76; preserve it.
3. Accept zero padding after the terminator, and refuse non-zero bytes there.
4. Keep the original member name bytes. Names are ASCII in this file set; the app decodes CP932 and
   requires a byte round trip.
5. Refuse unsafe member names with the same rules the other containers use (no rooted path, no `..`,
   no reserved DOS device names).
6. A PAC is not recursive: no member of a PAC is itself a PAC in this ROM.

## Open items for this family

- The 10 refused files need their own layout note: `tdata_*.pac` is a language pack, and
  `bg_qm.pac` / `bg_lv5.pac` are the two the app already labels as not-the-archive.
- The application needs two small changes, handed to the master:
  - `DqixGraphics.ReadPac`: accept zero padding after the terminator (rule above).
  - `DqixAllFilesBrowser.cs` structure check: route `.pac` to a PAC header check, not to NARC/GPC.
