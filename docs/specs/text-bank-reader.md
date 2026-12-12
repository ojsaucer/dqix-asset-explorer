# Text bank reader: the `text` family, four framings tested

Reader: `tests/readers/coverage/Invoke-DqixTextBankReader.ps1` (read-only). It reads each `text` row
whole and tests four framings, each of which must put its offsets inside the row and its text
NUL-terminated and printable:

| # | framing | test |
|---|---|---|
| 1 | `bstr` | head 12 bytes, u32 number at +4, one NUL-terminated text at +12 (the framing `DqixTextExport` already reads) |
| 2 | string bank | head u32 count in its low 12 bits, 8-byte (id, offset) entries, text base `4 + 8*count`, up to 64 texts checked |
| 3 | `item_tmn` | head u32 count in bits 0-11, text size in bits 12-31, and `4 + 16*count + textSize == size` |
| 4 | count + text offset | u32 count, u32 text offset, a third word, a u32 second count, and a printable NUL-terminated text at the offset |
| — | size-x8 wrapper | `u32 >> 3 == size`, byte 4 zero. A wrapper is not content |

## Result on all 24,009 rows

| framing | rows | strings | member paths |
|---|---|---|---|
| `bstr` | **8,421** | 8,421 | 2,928 |
| count + text offset | **434** | 434 | 500 |
| size-x8 wrapper | 83 | — | 86 |
| none | 15,071 | — | 4,942 |

`string-bank` and `item_tmn` fit **nothing** in this family. That is a result: those two framings
belong to other families, and the census "text" name covers at least three shapes.

## What the proved shapes really hold

Count + text offset is the `data/data/bin/*.bin` layout. The text is real:

- `data/data/bin/apinfo.bin`, count 4,012, second count 5, text at 144,400 = **`2009/04/13 …`**
- `data/data/bin/btlsys.bin`, count 21, second count 20, text at 272 = **`data/bin/lev…`**
- `data/data/bin/charaview4.bin`, count 3,974, second count 4,959, text at 111,248 = **`Load…`**

`bstr` rows have the text at +12 but **no row ends exactly after it**; the text is one string in a
row that carries more. So `bstr` proves **the string**, not the whole record layout. The row is
promoted to `decoded` on that basis, and its `fidelity_limits` says the rest of the row is not read.

## Against the text export

`Invoke-DqixTextExport` read **177 of 303** files and re-read **6,245 of 6,245** rows. This reader
covers **8,855** rows across **3,428** member paths and leaves **15,071** rows with no framing that
fits. The 15,071 are the honest remainder: their first 8 bytes are neither a text nor a wrapper, and
no framing this reader tries puts a text inside them.

## What is left in `text`

| state | rows | reason |
|---|---|---|
| decoded (`bstr`, string proved) | 8,421 | text at +12 |
| decoded (count + text offset) | 434 | header proved, text read |
| `not proved` | 83 | size-x8 wrapper; payload not decoded |
| `unchecked` | **15,071** | no framing fits; needs a per-file reader, not another sample |
