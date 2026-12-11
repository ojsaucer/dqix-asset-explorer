# Equipment stats table (USA ROM)

Settled on the USA retail ROM (`YDQE`) on 2026-12-11. The published account came from the DQIX
wiki, which measured the EU ROM; every offset below was re-checked on the USA bytes and the
differences are stated.

Table id: `itemdt_<c>_en.nat` inside `data/data/prm/itemdt_<c>.gp2`, opened as a GPC2 member
(member index from the census). `<c>` is the category letter:

| `<c>` | Category | Count |
|---|---|---:|
| `w` | weapon | 268 |
| `s` | shield | 45 |
| `b` | body | 183 |
| `u` | legwear | 85 |
| `h` | head | 132 |
| `a` | gloves | 78 |
| `l` | footwear | 101 |
| `d` | accessory | 52 |

944 entries in total. `recipe.gp2` and `itemdt_def.gp2` are not part of this table.

## File layout

| Range | Size | Meaning |
|---|---|---|
| 0x00 | 2 | u16 record count N, bits 0-11 |
| 0x02 | 2 | u16 with the top bit set (`0x8000 + N`); not established |
| 0x04 | 4 | u32, 0 in every file |
| 0x08 | 4 | u32 names block length L |
| 0x0C | 4 | u32, varies per file; not established |
| 0x10 | 2 | u16, varies (54 for weapons); not established |
| 0x12 | 14 | not established |
| 32 | 32 x N | item records (the item table; not decoded by this table) |
| 32N | 32 x N | equipment entries; entry 0 shares its first 32 bytes with the last record |
| 64N | 100 | not read |
| 64N+100 | L | N NUL-terminated names, one per entry, in entry order |

**Layout check that passes on all eight files:** `64N + 100 + L == file length`, and the names
block holds exactly N names. Example (weapons): `64x268 + 100 + 3712 = 20964`.

Names are markup text: `<1>` is an apostrophe, so `soldier<1>s sword` reads `soldier's sword`.
Other tags (`<:u>`) are left as stored.

## Entry (32 bytes, 8 u32 words)

| Offset | Width | Field | Status |
|---|---:|---|---|
| +0x00 | 2 x u16 | two action numbers, 252 = nothing | proved (252/252 pattern) |
| +0x04 | u32 | raw (`raw_word_0`) | raw |
| +0x08 | u32 | raw (`raw_word_1`) | raw |
| +0x0C | u32 | raw (`raw_word_2`); bits 7-10 = weapon kind + 1 | raw, weapon kind proved |
| +0x10 bits 0-11 | 12 bits | vocation set, bit 0 = Warrior | partly proved |
| +0x10 bits 20-26 | 7 bits | coup-de-grace bonus | inferred (published map) |
| +0x10 bit 27 / 28 | 1 bit each | male allowed / female allowed | inferred (published map) |
| +0x14 bits 0-9 | 10 bits | **attack** | proved |
| +0x14 bits 10-19 | 10 bits | **defence** | proved |
| +0x18 bits 0-9 | 10 bits | **block chance, tenths of a percent** | proved |
| +0x18 bits 10-19 | 10 bits | evasion, tenths of a percent | inferred |
| +0x18 bits 20-29 | 10 bits | critical chance, tenths of a percent | inferred |
| +0x1C bits 0-9 | 10 bits | deftness | inferred |
| +0x1C bits 10-19 | 10 bits | agility | inferred |
| +0x1C bits 20-29 | 10 bits | magical might | inferred |

The word numbering is the entry's own, not the item record's.

### What "proved" means here

- Attack: copper sword 7, soldier's sword 13, warrior's sword 63, rapier 19, Fizzle foil 67,
  iron broadsword 27, steel broadsword 45 — each equals the published attack.
- Defence: leather armour 6, iron helmet 11, steel helmet 15, gigasteel helmet 19, pot lid 1,
  bronze shield 6 — each equals the published defence.
- Block chance: bronze shield 0.5 percent stores 5, silver platter 1.0 percent stores 10,
  gold platter 2 percent stores 20. The unit is tenths of a percent, not a whole percent.
- Weapon kind: 1 on swords, 13 on shields (published subtype 0 and 12, so stored = subtype + 1);
  0 on every non-weapon row.
- Vocation set: leather armour stores 10 bits set and is published as usable by 10 vocations;
  warrior's armour stores bit 0 and is Warrior-only, so bit 0 = Warrior. The order of the other
  bits is not proved. A zero mask appears on weapons, shields and accessories and does not mean
  "no vocation".

### What is raw

`raw_word_0`, `raw_word_1`, `raw_word_2` are exported unchanged. The evasion, critical, deftness,
agility, magical-might, coup and sex fields follow the published map and are marked inferred: the
values are in range (evasion 0-60, critical 0-40, magical might 0-50) but no USA source proves the
bit order. No field name is invented; where only the offset is known the raw word is exported.

## Columns for the viewer

`category, entry_index, name, attack, defence, block_chance_tenth_pct, evasion_tenth_pct,
critical_tenth_pct, deftness, agility, magical_might, weapon_kind, vocations_mask, coup_bonus,
male_allowed, female_allowed, raw_word_0, raw_word_1, raw_word_2`

`category` is the lowercase letter's name (weapon, shield, body, legwear, head, gloves, footwear,
accessory). `entry_index` is the entry's position in the file and the name order. `block_chance_tenth_pct`
holds 5 for 0.5 percent.

## Tool

`tests/tables/equipment/DqixEquipmentTable.cs`, driver
`tests/tables/equipment/Invoke-DqixEquipmentTable.ps1` (probe mode prints the head words before any
field is decoded). Outputs go to the chosen folder only; the ROM is opened read-only.
