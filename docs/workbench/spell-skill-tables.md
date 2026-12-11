# Spell and skill record layout, proved on two files (2026-12-11)

Driver: `tests/readers/tables/Invoke-DqixSpellSkillTables.ps1`
(`DqixSpellSkillTables.cs` beside it). Run:

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/readers/tables/Invoke-DqixSpellSkillTables.ps1 -RomPath <rom> -Out <dir>

It reads the two census rows by header name (`layer`, `path`, `offset`, `size`, `sha256`),
copies only those byte ranges, and applies one rule with no fallback.

## The rule

    head    u32 count, u32 pool offset, u32 pool size, u32 extra
    record  u16 tag, u8 argc, u8 two-bit type map, pad to 4-byte boundary, then argc u32 words
    pool    bytes [pool, pool + poolSize) are NUL-separated text
    pad     every byte between the last record and the pool is 0x00 or 0xFF
    tail    every byte after pool + poolSize is 0xFF

A file closes only when exactly `count` records walk to or before the pool, the padding rule
holds, and the tail rule holds.

## Result: 2 of 2 files close

| file | bytes | count | records | walk end | pool | pool size | tail | closes |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `data/data/prm/spelltable.bin` | 2,576 | 175 | 175 | 2,540 | 2,544 | 27 | 5 | yes |
| `data/data/prm/skilltable.bin` | 12,704 | 289 | 289 | 12,660 | 12,672 | 27 | 5 | yes |

- Records: 464 in total.
- Tags, spell: `0x0064` x1, `0x0065` x1, `0x0066` x65, `0x0067` x108 (175).
- Tags, skill: `0x0064` x1, `0x0065` x1, `0x0066` x287 (289).
- Arguments: spell 456, skill 2,585. Tag `0x0066` carries up to 9 arguments (skill record 2
  is `0,1,3,63,1,0,0,0,1`); spell `0x0066` record 2 carries `0,9`.
- Pool text, spell: `2010/04/09 00:18:34|100203|`; skill: `2010/04/09 00:18:29|100203|`
  (19-byte build timestamp, then a 6-digit build id, each NUL-terminated). Neither pool
  holds a game name, so no name is claimed.
- The second copy of the family is `skilltable.bin`: it closes under the same rule with the
  same head shape, and its 289 records reach the pool exactly. Spell and skill use the same
  stride rule (`4 + ceil(argc/4)*4 + argc*4`), so the layout is not tuned to one file.
- No ARM9 caller was needed: the stride rule plus the exact record-to-pool closure on both
  copies is the proof. Tag semantics (what `0x0066`/`0x0067` mean) are not proved and are
  not claimed.

## Output and typed columns

`spell-skill-tables.json` holds per-file `count`, `pool_offset`, `pool_size`, `extra`,
`records`, `walk_end`, `tail_bytes`, `pool_text`, `closed`, `cause` and `tags`.

`spell-skill-records.csv` is one row per record with typed, named columns:

    file, record_index, tag, argc, types, arg0 .. argN

`argN` count is the maximum `argc` in the run (9 for this ROM). Unused columns are empty.
Values are signed 32-bit words as stored; no value is transformed.

The driver returns 0 only when both files close, 1 otherwise, and a file that does not close
is written with its `cause` (which byte, which record).
