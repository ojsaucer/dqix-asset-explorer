# Five families, sampled: what they really are

Reader: `tests/readers/coverage/Invoke-DqixFamilySamples.ps1 -Families <list> -PerFamily 24`.
It reads the first 4,096 bytes of each row at its true ROM offset and applies the same probes: LZ10
decode, `NARC` at 0/3/5, `GPC1`/`GPC2` at 0/5, the size-x8 wrapper, a four-byte stamp in both byte
orders, and an ASCII ratio.
Measured 2026-12-12 on the USA release, ROM SHA-256 `a5bbe96f…59b32`, fixed census (`2f0864f`).

**120 rows sampled, 24 per family.** A sampled row is promoted only on its own probe; a family is
promoted only when a reader parsed **every** row.

## The findings

| family | rows | sampled | probe result | what the family is | promoted |
|---|---|---|---|---|---|
| **battle-action** | 930 | 24 | no stamp; first bytes `54 02 00 00 f0 15 00 00 05 01 00 00` (`.bact`) | a table of u32 fields, not a stamped container. The existing reader parsed **930 of 930 rows**, 1,868 sections, **115,107 records**, no failures | **whole family → decoded** |
| **map** | 664 | 24 | **LZ10 decodes 24/24** (`10 b0 00 00 …`, `.bmbl`) | every sampled map row is an **LZ10 stream** over the map payload; the census marks the family `unchecked` | 24 sampled rows → decoded (LZ10); payload not decoded |
| **cell** | 33 | 24 | **`NCER` stamp 24/24** (`52 45 43 4e` = the stamp in reverse byte order) | Nitro cell resources, the family the census already reads | already `ok`; sampling confirms the stamp |
| **texture-member** | 4,865 | 24 | **G2D stamps 24/24**: `SCRN` 14, `PALT` 5, `CHAR` 5 | three Nitro 2D blocks, not one thing: screens, palettes and character tiles | 24 sampled rows → decoded (stamp) |
| **sprite** | 1,526 | 24 | **no stamp 24/24**; header `01 00 03 00 18 00 18 00 04 00 00 00` (`.spr`) | a 16-bit header with two dimensions and a count. The app parses it (`DqixSpritePreview.Load`), but **I did not run that loader over these rows**, so no row is promoted | **none** |

Counts after the pass: `battle-action` decoded **930 / 930**; `map` **24 / 664**; `cell` **33 / 33**;
`texture-member` **24 / 4,865**; `sprite` **0 / 1,526**.

## Wrapper over payload: where it applies

- **`map` is the wrapper case here.** The LZ10 layer is proved on 24 of 24; the payload under it is a
  map structure that is **not** decoded. Count it as "LZ10 over an unproved payload", as with the 30
  `.gp2` members (bit-length wrapper over a NARC).
- **`texture-member` is three payloads under one family name**, not one wrapper: `SCRN` screens
  (14), `PALT` palettes (5) and `CHAR` character blocks (5). The family name hides that split.
- **`battle-action` is not a wrapper.** It is a flat u32 table, and the reader proves it.
- **`sprite` is a header of u16 fields.** It is not a container and not LZ10.

## Why sprite stays unchecked

The app has a `.spr` loader, but running it over 1,526 rows is a viewer-side test, not a census
probe, and the loader needs a workspace context. Until that run happens, the family stays
`unchecked` and the 24 sampled rows stay `unchecked` too — a header shape is not a decode.

## Matrix after this pass

| field | before | after |
|---|---|---|
| rows | 75,342 | **75,342** |
| decoded = yes | 41,547 | **42,525** |
| unchecked | 33,107 | **32,129** |
| not proved | 32 | 32 |
| decoded = no | 656 | 656 |

The change is +978: 930 battle-action rows plus 48 sampled rows (24 map, 24 texture-member; the 24
cell rows were already `ok`) and no row lost.
