# Battle action script (.bact)

Settled from the retail USA ROM on 2026-12-11, from the DQIX wiki page
`Battle-Action-Scripts.md` (`github.com/DQIX/wiki`, read 2026-12-11) and from a byte walk over all
930 scripts on the cartridge. The layout below is the one that walks every file from its first
record to its string table with no leftover byte.

## Where the scripts are

| Container | Scripts | Path shape |
|---|---:|---|
| `data/data/skill/actskl.nsarc` | 160 | `actskl.nsarc!sp<nnn>.bact` |
| `data/data/skill/actspl.nsarc` | 84 | `actspl.nsarc!sp<nnn>.bact` |
| `data/data/skill/actetc.nsarc` | 67 | `actetc.nsarc!sp<nnn>.bact` |
| `data/data/pack_lv5/enemy.gp2` | 602 | `enemy.gp2!<code>.mon!<code>.bact` |
| `data/data/pack_lv5/chara_mp.gp2` | 13 | `chara_mp.gp2!mp02xxb.chr!mp02xx.bact` |
| `data/data/chara_sub/` | 2 | `s017b.chr!s017b.bact`, `s019f.chr!s019f.bact` |
| `data/data/bin/actdef.nsarc!default.bact` | 1 | actions without their own script |
| `data/data/bin/defaultaction.bact` | 1 | ROM-level; named nowhere in the game code the wiki read |

930 occurrences in the census, 930 resolved and SHA-256 matched, so no script is missing.

## File header, 16 bytes

| Offset | Size | Type | Meaning |
|---:|---:|---|---|
| 0x00 | 4 | u32 | record count (the trailing filler is not counted) |
| 0x04 | 4 | u32 | absolute offset of the string block (equals the file length when there is none) |
| 0x08 | 4 | u32 | string block size in bytes |
| 0x0C | 4 | u32 | string count |

## Records

| Offset | Size | Type | Meaning |
|---:|---:|---|---|
| +0x00 | 2 | u16 | tag (the opcode) |
| +0x02 | 1 | u8 | value count |
| +0x03 | 1 | u8 | 2-bit type per value, low pair first: 0 = string offset, 1 = number, 2 = float, 3 = unused |
| +0x04 | 4 | u32 | **only when the value count is more than 4**: one extra word, always `0xFFFFFF0X` in all 929 cases |
| then | 4 × count | u32 | the values |

A string value is an offset from the string block, and the block holds NUL-terminated ASCII.
Numbers are u32; floats are IEEE-754 single. No alignment padding is used inside the stream.

After the declared count, a run of `0xFFFFFFFF` words fills to the string block (one word in most
files, two in some). The filler is not a record.

### Proved on the USA bytes

- All 930 files walk from offset 0x10 to the string offset exactly: 115,107 records, 1,868 sections
  (a section opens on tag `1` or tag `16`).
- 929 records have more than four values, and every one of them carries the `0xFFFFFF0X` word;
  no record with four or fewer values carries one.
- The total (930) and the monster count (602) agree with the published page.
- The Hero's script, `chara_mp.gp2!mp0200b.chr!mp0200.bact`, decodes to:
  `16 / 18 "chara/mp0200be.chr" / 19 / 33 7 "chara/mp0200be.chr" / 69 101 101 / 9 3 2 2.0 /
  77 0.75 / 10 3 / 9 2 2 2.0 / 3 7 "attack1b" / 26 7 0.5 / 9 1 / 10 2 / 3 7 "attack1a" /
  5 60 330 0.25 / 26 7 60 / 70 40 / 26 7 0.61 / 10 1 / 70 85 / 9 108 11 / ...`
  which is the published list for that script, tag for tag and value for value (the page writes the
  float 2.0 as `2f`; the reader prints it as `2.0`).
- The published hit-stop example `116 0.1 200 100` is in that script, and appears in the same
  place (just before the reaction record at `61`).

### Raw or unknown

- The meaning of the extra `0xFFFFFF0X` word: it is always present with more than four values and
  never with four or fewer, but no source names it. It is kept, not named.
- String values inside records are offsets; the strings themselves are ASCII and readable.
- Tag meanings are not restated here. They come from the wiki page, which says five of its
  entries are inferred and several tags are "read and nothing to show".
- The contents of the spells' and skills' scripts are read as records, not interpreted.

## Columns for the viewer

Per script (`battle-action.csv`): `path, container, member, size, sha_ok, sections, records,
result`.
Per record (`battle-action-records.csv`): `path, member, record_index, section, offset, tag,
value_count, type_bits, value_0 … value_7`.

The viewer can show every script as a list of tag/value rows, with string values resolved against
the string block, and never needs to know the tag meanings to list a script.
