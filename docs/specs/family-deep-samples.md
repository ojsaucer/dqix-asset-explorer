# Families measured in full: sprite, texture-member, text, map

Measured 2026-12-12 on the USA release, ROM SHA-256 `a5bbe96f…59b32`, fixed census (`2f0864f`).
Readers: `Invoke-DqixSpriteLoadPass.ps1`, `Invoke-DqixFamilySamples.ps1`,
`Invoke-DqixTextShapeProof.ps1`, `tests/readers/battleaction/Invoke-DqixBattleActionTable.ps1`.

Rule kept through all of it: **a row is promoted only on its own evidence.** A wrapper is not content,
so a proved wrapper leaves the row `not proved`.

## sprite — the app loader run, 1,448 of 1,526

`DqixSpritePreview.Load(bytes, censusSHA256, false)` was called on each of the 1,526 rows, read-only
from the ROM. Loader commit: **`ae419aa`**.

| result | rows |
|---|---|
| **loaded** | **1,448** |
| refused: "Sprite part exponent exceeds bounded native" (the loader's own guard) | 75 |
| refused: SHA-256 mismatch after the wrapper retry | 3 |

The 78 that did not load are **wrapped**: all 78 carry the size-x8 prefix (`u32 >> 3 == size`,
byte 4 zero) and their payload starts with the `.spr` header (`01 00 03 …`). The loader accepts the
payload and then refuses 75 of them on its own exponent bound. So the count is **1,448 rows parsed by
the app sprite loader (commit `ae419aa`)**, not 1,526, and the 78 stay unchecked.

Side finding: for those 78 rows the census SHA-256 is **not** the SHA-256 of the stored bytes, so the
census hashes the payload. That is worth a census note.

## texture-member — one name, many payloads (full pass over 4,865)

`Invoke-DqixFamilySamples.ps1 -Families texture-member -PerFamily 6000` reads every row. The 24-row
sample suggested three payloads; **the full pass says otherwise**, and the sample is corrected here:

| shape | rows | matrix family | state |
|---|---|---|---|
| `NARC` at offset 5 | 595 | `texture-member-narc` | **decoded** |
| `SCRN` | 147 | `texture-screen` | **decoded** |
| `CHAR` | 95 | `texture-char` | **decoded** |
| `PALT` | 82 | `texture-palette` | **decoded** |
| `RLCN` | 34 | `texture-rect` | **decoded** |
| `RGCN` | 34 | `texture-rect` | **decoded** |
| LZ10 | 132 | `texture-member-lz10` | `not proved` (wrapper only) |
| size-x8 wrapper | 91 | `texture-member-wrapper` | `not proved` (wrapper only) |
| no stamp, no wrapper | **3,655** | `texture-member-no-shape` | `unchecked` |

So the family is **at least six payload kinds**, and more than three quarters of it has no stamp at
all. The 24-row sample was a poor guide; the full pass is the record.

## text — 24,009 rows, three shapes, one bank proof

`Invoke-DqixTextShapeProof.ps1` reads the first 4,160 bytes of every text row and tests, in order:

| shape | rows | basis | state |
|---|---|---|---|
| string bank (u32 count, offsets inside the row) | **31** | proved on the row | **decoded** |
| size-x8 wrapper | **6,112** | `u32 >> 3 == size`, byte 4 zero | `not proved` (payload not decoded) |
| no shape these tests prove | **17,866** | — | `unchecked` |

So "24,009 text resources" is not 24,009 strings. Only **31** rows pass a string-bank test, because
the count at +0 of the other rows is not a count. Those 17,866 rows need their own reader; they are
the single largest unchecked block left.

## map — 664 of 664 are LZ10, and the payload is a small descriptor table

Running LZ10 over all 664 map rows: **664 decode, 0 failures.** Decoded sizes: 176 B (141 rows),
160 B (59), 384 B (23), 400 B (23), 288 B (21), the rest smaller.

Payload head, identical for the first four rows: `09 00 00 00 | 90 00 00 00 | 12 00 00 00 |
02 00 00 00` = **9, 144, 18, 2** as u32. That is a short table of counts, not geometry.

So map is **LZ10 over a payload that is not decoded**, and the family stays `not proved` for the
payload even though the wrapper is proved on 664 of 664. The next pass has a clear start: read the
u32 fields and test whether the second value is an offset into the decoded buffer (144 + header
would land inside 176).

## battle-action — whole family parsed (from the previous pass)

`Invoke-DqixBattleActionTable.ps1` parsed **930 of 930** rows: 1,868 sections, 115,107 records, no
failures. `decode_basis` = `parsed by the app reader, 930 of 930`.

## Matrix after these passes

| field | before | after |
|---|---|---|
| rows | 75,342 | **75,342** |
| decoded = yes | 42,525 | **44,943** |
| not proved | 32 | **7,031** |
| unchecked | 32,129 | **22,712** |
| no | 656 | 656 |
| families | 25 | **32** |

`not proved` rose from 32 to 7,031 because a wrapper is now counted as what it is: 6,112 text rows,
664 map rows, 132 + 91 texture-member rows, and the 32 already there.

## What is still unchecked, by size

| family | rows | what it needs |
|---|---|---|
| text | **17,866** | a reader for the `.bin` bank shape; a count-at-zero test does not fit them |
| texture-member-no-shape | **3,655** | a stamp test that works on data with no magic (tile sizes, NCLR order) |
| unknown | 557 | identification first |
| data-table | 303 | table layout per file |
| package | 123 | the `.pac` members with no container rule |
| effect-table | 102 | table layout |
| sprite | 78 | the loader's exponent bound, or an approved wider layout |
| font | 25 | font block layout |
| minimap-manifest | 3 | small; one file each |
| **total** | **22,712** | |

`unchecked` is **not under 10,000**: 21,521 of the 22,712 rows sit in two shapes (text `.bin` banks
and texture-member with no stamp). Both need a reader, not a longer sample.
