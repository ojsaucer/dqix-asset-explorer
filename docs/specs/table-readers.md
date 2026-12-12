# Table readers: `.nat` data tables, `.beff` effect tables, minimap rows

Reader: `tests/readers/coverage/Invoke-DqixTableReaders.ps1` (read-only) and `Invoke-DqixTablePrefix.ps1`
(the rising-offset test). One reader per family, run over **every** row of that family, no sampling.

## `data-table` (303 rows, 281 distinct file names)

The reader tests: u32 count at 0, then `count` u32 offsets that rise and stay inside the row.
**0 of 303 rows pass.** The family is `.nat` files under `data/data/prm/` and `data/data/bin/`
(`actname.nat`, `itemplace2.nat`, `itemdrop2.nat`, `itemexpl_<lang>.nat`, `enchab_<lang>.nat`,
`article_<lang>.nat`, …).

The shape the bytes show, from a measured row:
`actname.nat` (9,557 B): first three bytes `AA 12 00` = **4,770** (a count), byte 3 `01` (a flag),
then 6-byte entries, then the text block at 5,454 with 337 strings (`Attack`, `Defend`, `Frizz`, …).
`verinfo.nat` (1,232 B): first u32 `1B` = 27, then u16 entries, text at 164 (`map_list`,
`090401`, `2009/04/01 11:13:17`).

So `.nat` is **a u24 count + a flag byte + fixed-width records + a text block**, and the record width
differs from name to name. One reader per record width is needed. The 303 rows stay `unchecked`.

## `effect-table` (102 rows, all `.beff` inside `.chr` inside `btarc.nsarc`)

Test 1: a plain table of u32 string offsets. **0 of 102** pass.
Test 2: a rising prefix of in-range u32 offsets. **0 of 102** pass (the prefix stops below 4).

Measured head of `eb0400.beff` (428 B): u32 `36, 52, 100, 108, 132, 136, 144, 156, 168, 180`, then
`0, 1, 0, 200, 208, 216, …`. The values rise like offsets but the bytes they point at are not
printable, so they are not text offsets. This is a **fixed-record table with a small header**, not a
string table. The 102 rows stay `unchecked`.

## `minimap-manifest` (3 rows: two `.MBK`, one `.MAP`)

First u32 is larger than the row itself (`C01M0001.MBK` 14,444 B, u32@0 = 115,554; `C01M0000.MAP`
81,643 B, u32@0 = 653,147), and no offset table follows. These are raw tile and map data, not a
manifest with names. **0 of 3 rows pass.** They stay `unchecked`. The family name is a guess from
the file names and should not be read as a proved container.

## Exact-fit search (second pass)

`Invoke-DqixFitSearch.ps1` searches every row for a counted record table: header `h` of 0 to 32
bytes, u32 count at `h`, `count` records of stride `s`, then an optional text tail, with
`h + 4 + count * s` equal to the row end or to the text start. This is the shape the owner described
for `.beff` (fixed records of shorts or floats).

| family | rows | a fit | no fit | shapes found |
|---|---|---|---|---|
| `effect-table` | 102 | **9** | 93 | `h12 s4`, `h0 s12`, `h0 s16` — three different layouts |
| `data-table` | 303 | **6** | 297 | `h0 s4`, `h0 s8`, `h0 s44`, `h0 s64`, `h8 s34` — five different layouts |

The fits do not agree with each other, so none of them is the family layout. One file matching
`count * stride == size` is arithmetic, not a proof: a 428-byte row divides by many pairs. **No row is
promoted.**

The three fits that are worth naming as single files, because the numbers are round:
`em0200.beff`, `em0210.beff`, `em0220.beff` — 36 records of 16 bytes, no header, no text tail.
Three files in one name group is under the rule for a family claim, so they stay `unchecked` too.

## Rule kept

A failed reader is a result too. All three readers ran over every row of their family and passed
none, so no row in these families is promoted, and the matrix `decode_basis` for them says
`no framing fits`.
