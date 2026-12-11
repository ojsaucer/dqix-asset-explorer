# PAC containers

Format spec for the `.pac` family, written to be read outside this C# tree. Status: measured on the
prepared workspace `a5bbe96f69256d97\b-7cba6c682658` on 2026-12-11. Owner: Agent 01. Evidence:
`tests\v1-01\Probe-DqixPacCensus.ps1` (`.pac` census) and `tests\v1-01\Measure-DqixBactResolution.ps1`
(`.bact` names against every container).

All multi-byte values are little-endian.

## 1. The extension covers two containers

`.pac` is not one format. Counted over the 126 `.pac` files at file level:

| Kind | Files | Members | Proof |
| --- | --- | --- | --- |
| Level-5 PAC (80-byte entry record) | 123 | 541 | record 0 of each file has header word `80` and a step that matches the length |
| NARC (`NARC` stamp at offset 0) | 3 | 141 | the NARC reader reads all three |
| refused | 0 | — | — |

A Level-5 PAC is also stored as a member of a GPC2 (for example `gl_en.pac` inside `gl.gp2`). Counted
that way there are **2,006** Level-5 PAC members in the tree, 1,465 more than the file-level count. The
same record layout reads both places; no second parser is needed.

The stamp at offset 0 decides the reader: `NARC` goes to the NARC reader, everything else that matches
the rules below goes to the Level-5 PAC reader.

## 2. Level-5 PAC entry record

Records are back to back from offset 0. Each record is 80 bytes, then the payload.

| Offset | Size | Field |
| --- | --- | --- |
| +0 | 64 | member name, CP932, NUL-terminated, rest of the field NUL |
| +64 | 4 | header word, always `80` |
| +68 | 4 | stored length of the payload in bytes |
| +72 | 4 | step: the distance from this record to the next one |
| +76 | 4 | unknown word, see section 6 |
| +80 | length | the payload |

Rules proved on every record read:

- `step == (80 + length + 15) & ~15`. The payload is padded to a 16-byte boundary.
- The payload starts at record + 80 and is `length` bytes; the padding is not part of the payload.
- The name is inside the 64-byte field, so a name is at most 63 bytes plus its NUL.

**Names are stored, not derived from the order.** The order gives the index only. 6 of the 541 names
need CP932: `ｑｔｌ_01.bncg`, `ｑｔｌ_01.bncl`, `ｑｔｌ_01.bnsc` in `bg_qm.pac`, and `ｌｖ5.bncg`,
`ｌｖ5.bncl`, `ｌｖ5.bnsc` in `bg_lv5.pac`. A reader must decode CP932 and must round-trip the bytes, or
it changes the name.

### End marker

The last 80 bytes of a file are a terminator record, in one of two forms; nothing follows it:

| Form | Count in the 123 files | Where |
| --- | --- | --- |
| header word `80`, length and step both `0xFFFFFFFF` | 7 | all seven in `data\effect` |
| 80 zero bytes | 116 | the rest |

A reader must accept both and must not report either as a member.

## 3. One measured archive: `data\ani\bg_iilist.pac`

| Measure | Value |
| --- | --- |
| SHA-256 | `50cd2e2234df439d853773b25fc6f848ba1fd3ff75f1e9610632be3c5131e036` |
| bytes | 26,992 |
| members | **3** |

| Index | Record offset | Data offset | Length | Step | Name |
| --- | --- | --- | --- | --- | --- |
| 0 | 0 | 80 | 24,592 | 24,672 | `bg_iilist.bncg` |
| 1 | 24,672 | 24,752 | 524 | 608 | `bg_iilist.bncl` |
| 2 | 25,280 | 25,360 | 1,552 | 1,632 | `bg_iilist.bnsc` |

The last record ends at `25,280 + 1,632 = 26,912`; the file ends at `26,912 + 80 = 26,992`, so the
terminator fills the tail.

Two members read back out, with the first bytes as stored:

| Member | First 16 bytes | SHA-256 |
| --- | --- | --- |
| 0 `bg_iilist.bncg` | `43-48-41-52-00-03-20-00-18-00-00-7C-00-60-00-00` | `68f9ad037361f8acacded17f33accdbf3d461f2899cdd9a3a4a83872a5dd4b73` |
| 1 `bg_iilist.bncl` | `50-41-4C-54-00-00-00-00-00-02-00-00-1F-7C-6F-15` | `87addc19d2f06372f7dc99204163c0f9e7ae76fc6c8d2347853bf7f9dd1ef7ae` |

`43 48 41 52` is `CHAR` and `50 41 4C 54` is `PALT`. Those are the game's own tile and palette stamps,
and member 2 starts with `SCRN`. The composer drew this archive from the index on 2026-12-11:
`composed 256x192 (tiles 768, flips 0, char bg_iilist.bncg, pal bg_iilist.bncl)`.

The picture is the game's item-list background: a parchment sheet with a bag and item icons. So the
member count, the offsets, the names and the lengths are the ones the game uses, not a guess.

## 4. The three NARC-stamped `.pac` files

| File | Members | Member names (first few) |
| --- | --- | --- |
| `data\event_lv5\inevent.pac` | 2 | `inevent.bin`, `inevent.stb` |
| `data\scenario\flditem.pac` | 126 | `F01flditem.bin` … `fldbias.bin`, plus `.svn` store copies |
| `data\tmap\param.pac` | 13 | `p_500.dat` … `p_514.dat` |

These are NARCs. The existing NARC reader reads all 141 members with no refusal. Today
`DqixGraphics.ReadPac` refuses them, because header word `80` is not there. The fix is a stamp branch,
not a new parser.

## 5. Three `.dat` files are PACs too

The same record layout reads `bin\spell.dat`, `bin\spell2.dat` and `bin\battleaction.dat`:

| File | Records | Bytes | SHA-256 |
| --- | --- | --- | --- |
| `bin\spell.dat` | 14 | 6,368 | `62e5a00e3fb76c1156715261ca45cd1d00daba49dae70bdbe3fd9bc2cdc4c5c3` |
| `bin\spell2.dat` | 14 | 6,368 | `77c11b2c3193efe437b154c897c9d07c4bf8d76fd9510cf12479e7c1961035a0` |
| `bin\battleaction.dat` | 53 | 20,032 | `ee265ed665bfd155f6b7015c98d6c3168149c8200a620af5835276ef75afaa8f` |

`DqixGraphics.ReadPac` reads all 81 records with no change. Every record name is a record label, not a
path to another file, and every payload parses as a script (81 of 81, raw first and LZ on failure).

**One difference from the other PACs:** the bytes after the name's NUL are not zero. The same template
text sits there in every record (`\resource\`, then CP932 bytes, then `\out\sp409.bact`). Only the bytes
before the first NUL are the name. A reader must stop at the NUL and must not treat the whole 64-byte
field as a name.

So `spell.dat` and `spell2.dat` are archives of 14 battle-action scripts each, and `battleaction.dat`
is an archive of 53. They are not tables of paths, and not scripts.

`docs\workbench\battleaction-index-test.md` tests the guess that `battleaction.dat` indexes the 84
members of `skill\actspl.nsarc`: **1 of 53 positions agree**, so it does not.

## 6. What this resolves, and what it does not

Resolved:

- 141 members in 3 `.pac` files that the current reader refuses.
- All 541 file-level Level-5 PAC members and the 1,465 that sit inside a GPC2, with names.
- The effect family: `data\effect\ev001_kenhikari.pac` holds `ev001_kenhikari.nsbmd`, `.nsbca`,
  `.nsbma`, `.nsbta` and `.bcfg`.

**`.bact` does not live in a `.pac` file.** The scan over 123 Level-5 PAC files finds **0** `.bact`
members, and the three `.dat` files that carry `.bact` data are PACs themselves (section 5). Checked
against every other container — 35,418 distinct member names from 123 PAC files, 4,129 NARCs and 1,671
GPC2 archives — 20 of the 53 `battleaction.dat` names also exist in `data\skill\actspl.nsarc` (84
members, `sp009.bact` … `sp912.bact`). The other 48 names have no member in any container and need none:
each is a record label inside a `.dat`.

## 7. Unproved

- The fourth word at record + 76. It is constant inside one archive (`4,426,824` in `bg_iilist.pac`,
  `1,128,415,552` in `ev001_kenhikari.pac`) and changes between archives. It is not a length, an
  offset or a CRC that this census can check. Do not use it.
- Whether a name can be exactly 64 bytes with no NUL. None was seen.
- The template text after the name's NUL in the three `.dat` files (section 5). It is the same in every
  record and is not part of any name.
- No checksum over the record was found.

## For the port

One reader, chosen by the stamp:

1. `NARC` at offset 0 → the NARC reader (`docs\workbench\narc-reader-change-list.md`).
2. Header word `80` at record + 64 → the Level-5 PAC reader described here.
3. Anything else → refuse, and name the file.

Keep the name as CP932 bytes and check the round trip. Keep `length` and `step` separate: `length` is
the payload, `step` is the walk. Use `step` to advance and refuse when it does not match
`(80 + length + 15) & ~15`.

## What a viewer needs

A `.pac` node lists its members by stored name with the length. A member with a `CHAR`/`PALT`/`SCRN`
stamp can be drawn with the screen spec; a member that is itself a NARC recurses. The fourth word is not
needed to list or to draw anything.

## Reader dispatch in the app (2026-12-11)

`DqixArchiveView.Read` in `src/DqixDesktop/DqixModelResources.cs` now dispatches on the bytes:
NARC, GPC1/GPC2, Level-5 PAC (including a `.dat` that stores this shape), a nameless count+offset
container, and a GPC1/GPC2/NARC behind a measured 4-byte compression prefix. The PAC branch calls
`DqixGraphics.ReadPac`, so the record, name and terminator rules above are the only PAC rules the app
uses. `tests\v1-01\Test-DqixArchiveReaders.ps1` proves each branch on retail files, plus a
synthetic PAC with a Shift-JIS name (28 checks).
