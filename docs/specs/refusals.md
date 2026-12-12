# Refusals: what the 1,141 refused rows are

Reader: `tests/readers/coverage/Invoke-DqixRefusalStudy.ps1` (read-only).
Measured on the USA release, ROM SHA-256 `a5bbe96f…59b32`. Exit 0 only when every refused row
has a class with its own evidence and the classes sum to the refused count.

The census refuses 1,141 rows for six reasons. Each row is read at its true ROM offset (member
offsets are relative to their container, so the reader sums the chain) and put through named
tests. **No class is a format name unless the project already has that format.** Where a class
is only a byte pattern, it is called a pattern.

## Classes

| rows | class | what the bytes are |
|---|---|---|
| 478 | `lz10-decoded` and `lz10-decoded-is-file-size` | **valid LZ10.** The reader decodes each one to its declared size. 469 are `.nsbta` with a declared size different from the file size; 9 are `.nsbta` whose declared size equals the file size. |
| 628 | `bit-length-prefixed` | the first `u32` holds **file size × 8** in its top bits, with 1 to 3 low bits of flags, then a zero byte and a name: **345 `.pac`** and **283 `.bmmp`**. |
| 12 | `plain-table` | `.bmed`: four little-endian fields and no wrapper. |
| 5 | `pac-chain` | the project's PAC named-record chain opens them: **3 `.dat`** (`battleaction.dat`, `spell.dat`, `spell2.dat`, 81 records of `.bact`) and **2 `.pac`** (`bg_qm.pac`, `bg_lv5.pac`). |
| 4 | `gpc-prefixed` | `GPC1`/`GPC2` magic at **offset 5**, not at offset 0: 2 `.gp1`, 2 `.gp2`. |
| 14 | `unexplained` | 13 `.dat` and 1 `.sadl`. Recorded with their first bytes; nothing is claimed. |

## Two defects in the census, both countable

1. **The LZ10 rule compares the wrong length.** A refused row with reason "declared decoded size
   does not exceed the packed length" is refused because the census requires
   `decoded > file size`. The honest comparison is `decoded > payload length`, that is
   `file size - 4`. All **478** such rows decode. Case: `B01M05.amdj!B01M05N1.nsbta`, 420 bytes,
   header `10 a4 01 00` says 420, payload 416, and the stream decodes to 420 bytes that start
   `42 54 41 30` (`BTA0`). So this group is **not** a refusal at all.
2. **No container probe tries PAC or a prefixed magic.** 345 `.pac` rows are refused with "no
   NARC or GPC1/GPC2 magic" although the project has a PAC spec, and 4 GPC files put their
   magic at offset 5. The two `.pac` rows that the PAC rule does open (`bg_qm.pac`,
   `bg_lv5.pac`, 3 records each) are the two the PAC spec calls not-the-archive; this reader
   opens them, so the two readings disagree and the PAC spec's "10 refused" list needs the
   number re-measured before it is quoted again.

## What stays refused, and why that is right

- **628 `bit-length-prefixed`** are described, not decoded. The 345 `.pac` rows have a name after
  the prefix, and the 283 `.bmmp` rows do not, so the bytes are two shapes of one pattern; no
  reader exists and none is invented. They stay refused, with a counted reason.
- **12 `.bmed`** are plain tables: no length field, no name. They stay refused until their field
  meaning is proved.
- **14 `unexplained`**: `sound_data.sadl` is ASCII text (`#pragma once`), which the census tried
  as a compressed container; 13 `.dat` rows have no test that fits. They stay refused by name.

## Counts

| group | rows | resolution |
|---|---|---|
| "declared decoded size does not exceed the packed length" | 478 | **false refusal**: valid LZ10 |
| "no NARC or GPC1/GPC2 magic" | 349 | 345 bit-length pattern, 2 PAC chain, 2 GPC at offset 5 |
| "type byte is not LZ10" | 307 | 279 bit-length pattern (`.bmmp`), 12 plain table, 3 PAC chain, 13 unexplained |
| "declared decoded size is below the payload header" | 4 | 4 bit-length pattern |
| "shorter than a GPC header" | 2 | 2 GPC at offset 5 |
| "no `#def` header" | 1 | 1 unexplained (ASCII text) |
| **total** | **1,141** | **487 explained as readable content, 640 described but not decoded, 14 unexplained** |

## Hand to master

1. `tests/census/DqixRomCensus.cs`: compare the declared size to the payload length, not the
   file length. That alone turns 478 refused rows into decoded rows and changes no other count.
2. The container probe should try PAC (`docs/specs/pac-named-entry-chain.md`) and accept a magic
   word inside the first 64 bytes, not only at offset 0.

## Reproduce

```bash
powershell -NoProfile -File tests/readers/coverage/Invoke-DqixRefusalStudy.ps1 \
    -RomPath <rom> -Census <census.csv> -Out <refusals>
```

The reader writes `refusal-classes.csv` (path, layer, family, size, census reason, class, record
count, decoded size, detail, first bytes), `refusal-summary.json` and `refusal-report.txt`.
