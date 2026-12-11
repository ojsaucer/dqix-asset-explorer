# Does `battleaction.dat` index `skill\actspl.nsarc`?

Test run 2026-12-11 with `tests\v1-01\Measure-DqixBattleActionIndex.ps1` on the prepared workspace
`a5bbe96f69256d97\b-7cba6c682658`.

**Answer: no.** The two files are different containers. `actspl.nsarc` is a NARC with 84 members.
`battleaction.dat` is itself a Level-5 PAC with **53 records**, and each record carries its own name and
its own script payload. There is no positional table that points into `actspl.nsarc`.

## 1. The test

The simplest reading of "indexes the set" is position for position: actspl member *p* against
`battleaction.dat` record *p*. Measured:

| Measure | Value |
| --- | --- |
| actspl members | 84 |
| battleaction records | 53 |
| positions where both exist | 53 |
| positions that agree | **1** (position 0, `sp009.bact`) |
| records whose name is an actspl member | 20 of 53 |
| those 20 indices ascend with the record order | yes |

The one agreement is the first name of both lists. From position 1 the lists differ.

## 2. Full table, position by position

`-` means `battleaction.dat` has no record at that position.

| # | actspl member | battleaction record | agree |
| --- | --- | --- | --- |
| 0 | sp009.bact | sp009.bact | yes |
| 1 | sp010.bact | sp012.bact | no |
| 2 | sp011.bact | sp013.bact | no |
| 3 | sp012.bact | sp016.bact | no |
| 4 | sp013.bact | sp017.bact | no |
| 5 | sp014.bact | sp020.bact | no |
| 6 | sp015.bact | sp021.bact | no |
| 7 | sp016.bact | sp023.bact | no |
| 8 | sp017.bact | sp024.bact | no |
| 9 | sp018.bact | sp030.bact | no |
| 10 | sp019.bact | sp031.bact | no |
| 11 | sp020.bact | sp032.bact | no |
| 12 | sp021.bact | sp041.bact | no |
| 13 | sp022.bact | sp042.bact | no |
| 14 | sp023.bact | sp043.bact | no |
| 15 | sp024.bact | sp044.bact | no |
| 16 | sp025.bact | sp049.bact | no |
| 17 | sp026.bact | sp053.bact | no |
| 18 | sp027.bact | sp063.bact | no |
| 19 | sp028.bact | sp064.bact | no |
| 20 | sp029.bact | sp065.bact | no |
| 21 | sp030.bact | sp066.bact | no |
| 22 | sp031.bact | sp067.bact | no |
| 23 | sp032.bact | sp068.bact | no |
| 24 | sp033.bact | sp081.bact | no |
| 25 | sp034.bact | sp082.bact | no |
| 26 | sp035.bact | sp083.bact | no |
| 27 | sp036.bact | sp084.bact | no |
| 28 | sp037.bact | sp092.bact | no |
| 29 | sp038.bact | sp093.bact | no |
| 30 | sp039.bact | sp094.bact | no |
| 31 | sp040.bact | sp095.bact | no |
| 32 | sp041.bact | sp096.bact | no |
| 33 | sp042.bact | sp103.bact | no |
| 34 | sp043.bact | sp104.bact | no |
| 35 | sp044.bact | sp105.bact | no |
| 36 | sp045.bact | sp107.bact | no |
| 37 | sp046.bact | sp108.bact | no |
| 38 | sp047.bact | sp142.bact | no |
| 39 | sp048.bact | sp218.bact | no |
| 40 | sp049.bact | sp246.bact | no |
| 41 | sp050.bact | sp247.bact | no |
| 42 | sp051.bact | sp253.bact | no |
| 43 | sp052.bact | sp254.bact | no |
| 44 | sp053.bact | sp255.bact | no |
| 45 | sp054.bact | sp256.bact | no |
| 46 | sp055.bact | sp257.bact | no |
| 47 | sp056.bact | sp258.bact | no |
| 48 | sp057.bact | sp260.bact | no |
| 49 | sp058.bact | sp261.bact | no |
| 50 | sp059.bact | sp262.bact | no |
| 51 | sp060.bact | sp263.bact | no |
| 52 | sp061.bact | sp409.bact | no |
| 53 | sp062.bact | - | no |
| 54 | sp246.bact | - | no |
| 55 | sp247.bact | - | no |
| 56 | sp455.bact | - | no |
| 57 | sp456.bact | - | no |
| 58 | sp457.bact | - | no |
| 59 | sp458.bact | - | no |
| 60 | sp459.bact | - | no |
| 61 | sp460.bact | - | no |
| 62 | sp461.bact | - | no |
| 63 | sp462.bact | - | no |
| 64 | sp463.bact | - | no |
| 65 | sp464.bact | - | no |
| 66 | sp465.bact | - | no |
| 67 | sp466.bact | - | no |
| 68 | sp467.bact | - | no |
| 69 | sp468.bact | - | no |
| 70 | sp469.bact | - | no |
| 71 | sp578.bact | - | no |
| 72 | sp579.bact | - | no |
| 73 | sp580.bact | - | no |
| 74 | sp581.bact | - | no |
| 75 | sp582.bact | - | no |
| 76 | sp682.bact | - | no |
| 77 | sp779.bact | - | no |
| 78 | sp780.bact | - | no |
| 79 | sp781.bact | - | no |
| 80 | sp782.bact | - | no |
| 81 | sp783.bact | - | no |
| 82 | sp784.bact | - | no |
| 83 | sp912.bact | - | no |

## 3. What `battleaction.dat` is instead

It is a Level-5 PAC, the container `docs\specs\pac.md` specifies. The shipped `DqixGraphics.ReadPac`
reads it with no change:

| File | Records | Bytes |
| --- | --- | --- |
| `bin\spell.dat` | 14 | 6,368 |
| `bin\spell2.dat` | 14 | 6,368 |
| `bin\battleaction.dat` | 53 | 20,032 |

Each record is the 80-byte entry record: a 64-byte name field, the header word `80`, the payload
length, the step, and the payload. Every record name is a record label, not a path to another file.

One difference from the other PACs: the bytes after the name's NUL are **not** zero. They hold the same
template text in every record (`\resource\`, then CP932 bytes, then `\out\sp409.bact`). The name ends at
the first NUL, and the rest of the 64-byte field is not part of it. A reader that takes the whole field
as the name gets a path-shaped string; a reader that stops at the NUL gets `sp012.bact`.

The payloads are scripts. Read with the script reader, raw first and LZ on failure:

| File | Payloads that parse |
| --- | --- |
| `spell.dat` | 14 of 14 |
| `spell2.dat` | 14 of 14 |
| `battleaction.dat` | 53 of 53 |

So the three refused `.dat` files are **archives of battle-action scripts**, not tables of file paths
and not scripts. The reader must split them with the PAC reader, then read each member as a script.

## 4. The 48 names with no `actspl.nsarc` member

These names are record labels inside the three `.dat` files. The ROM has no `.bact` member of that
name in any container, and it does not need one: the payload is inside the `.dat` itself. The question
is closed.

A correction: an earlier count said 38. That count came from a regex over the raw bytes, which saw
fragments of the template text (`p0133.bact` from `sp0133.bact`, `ut\sp0133.bact` from `out\sp0133.bact`).
The measured set is **48 record names**:

```
sp0009.bact  sp0100.bact  sp0103.bact  sp0111.bact  sp0112.bact  sp0113.bact
sp0114.bact  sp0116.bact  sp0120.bact  sp0128.bact  sp0129.bact  sp0130.bact
sp0131.bact  sp0132.bact  sp0133.bact  sp063.bact   sp064.bact   sp065.bact
sp066.bact   sp067.bact   sp068.bact   sp081.bact   sp082.bact   sp083.bact
sp084.bact   sp092.bact   sp093.bact   sp094.bact   sp095.bact   sp096.bact
sp103.bact   sp104.bact   sp105.bact   sp107.bact   sp108.bact   sp142.bact
sp218.bact   sp253.bact   sp254.bact   sp255.bact   sp256.bact   sp257.bact
sp258.bact   sp260.bact   sp261.bact   sp262.bact   sp263.bact   sp409.bact
```

33 of them are `battleaction.dat` record names, 14 are `spell.dat` record names, and 1 (`sp0009.bact`)
is a `spell2.dat` record name. The 13 names that `spell.dat` and `spell2.dat` share are counted once.

## 5. Why the overlap is 20, and what it suggests

20 of the 53 `battleaction.dat` names also exist in `actspl.nsarc`, and their actspl indices ascend with
the record order. That fits a filtered copy of the actspl order: `battleaction.dat` holds the actions
that need a script, in the same relative order, with 33 extra records that have no actspl counterpart.
It does not fit an index, because 33 records have no target and the positions do not match.

## 6. Unproved

- What selects a record. The name is the only key this test found; no id field was proved.
- Why 33 records have no actspl member. The extra names may belong to an archive that is not in this
  workspace, or they may be records the game never loads.
- Whether `spell2.dat` is a newer copy of `spell.dat`. The two files differ in record 0
  (`sp0100.bact` against `sp0009.bact`) and agree in the other 13 names and lengths.
