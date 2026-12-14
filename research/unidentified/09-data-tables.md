# Group 9 — Game data record tables (`.nat`)

**Count:** 303 files, 3,943,149 bytes.
**First four bytes:** no magic. Top values `0x8F05A584`, `0x33018902`, `0x4E004E80`, `0xB700B780` —
five files each, i.e. one table in five languages.
**State:** the class is named (localized data tables). There is **no single layout**, and the layout
the repo documents for one table does not generalise.

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/bin/bstr.gp2` (GPC2) | 125 | `bstr216_de.nat` … one per language |
| `data/prm/*.gp2`, `data/bin/*.gp2` | most of the rest | `itemdt_en.nat`, `mons_info2.nat` |
| `UNPACKED/data/data/…` loose | 10 | |

Names are the game's: `itemdt_en.nat` (item data), `mons_info2.nat` (monster info),
`mon_btldata.nat` (monster battle data), `strbtl_de.nat`, `bstr216_en.nat`.

## The repo's evidence, and its limit

`ASSET-COVERAGE-NAT-ITEM-FIELD-JOIN-RESEARCH.md` documents **one** table: `itemdt_en.nat`,
101,500 bytes, a `0x3c` prefix followed by 3,170 structural `0x20` slices of eight little-endian
words. `research-pilot-audit.md` names the others but says outright that `mons_info2.nat` and
`mon_btldata.nat` "are not parsed by any reviewed code".

## The experiment, and its result

I applied that arithmetic to the whole group: find a `0x3c` word, then require the rest of the file
to be a whole number of `0x20` records.

**Result: it does not generalise. 3 of 303 files fit.** The `0x3c` word is present in 104 files, but
in all but three the remainder is not a whole number of `0x20` slices. So the item table's layout is
a property of `itemdt`, not of `.nat`.

The same pass found a second, different shape: **37 files use a 12-byte header then a
`(key, offset)` table with ascending keys** — 2,055 pairs in total. `strbtl_de.nat` opens
`11 e0 60 00 | 00 00 00 00 | 00 00 00 00` then `(1, offsets…)`. That is a keyed string table, the
same shape `str_ch0_en.nat` shows with keys 1–5 then 10, 11, 12, …

The rest (263 files) use headers I have not matched to any table: `itemdt_fr.nat` opens
`8f 05 a5 84` and immediately shows `0xFFFF` sentinels and repeated `0x3EB` values.

## What it is, and what it is not

**It is** a set of localized game data tables: item data, monster data, monster battle data, battle
strings, some keyed string tables and some fixed-width record arrays.

**It is not** a `str_*.bin` text table (those are a different, already-exported family) and not a
script. The repo's own warning applies here (`catalog-notes.md` line 57): a name proves nothing —
`str_ark_de.nat` is not a string table.

## What a reader gains

Named fields for items and monsters, joining the equipment-inventory and monster-naming work to
tables it currently reads only as bytes. This is real but smaller than the first page claimed: it is
one table at a time, and the arithmetic must be proved per table.

## The one experiment that settles it

Take `mon_btldata.nat`, where the decomp says the data exists and the repo says it is unparsed, and
find its record stride the honest way: test every stride from 4 to 64 and require the stride to divide
the body exactly *and* the first word of each record to stay in a small range. One table answered is
better than a family guessed.
