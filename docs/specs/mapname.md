# `bin\mapname.bin`: a name table

Format spec for `data\data\bin\mapname.bin`, written to be read outside this C# tree. Status: the record
rule is **proved** — it walks the file to its last byte with no padding and no special case. Measured
2026-12-11 with `tests\v1-01\Probe-DqixMapNameWalk.ps1` and `Probe-DqixMapNameJoin.ps1`.

All multi-byte values are little-endian.

## 1. The file

| Measure | Value |
| --- | --- |
| SHA-256 | `9d15e0df53039a1dbfe1e622b6501857c107521b9743a4bfccce850a214bffd1` |
| bytes | 8,771 |
| records | **463** |
| header | none |
| terminator | none |
| padding | none |

## 2. Record rule

Records start at byte 0 and follow each other with no gap. Each record is:

| Offset | Size | Field |
| --- | --- | --- |
| +0 | 2 | id |
| +2 | 2 | constant `8` in every record |
| +4 | 2 | text length in bytes |
| +6 | length | name text, Shift-JIS, **no** NUL |

`offset += 6 + length`. The walk ends at `8,771` exactly, after 463 records. Nothing is skipped.

The constant `8` is the same in all 463 records. It is not a version: it never changes. What it selects
is not proved.

## 3. Why the first rule failed

Two earlier readings failed, and both had the same cause — an extra `u16` was taken as part of the
record:

- Starting at byte 2 with a trailing `u16` read 462 records and stopped at 8,755 with 16 bytes left.
- Starting at byte 0 with a trailing `u16` read 462 records and stopped at 8,755 with 16 bytes left.

The bytes called "a third `u16`" (`03 00` before `08 00 14 00`) are the **id of the next record**, and
the "length word that is 2 short" is the **constant `8` of the next record**. When the record is read
from byte 0 with the constant inside the record, the count is 463 and the end is exact.

## 4. First twelve records

| # | id | text |
| --- | --- | --- |
| 0 | 1 | `デバッグフロア` |
| 1 | 20000 | `ベッドテスト` |
| 2 | 3 | `モンスターモデファイ` |
| 3 | 19999 | `エンカウントテストよう` |
| 4 | 20001 | `ウォルロちほう` |
| 5 | 20043 | ` ウォルロちほう(れっしゃ)` |
| 6 | 20101 | ` ウォルロちほう(オープニング)` |
| 7 | 20102 | ` ウォルロちほう(エンディング)` |
| 8 | 20002 | `にしセントシュタイン` |
| 9 | 20063 | `きたセントシュタイン` |
| 10 | 20003 | `エラフィタちほう` |
| 11 | 20004 | `ほろびのもり` |

The names are real game places: Wolro region, West Stornway, North Stornway, Erafita region, the
Witherwood.

## 5. The id field

| Measure | Value |
| --- | --- |
| distinct ids | 461 of 463 |
| range | 1 … 20,207 |
| ids below 1,000 | 58 |
| ids of 19,999 and above | 62 |
| duplicates | `16900` twice, `17000` twice |
| distinct texts | 134 |
| texts used by more than one id | 47 |

The ids are not sorted. They run `1, 20000, 3, 19999, 20001, 20043, …` at the start and
`15800, 15900, …, 17000, 16900, 17000` at the end.

## 6. The join to a map file id: not found

All 681 `map\*.ambl` archives were tried (667 `.bmbl` scripts, all parsed), and all 665 `.amdj`
companions (755 `.bmdj` scripts, all parsed). Six places were tested, and all six are empty:

| Test | Result |
| --- | --- |
| Name text as a string argument in a map script | **0** of 463 names, in 0 maps |
| Id of 19,999 or above as an integer argument in a map script | **0** of 62 ids, in 0 maps |
| Id in the 16-byte `.bmbl` header, as u16 or u32 at every 2-byte offset | **0** of 62 ids; the only hits are the four known header words |
| Id in the padding after the instructions (587 members, 0 to 12 bytes of `0xFF`) | **0** |
| Name text as a pool string of a `.bmbl` | **0** of 667 members |
| Id in the 16-byte `.bmdj` header, as u16 or u32 at every 2-byte offset | **0** of 62 ids (755 members, 590 hits, all inside the four known words) |
| Id in the `.dat` member of an `.ambl`, raw and after LZ10 expansion | **0** of 62 ids (657 members; 983 raw hits and 2,008 expanded hits, all low ids) |

**No name link exists in the `.bmbl` file, the `.bmdj` file or the `.dat` member.** That question is
closed for all three. The `.bmbl` header is four words and all four are accounted for: instruction
count, pool offset, pool length, string count (`ambl-bmbl.md` §2.1). The `.bmdj` header has the same
four words; its string count equals the pool NUL count in 755 of 755. There is no fifth field and no
spare byte. The `.dat` member is not a data blob either: it is LZ10 and expands to a 2-instruction
script (`ambl-bmbl.md` §1), and the scan covers both its stored and expanded bytes.

The `id` is therefore **not** proved to be a map-file id. Two names can be shown with their own ids
(`20001` = `ウォルロちほう`, `20002` = `にしセントシュタイン`), and the order `20000, 20001, 20002,
20003` follows the story order (Stornway, Wolro, Erafita). That is a shape, not a join.

## 7. Unproved

- What `id` selects. It is not a map file id by any of the tests above.
- Where a map file could carry this id, if anywhere. Not in `.bmbl`, `.bmdj` or the `.dat` member;
  other members of an `.ambl`/`.amdj` are not tested.
- What the constant `8` means.
- Why 47 texts carry more than one id, and why two ids repeat.
- Whether the low ids (1, 3) are debug-only entries.

## For the port

Read the records from byte 0 with the rule in section 2 and stop only at the end of the file. Keep the
id and the raw text. Do not trim the leading space: records 5 to 7 start with one, and it is part of the
name. Do not join the id to a map file.

## What a viewer needs

A list of 463 rows: index, id, name. Nothing else in the file can be shown today. A map view that wants
to label a map by this table needs the missing join, which is not proved.
