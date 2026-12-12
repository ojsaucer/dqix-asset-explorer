# `scenario-script`: the `.bin` rows once called text

15,071 rows were counted in the `text` family and no text framing fit them. They are **scenario and
event scripts**: opcode bytes with inline markup strings. The family name now says that.

## Where they live

| folder | rows |
|---|---|
| `data/data/scenario` | 12,089 |
| `data/data/event` | 1,798 |
| `data/data/evspt_lv5` | 552 |
| `data/data/pack` | 295 |
| `data/data/bin` | 217 |
| `data/data/pack_lv5` | 98 |

## What the bytes show

- **Not `SB2`.** No row starts with `53 42 32 00` — **0 of 15,071**, measured over the whole family. The 736 `event-script` rows all do.
- **Head:** byte 0 is `01`, byte 3 is `00`, and the u16 at 2 is a small number (`01 15 00 00`,
  `01 0e 00 00`, `01 06 00 00`). The next four bytes also end in `00`.
- **Opcode marker:** the u32 at +4 ends in `0xFF` on all 200 rows of the first sample; the whole-family pass below does not repeat that test
  (`0x00FFFFFB`, `0x00FFFFF3`, …).
- **Inline text:** 193 of 200 carry a short printable run (2 to 8 bytes) in the first 512 bytes.
- **Markup:** the strings carry tags such as `<ADD>`, `<SHOP=15>`, `<END>`, and the text of large
  scripts is plain ASCII with `00` bytes used as separators between fragments.

Example `data/data/scenario/S14Q0.gp2!101_fr.bin` (192 B) ends
`61 69 72 00 64 3c 08 45 4e 44 3e` = `air`, `d<`, `END>`, then four u32 values.

## Difference from `event-script` (736 rows)

| | `event-script` | `scenario-script` |
|---|---|---|
| magic | `SB2\0`, 736 of 736 | none, 0 of 15,071 |
| header | fixed `0x40` bytes, data offset `0x40 + 8 * count` | 4 bytes, `01 <u16> 00 00` |
| table | u32 id + u32 absolute offset pairs | not found |
| instruction shape | three u32 words per instruction | byte-level opcodes; not walked |
| text | separate string pool, not located | inline, with markup tags |
| reader | `tests/readers/event/DqixEventScript.cs` | **none** |

**The existing `event-script` reader cannot read these rows.** It refuses them on the missing magic,
so `scenario-script` needs its own reader. That is the honest cost: the check the owner asked for did
not save a reader.

## State

`unchecked`. The name is proved; the layout is not. The opcode walk needs the inline-string rule
and the markup table, and no source consulted names either.

## Whole-family pass (all 15,071 rows)

`tests/readers/coverage/Invoke-DqixScenarioPass.ps1` reads every row and tests the head, the magic, a
markup tag (`<` followed by an upper-case letter) and the longest printable run.

| test | rows | share |
|---|---|---|
| starts with `SB2\0` | **0** | 0% |
| head byte 0 = `01`, byte 3 = `00` | 6,661 | 44% |
| holds a markup tag | **13,550** | 90% |
| longest printable run >= 8 | **14,619** | 97% |
| longest printable run >= 16 | 4,077 | 27% |

So the family is one thing by content: printable text with markup, in a stream that is not `SB2`.
The head `01 <u16> 00 00` holds on only 44 percent, so the head is **not** a proved field — only the
content is. The 452 rows with no run of 8 stay in the family because their paths and neighbours say
script, and their state is `unchecked` like the rest.
