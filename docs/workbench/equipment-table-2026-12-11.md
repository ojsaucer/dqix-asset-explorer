# Equipment stats table: run of 2026-12-11

Read-only run on the retail USA ROM through the v3 census. Tool:
`tests/tables/equipment/DqixEquipmentTable.cs`; driver
`tests/tables/equipment/Invoke-DqixEquipmentTable.ps1`. Exit code 0.

Outputs (not committed, they carry game data): `%TEMP%\a03-tables\equipment\equipment.csv`,
`equipment.json`, `equipment-summary.json`, `probe.txt`.

## Counts

| Category | File | Bytes | N | Names | 64N+100+L |
|---|---|---:|---:|---:|---:|
| weapon | itemdt_w.gp2!itemdt_w_en.nat | 20,964 | 268 | 268 | 17,252+3,712 |
| shield | itemdt_s.gp2!itemdt_s_en.nat | 3,640 | 45 | 45 | 2,980+660 |
| body | itemdt_b.gp2!itemdt_b_en.nat | 14,646 | 183 | 183 | 11,812+2,834 |
| legwear | itemdt_u.gp2!itemdt_u_en.nat | 6,976 | 85 | 85 | 5,540+1,436 |
| head | itemdt_h.gp2!itemdt_h_en.nat | 10,447 | 132 | 132 | 8,548+1,899 |
| gloves | itemdt_a.gp2!itemdt_a_en.nat | 6,508 | 78 | 78 | 5,092+1,416 |
| footwear | itemdt_l.gp2!itemdt_l_en.nat | 8,083 | 101 | 101 | 6,564+1,519 |
| accessory | itemdt_d.gp2!itemdt_d_en.nat | 4,171 | 52 | 52 | 3,428+743 |

**944 entries exported**, one row each. The layout identity `64N + 100 + L == file length` holds
on all eight files, and every names block holds exactly N names, so the entry order is the name
order.

Field coverage over the 944 rows: attack set on 273, defence on 576, block chance on 42, evasion
on 61, deftness on 45, agility on 17, magical might on 143, weapon kind on 313, vocation mask on
631, coup bonus on 5, male allowed on 863, female allowed on 904. Word 6 is nonzero on 104 rows
and word 7 on 202 rows, so those words carry data and are not padding.

## Verified rows

Attack and defence were compared to the published lists (Thonky, GameFAQs weapon and equipment
guides, dragon-quest.org armour/headwear/shield lists):

| Row | Stored | Published |
|---|---|---|
| copper sword (weapon 0) | attack 7 | 7 |
| soldier's sword (weapon 1) | attack 13 | 13 |
| warrior's sword (weapon 2) | attack 63 | 63 |
| iron broadsword (weapon 5) | attack 27 | 27 |
| steel broadsword (weapon 6) | attack 45 | 45 |
| leather armour (body 0) | defence 6 | 6 |
| iron helmet (head 0) | defence 11 | 11 |
| steel helmet (head 1) | defence 15 | 15 |
| bronze shield (shield 6) | defence 6, block 5 | 6, block 0.5 percent |
| silver platter (shield 3) | defence 6, block 10 | 6, block 1.0 percent |
| gold platter (shield 4) | defence 9, block 20 | 9, block 2 percent |

Ten rows, not five. Block chance is in tenths of a percent: 0.5 percent stores 5.

## Names

Entry names are markup text. `<1>` is an apostrophe (`soldier<1>s sword`), decoded. `<:u>` is a
letter tag (`<:u>ber falcon blade`); it is kept as stored because the tag table is not proved.
5 rows still contain a `<:u>` tag; none is a guess.

## Not proved

- The order of the vocation bits beyond bit 0 (Warrior). Mask 0 on weapons, shields and
  accessories is not "no vocation".
- Evasion, critical, deftness, agility, magical might, coup bonus and the two sex bits follow the
  published map only; their values are in range but the bit order is not proved on the USA ROM.
- The 100-byte gap at 64N and the head words at +0x02, +0x0C and +0x10.
- Nothing was rendered: this is the stats table, not a model or an icon.

## Columns for the master

`category, entry_index, name, attack, defence, block_chance_tenth_pct, evasion_tenth_pct,
critical_tenth_pct, deftness, agility, magical_might, weapon_kind, vocations_mask, coup_bonus,
male_allowed, female_allowed, raw_word_0, raw_word_1, raw_word_2`

`block_chance_tenth_pct` is correct as named (5 = 0.5 percent). `entry_index` matches the name
order in the file, so a viewer can show entry k and name k without a join.
