# Group 9 — Game data record tables (`.nat`)

**Count:** 303 files, 3,943,149 bytes.
**First four bytes:** no magic. Top values `0x8F05A584` (5), `0x33018902` (5), `0x4E004E80` (5),
`0xB700B780` (5) — five files each, i.e. the same table in five languages.
**State:** explained as a class, with the record layout documented for one table only.

## Where they sit

| Parent | Files | Example |
| --- | ---: | --- |
| `data/bin/bstr.gp2` (GPC2) | 125 | `bstr216_de.nat`, … one per language |
| `data/prm/*.gp2`, `data/bin/*.gp2` | most of the rest | `itemdt_en.nat`, `mons_info2.nat` |
| `UNPACKED/data/data/…` loose | 10 | |

Names are the game's: `itemdt_en.nat` (item data), `mons_info2.nat` (monster info),
`mon_btldata.nat` (monster battle data), `bstr216_en.nat` (battle string set 216).

## What the parent says about the member

The parent is a GPC2 package whose member name carries the role (`itemdt`, `mons_info2`, `bstr`)
and the language tag. The repository's decomp work already lists these names with their roles
(`research-pilot-audit.md` §5.2 step 7, §5.4): `data/prm/mons_info2.nat` is the monster info table,
`itemname_<LG>.nat` the localized item names, `mon_btldata.nat` the monster battle data.

## Evidence

1. **The repo already documents one table's layout.** `ASSET-COVERAGE-NAT-ITEM-FIELD-JOIN-RESEARCH.md`:
   English input `itemdt_en.nat`, 101,500 bytes, a `0x3c` prefix followed by 3,170 structural
   `0x20` slices, eight little-endian words each.
2. **The group's header matches that shape.** `str_ch0_en.nat` begins with a u32 header word, then
   two zero words, then a run of `(key, offset)` pairs — `(1, 0x12)`, `(2, 0x1D)`, `(3, 0x2A)`,
   `(4, 0x37)`, `(5, 0x43)`, `(10, 0x4B)`, `(11, 0x52)` … The keys are sparse (1–5, then 10, 11,
   12, …), which is what a keyed string table looks like, and offsets ascend.
3. **`itemdt_fr.nat` shows the same table body across languages.** Its words include a `0xFFFF`
   sentinel and the same repeated `0x3EB` value that the English member's arithmetic produces, with
   the strings in French.
4. **The names are language-tagged in sets of five**, which is the mark of a localized table rather
   than a binary record dump.

## What it is, and what it is not

**It is** a localized game data table: item data, monster data, monster battle data, battle strings.
Some are keyed string tables (`bstr*`, `str_ch*`), some are fixed-width record arrays (`itemdt`,
`mons_info2`).

**It is not** a text table in the sense the report means (those are `str_*.bin` with the
`0x12000C0C` header and are already exported), and not a script or a model. Note the trap the repo
already warns about (`catalog-notes.md` line 57): a name proves nothing — `str_ark_de.nat` is not a
string table. The evidence for this group is the header shape and the documented arithmetic, not
the name.

## What a reader gains

Named fields for items and monsters, joining the existing equipment-inventory and monster-naming
work to the tables it currently reads only as bytes. `mon_btldata.nat` and `mons_info2.nat` are the
two the research notes name as "present locally but not parsed by any reviewed code".

## The one experiment that settles it

Apply the documented arithmetic to `mon_btldata.nat`: find the `0x3c` prefix, slice 0x20-byte
records, and check that the record count times 0x20 plus the prefix equals the file length. If it
does, the layout generalises and only field naming is left.

## Why the report counts it as unidentified

`FamilyOf` has no `.nat`, and the text rule keys on `str_` in the name. `itemdt_en.nat` is a data
table with a language tag and falls through.
