# Script family: the tagged data table

Settled on the USA ROM with `tests/readers/script/DqixScriptShapes.cs` (run
`tests/readers/script/Invoke-DqixScriptShapes.ps1`). The family called `script` in the census is
not one format: 1,708 of its 1,724 occurrences are **tagged data tables** and 16 are not (below).

## Where the framing comes from

Two public implementations state this framing, and both were checked against our bytes before any
claim was made here:

- `birabittoh/DQ9Recompiled` @ `96034110232421c8af8136cb1141ba2be06808df`,
  `scripts/dq9_text_table.py`: header `u32 record count, u32 pool offset, u32 pool size, u32 extra`;
  records `u16 kind, u8 argument count`, 2-bit types, `0xFF` padding to 4 bytes, then the arguments.
- `recompsmith/Dragon-Quest-IX-Modern` @ `052943b8ee519cea23e8d48d0baac214b489c8f3`,
  `runtime/romdata.h`: "script records: u16 tag, u8 count, 2-bit types (0 a string, 1 a number,
  2 a float), then the words", with a `0xFFFF` end mark.

Only the framing facts are used. No code was copied.

## Layout (little endian)

| Offset | Size | Meaning | Status |
|---:|---:|---|---|
| 0x00 | 4 | record count | proved |
| 0x04 | 4 | pool offset (absolute in the decoded file) | proved |
| 0x08 | 4 | pool size in bytes | proved |
| 0x0C | 4 | "extra" word, meaning not established | raw |
| 0x10 | — | records, to the pool | proved |
| pool | pool size | NUL-terminated strings | proved |
| after pool | — | `0xFF` fill to the end | observed |

Record:

| Offset | Size | Meaning | Status |
|---:|---:|---|---|
| +0 | 2 | tag (an instruction opcode) | proved |
| +2 | 1 | argument count | proved |
| +3 | ceil(count/4) | 2-bit type per argument, least significant pair first (0 string offset, 1 number, 2 float) | per the references; the type bits correlate with the values but the meaning of 3 is not established |
| +3+n | — | `0xFF` padding to a 4-byte boundary | proved |
| head | 4 × count | arguments, `u32` each | proved |

String arguments are offsets into the pool. The terminator `0xFFFF` named by the Modern reference was
not seen as a record in any of our 1,708 files; their records end in `0xFF` padding before the pool.

## Proof on the retail ROM

- 1,724 occurrences of family `script`; **1,724 resolve and all 1,724 SHA-256 values match the
  census**, so the bytes read are the bytes counted.
- 1,413 members are LZ10 streams; the decode is the app's verified LZ10 reader. 311 are stored.
- **1,708 files parse as tagged tables: 19,694 records, 16 distinct tags.**
- In all 1,708, the record walk lands before the pool with nothing but `0xFF` bytes between
  (1,028 of them land exactly on the pool). The pool ends inside the file in every case.
- Every one of the 1,708 files carries at least one string argument. Example, from
  `data/data/map/B01M05.amdj!B01M0500.bmdj`, record 2: tag `0x006C`, 4 arguments, types
  `1 0 1 1`, values `0 0 0 0`, argument 1 = `B01M0500.imd`; record 3 = `B01M05L1.imd`,
  record 4 = `B01M05N1.imd`. The strings are the map's own model file names, which is what makes
  the table readable to a person and not only to a parser.

## Not proved

- The meaning of any tag. Tags are reported as hex opcodes, never as named instructions.
- Type value 3 in the 2-bit type field.
- The `extra` word at +0x0C.
- The 13 `data/data/tmap/param.pac!p_50x.dat` files and the 3 `data/data/bin` name indexes
  (`battleaction.dat`, `spell.dat`, `spell2.dat`), which are not tagged tables. They are named in
  `docs/workbench/script-shapes-2026-12-11.md` with their measured cause.

## Reader

`DqixScriptShapes` parses every file and writes `tagged-files.csv` (one row per file: count, pool,
pool size, extra, record count, tag list), `tagged-records.csv` (one row per record: path, index,
tag, argument count, type bits, values, resolved string arguments) and `tagged-summary.json` (tag
histogram). It is a reader for the framing above and nothing else; it does not execute scripts.
