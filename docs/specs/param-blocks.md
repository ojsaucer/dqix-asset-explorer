# `data/data/tmap/param.pac` blocks

Settled from the retail USA ROM on 2026-12-11 with `tests/readers/param/DqixParamLayouts.cs`
(driver `Invoke-DqixParamLayouts.ps1`, exit 0). Read-only.

## Where they are

`data/data/tmap/param.pac` is a PAC container at ROM offset 227,885,568, 31,748 bytes. It holds
13 members: `p_500` to `p_508`, then `p_511` to `p_514`. There is no `p_509` or `p_510`.
Every member is **2,417 bytes**, stored raw (no LZ10 stream), and all 13 match their census
SHA-256 when read back from the container.

## What the bytes are, and what they are not

They are not a tagged data table: there is no `u32` count / pool header, no `0xFF` instruction
padding and no string pool anywhere in the 2,417 bytes. They are not a `Script::FileHeader` file
(no instruction count / data offset / string count). They are not an LSB or SB2 container.

## Proved framing

| | |
|---|---:|
| File size | 2,417 B (13 of 13) |
| Record stride | **24 B** |
| Records per file | **99** (13 of 13) |
| Record area | bytes `0x0000..0x0947` (0 to 2,375) |
| Trailer | **41 B** (bytes 2,376 to 2,416) in 13 of 13 |

The stride is proved by the record marker: the word at record `+0x04` is `0xFF` (bytes
`FF 00 00 00`) in **1,287 of 1,287 records** of all 13 files. Scanning every offset finds exactly 99
such starts per file and every gap between them is 24 bytes (1,274 gaps, no exception). No other
offset in any file carries that marker.

The last 41 bytes are not a record: they carry no marker and differ in every file. They end in a
run of zero bytes, so they are a trailer plus padding, not a 100th record.

## Record fields, by offset only

No field is named. No source describes these blocks and the values carry no self-describing
header, so each field keeps its offset. The widths below are the grouping that covers all 24 bytes
exactly; they are **not** separately proved.

| Offset | Width | Observed range over 1,287 records | Note |
|---:|---:|---|---|
| `+0x00` | u32 | 6,000 to 17,074 | strictly increasing in every file; first value is a multiple of 250 |
| `+0x04` | u32 | 255 | the record marker, 1,287 of 1,287 |
| `+0x08` | u16 | 170 to 560 | rises in 10 of 13 files |
| `+0x0A` | u16 | 400 to 1,567 | rises with the record index |
| `+0x0C` | u16 | 400 to 915 | rises with the record index |
| `+0x0E` | u8 | 1 to 3 | raw |
| `+0x0F` | u32 | 59,600 to 197,803 | rises with the record index |
| `+0x13` | u32 | 2,490 to 6,602 | rises with the record index |
| `+0x17` | u8 | 1 to 10 | small values, not monotonic |

The eight distinct `+0x00` start values split the 13 files into groups: 6,000 (1 file), 6,500 (1),
6,750 (1), 7,000 (1), 7,500 (4), 8,000 (3), 8,250 (1), 8,500 (1). Each file's list runs from its
start value to about twice that value; the step between records grows slowly along the list, from 43 to 61 at the start to about 107 to 121 at the end.

The trailer's first bytes read as small `u16` values and its last bytes are zero; its meaning is
not established.

## Why no field is named

- No published source describes `tmap`, `param.pac` or `p_500..p_514`. Checked: `DQIX/dqix-decomp`
  @`6bc290369117830e839bd363ca1536858c89d98b` `src/Resource/Script.cpp` (a different framing),
  `ojsaucer/DQIX-3DS` `docs/re/ASSET_FORMATS.md` (no tmap section), `DQIX/wiki`
  @`35ff9d3ef01aa51256568e4b4e45460b9ab316d8` `Tagged-Data-Table.md` and `Map-Objects.md`
  (no param block).
- The block has no names, no count, and no reference table, so a name cannot be checked against
  the game's own text.
- The values could be angles in hundredths, positions in some fixed point, or lengths; more than
  one reading fits the monotonic run, so none is claimed.

Until a function in the game code that reads these blocks is located, a viewer must show
`record_index` and the `raw_0xNN` values as numbers. It must not print them as script instructions
or name them.

## Export

`param-records.csv`: `param_file, record_index, offset, raw_0x00, raw_0x04, raw_0x08, raw_0x0A,
raw_0x0C, raw_0x0E, raw_0x0F, raw_0x13, raw_0x17, record_hex` (1,287 rows).
`param-summary.json`: file count, record count, the marker and stride checks, per-file trailer
length and hex, and the min/max of each raw field.

## Tests

`Invoke-DqixParamLayouts.ps1 -Rom <rom>` re-extracts all 13 members, checks each against its census
SHA-256, and prints the invariants. A run fails if any member's hash differs or the marker is not in
every record.
