# Screen layers (LIA): 38 of 38 occurrences validate

Run on 2026-12-11 against the retail USA ROM and the v3 census
(`%TEMP%\a03-census-v3\census.csv`, family column 10, 38 rows say `screen-layer`). Tool
`tests/readers/screen/DqixScreenLayers.cs`, driver
`tests/readers/screen/Invoke-DqixScreenLayers.ps1`. **Exit 0.** Outputs:
`%TEMP%\a03-screen\screen-layers.csv` (38 rows) and `screen-layers-summary.json`.

| | |
|---|---:|
| Occurrences | 38 |
| Resolved from the ROM (container member or ROM file) | 38 |
| SHA-256 matching the census row | 38 |
| Member-level LZ10 streams | 0 |
| Valid under the proved container rules | 38 |
| Refused | 0 |
| Distinct payloads | 9 |
| Elapsed | 0.8 s |

The bytes are reached with `DqixPerFilePass.Resolve`, the resolver the per-file pass already
matched against all 1,141 census SHA-256 values of the older v3 export, so no second container
reader was added. (Correction measured 2026-12-15: fresh census on ROM SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, output
`C:/Users/johnn/Desktop/v1-acceptance/a2-universal/audit-census/`, has 661 refused rows;
accepted workspace `.../ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` checked by inventory, 7,521 files
matched. This screen-layer result itself was measured on 2026-12-11 against the v3 census.)

## The nine payloads

| Payload | Bytes | Layers | Table end | Name block | Tail | Slots | Slot 0 | Slot 1 |
|---|---:|---:|---:|---:|---:|---:|---|---|
| `lay_dama.lia` | 1324 | 20 | 588 | 1228 | 32 | 2 | `dama_en` | `tmp` |
| `lay_eq.lia` | 1282 | 20 | 588 | 1188 | 30 | 2 | `eq_layout2` | `tmp` |
| `lay_glist.lia` | 1492 | 20 | 588 | 1388 | 40 | 2 | `tmp` | `rikka_00` |
| `lay_iie.lia` | 3452 | 57 | 1624 | 3304 | 84 | 2 | `仮そうび` | `tmp` |
| `lay_iiu.lia` | 1450 | 23 | 672 | 1352 | 34 | 2 | `仮どうぐ` | `tmp` |
| `lay_mm.lia` | 834 | 13 | 392 | 752 | 18 | 2 | `eq_layout2` | `tmp` |
| `lay_rb.lia` | 2164 | 35 | 1008 | 2048 | 52 | 2 | `レシピ一覧` | `tmp` |
| `lay_rrb.lia` (ROM file) | 2164 | 35 | 1008 | 2048 | 52 | 2 | `レシピ一覧` | `tmp` |
| `lay_rrb_<lang>.lia` (in `lay_rrb.gp2`) | 2270 | 35 | 1008 | 2088 | 54 | 4 | `al_base01` | `tmp` |
| `lay_sml.lia` | 1856 | 27 | 784 | 1744 | 48 | 2 | `mon_03` | `tmp` |

## What the run proves

1. Magic `LI5\0` at 0x00 and tag `NDS\0` at 0x08, header size 28 at 0x04: 38 of 38.
2. Layer count at 0x18 (13 to 57) and table end at 0x0C = `28 + 28 × count`: 38 of 38.
3. Name block at 0x10, tail at 0x14, both ascending and inside the file: 38 of 38.
4. Name block length `0x14 − 0x10` is a multiple of 32: 33 files have 2 slots, 5 have 4.
5. Slot bytes decode as ASCII or Shift-JIS names with a NUL terminator, slot 1 is `tmp` on all 38.
6. Tail byte count is even; values are 16-bit.

## What the run refutes

A first reading took the name block to be a fixed 64 bytes (two 32-byte names). The five
`lay_rrb.gp2` members have `0x14 − 0x10 = 128` and the check failed on exactly those five, so the
fixed size is wrong and the `32 × slots` form is the measured one. The 5 refusals in the first run
were this check, not bad bytes: all five were later valid without a byte changing.

## What stays raw

- **The 28-byte layer record has no named field.** Column ranges over the nine payloads: u16 6 is
  10 (10, 12 and 15 in `lay_glist`); u16 7 is 0 or 1; u16 8 runs 1 to count in three payloads and
  is not a permutation in the other six; the columns at `+0x10` to `+0x1A` hold small numbers that
  exceed the layer count in several files. No field name is claimed.
- **The tail is not an index into the layer table**: `lay_glist` reaches 29 with 20 layers.
- What the layout names refer to (a menu screen), and whether a preview can draw anything, is not
  proved.

## References checked

| Source | Result |
|---|---|
| DQIX wiki `2D-Graphics.md` | pages for NCLR/NCGR/NCER only; no `.lia` page in the repository listing |
| DQIX wiki `Motion-Tables.md` | `.bcfg` motion tables, not `.lia` |
| `ojsaucer/DQIX-3DS` `docs/re/ASSET_FORMATS.md` | lists NARC, GPC2, NAT, scripts, SB2, NSBMD/NSBTX; no LIA entry |
| `DQIX/dqix-decomp` @ `6bc290369117830e839bd363ca1536858c89d98b`, `ZevyaDev/dqix-decomp` @ `a106274e8358f70e2f37ddad5edafc97205ac1cf` | no public LIA layout found in the pages and files read |

No public implementation describes this format, so the record fields cannot be named from
evidence yet. The four questions that would unblock them are in
`docs/specs/lia-screen-layer.md`, for the LIA work (Agent 01). No second LIA decoder was written
here: this is a validator and a spec.

## Limits

- Validation is structural. No layer was drawn and the app's preview was not run.
- The nine payloads are the whole family, so the 38 of 38 result is complete for the census, not a
  sample.
- The five 4-slot members are the only evidence that the name block size varies; no other file
  has more than two slots.
