# Refusals: what the 661 refused rows are

Reader: `tests/readers/coverage/Invoke-DqixRefusalStudy.ps1` (read-only).
Measured on the USA release, ROM SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (268,435,456 bytes).

**Correction measured 2026-12-15.** Fresh census run against
`C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, output
`C:/Users/johnn/Desktop/v1-acceptance/a2-universal/audit-census/census.csv` and
`census-summary.json`. The census reads the ROM only; the universal inventory comparison used
the accepted workspace
`C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`. The current census
refuses **661** rows (633 unique contents), not 1,141 and not 1,107. The 1,141-row study below
is kept as history and is marked superseded.

The current census refuses 661 rows for five stated reasons. Every refused row names its reason;
the reader fails if any does not.

## Current refusal counts (661 rows)

| occurrences | reason as the census states it |
|---|---:|
| 347 | no NARC, GPC1/GPC2 (plain or prefixed) or PAC magic. |
| 307 | type byte is not LZ10. |
| 4 | declared decoded size is below the payload header. |
| 2 | shorter than a GPC header (32 bytes). |
| 1 | no `#def` header. |
| **661** | **total** |

By family: `package` 349, `script` 311, `sound-defines` 1; all other families 0, including
`animation` 0 (the older 1,141-row study had 478 refused animation rows).

`ArchiveRefusals` in the census summary is a different measure: **189** records = 179
`LZ10 wrapper refused` + 10 `PAC filename lacks a NUL terminator.` `Members.ArchivesRefused`
separately counts **10** containers refused to open. The 10 PAC NUL refusals
(`battleaction.dat`, `spell.dat`, `spell2.dat` and seven `ev*.pac`) are false refusals for the
production reader: the universal inventory opens them with `DqixGraphics.ReadPac`.

The current census also skips a container after its first content hash (514 duplicate ROM
package rows + 558 member container rows; 26,264 member occurrences hidden against the
inventory's 88,959 members). Those skipped members are not refused rows; they are absent from
the census member population.

## Earlier study on the 1,141-row export (superseded; kept for provenance)

Reader: `tests/readers/coverage/Invoke-DqixRefusalStudy.ps1` (read-only).
Measured on the USA release, ROM SHA-256 `a5bbe96f…59b32`. Exit 0 only when every refused row
has a class with its own evidence and the classes sum to the refused count.

The older census refused 1,141 rows for six reasons. Each row is read at its true ROM offset
(member offsets are relative to their container, so the reader sums the chain) and put through
named tests. **No class is a format name unless the project already has that format.** Where a
class is only a byte pattern, it is called a pattern. This table describes the earlier
1,141-row export, not the current 661 rows.

### Classes (earlier 1,141-row export)

| rows | class | what the bytes are |
|---|---|---|
| 478 | `lz10-decoded` and `lz10-decoded-is-file-size` | **valid LZ10.** The reader decodes each one to its declared size. 469 are `.nsbta` with a declared size different from the file size; 9 are `.nsbta` whose declared size equals the file size. |
| 628 | `bit-length-prefixed` | the first `u32` holds **file size × 8** in its top bits, with 1 to 3 low bits of flags, then a zero byte and a name: **345 `.pac`** and **283 `.bmmp`**. |
| 12 | `plain-table` | `.bmed`: four little-endian fields and no wrapper. |
| 5 | `pac-chain` | the project's PAC named-record chain opens them: **3 `.dat`** (`battleaction.dat`, `spell.dat`, `spell2.dat`, 81 records of `.bact`) and **2 `.pac`** (`bg_qm.pac`, `bg_lv5.pac`). |
| 4 | `gpc-prefixed` | `GPC1`/`GPC2` magic at **offset 5**, not at offset 0: 2 `.gp1`, 2 `.gp2`. |
| 14 | `unexplained` | 13 `.dat` and 1 `.sadl`. Recorded with their first bytes; nothing is claimed. |

### Two defects found in the earlier census

1. **The LZ10 rule compared the wrong length.** A refused row with reason "declared decoded size
   does not exceed the packed length" was refused because the census required
   `decoded > file size`. The honest comparison is `decoded > payload length`, that is
   `file size - 4`. All **478** such rows decode. The current census has 0 refused animation
   rows and no such refusal reason.
2. **No container probe tried PAC or a prefixed magic.** 345 `.pac` rows were refused with "no
   NARC or GPC1/GPC2 magic" although the project has a PAC spec, and 4 GPC files put their
   magic at offset 5. The current census still records 10 PAC NUL refusals in `ArchiveRefusals`
   (opened by the inventory); its fresh refusal list has 347 "no NARC, GPC1/GPC2 (plain or
   prefixed) or PAC magic." rows.

### What stayed refused in the earlier pass

- **628 `bit-length-prefixed`** are described, not decoded. The 345 `.pac` rows have a name after
  the prefix, and the 283 `.bmmp` rows do not, so the bytes are two shapes of one pattern; no
  reader exists and none is invented. They stay refused, with a counted reason.
- **12 `.bmed`** are plain tables: no length field, no name. They stay refused until their field
  meaning is proved.
- **14 `unexplained`**: `sound_data.sadl` is ASCII text (`#pragma once`), which the census tried
  as a compressed container; 13 `.dat` rows have no test that fits. They stay refused by name.

### Counts (earlier 1,141-row export)

| group | rows | resolution |
|---|---:|---|
| "declared decoded size does not exceed the packed length" | 478 | **false refusal**: valid LZ10 |
| "no NARC or GPC1/GPC2 magic" | 349 | 345 bit-length pattern, 2 PAC chain, 2 GPC at offset 5 |
| "type byte is not LZ10" | 307 | 279 bit-length pattern (`.bmmp`), 12 plain table, 3 PAC chain, 13 unexplained |
| "declared decoded size is below the payload header" | 4 | 4 bit-length pattern |
| "shorter than a GPC header" | 2 | 2 GPC at offset 5 |
| "no `#def` header" | 1 | 1 unexplained (ASCII text) |
| **total** | **1,141** | **487 explained as readable content, 640 described but not decoded, 14 unexplained** |

## Hand to master (historical notes; current census counts above take precedence)

1. `tests/census/DqixRomCensus.cs`: compare the declared size to the payload length, not the
   file length. The current census reports 0 rows with that refusal reason.
2. The container probe should try PAC (`docs/specs/pac-named-entry-chain.md`) and accept a magic
   word inside the first 64 bytes, not only at offset 0.

## Reproduce

```bash
powershell -NoProfile -File tests/readers/coverage/Invoke-DqixRefusalStudy.ps1 \
    -RomPath <rom> -Census <census.csv> -Out <refusals>
```

The reader writes `refusal-classes.csv` (path, layer, family, size, census reason, class, record
count, decoded size, detail, first bytes), `refusal-summary.json` and `refusal-report.txt`.
