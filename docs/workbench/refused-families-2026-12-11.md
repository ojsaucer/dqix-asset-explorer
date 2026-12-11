# Refused families by occurrences, worst first

Run on 2026-12-11 against the retail USA ROM and the v3 census
(`%TEMP%\a03-census-v3\census.csv`, 70,211 rows). Tool
`tests/readers/refused/DqixRefusedFamilies.cs`, driver
`tests/readers/refused/Invoke-DqixRefusedFamilies.ps1`, exit 0.
Outputs: `%TEMP%\a03-refused\refused-families.csv` (10,280 rows), `.json`,
`refused-families-summary.json`.

## Ranking

The count is every census path that names the family, so language members and duplicate copies
count. This is the owner's rule: rank by what the workspace holds, not by how many file names one
family has.

| Rank | Family | Occurrences | Outcome |
|---:|---|---:|---|
| 1 | itemexpl | 11 | **proved**: 5,890 descriptions in 5 languages |
| 2 | actdt_a | 7 | refused, named reason |
| 3 | actdt_b | 7 | refused, named reason |
| 4 | item_tmn | 6 | **proved**: 70 records x 5 languages; name tail unaligned |
| 5 | mon_trv2 | 6 | refused, named reason |
| 6 | mon_trv1 | 6 | refused, named reason |
| 7 | enchab | 6 | refused, named reason |
| 8 | strstd | 6 | refused, named reason |
| 9 | skl_art | 6 | refused, named reason |
| 10 | itemdrop2 | 5 | **proved**: 263 x 4 languages |
| 11 | itemplace2 | 5 | **proved**: 747 x 4 languages |
| 12 | tv | 2 | refused, named reason |
| 13-20 | actdamage_a, actdamage_b, expadj, verinfo, itembtlprm, mon_moddata, actname, mons_info2 | 1 each | refused, named reason |

Four families are now proved, covering 27 of the 81 occurrences this ranking lists; 54 remain refused.

## Proved

### itemexpl (11) - item descriptions

`data/data/prm/itemexpl.gp2!itemexpl_<lang>.nat`. Head u32 with the count in bits 0-11 (1,178);
8-byte records `(u32 item id, u32 text offset)`; text area at `4 + 8 x count`; NUL-terminated UTF-8
with the game's control markers kept. Five languages (de, en, es, fr, it), 5,890 rows. The
descriptions are real game text, for example id 12170 (wonder helm): "A holy helm that holds off
confusion<,> illusion and poison." Five rows are checked against the item-name table in
`docs/specs/itemexpl-table.md`.

The same five members also sit in `iteminfo_<lang>.gp2` with identical bytes. The reader reads only
the `itemexpl.gp2` copy so no row is counted twice.

### itemplace2 (5) and itemdrop2 (5) - a value beside an item id

`data/data/prm/iteminfo_<lang>.gp2!itemplace2.nat` (747 records per language, de/es/fr/it) and
`!itemdrop2.nat` (263 per language). Head u32 count in bits 0-11, 8-byte records `(u32 value, u32 id
word)`. The id word's low 16 bits are an item id: 747 of 747 and 263 of 263 land in
0x2F8A-0x5712 in every language. Bit 16 is set on 589 of 747 and 182 of 263; other high bits are
zero. Exported as `item_id = word & 0xFFFF` and `extra = word >> 16`, with `value` raw because its
meaning is not proved (a place, a count and a slot all fit). Tails are 11,586 B and 7,520 B of
non-text data, raw.

Specs: `docs/specs/itemplace2-table.md`, `docs/specs/itemdrop2-table.md`.

### item_tmn (6) - 70 records plus 70 names

`data/data/prm/item_tmn.gp2!item_tmn_<lang>.nat`. Head u32: count 70 in bits 0-11 and 0x416
(1,046) = the trailing text size above bit 11. Records are 16 B: `u32 value`, constant `0x0E`,
packed `0x041041`/`0x041042`, `u32 item id` at +0x0C (70 of 70 in range). Then 70 NUL-terminated
names, and the size arithmetic closes exactly: 4 + 70 x 16 + 1,046 = member length.

The names do **not** line up with the records: record 0's id 12188 is the hallowed helm, while the
first name is "miracle sword". The ordering rule is not proved, so the spec says so and no row is
labelled with a name it may not own. Spec `docs/specs/item-tmn-table.md`.

## Refused, with the reason

| Family | Occurrences | Reason |
|---|---:|---|
| actdt_a, actdt_b | 14 | head has a 12-bit count, body stride does not close on the member length |
| mon_trv1, mon_trv2 | 12 | head counts 345 and 337 but the body is a u32 grid with no proved stride |
| enchab | 6 | 4-byte records of small values that fit several readings |
| strstd | 6 | the head count does not index the trailing text |
| skl_art | 6 | 12-byte-looking records that the first word does not count |
| tv, actdamage_a/b, expadj, verinfo, itembtlprm, mon_moddata, actname, mons_info2 | 2 + 7 | one member each; no public source and no proved grid |

No public source describes these files. The references checked first were
`birabittoh/DQ9Recompiled` @ `96034110232421c8af8136cb1141ba2be06808df`
(`scripts/dq9_text_table.py` for the `.nat` header facts),
`recompsmith/Dragon-Quest-IX-Modern` @ `052943b8ee519cea23e8d48d0baac214b489c8f3`
(`runtime/romdata.h`), `sackchief/dqix-enhanced` @ `2a0adfdd2507638d1b65762bb56b925ed3a79bce`,
and both pinned `dqix-decomp` trees. None of them names these members.

## Export columns

`family, language, item_id, value, extra, text, member, source_path`.

- itemexpl: `text` is the description, `value` the text offset.
- itemplace2 / itemdrop2: `value` raw, `extra` the id word's high bits, `text` empty.
- item_tmn: `value` raw, `extra` the packed word, `text` the tail name at that row's position
  (unaligned, stated in the spec).

## Limits

- Values in itemplace2, itemdrop2 and item_tmn are exported raw. Their meaning is not proved.
- The item_tmn name order is not solved.
- The English iteminfo package holds no itemplace2 or itemdrop2 member; the CSV reflects what is
  there (four languages each).
- No preview was run. Everything above is from real runs on the retail ROM.
## Update, later the same day: the four next families close on their length

`actdt_a`, `actdt_b`, `mon_trv1` and `mon_trv2` are now **proved**, by a test that closes on the
member length (`tests/readers/refused/Invoke-DqixStrideProof.ps1`, exit 0, 20 of 20 members).

The head of all four is the same shape, and the sum proves both parts of it:

- bits 0-11 of the head u32 = **record count**;
- bits 12-31 of the head u32 = **text size**;
- `4 + count x stride + textSize == member length`, and the text area is NUL-terminated strings that
  end on the member's last byte.

| Family | Stride | Count per member | Members | Records |
|---|---:|---:|---:|---:|
| actdt_a | 60 B | 63 | 5 | 315 |
| actdt_b | 60 B | 618 | 5 | 3,090 |
| mon_trv1 | 8 B | 345 | 5 | 1,725 |
| mon_trv2 | 8 B | 345 | 5 | 1,725 |
| **total** | | | **20** | **6,855** |

Specs: `docs/specs/actdt-a-table.md`, `docs/specs/actdt-b-table.md`, `docs/specs/mon-trv-table.md`.

What stays raw: every field inside the 60-byte and 8-byte records. For `mon_trv1`/`mon_trv2` the
second u32 behaves like a text offset and 3,430 of 3,450 records land on a string start; the 20 that
do not keep their text empty. No record is given a name in `actdt_a` or `actdt_b`: their tails hold
92/86/89/92/96 and 318/317/316/315/505 strings against 63 and 618 records, so one name per record is
ruled out by the count.

### New ranking

| Rank | Family | Occurrences | Outcome |
|---:|---|---:|---|
| 1 | itemexpl | 11 | proved: 5,890 descriptions |
| 2 | actdt_a | 7 | **proved**: 63 x 60 B, 315 records |
| 3 | actdt_b | 7 | **proved**: 618 x 60 B, 3,090 records |
| 4 | item_tmn | 6 | proved: 70 records, 71 names per language |
| 5 | mon_trv2 | 6 | **proved**: 345 x 8 B, 1,725 records |
| 6 | mon_trv1 | 6 | **proved**: 345 x 8 B, 1,725 records |
| 7 | enchab | 6 | refused, named reason |
| 8 | strstd | 6 | refused, named reason |
| 9 | skl_art | 6 | refused, named reason |
| 10 | itemdrop2 | 5 | proved: 263 x 4 languages |
| 11 | itemplace2 | 5 | proved: 747 x 4 languages |
| 12 | tv | 2 | refused, named reason |
| 13-20 | actdamage_a, actdamage_b, expadj, verinfo, itembtlprm, mon_moddata, actname, mons_info2 | 1 each | refused, named reason |

**Eight families are proved, covering 53 of the 81 occurrences this ranking lists. 28 occurrences in
12 families stay refused; the largest of them is 6.** The next three to take are `enchab`, `strstd`
and `skl_art`, all at 6.

The tool that produced this pass is `tests/readers/refused/Invoke-DqixRefusedProbe.ps1`
(`refused-probe.txt`), which measured the head, the text start, the string count and every even
stride division before the proof was written. Its output is in `%TEMP%\a03-probe\`.
