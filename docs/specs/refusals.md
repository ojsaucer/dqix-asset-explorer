# Refusals: what the 1,105 refused rows are

Reader: `tests/readers/coverage/Invoke-DqixRefusalStudy.ps1` (read-only).
Measured on the USA release, ROM SHA-256 `a5bbe96f…59b32`. Exit 0 only when every refused row
has a class with its own evidence and the classes sum to the refused count.

**Measured on the fixed census** (`release/v1.0-integration` at `2f0864f`, own worktree, census run
here on 2026-12-12): **1,105 refusals, all classified, 0 failures.** Both repos quote 1,105.

Classes on the fixed census: `bit-length-prefixed` 628, `lz10-decoded` **444**,
`unexplained` 14, `plain-table` 12, `pac-chain` 5, `gpc-prefixed` **2**. Sum 1,105.

### The 36 rows that moved, by name

| rows | class before | what changed |
|---|---|---|
| 32 `.nsbta` | `lz10-decoded` or `lz10-decoded-is-file-size` | the new payload-length rule accepts them; example `B01M05.amdj!B01M05N1.nsbta`, 420 B |
| 1 `.nsbca` | `lz10-decoded` | same rule |
| 1 `.nsbma` | `lz10-decoded` | same rule |
| 2 `.gp1` (`data/data/effect/ev99_liner.gp1`, `ev99_ship.gp1`) | `gpc-prefixed` | the new prefixed-magic probe reads them |
| **36** | | full list: `rows-that-moved.csv` from the diff of the two runs |

### The LZ10 rule is still wrong for 444 rows

The fix compares the declared size to the **payload** length. That is still too strict, because a
valid stream may declare **fewer** bytes than the payload holds: `B01M0600.nsbta` is 543 bytes,
declares **532**, payload 539, and the stream decodes to exactly 532 bytes. The only honest test is
**decode the stream and require the declared size to be reached**; a declared size below the payload
is normal slack, not a defect. So 444 rows remain false refusals, and 34 of the old 478 only left
because their declared size happened to exceed the payload. Each row is read at its true ROM offset (member
offsets are relative to their container, so the reader sums the chain) and put through named
tests. **No class is a format name unless the project already has that format.** Where a class
is only a byte pattern, it is called a pattern.

## Classes

| rows | class | what the bytes are |
|---|---|---|
| 478 | `lz10-decoded` and `lz10-decoded-is-file-size` | **valid LZ10.** The reader decodes each one to its declared size. 469 are `.nsbta` with a declared size different from the file size; 9 are `.nsbta` whose declared size equals the file size. |
| 628 | `bit-length-prefixed` | the first `u32` holds **file size × 8** in its top bits, with 1 to 3 low bits of flags, then a zero byte and a name: **345 `.pac`** and **283 `.bmmp`**. |
| 12 | `plain-table` | `.bmed`: four little-endian fields and no wrapper. |
| 3 | `pac-chain` | the project's PAC named-record chain decodes them: `battleaction.dat`, `spell.dat`, `spell2.dat`, 81 records of `.bact`. |
| 2 | `pac-shaped-only` | `bg_qm.pac`, `bg_lv5.pac`: the field checks pass (header size 80, stride, terminator, 3 records each) but the first record name starts with non-text bytes, so the meaning is **not proved** (`docs/specs/decoder-cross-check.md` D2). |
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

- **628 `bit-length-prefixed`** are described, not decoded. The 345 `.pac` rows are **members
  inside `.gp2`** and carry a name after the prefix; the 283 `.bmmp` rows do not, so the bytes are
  two shapes of one pattern. No reader exists and none is invented. They stay refused, with a
  counted reason.
- **The 30 `.gp2` members with `NARC` at offset 5 carry the same wrapper.** Measured 30/30
  (`Invoke-DqixBitLengthWrapperCheck.ps1`): first `u32 >> 3` equals the file size, low bits are
  `0x1`, byte 4 is zero, then `NARC`. So the wrapper family is **375 members** (345 name payloads +
  30 NARC payloads), not 345 plus an unrelated 30. The wrapper's *meaning* is still not proved; its
  payload in those 30 is a NARC.
- **12 `.bmed`** are plain tables: no length field, no name. They stay refused until their field
  meaning is proved.
- **14 `unexplained`**: `sound_data.sadl` is ASCII text (`#pragma once`), which the census tried
  as a compressed container; 13 `.dat` rows have no test that fits. They stay refused by name.

## Counts

| group | rows | resolution |
|---|---|---|
| "declared decoded size does not exceed the packed payload length" | 444 | **false refusal**: valid LZ10 (the rule still compares sizes instead of decoding) |
| "no NARC, GPC1/GPC2 (plain or prefixed) or PAC magic" | 347 | 345 bit-length pattern, 2 PAC-shaped only |
| "type byte is not LZ10" | 307 | 279 bit-length pattern (`.bmmp`), 12 plain table, 3 PAC chain (decoded), 13 unexplained |
| "declared decoded size is below the payload header" | 4 | 4 bit-length pattern |
| "shorter than a GPC header (32 bytes)" | 2 | 2 GPC at offset 5 |
| "no `#def` header" | 1 | 1 unexplained (ASCII text) |
| **total** | **1,105** | **447 decoded (444 LZ10 + 3 `.dat` chains), 4 identified but not decoded (2 GPC magic, 2 PAC-shaped), 640 described, 14 unexplained** |

## Hand to master

1. `tests/census/DqixRomCensus.cs`: compare the declared size to the payload length, not the
   file length. That alone turns 478 refused rows into decoded rows and changes no other count.
2. The container probe should try PAC (`docs/specs/pac-named-entry-chain.md`) and accept a magic
   word within the first 16 bytes, not only at offset 0: 30 `.pac` members hold `NARC` at offset 5
   (`docs/specs/decoder-cross-check.md` D3).

## Reproduce

```bash
powershell -NoProfile -File tests/readers/coverage/Invoke-DqixRefusalStudy.ps1 \
    -RomPath <rom> -Census <census.csv> -Out <refusals>
```

The reader writes `refusal-classes.csv` (path, layer, family, size, census reason, class, record
count, decoded size, detail, first bytes), `refusal-summary.json` and `refusal-report.txt`.
