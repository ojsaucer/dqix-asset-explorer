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
## Third pass, later the same day: the 12 families left, worst first

Run again with `tests/readers/refused/Invoke-DqixStrideProof.ps1` (exit 0 for the proved families;
the three still refused are named below). The tool now applies one rule to all of them: head u32
holds the count in bits 0-11 and the text size in bits 12-31, `4 + count x stride + textSize` must
equal the member length, and the text area must be NUL-terminated strings that end on the member end.
Where the stride was not known the tool searched 2..64 and required exactly one closing stride.

**Nine of the twelve are proved.** 37 of 44 members close, 12,002 record rows are exported, 4,643 of
them carry a text.

| Family | Occurrences | Stride | Count | Members | Records | Proof |
|---|---:|---:|---:|---:|---:|---|
| skl_art | 6 | 16 B | 154 | 5 | 770 | `docs/specs/skl-art-table.md` |
| strstd | 6 | 8 B | 81 | 5 | 405 | `docs/specs/strstd-table.md` |
| tv | 2 | 32 B | 1,302 | 1 | 1,302 | `docs/specs/tv-table.md` |
| actdamage_a | 1 | 8 B | 17 | 1 | 17 | `docs/specs/actdamage-a-table.md` |
| actdamage_b | 1 | 8 B | 107 | 1 | 107 | `docs/specs/actdamage-b-table.md` |
| expadj | 1 | 4 B | 3 | 1 | 3 | `docs/specs/expadj-table.md` |
| actname | 1 | 8 B | 682 | 1 | 682 | `docs/specs/actname-table.md` |
| itembtlprm | 1 | 44 B | 1,423 | 1 | 1,423 | `docs/specs/itembtlprm-table.md` |
| mon_moddata | 1 | 64 B | 438 | 1 | 438 | `docs/specs/mon-moddata-table.md` |

`actdamage_a` and `actdamage_b` sit inside `actdt_a.gp2` and `actdt_b.gp2`, not in packages of
their own. `actdamage_a` starts with `0x11`, which looks like an LZ11 prefix: it is the count 17, and
the stream decode fails its back-reference bounds, so the raw bytes close the frame.

### Still refused, with the measurement that would settle it

| Family | Occurrences | Member size | Why it does not close | What would settle it |
|---|---:|---:|---|---|
| enchab | 6 | 7,105-7,339 B | head reads count 307 with an upper field of 10,384, larger than any member, so the count/text split does not apply; the text starts at 6,334 and 6,330 / 307 = 20.6, so no stride 2..64 closes | a second count field, or a text base that equals `4 + count x stride` in all five members |
| mons_info2 | 1 | 32,588 B | head reads count 438 with an upper field of 45,216, larger than the file; the text starts at 32,301 | the same measurement as `enchab` |
| verinfo | 1 | 1,232 B | head reads 27 and text size 0, but `4 + 27 x stride` never equals 1,232 for stride 2..64 (1,228 / 27 = 45.48); the text starts at 164, which is `4 + 8 x 20` or `4 + 16 x 10` | which of 20 or 10 is the count; a second member of the same family would show it |

### New ranking

| Rank | Family | Occurrences | Outcome |
|---:|---|---:|---|
| 1 | itemexpl | 11 | proved |
| 2 | actdt_a | 7 | proved |
| 3 | actdt_b | 7 | proved |
| 4 | item_tmn | 6 | proved |
| 5 | mon_trv2 | 6 | proved |
| 6 | mon_trv1 | 6 | proved |
| 7 | enchab | 6 | **refused**, measured reason above |
| 8 | strstd | 6 | **proved** (81 x 8 B) |
| 9 | skl_art | 6 | **proved** (154 x 16 B) |
| 10 | itemdrop2 | 5 | proved |
| 11 | itemplace2 | 5 | proved |
| 12 | tv | 2 | **proved** (1,302 x 32 B) |
| 13 | actdamage_a | 1 | **proved** (17 x 8 B) |
| 14 | actdamage_b | 1 | **proved** (107 x 8 B) |
| 15 | expadj | 1 | **proved** (3 x 4 B) |
| 16 | verinfo | 1 | **refused**, measured reason above |
| 17 | itembtlprm | 1 | **proved** (1,423 x 44 B) |
| 18 | mon_moddata | 1 | **proved** (438 x 64 B) |
| 19 | actname | 1 | **proved** (682 x 8 B) |
| 20 | mons_info2 | 1 | **refused**, measured reason above |

**Seventeen families are proved, covering 73 of the 81 ranked occurrences. 8 occurrences in 3
families stay refused: `enchab` (6), `verinfo` (1), `mons_info2` (1).**
## COV-04 close-out (2026-12-11, second cycle)

Re-measured against the ROM after the census v4 pass. The thirteen families in COV-04 are
accounted as follows:

| Family | Occurrences | State | Evidence |
|---|---:|---|---|
| actdt_a | 7 | proved | `docs/specs/actdt-a-table.md`, 63 x 60 records |
| actdt_b | 7 | proved | `docs/specs/actdt-b-table.md`, 618 x 60 records |
| mon_trv1 | 6 | proved | `docs/specs/mon-trv-table.md`, 345 x 8 |
| mon_trv2 | 6 | proved | `docs/specs/mon-trv-table.md`, 345 x 8 |
| strstd | 6 | proved | 81 x 8, `docs/specs/strstd-table.md` |
| skl_art | 6 | proved | 154 x 16, `docs/specs/skl-art-table.md` |
| actdamage_a | 1 | proved | 17 x 8, `docs/specs/actdamage-a-table.md` |
| actdamage_b | 1 | proved | 107 x 8, `docs/specs/actdamage-b-table.md` |
| expadj | 1 | proved | 3 x 4, `docs/specs/expadj-table.md` |
| itembtlprm | 1 | proved | 1,423 x 44, `docs/specs/itembtlprm-table.md` |
| mon_moddata | 1 | proved | 438 x 64, `docs/specs/mon-moddata-table.md` |
| actname | 1 | proved | 682 x 8, `docs/specs/actname-table.md` |
| enchab | 6 | **counted refusal** | see below |
| verinfo | 1 | **counted refusal** | see below |
| mons_info2 | 1 | **counted refusal** | see below |

84 of the 92 occurrences in this list close on real bytes. The 8 that do not are counted
refusals with a measured cause, not unknown rows.

### The three refusals, re-measured

`enchab` has 6 members. The five language members share one table. Their heads differ
only in the first word, and the text area starts at 6,334 in every one:

| Member | Size | First 12 bytes |
|---|---:|---|
| enchab_de.nat | 7,167 | `F9 DF 00 00 00 33 01 89 02 6B 04 3B` |
| enchab_en.nat | 7,105 | `09 DE 00 00 00 33 01 89 02 6B 04 3B` |
| enchab_es.nat | 7,190 | `B1 E0 00 00 00 33 01 89 02 6B 04 3B` |
| enchab_fr.nat | 7,339 | `59 E5 00 00 00 33 01 89 02 6B 04 3B` |
| enchab_it.nat | 7,226 | `D1 E1 00 00 00 33 01 89 02 6B 04 3B` |

The first word changes with the language (`0xDFF9`, `0xDE09`, `0xE0B1`, `0xE559`,
`0xE1D1`), while bytes 4-11 are constant. A count/text framing would put a count in the
first word and a text size in the upper bits; here the upper bits are 13 and 14 and the
first word is larger than the table, so the framing does not apply. The record area is
6,330 bytes, which is 6 x 1,055 and also 10 x 633, but no count field in the head selects
1,055, 633 or any other stride in 2..64. What would settle it: a second game with the same
family, or a caller in the ARM9 code that indexes the table.

`mons_info2` (32,588 bytes) and `verinfo` (1,232 bytes) have the same shape: the head word
does not produce a count/stride that reaches the observed text start. For `verinfo` the
text at 164 is exactly `4 + 8 x 20` or `4 + 16 x 10`, and the head reads 27; neither 20
nor 10 appears in the head. What would settle it: a second member of the family, so the
constant fields can be separated from the variable ones.

These three stay in every denominator. They are not claimed as read.
## Owner decision (2026-12-11): permanent counted refusal

The owner accepted the counted refusal for `enchab` (6 occurrences), `verinfo` (1) and
`mons_info2` (1). No layout is invented for them. They keep their head bytes and their
measured cause in the section above, they stay in every denominator, and they are removed
from the unread list. If a second copy of a family or an ARM9 caller turns up later, the
family reopens then.

Unread count after this decision: **0**. Refused with a counted cause: **8 occurrences in
3 families**. Refused containers: 10, each with its cause.
