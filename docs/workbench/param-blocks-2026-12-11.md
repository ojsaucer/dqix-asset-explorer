# Param blocks, 2026-12-11

The 13 unproved `param` layouts from the script family are `data/data/tmap/param.pac` members
`p_500..p_508` and `p_511..p_514`. This pass proves their framing and stops there: no field is
named.

Tool: `tests/readers/param/DqixParamLayouts.cs`, driver `tests/readers/param/Invoke-DqixParamLayouts.ps1`.
Run on the retail USA ROM, read-only, **exit 0**, 10.6 s. Spec: `docs/specs/param-blocks.md`.
Outputs: `%TEMP%\a03-param\param-records.csv` and `param-summary.json`.

## What the run did

1. Found the container row in the census: `data/data/tmap/param.pac`, ROM offset 227,885,568,
   31,748 B.
2. Copied the 13 members out by their census offsets and checked each against its census
   SHA-256: **13 of 13 matched**.
3. Found record starts by the marker word `0xFF` at `+4`; scanned every offset.
4. Wrote one CSV row per record and a JSON summary of the invariants and field ranges.

## Numbers

| | |
|---|---:|
| Members | 13 |
| Member size | 2,417 B (13 of 13) |
| Members matching census SHA-256 | 13 of 13 |
| Records | **1,287** |
| Records per file | 99 (13 of 13) |
| Record stride | 24 B |
| Gaps between starts that are not 24 B | **0** (1,274 gaps) |
| Records whose `+4` word is 255 | **1,287 of 1,287** |
| Trailer after the last record | 41 B in 13 of 13 |
| Distinct `+0x00` start values | 8 (6,000 to 8,500, all multiples of 250) |
| Files where `+0x00` rises strictly | 13 of 13 |

Field ranges over all 1,287 records (`raw_0x00: 6,000..17,074`, `+0x08: 170..560`,
`+0x0A: 400..1,567`, `+0x0C: 400..915`, `+0x0E: 1..3`, `+0x0F: 59,600..197,803`,
`+0x13: 2,490..6,602`, `+0x17: 1..10`).

## Outcome

**Proved:** the container, the 13 member sizes, the 24-byte record grid, 99 records per file, the
`0xFF` marker at `+4` in every record, the 41-byte trailer with zero padding at the end, and the
monotonic run of `+0x00` in every file.

**Not proved:** what any field means, what the trailer is, and why there are 99 records.

**Named reason:** no published source describes these blocks, and the bytes carry no
self-describing header (no count, no names, no string pool, no tag stream). Without a reader
function in the game code, several readings fit the same monotonic values (angle in hundredths,
position in a fixed point, a distance), so a name would be a guess.

Sources checked:

- `DQIX/dqix-decomp` @`6bc290369117830e839bd363ca1536858c89d98b`, `src/Resource/Script.cpp`:
  the script framing is four `u32` header words and tagged instructions. These blocks match none
  of those fields.
- `ojsaucer/DQIX-3DS`, `docs/re/ASSET_FORMATS.md` (read 2026-12-11): describes GPC2, NARC, SB2,
  SDAT, NSBMD and textures; no `tmap` or `param.pac` section.
- `DQIX/wiki` @`35ff9d3ef01aa51256568e4b4e45460b9ab316d8`, `Tagged-Data-Table.md` and
  `Map-Objects.md`: the map tables use the tagged framing; no param block is described.
- `recompsmith/Dragon-Quest-IX-Modern` @`052943b8ee519cea23e8d48d0baac214b489c8f3` and
  `birabittoh/DQ9Recompiled` @`96034110232421c8af8136cb1141ba2be06808df`: no mention of `tmap`,
  `p_50x.dat` or a 24-byte placement record in the files searched.

## What a viewer should show

`param_file`, `record_index`, and the raw values by offset. It must label them `raw_0xNN` and must
not present them as script instructions. The earlier claim that these blocks have "no count/pool
header" still holds and is now precise: they have a 99-record grid and a 41-byte trailer.

## Next step

Find the game-code function that reads these blocks (the decomp's script opcode handlers are the
likely caller). Once an opcode or a loader names a field, the spec can name that one field and keep
the rest raw.
