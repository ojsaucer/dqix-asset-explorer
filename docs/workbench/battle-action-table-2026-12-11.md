# Battle action scripts: 930 of 930 read

Run on the retail USA ROM on 2026-12-11. Tool: `tests/readers/battleaction/DqixBattleActionTable.cs`,
driver `Invoke-DqixBattleActionTable.ps1`. Outputs: `%TEMP%\a03-battleaction\`
(`battle-action.csv`, `battle-action-records.csv`, `battle-action-summary.json`). Exit 0.

## References used, and where

| Reference | Commit / path | What it gave |
|---|---|---|
| DQIX wiki | `github.com/DQIX/wiki`, `Battle-Action-Scripts.md`, read 2026-12-11 | the tag list, the 930/602 counts, the Hero's script worked example, the hit-stop example |
| recompsmith/Dragon-Quest-IX-Modern | `052943b8ee519cea23e8d48d0baac214b489c8f3`, `runtime/romdata.h` | the record framing: u16 tag, u8 count, 2-bit types, then the words (declared GPL-3.0; documented facts only, no code copied) |

The wiki page states that its file work was done on the European release. Every number and every
field below was therefore re-proved on the USA bytes before it was written down.

## Result

| | |
|---|---:|
| Census occurrences (family `battle-action`) | 930 |
| Occurrences resolved from the ROM | 930 |
| Bytes whose SHA-256 matches the census row | 930 |
| Files that walk from first record to string table | 930 |
| Refusals | 0 |
| Sections (tag `1` or `16` openers) | 1,868 |
| Records | 115,107 |
| Records with more than four values | 929 |

By container: `actskl.nsarc` 160, `actspl.nsarc` 84, `actetc.nsarc` 67, `enemy.gp2` (monsters)
602, `chara_mp.gp2` 13, `chara_sub` 2, `actdef.nsarc!default.bact` 1, `defaultaction.bact` 1.

The total and the monster count agree with the published page (930 scripts, 602 monsters).

## The layout

Header 16 bytes: u32 record count, u32 string offset, u32 string size, u32 string count. Record:
u16 tag, u8 value count, u8 2-bit types, **one extra u32 word (`0xFFFFFF0X`) when the value count is
more than four**, then count × u32. Strings are NUL-terminated ASCII at the string offset; a value
whose type is 0 is an offset into that block.

Two things had to be measured rather than assumed:

1. The extra word. The published framing has four header bytes per record, but 929 records carry
   one more word after the type byte. Every one of the 929 begins `0xFFFFFF0X`, and no record with
   four or fewer values has one. With that rule all 930 files land exactly on their string table;
   without it 471 do not.
2. The filler. Between the last record and the string table there is a run of `0xFFFFFFFF` words
   (one, sometimes two). It is not counted by the header's record count.

## Proofs a reader can repeat

Five scripts checked value by value:

1. `chara_mp.gp2!mp0200b.chr!mp0200.bact` — the Hero's blow. The reader prints `9 3 2 2.0`,
   `77 0.75`, `10 3`, `9 2 2 2.0`, `3 7 "attack1b"`, `26 7 0.5`, `9 1`, `10 2`,
   `3 7 "attack1a"`, `5 60 330 0.25`, `26 7 60`, `70 40`, `26 7 0.61`, `10 1`, then `70 85`.
   That is the published list for this script, tag for tag (the page writes the float 2.0 as `2f`).
2. Same script — the hit-stop `116 0.1 200 100` sits just before the reaction record `61`, as the
   published page says.
3. Same script — every string value resolves to readable text: `18 "chara/mp0200be.chr"`,
   `33 7 "chara/mp0200be.chr"`, `3 7 "attack1b"`, `3 7 "attack1a"`. The reader follows the
   type-0 offset into the string block; nothing is guessed.
4. `chara_sub/s017b.chr!s017b.bact` — Ivor's blow: `77 0.75` (the published 0.75 gap) after
   `9 3 2 2.0`, and the motion `attack1b` before it. 24 records, 62 string bytes.
5. `enemy.gp2!z000a.mon!z000a.bact` — the slime's script: `16`, `18 "effect/z000000.chr"`,
   `19`, `20 100 "effect/z000000.chr"`, `69 500 500`, `9 3 2 2.0`, `77 0.75`, `10 3`,
   `9 2 2 2.0`, `3 7 "attack0a"`, `21 100 26 "1"`. That is the published slime shape, with
   `attack0a` as the near swing and its own effect archive loaded first.

The five are also reachable from the CSV: filter `battle-action-records.csv` on the path and read
`tag`, `value_count` and the values in order.

## Limits

- Tag meanings are not restated or invented here. They come from the wiki page, which says five of
  its entries are inferred and several tags are "read and nothing to show".
- The extra `0xFFFFFF0X` word is kept as a field and never named: no source explains it.
- The spells' and skills' scripts (`actspl`, `actskl`, `actetc`) are read as records but their
  gameplay effect is not interpreted.
- The tool reads the ROM only and writes only to its output folder; the app's own viewer was not
  changed and does not yet show these scripts.
