# bstr text tables

Settled from the retail USA ROM: 125 files, `data/data/bin/bstr.gp2!bstr<NNN>_<lang>.nat`, 25
numbers (216, 219, 225, 227, 234, 322, 326, 332, 335, 336, 337, 338, 500, 501, 502, 503, 504, 505,
506, 507, 508, 511, 512, 513, 514) in five languages each. Proven by
`tests/readers/datatables/DqixDataTables.cs`; run in
`docs/workbench/data-tables-2026-12-11.md`.

## Layout (little endian)

| Offset | Size | Meaning |
|---:|---:|---|
| 0x00 | 2 | raw |
| 0x02 | 2 | raw |
| 0x04 | 4 | **the bstr number**; equals the number in the member name in all 125 files |
| 0x08 | 4 | 0 in all 125 files |
| 0x0C | — | one NUL-terminated text, then zero padding to the end of the file |

The text is one dialogue block for a boss or battle event. The speaker is written inside the text
as `//Name//`, pages are `<PAGE>`, and the end is `<END>`. Example, `bstr503_en.nat`:

    //Zoma// Why do you struggle to live?<PAGE>//Zoma// My joy is thy destruction.

## What is proved

- The head is 12 bytes and the text starts at 0x0C, in all 125 files.
- The u32 at 0x04 is the file's number: 125 of 125 match the member name.
- The text is a single NUL-terminated string and nothing but zero bytes follows it.

## What stays raw

- The u16 at 0x00 and the u16 at 0x02. They differ by file and by language; no source names them,
  and no rule was found that ties them to the text length.
- The text's markup. `//Name//`, `<PAGE>`, `<END>`, `<IF_SOLO>`, `<'e>` and `<:a>` are the game's
  own control codes. They are kept as they are; the text is not rewritten.

## Reader

`DqixDataTables.TryBstr` accepts a file only when all four checks above hold for the whole byte
range. A file that fails goes to the id/offset string-bank test instead, so a bstr text is never
read as a string table and the start of the text is never lost.
