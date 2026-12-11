# Quest tables

Settled on the USA release (`YDQE`) from the retail ROM. Only the message table is decoded fully;
the other three files are read and their headers proved, and their records are reported raw.

## Files

| File | ROM offset | Bytes | Kind |
|---|---:|---:|---|
| `data/data/scenario/questmsg.gp2` | 202,147,328 | 270,476 | GPC2; member `questmsg_en.bin` at +54,064, stored 129,920 |
| `data/data/scenario/questidtbl.bin` | 202,144,768 | 2,512 | tagged table |
| `data/data/scenario/questorder3.bin` | 202,418,176 | 10,656 | tagged table |
| `data/data/scenario/questcancel.bin` | 202,140,160 | 4,352 | tagged table |

`questmsg_en.bin` starts with the GPC prefix (method 1), decoded length 129,920.

## questmsg_en.bin

| offset | size | meaning |
|---:|---:|---|
| +0x00 | 4 | record count, 206 |
| +0x04 | 4 | string-table offset, 12,224 |
| +0x08 | 4 | string-table size, 117,684 |
| +0x0C | 4 | string count, 819 |
| +0x10 | — | records to offset 12,224 |

Record framing is the same tagged form as the alchemy table: `u16` tag, `u8` value count,
`ceil(count / 4)` type bytes, pad to 4, then the values.

All 203 quest records are tag `0x67` with **13 values**:

| value | meaning | status |
|---:|---|---|
| 0 | quest number | **proved**: five rows match the published numbered quest list by name and by their offer text |
| 1 | text offset 0, the quest name | **proved**: reads as the quest name |
| 2 to 12 | text offsets 1 to 11 | **raw**: each resolves to readable text, but which position is "as offered" or "progress" is not proved here |

An offset of `0xFFFFFFFF` is "no text". Offsets count from the string-table offset.

Counts observed: 203 rows; 185 rows carry numbers 0 to 184; **18 rows carry `0xFF` (255)** as a
placeholder and are exported as they are. Numbers 185 to 203 have no record in this file. 196 rows
have a name; 7 have none.

The remaining header values: `questidtbl.bin` declares 205 records with a string table of 27 B and
2 strings; it carries tag `0x68` records of 2 values and one tag `0x65` record.
`questorder3.bin` declares 203 records, no string table, and its records are tag `0x66` with 6
values. `questcancel.bin` declares 203 records, no string table, and its records are tag `0x67` with
3 values. Those record contents are not named here beyond their tag and width.

## Rows

203 quest message rows. Exported columns, in this order:

`quest_number, name, text_1, text_2, text_3, text_4, text_5, text_6, text_7, text_8, text_9,
text_10, text_11`

Proof rows against `https://dragon-quest.org/wiki/List_of_quests_in_Dragon_Quest_IX:_1-50`:

| # | ROM name | published name | matching text |
|---:|---|---|---|
| 2 | Pleased as Punch | Pleased as Punch | "A girl in the church in Stornway wants you to egg her on with an air punch." |
| 26 | Doug and the Sluggers | Doug and the Sluggers | "Poor old Doug in Coffinwell..." |
| 27 | Big-Headed Bard | Big-Headed Bard | "A poet in Coffinwell called Earnest wants... tech­nicolour dreamcloth" |
| 28 | Desert Foxes | Desert Foxes | "According to the back of a sign you saw just outside Gleeba..." |
| 30 | Wrapper's Delight | Wrapper's Delight | "Mehdik, a guard from Gleeba, wants you to grab five grubby bandages..." |

Quest 0 is a test row ("Quest Test", text "Trigger time") and is kept, because it is in the file.

## Not proved

- The meaning of text offsets 1 to 11.
- The contents of `questidtbl.bin`, `questorder3.bin` and `questcancel.bin` beyond tag and width.
- Why numbers 185 to 203 are absent and why 18 rows hold 255.
