# Id/offset string banks

Settled from the retail USA ROM: 42 files in 9 families. Proved by
`tests/readers/datatables/DqixDataTables.cs`; run in
`docs/workbench/data-tables-2026-12-11.md`.

## Layout (little endian)

| Offset | Size | Meaning |
|---:|---:|---|
| 0x00 | 4 | u32 head; bits 0-11 = the header record count |
| 0x04 | 4 | raw |
| 0x08 | 4 | raw |
| 0x0C | 8 x K | entry: u32 id, u32 offset |
| 0x0C + 8K | — | text base; `offset` counts from here |

`K = (text base - 12) / 8`. The header count is K - 1 or K + 1 in the files read so far (a sentinel
entry, or a header that counts the terminator); the text base is what fixes K.

A string at `text base + offset` starts at the base, after a NUL, or after 0xFF padding. Offsets
do not have to ascend: two ids can share one string, and an empty string is a real value
(`ttlname0` ids 117 and 120 in the Italian copy both point at one empty string).

## Families read

| Family | File | Files | Records | What the text is |
|---|---|---:|---:|---|
| ttlname0 | `data/data/bin/ttlname0.gp2` | 5 | 2,215 | accolade titles (id 3 `Eroe supremo`) |
| ttlname1 | `data/data/bin/ttlname1.gp2` | 5 | 2,215 | second title set |
| actmsg | `data/data/prm/actmsg.gp2` | 5 | 2,950 | action messages (`<Cap><DEF_ART_ACTOR> attacca!`) |
| actexp | `data/data/prm/actexp.gp2` | 5 | 1,165 | spell and skill descriptions |
| itm_mob | `data/data/prm/itm_mob.gp2` | 5 | 1,530 | monster-related item names |
| article | `data/data/prm/article.gp2` | 5 | 326 | grammar articles (`la`, `el`, `las`) |
| strbtl | `data/data/bin/strbtl.gp2` | 5 | 80 | battle system text (`<TIME=30><CLOSE>`) |
| qtutomsg | `data/data/prm/qtutomsg.gp2` | 5 | 5 | mission-list tutorial |
| — | `data/data/bin/res` | 1 | 23 | resource names |
| — | `data/data/prm/item_fn_div.nat` | 1 | 9 | item name fractions |

`qtutomsg` has one indexed text and one leading text that no entry points at; only the indexed text
is exported, and the leading one is recorded as unindexed in the workbench doc.

## What stays raw

- The u32 words at 0x04 and 0x08, and the high bits of the head word.
- The meaning of each id: it is the game's own key (title number, action number, and so on), and the
  family that owns the id is named above only where the ids line up with a known table.
- The text markup. Control codes such as `<Cap>`, `<IF_SOLO>`, `<'e>` and `<:a>` are kept as they
  are.

## Files this framing does not read

`strstd`, `itemexpl`, `skl_art`, `item_tmn`, `enchab`, `mon_trv1`, `mon_trv2` and the numeric
tables (`itemdt*`, `mon_*`, `actdt_*`) fail the closure test: the entry count, the text base or the
end of the file does not agree. They are named in the workbench doc and are not guessed at.
