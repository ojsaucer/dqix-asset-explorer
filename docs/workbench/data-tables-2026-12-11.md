# Data tables: 303 occurrences, 167 read, 136 refused by name

Run on 2026-12-11 against the retail USA ROM. Tool: `tests/readers/datatables/DqixDataTables.cs`,
driver `tests/readers/datatables/Invoke-DqixDataTables.ps1`, exit 0. Every occurrence resolves with
`DqixPerFilePass.Resolve`, and the reader checks its own rule against each file's full byte range.
Outputs: `%TEMP%\a03-datatables\` (`data-files.csv`, `data-records.csv`, `data-families.csv`,
`data-heads.txt`, `data-tables-summary.json`, `dump\`).

## Result

| | |
|---|---:|
| Census `data-table` occurrences | 303 |
| Resolved to bytes | 303 |
| Read by a proved framing | 167 |
| Refused with a named cause | 136 |
| Distinct families | 70 |
| Families read | 35 |

The family is **not one structure**. Two framings were proved, and each file is checked on its own
bytes. The published tagged-table framing (u16 tag, u8 count, 2-bit types, then words) does not fit
any of the 303 files, so it is not used here.

## Framing A: bstr text (125 files)

`data/data/bin/bstr.gp2!bstr<NNN>_<lang>.nat` — 25 numbers x 5 languages.

| Offset | Size | Meaning |
|---:|---:|---|
| 0x00 | 2 | raw; differs by file and by language |
| 0x02 | 2 | raw |
| 0x04 | 4 | **the bstr number**; equals the number in the member name in all 125 files |
| 0x08 | 4 | 0 in all 125 |
| 0x0C | — | one NUL-terminated text; only zero bytes follow it |

The text is the boss or battle dialogue, with the speaker in `//Name//` form. Example, bstr503_en:
`//Zoma// Why do you struggle to live?<PAGE>//Zoma// My joy is thy destruction.`

## Framing B: id/offset string bank (42 files, 9 families)

| Offset | Size | Meaning |
|---:|---:|---|
| 0x00 | 4 | u32 head; bits 0-11 = the header record count |
| 0x04 | 4 | raw |
| 0x08 | 4 | raw |
| 0x0C | 8 x K | entry: u32 id, u32 offset, offset relative to the text base |
| 0x0C + 8K | — | text base; K = (text base - 12) / 8 |

The header count can be K - 1 or K + 1; the text base fixes K. Offsets need not ascend: a string can
be shared, and empty strings exist (ttlname0 ids 117 and 120 in the Italian copy both point at one
empty string). Every string must start after a NUL or at the base, and the last string must reach
the end of the file.

| Family | Files | Records | Example |
|---|---:|---:|---|
| ttlname0 | 5 | 2,215 | id 3 = `Eroe supremo` (Italian) |
| ttlname1 | 5 | 2,215 | id 2 = `Hero'i'na Prometida` (Spanish) |
| actmsg | 5 | 2,950 | `<Cap><DEF_ART_ACTOR> attacca!` |
| actexp | 5 | 1,165 | `Chamusca a un enemigo con una peque<~n>a bola de fuego.` |
| itm_mob | 5 | 1,530 | `Saure Gurke`, `Flederkuh`, `Drako` |
| article | 5 | 326 | `la`, `el`, `las`, `los` |
| strbtl | 5 | 80 | `<Cap><DEF_ART_ACTOR> flieht.<TIME=30><CLOSE>` |
| qtutomsg | 5 | 5 | mission-list tutorial text |
| result | 1 | 23 | resource names |
| item_fn_div | 1 | 9 | item name fractions |

`qtutomsg` keeps one indexed text per file; the first text in the block (the "new missions" line)
is not referenced by an entry, so it is not exported.

## Refused: 136 occurrences, 70 families

The refusal is a real outcome, not a skipped file: the reader reports which framing was tested and
why each closed. Two groups are already covered by earlier specs and are listed here only because
the census also labels them `data-table`:

- 46 item-data occurrences (`itemdt`, `itemdt_a`..`itemdt_t`, `itemdt_def`): numeric 32-byte
  records, no strings. Layout and prices: `docs/specs/item-prices.md`.
- 5 `itemname` occurrences: `docs/specs/items-table.md`.
- 11 monster occurrences (`mon_data` 5, `mon_list` 5, `mon_btldata` 1):
  `docs/specs/monsters-table.md`.

The remaining 74 occurrences have no proved layout here:

| Count | Family | Why it is not read |
|---:|---|---|
| 10 | itemexpl | no id/offset table closes: the first entry's value is 12,170 (an item id) but the paired value does not index the text block under either order |
| 5 | strstd | entry count and text base do not close: 81 header records but 82 entries and the last entry does not reach the end |
| 5 | actdt_a, 5 actdt_b | fixed-size binary records, no text block, no public layout |
| 5 | actdamage_a/b (2), actname (1), itembtlprm (1), tv (1), expadj (1), verinfo (1) | numeric tables without a proved record grid |
| 5 | skl_art, 5 item_tmn, 5 enchab | no framing closes on the whole file |
| 5 | itemplace2, 5 itemdrop2 | numeric joins to items and monsters; no proved field map |
| 5 | mon_trv1, 5 mon_trv2 | no framing closes on the whole file |
| 1 | mon_moddata, mons_info2 | no framing closes on the whole file |

## References

- `birabittoh/DQ9Recompiled` @ `96034110232421c8af8136cb1141ba2be06808df`,
  `scripts/dq9_text_table.py`: `.nat` head and record framing (the tagged framing was tested and
  does not fit these files).
- `recompsmith/Dragon-Quest-IX-Modern` @ `052943b8ee519cea23e8d48d0baac214b489c8f3`,
  `runtime/romdata.h`: `Rec` framing (u16 tag, u8 count, 2-bit types). Tested, not used.
- The two framings above are measured from the USA bytes; no public source describes them.

## Limits

- The bytes are read; the meaning of the `raw` words at +4 and +8, and the bstr tag, is not proved.
- `qtutomsg` has an unindexed leading text that is not exported.
- 74 occurrences still have no layout, each named above.
- No frame was rendered and the application's own preview was not run.
