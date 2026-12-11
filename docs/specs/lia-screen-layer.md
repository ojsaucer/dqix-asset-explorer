# LIA screen layers

A `.lia` file is a small layout list: a header, a fixed-stride layer table, a name block and a
tail of 16-bit values. This spec states only what the bytes prove on the USA ROM. It was checked
on **38 of 38** census `screen-layer` occurrences, which are **9 distinct payloads** (the
localised `lay_*_<lang>.lia` members repeat the payload). Tool:
`tests/readers/screen/DqixScreenLayers.cs`, driver
`tests/readers/screen/Invoke-DqixScreenLayers.ps1`. Run output:
`%TEMP%\a03-screen\screen-layers.csv` and `screen-layers-summary.json`.

Source files: `data/data/ani/lay_*.lia` and members of `data/data/ani/lay_*.gp2`,
`bgii21.gp2`, `bgii22.gp2`, `bglii21.gp2`, `bglii22.gp2`.

## File layout (little endian)

| Offset | Size | Meaning | Proved by |
|---:|---:|---|---|
| 0x00 | 4 | `LI5\0` | 38 of 38 |
| 0x04 | 4 | header size, always 28 | 38 of 38 |
| 0x08 | 4 | `NDS\0` tag | 38 of 38 |
| 0x0C | 4 | end of the layer table (`28 + 28 × count`) | 38 of 38 |
| 0x10 | 4 | start of the name block | 38 of 38 |
| 0x14 | 4 | start of the tail | 38 of 38 |
| 0x18 | 4 | layer count (13 to 57 here) | 38 of 38 |
| 0x1C | 28 × count | layer table | 38 of 38 |
| end of table | 32 × slots | name block, NUL-terminated names | 38 of 38 |
| tail start | rest | 16-bit values, even byte count | 38 of 38 |

The block offsets are ascending and inside the file in all 38. `0x0C` equals `28 + 28 × count`
exactly, so the layer table stride is 28 bytes and the count at `0x18` is the layer count.

## Name block

`0x14 − 0x10` is `32 × slots`, with **2 slots** in 33 occurrences and **4 slots** in the five
`lay_rrb_<lang>.lia` members of `lay_rrb.gp2`. Each slot is 32 bytes holding a NUL-terminated
name, ASCII or Shift-JIS:

| Payload | Slot 0 | Slot 1 | Slots |
|---|---|---|---:|
| `lay_dama.lia` | `dama_en` | `tmp` | 2 |
| `lay_eq.lia`, `lay_mm.lia` | `eq_layout2` | `tmp` | 2 |
| `lay_glist.lia` | `tmp` | `rikka_00` | 2 |
| `lay_iie.lia` | `仮そうび` | `tmp` | 2 |
| `lay_iiu.lia` | `仮どうぐ` | `tmp` | 2 |
| `lay_rb.lia`, ROM `lay_rrb.lia` | `レシピ一覧` | `tmp` | 2 |
| `lay_rrb.gp2` members | `al_base01` | `tmp` | 4 |
| `lay_sml.lia` | `mon_03` | `tmp` | 2 |

The names are layout names: "temporary equipment", "temporary items", "recipe list". Slot 1 is
`tmp` on all 38, so the slots are not simply "name and comment". The five 4-slot members carry
128 bytes, which is the measured reason the name block is `32 × slots` and not a fixed 64.

## Tail

The tail is a list of 16-bit values from `0x14` to the end: 18 to 84 bytes here, always even.
Values reach 49 in `lay_dama` and above the layer count in several files (`lay_glist` reaches 29
with 20 layers), so the tail is not an index into the layer table.

## What is not proved, and why

**The 28-byte layer record has no named field.** Six u16 columns at `+0x00` up to `+0x0A` are zero
in most files, `+0x0C` holds 10 (or 10, 12 and 15 in `lay_glist`), `+0x0E` holds 0 or 1, and the
columns at `+0x10` to `+0x1A` hold small numbers. The only candidate identity, "the u16 at `+0x10`
is the layer's id from 1 to count", holds in 3 of the 9 payloads and fails in the other 6, so it is
not named.

The reason is the same for the whole table and the tail: **no published description of `LI5`/LIA
exists to check against.** The DQIX wiki has pages for NCLR/NCGR/NCER, NSBMD, tagged tables, motion
tables and the map archive, and none for `.lia`; `DQIX-3DS` `docs/re/ASSET_FORMATS.md` lists the DS
2D formats, SDAT, scripts, NARC, NAT and SB2 and not this one; the decompilation at
`DQIX/dqix-decomp` `6bc290369117830e839bd363ca1536858c89d98b` and
`ZevyaDev/dqix-decomp` `a106274e8358f70e2f37ddad5edafc97205ac1cf` was searched for a LIA reader
and none is described in the public pages read. Field meanings cannot be proved from data alone
when the numbers are small and unconstrained.

**Questions for the LIA work (Agent 01), so one reader is written, not two:**

1. Does your LIA loader read the layer table as 28-byte entries ending at the `+0x0C` offset? If
   it uses another stride, which field does it read instead?
2. What do you read in the name block: two 32-byte names, or `32 × slots` with `slots` taken from
   `(+0x14 − +0x10) / 32`? The five 4-slot `lay_rrb` members are the test case.
3. Is the tail a list of layer ids, sprite ids or frame numbers? A single named field there decides
   whether a preview can draw anything.
4. Which layer field is the sprite or texture index, and which is the rectangle? Naming either
   makes the record table readable; without them the table stays raw.

Until those answers exist, the app can list a `.lia` file, its layer count and its layout names,
and must not draw a layer.

## How to re-run

```
powershell -File tests/readers/screen/Invoke-DqixScreenLayers.ps1 -Rom <rom> -Census <census.csv> -Out <dir>
```

Exit 0; it prints the occurrence count, the SHA-matched count and the valid count. It writes
`screen-layers.csv` (one row per occurrence) and `screen-layers-summary.json`. It reads the ROM
read-only and writes only to `-Out`.
