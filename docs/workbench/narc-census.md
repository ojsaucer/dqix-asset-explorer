# NARC census and reader

Measured on the prepared workspace `a5bbe96f69256d97\b-7cba6c682658` on 2026-12-11 with
`tests\v1-01\Measure-DqixNarcCensus.ps1`.

## Layout read from the references

GBATEK "NitroARC", ndspy `narc`/`fnt`, and `pret/pokediamond include/filesystem.h` agree on this:

| Offset | Size | Field |
| --- | --- | --- |
| 0x00 | 4 | `NARC` |
| 0x04 | 2 | byte order `0xFFFE` (note: not `0xFEFF`) |
| 0x06 | 2 | version `0x0100` |
| 0x08 | 4 | file size, from the `NARC` stamp to the end |
| 0x0C | 2 | block size `0x10` |
| 0x0E | 2 | block count `3` |
| 0x10 | 4 | `BTAF` |
| 0x14 | 4 | BTAF size, including the stamp |
| 0x18 | 2 | file count |
| 0x1A | 2 | reserved |
| 0x1C | 8 × n | FAT: start and end, both relative to the `GMIF` data start |

`BTNF` follows `BTAF` (`0x10 + BTAF size`); `GMIF` follows `BTNF`; member data starts at `GMIF + 8`.

The file allocation table gives offsets **relative to the data section**, not to the file.

Names follow ndspy's `fnt.py`: a folder table of 8-byte entries at the FNT start (root folder id
`0xF000`), and per folder an entries table of a control byte plus a Latin-1 name, with a u16 subfolder
id after a folder name and a `0x00` end. Names are optional: a NARC can ship none (Pokémon DP does).
The index stays the identity; the name sits beside it, and is null when the archive has none.

## Results

| Measure | Value |
| --- | --- |
| NARC files at file level | 4,129 |
| members across all NARCs | 24,679 |
| members that carry a real name | 24,679 |
| NARC members that hold another NARC | 52 |
| deepest nesting seen | 3 (`btarc.nsarc` → member 43 → member 4) |
| NARCs refused by the reader | 0 |
| `BTP0` members reached | 47 |
| `.nsarc` files | 7 |
| `.chr` files | 2,683 |

The 47 `BTP0` members match the 47 that Agent 02's parser counted, from an independent path. That is
the strongest check this census has.

## Members by container kind

| Kind | NARCs | Members |
| --- | --- | --- |
| `.nsarc` | 35 | 975 |
| `.chr` | 2,683 | 12,201 |
| `.pac` | 3 | 141 |
| other | 1,460 | 11,362 |
| total | 4,181 | 24,679 |

The NARC count here is 4,181 because a nested NARC member is counted in its parent's kind. The
file-level count stays 4,129.

Names now read like the game's own: `s224a.chr/stand.nsbtp`, `btarc.nsarc/eb0420.chr/eb0420.nsbtp`.
A store copy is visible in one archive (`btarc.nsarc/.svn/text-base/eb0420.chr.svn-base/eb0420.nsbtp`),
which is a good sign that the name table is real and not guessed.

## Reachable gain

Before a NARC reader, the direct-open path refused every one of these: a `.chr` or `.nsarc` file hit
`ReadPac` and stopped with "tdata packs and NARC require another decoder". After it, **24,679 members**
become listable through one reader, in 4,129 containers, with ancestry carried as
`file/member/member`. The membership gain is 24,679 members, of which 52 are themselves containers.

## What is not proved

- Folders. A name is kept as a path relative to the archive (`folder/name`), with the root prefix
  dropped. No name is translated or cleaned.
- The 4,129 count comes from a `NARC` stamp at offset 0. A NARC that starts at a non-zero offset inside
  a `.pac` payload is only reached when a parent member is itself a NARC.
- No member is decoded here. A member is counted, not shown.
