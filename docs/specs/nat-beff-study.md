# `.nat` field study and `.beff` 16-byte test

Both families are `unchecked` before and after this study. What follows is what the bytes show.

## `.nat`: the u24 does not count records

Reader: `tests/readers/coverage/Invoke-DqixNatStudy.ps1`. Three names measured:

| name | size | u24 at 0 | flag | text start | body | u24 `x` body |
|---|---|---|---|---|---|---|
| `itemplace2.nat` | 17,566 | 140,529 | 0 | 17,556 | 17,552 | 0.125 |
| `itemdt_d_en.nat` | 4,171 | 33,369 | 0 | 4,166 | 4,162 | 0.125 |
| `actname.nat` | 9,557 | 4,770 | 1 | 5,454 | 5,450 | 1.143 |

The two packed names have the same relation, and it is not a record count:

- `itemplace2.nat`: `8 * 17,566 + 1 = 140,529`
- `itemdt_d_en.nat`: `8 * 4,171 + 1 = 33,369`

So the first three bytes are **8 times the file size, plus one** on both rows. That is a size
relation, not a count, and the flag byte is 0 on both.

`actname.nat` is a different shape again: flag 1, and its text tail is real (`Attack`, `Defend`,
`Frizz`). The tails of the two packed names are **not text**: `A$'moG$/B/` and `catho`. They are the
run of printable bytes the tail rule happens to find in packed data.

**Result:** the family holds at least two shapes — a text table with a real string block, and a
bit-packed table whose tail is not text. The u24 does not relate to the body in a way that gives a
record width. **0 of 303 rows promoted.** The family stays `unchecked`.

## `.beff`: 16-byte records, 8 u16 and 4 floats

Files `em0200.beff`, `em0210.beff`, `em0220.beff` are **580 bytes**: a 4-byte head, then **36 records
of 16 bytes** (`4 + 36 * 16 = 580`).

Record 0 read as 8 u16: `36 0 52 0 100 0 108 0` — the same rising numbers as every other `.beff`
head, now at record granularity: 36, 52, 100, 108, 132, 136, 144, 156, 168, 180.

Read as 4 floats, records 0 to 2 give `0 0 0 0`. The last record of `em0200` gives
**`0.52, 0, 1, 1`**, and `em0220` gives **`0.52, 0, 0.8, 0.8`**. Those are plausible effect values
(a scale and an alpha), and every other record reads as zeros or tiny denormals.

Two whole-family float tests were run over all 102 rows:

| test | rows that pass |
|---|---|
| every 4-byte group is 0 or \|x\| <= 1,000,000 | 101 of 102 — too permissive to mean anything |
| every group is 0 or 1e-3 <= \|x\| <= 1e5, and 10 percent non-zero | **0 of 102** |

So a float field is **plausible on the last record of three files** and nowhere else. Three files is
under the three-example rule, so nothing is promoted. The family stays `unchecked`.

**What would settle it:** one more file in the same name group with the same 580-byte shape and the
same last-record floats, or a source that names the effect fields. Neither exists in this tree.

## Fourth file found: `z023120.beff` (580 B)

The owner asked for a search across all 102 `.beff` rows for another 580-byte file, and there is one:

| row | size | head | records | last record (4 floats) |
|---|---|---|---|---|
| `em0200.beff` | 580 | 4 bytes | 36 × 16 | `0.52, 0, 1, 1` |
| `em0210.beff` | 580 | 4 bytes | 36 × 16 | `0.52, 0, 1, 1` |
| `em0220.beff` | 580 | 4 bytes | 36 × 16 | `0.52, 0, 0.8, 0.8` |
| **`z023120.beff`** | **580** | **4 bytes** | **36 × 16** | **`0, 1.3, 1, 1`** |

The layout `4 + 36 * 16 = 580` holds on **4 of 4** 580-byte rows, so the record boundary is proved for
those rows and they move from `unchecked` to **`not proved`**: the fields inside a record are still
not shown to mean anything. The 98 other `.beff` rows are not 580 bytes and stay `unchecked`.

## The 456-byte group (79 rows): the boundary test is underdetermined

The owner asked for the same boundary test on the largest `.beff` group. All 79 rows are **exactly 456
bytes**, so every `(head, stride)` pair that divides 456 fits all 79 rows: `h16 s8 n55`, `h0 s8 n57`,
`h16 s20 n22`, `h24 s16 n27`, `h24 s24 n18` and more, each on 79 of 79.

Equal sizes mean the test cannot choose. The shape that was proved on 580-byte rows was **head 4 +
records of 16**; for 456 bytes, `456 - 4 = 452` is not divisible by 16, so the same shape does **not**
hold. **No row of this group is promoted**; all 79 stay `unchecked`.
