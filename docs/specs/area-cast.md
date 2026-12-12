# Area cast (`<area>.npc`): who stands in an area, where

`data/data/scenario/<area>.npc` is a NARC with two members. Both are tagged data tables, the
container `docs/specs/map-link-table.md` describes.

| member | holds |
|---|---|
| `<map>npc.bin` | **the cast**: one record per character, its id, how it is drawn, and its name |
| `<map>place.bin` | **the placements**: where a character stands, in which map, over which span of the story |

This is the only place in the game data that pairs a character with a position. The map's own
scripts (`0x6F`, `0x73`, `0x74`) never name a character.

## References used

| Source | Commit | What it gives |
|---|---|---|
| `DQIX/wiki` `Area-Cast.md` | `35ff9d3ef01aa51256568e4b4e45460b9ab316d8` | the two members, the record shapes, the span words, the time of day, the talk box, the loader and runner in the code |
| `DQIX/wiki` `Tagged-Data-Table.md` | same | the header and the record framing |
| this driver | — | the USA release's own shapes, joins and sprite/model rule |

The wiki read the files on the European release (`YDQP`) and the code on the USA release
(`YDQE`). The counts below are this release's, measured here.

## The cast: `<map>npc.bin`

Every record is tag `0x03` with **five values**: `1,401` of `1,401` in 74 archives.

| column | slot | type | meaning | status |
|---|---:|---|---|---|
| `character_id` | 0 | integer | the character's id, unique inside its archive, which a placement refers to | proved: 1,401 ids, no repeats in an archive |
| `drawn_as` | 1 | integer | 0 a 2D sprite, 2 a 3D model, 1 no name, 5 not established | proved for 0 and 2 (below) |
| `label` | 2 | text or `-1` | an authoring label (`うら`, `おもて`, `武器屋`, `※幽霊` = back, front, weapon shop, ghost) | read as text; its use in the game is not established |
| `asset_name` | 3 | text or `-1` | the sprite or the model's name, without extension | proved |
| — | 4 | integer | a small number, 0 to 5 | **not established** |

**`drawn_as` is proved from the bytes, not assumed.** The driver asks the census whether the
asset name has a `/data/ani/<name>.spr` or a `/data/chara_sub/<name>.chr`:

| slot | sprite records: sprite and no model | model records: model and no sprite | records against it |
|---|---:|---:|---:|
| slot 1 (this release) | **784** | **133** | **1** |
| slot 4 (tested and rejected) | 431 | 48 | 336 |

So slot 1 decides how a character is drawn: 0 is a sprite, 2 is a model. One of 918 named
records breaks it, and it is counted, not excused. 617 of the 1,401 records carry no asset
name; 981 do.

The published reading lists a leading `0xFFFFFF01` before the id. **No record in this release
carries that word**: every cast record's first value is a character id (0 to 137 and up). The
field order above is this release's, measured; the wiki's slot numbering is one to the left.

## The placements: `<map>place.bin`

The game runs this file as a script; a record's tag is its opcode, and the records are read in
file order. Four tags are named below. The file's other tags are counted with their shapes in
`cast-records.csv` and stay raw.

| tag | shapes (values) | meaning | status |
|---|---|---|---|
| `0x03` | **6**, **2** | six values: **place** a character — map, character, x, y, z, facing. Two values: map and character with no place, which **takes the character away** | proved |
| `0x05` | **13**, **9** | a **span of the story**: first stage, sub-stage and step, then last; the time of day; map; character; then x, y, z and facing (13 values) or none (9) | proved |
| `0x04` | **10**, **6** | a place at **one point** of the story: stage, sub-stage, step, time, map, character, then a position or none | shape proved; the rule for the position is the span's |
| `0x06` | **6** | a **talk box**: character, then x and z at most, then x and z at least, then a label | proved |
| `0x11` | 9, 13, 11, 5, 4, 10, 12 | places while game-wide flags hold | **not established here**; the published reading gives condition pairs, then time, map, character and the place |

A placement's columns:

| column | meaning |
|---|---|
| `map_id` | the map the character stands in, by the map list's own id |
| `character_id` | the character this record places or removes |
| `x`, `y`, `z` | the position, in the units map placements use |
| `facing` | the direction the character faces, radians |
| `tag`, `shape`, `index` | which record it was, so a reader can tell a place from a removal |

`0x05` carries a span: words 0, 1 and 2 are the first stage, sub-stage and step, words 3, 4
and 5 the last, and word 6 the time of day (0 by day, 1 by night, 2 either).

## Evidence for this USA release

Driver: `tests/readers/cast/Invoke-DqixCastTables.ps1`.

| check | result |
|---|---|
| `.npc` archives | **74**, each with exactly the two named members |
| archives refused | **0** |
| cast records | **1,401**, all tag `0x03` with five values, no repeated id inside an archive |
| named characters | **981** |
| placement records | **3,382** |
| of them, with a position | 2,672 |
| placements joined to a cast record of the same archive | **3,381 of 3,382** |
| facings inside 0 to 2π | 2,672 of 2,672 |
| distinct maps placed in | 197 |
| areas with a cast | 74 |
| sprite/model rule, slot 1 | 917 of 918 named records |
| bytes between the records and the string table | 824, over all files; kept, not interpreted |

The one unjoined placement is reported by the driver with its area and character id. The
published reading also leaves 2 of 1,285 unjoined, so an unmatched record is a fact of the
data, not a walk error.

Positions, as stored: x −95.89 to 80.44, y −5.8 to 104.49, z −96 to 63.55. The high Y tail is
the same one the map's `0x73` region centres show (to 119.1). Both are reported as stored.

## The coordinate frame: what this file does and does not settle

The test asked for — place a character from this table and read the same character's
`0x73`/`0x74` placement — **cannot be made**. A `0x73` record is a region with a type, a
centre, a size and two angles; it has no character field at all (0 of 2,301 records carry one),
and a character is placed only by this file. There is no shared key between the two.

What this file does give is a second source of **positions in map space**, in the same units:
3,382 records over 197 maps, with a facing. What is still missing to close the frame is one
**map extent in those units** — the bounding box of a map's collision mesh or of its models —
to check these positions and the link table's arrivals against. With that, the scale, the
origin and the axis order can be tested together. Without it they stay unproved.

## Columns for the viewer

- `cast-characters.csv`: `area, character_id, flag, label, asset_name, kind, sprite_exists,
  model_exists`. Here `flag` is `drawn_as` and `kind` is slot 4, whose purpose is not
  established; the names are kept from the driver so an existing reader does not break, and the
  spec's words are `drawn_as` and the unnamed slot.
- `cast-placements.csv`: `area, map_id, character_id, x, y, z, facing, tag, shape, index`.
- `cast-records.csv`: `area, member, index, tag, shape, values` — every record, including the
  tags that are not named.

## Not established

- Slot 4 of a cast record.
- The authoring label's use in the game.
- `drawn_as` value 5, and the 617 records with no asset name.
- Tag `0x11` and the placement file's other tags: `0x07`, `0x08`, `0x09`, `0x0A`, `0x0B`,
  `0x0C`, `0x0D`, `0x0E`, `0x0F`, `0x10`, `0x12`, `0x13`, `0x14`, `0x15`, `0x16`.
- The 824 bytes that sit between the last record and the string table.
- The map extent that would close the coordinate frame.

## Reproduce

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/readers/cast/Invoke-DqixCastTables.ps1 -RomPath <rom> -Out <dir>
```

It reads the census by header name and only those byte ranges, writes four files into `-Out`,
and exits 0 only when every archive parses, every shape holds, every placed character joins,
and the sprite/model rule holds for one slot and not the other.
