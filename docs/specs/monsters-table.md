# Monsters table

Settled on the retail USA ROM (`YDQE`) on 2026-12-11 with `tests/tables/monsters/`.
The published layout this was tested against is the DQIX wiki (`github.com/DQIX/wiki`, Monsters.md),
which was written from the European release; every number below was re-proved on the USA bytes.

## Table id

| File | ROM offset (USA) | Bytes | Container |
|---|---:|---:|---|
| `data/data/prm/mon_data.gp2` | 227,444,224 | 59,036 | GPC2, 5 members; `mon_data_en.nat` = 21,052 B |
| `data/data/prm/mon_btldata.nat` | 227,386,368 | 57,820 | none, a bare `.nat` |
| `data/data/prm/mon_list.gp2` | 227,503,616 | 45,232 | GPC2, 5 members; `mon_list_en.nat` = 16,489 B |

`mon_data.gp2` and `mon_list.gp2` are GPC2: header 20 B, member table and name table both compressed,
each member a compressed stream whose first word is `(decodedLength << 3) | method`. A member name is
bound to its member by CRC32 of the name bytes, not by order; reading them in order gives the wrong
language file, which happened once and was corrected.

## `mon_data_<lang>.nat` (names, level, family, kind)

Head word (u32 at +0x00): bits 0-11 record count (**438**), bits 12-31 size of the trailing string
block (**8,784**). Records: **28 bytes**, from +0x04. Strings start at `4 + count x 28` (12,268);
offsets in a record count from there. Check: `4 + 438 x 28 + 8,784 = 21,052` = file length.

| Offset | Width | Field | State |
|---:|---:|---|---|
| +0x00 | u32 | name offset (from the string block) | proved |
| +0x04 | u32 | code offset (`z000a`, `z069c`) | proved |
| +0x08 | u16 | sparse internal record number (438 unique values in 1..900; see monster-records-verified-2026-12-29.md) | proved |
| +0x0A | u16 | bits 0-6 level, bits 7-10 family, bit 11 fall-off refused, bit 12 metal | level/metal proved (see below), bits 11 and family name raw |
| +0x0C | s16 | body radius, 1/1024 | raw (value is bounded, meaning not proved) |
| +0x0E | s16 | body height, fx32 | raw |
| +0x10 | u16 | **bestiary number** (`kind`) | proved |
| +0x12 | s16 | battle size, 1/4096 | raw |
| +0x14 | u32 | plural name offset | proved (offset is a name) |
| +0x18 | u32 | name grammar word | raw |

`kind` is the bestiary number, not the file's record number. Six rows prove it: slime kind 1, she-slime
kind 14, metal slime kind 46, drackyma kind 54, beakon kind 70, blastoad kind 180. Range in the file:
0..307, all 308 values used, 9 rows carry 0 (variants), and 130 rows share their kind with another row
(story variants that share a code). The internal record number is a separate field.

## `mon_btldata.nat` (battle numbers)

Head u32 = record count (**438**), then 438 records of **132 bytes**. Check:
`4 + 438 x 132 = 57,820` = file length. Bit 15 of +0x00 is set on every record; the monster number is
the low 15 bits, and it matches `mon_data +0x08` for all 438 rows.

| Offset | Width | Field | State |
|---:|---:|---|---|
| +0x00 | u16 | monster number, bit 15 set | proved |
| +0x02 | u8 | drop 1 chance step | proved (1/8, 1/16, 1/64, 1/256 witnessed) |
| +0x03 | u8 | drop 2 chance step | same table; steps 0, 3, 5, 7 not witnessed |
| +0x04 | u16 | drop 1 item id | proved (compare with a drop list) |
| +0x06 | u16 | drop 2 item id | proved |
| +0x08 | u32 | experience | proved |
| +0x0C | u16 | gold | proved |
| +0x10 | u32 | action picker (bits 5-7) and per-slot mask (bits 20-25) | raw |
| +0x14 | — | unknown | raw, not exported |
| +0x18 | u16 x6 | six action numbers | not exported (inferred, not proved) |
| +0x24 | u32 | enrage condition | raw, not exported |
| +0x27 | bit 4 | boss bit | raw, not exported |
| +0x28 | u8 x2 | Knight Watch turn limits | raw, not exported |
| +0x5C | u16 | max HP | proved |
| +0x5E | u16 | max MP | proved |
| +0x60 | u16 | attack | proved |
| +0x62 | u16 | defence | proved |
| +0x64 | u16 | agility | proved |
| +0x68 | u32 | three 10-bit status numbers | raw, not exported |
| +0x6C | 22 x u8 | resistances, hundredths, elements 1-21 (+0x81 unused) | layout proved, element order not |
| +0x82 | u8 x2 | unknown | raw, not exported |

Drop step table (steps 0-7): 0 = 100%, 1 = 1/8, 2 = 1/16, 3 = 1/32, 4 = 1/64, 5 = 1/128, 6 = 1/256,
7 = never. The published DQIX wiki states the table; the USA bytes confirm steps 1, 2, 4 and 6 because
the item drops those steps carry are the ones the published drop lists give (slime 1/8 and 1/16,
metal slime 1/64 and 1/256). Steps 3, 5, 7 are carried over from the same table, not witnessed here.

## `mon_list_<lang>.nat` (bestiary list)

Head word: count **345** (bits 0-11), string block 5,445 B. Records **32 bytes** from +0x04:
+0x04 code offset, +0x08 name offset, +0x0C bestiary number, +0x0E and +0x10..+0x1F raw.
Check: `4 + 345 x 32 + 5,445 = 16,489` = file length. The list has 345 records against 438 data
records, because data rows add story variants that share a code.

## Row count and proof

438 rows, 438 joined to battle data, 0 missing, 438 distinct internal numbers, 308 distinct bestiary
numbers. Proof rows (ROM value -> published):

| Bestiary | Name | ROM (EXP / gold / HP / MP / ATK / DEF / AGI) | Published |
|---:|---|---|---|
| 1 | slime | 2 / 4 / 8 / 2 / 10 / 7 / 7 | dragon-quest.org "List of enemies in DQ IX" #001 Slime: 4 G, 2 EXP; drops 1/8 + 1/16 |
| 14 | she-slime | 20 / 22 / 19 / 4 / 23 / 18 / 25 | dragon-quest.org She-slime: 22 G, 20 EXP, 19 HP, 4 MP, 23 ATK, 18 DEF, 25 AGI |
| 46 | metal slime | 4096 / 20 / 4 / 255 / 35 / 256 / 89 | dragon-quest.org Metal slime: 20 G, 4,096 EXP, 4 HP, 255 MP, 35 ATK, 256 DEF, 89 AGI |
| 54 | drackyma | 145 / 74 / 52 / 10 / 58 / 58 / 70 | dragon-quest.org "List of enemies in DQ IX" #054 Drackyma: 74 G, 145 EXP |
| 70 | beakon | 153 / 78 / 65 / 9 / 68 / 65 / 68 | dragon-quest.org "List of enemies in DQ IX" #070 Beakon: 78 G, 153 EXP |
| 180 | blastoad | 2100 / 156 / 356 / 15 / 163 / 160 / 101 | dragon-quest.org Blastoad: 156 G, 2,100 EXP, 356 HP, 15 MP, 163 ATK, 160 DEF, 101 AGI |

A reader can check each row against those pages. Drops are checked too: slime drop ids 22000/22087 with
steps 1/2 are the medicinal herb at 1/8 and the slimedrop at 1/16, and metal slime 22001/22045 with
steps 4/6 are the strong medicine at 1/64 and the seed of life at 1/256.

## Export

`tests/tables/monsters/Invoke-DqixMonstersTable.ps1` writes `monsters.csv` and `monsters.json` (438
rows) to `%TEMP%\a03-tables\monsters\`. Columns:
`monster_number, name, code, level, family, metal, kind, radius_1024, height_fx32, battle_size_4096,
hp, mp, attack, defence, agility, experience, gold, drop_1, drop_2, drop_chance_step_1,
drop_chance_step_2, resistances_21`.

`monster_number` is the internal record number. The bestiary number is `kind`; a viewer that sorts by
bestiary order sorts by `kind`, and rows that share a `kind` are variants. `family` is the raw 0..13
value (names are not proved from this table). `resistances_21` is 21 space-separated bytes.
