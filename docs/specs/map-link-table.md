# Map link table (`.bmbl`): regions, doorways and the start point

Each map archive (`<area>.ambl`) holds one `.bmbl`. It is a tagged data table, the same
container as `docs/specs/event-script.md` describes for the `.bmdj` scene script, and the game
runs it as a script. Its records hold three things that carry positions:

- a **region**: a box in the map with a type, and what entering it does;
- a **doorway**: a region whose record names another map, and where the party arrives there;
- the map's **start point**.

This spec names those meanings and the evidence for each. A meaning is listed only when the
consumer code or an exact count proves it. Everything else is listed as not established.

## References used

| Source | Commit | What it gives |
|---|---|---|
| `DQIX/wiki` `Map-Textures.md` | `35ff9d3ef01aa51256568e4b4e45460b9ab316d8` | the record walk, the doorway slot tables for both forms, the region handler and its fields, the type table, the start point |
| `DQIX/wiki` `Bookshelves.md` | `35ff9d3ef01aa51256568e4b4e45460b9ab316d8` | region type 8 is a bookcase, and its two angles |
| `DQIX/wiki` `Travel.md` | `35ff9d3ef01aa51256568e4b4e45460b9ab316d8` | `.bmbl` opcode `0x6E` is the map's start point, four floats, one per file |
| `DQIX/dqix-decomp` | through the wiki | the handlers: link-table dispatch `0x020ef3d8` (tags `0x64` to `0x7e`), region `func_0201d530`, region effect `func_0201d638`, region add `func_0201e710`, region test `func_02094b9c`, start point `func_0201d494` |
| this driver | — | the USA release's own counts and shape checks |

The wiki read the files on the European release (`YDQP`) and the code on the USA release
(`YDQE`). This spec's counts are from the USA release, measured here.

## Container

Header: `u32 count`, `u32 string offset`, `u32 string size`, `u32 string count`; the record
stream runs from `0x10` to the string table. Each record is `u16 tag`, `u8 value count`, two
type bits per value, padded to four bytes, then one `u32` per value. Type `0` is a byte offset
into the string table, `1` an integer, `2` an IEEE float.

A `.bmbl` is run with its own handler table. Two things about the files this driver hit:

- Some `.bmbl` begin with the word 16, which reads as an empty LZ10 stream; the published
  European reading counts 25 of them. The driver decodes a member as LZ only when the declared
  decoded size is positive and in range, so such a file is read as stored. All 667 files walk
  exactly to their own string table.
- 681 `.ambl` archives exist. 14 are the `ats_` grouping archives and hold no `.bmbl`, so 667
  archives carry a link table.

## Records

| tag | meaning | status |
|---|---|---|
| `0x6E`, four values | **the map's start point**: x, y, z, facing in radians | proved: 667 files, one each, four floats each |
| `0x73` | **a region**: type, centre, size, two angles | proved by shape, type meaning by type |
| `0x74` | **what the region does**; follows every `0x73` | only the doorway shapes are named |
| `0x72` | **the other doorway form**: volume, destination, arrival | proved by shape |
| `0x64`, `0x65`, `0x66`, `0x68`, `0x6A`, `0x6B`, `0x6C`, `0x6D`, `0x70`, `0x71`, `0x7B` | other link-table settings | not established |

## `0x73`: a region

Nine values, always. Read by `func_0201d530`, which takes a type, a centre, a size, an angle
in radians and one more angle, makes a squared radius from the width and the depth, and adds
the region through `func_0201e710`.

| column | slot | type | meaning | status |
|---|---:|---|---|---|
| `region_type` | 0 | integer | what kind of region it is | proved by type (below) |
| `centre_x`, `centre_y`, `centre_z` | 1, 2, 3 | float | the centre of the box | proved |
| `size_x`, `size_y`, `size_z` | 4, 5, 6 | float | width, height, depth: the **whole** size, not half of it | proved |
| `angle` | 7 | float | the box's turn, radians, not scaled | proved |
| `angle_2` | 8 | float | a second angle, radians | **its purpose is not established** |

The size is the whole size, not a half extent. Evidence: the wiki measured the village's nine
doorway triggers against the doorway models they stand at, 0.250 against 0.193 tall, so the
stored number is a little bigger than the door. Read as half-extents the triggers would stand
two and a half doors tall.

A region's test is `func_02094b9c`: it is off while flag 8 is set, it uses the turned-box test
when the region has depth, and it carries once-only flags.

### Region types

| type | regions (USA) | areas | meaning | status |
|---:|---:|---:|---|---|
| 0 | 283 | 102 | | not established |
| 1 | 184 | 96 | | not established |
| 2 | 670 | 174 | **a doorway** | proved |
| 3 | 22 | 15 | **an area of the map**, numbered by its `0x74`'s first value | proved |
| 4 | 63 | 53 | | not established |
| 5 | 113 | 75 | | not established |
| 6 | 160 | 64 | | not established |
| 8 | 163 | 64 | **a bookcase** | proved |
| 9 | 56 | 20 | | not established |
| 10 | 204 | 30 | | not established |
| 11 | 360 | 57 | | not established |
| 12 | 23 | 7 | | not established |
| **total** | **2,301** | | | |

Type 7 does not occur on the cartridge. The twelve counts, the 2,301 total, the 22 type-3
regions in 15 maps and the 163 type-8 regions in 64 maps are **identical to the European
release's published counts**, measured here from the USA bytes. Two readings agreeing
count-for-count on different releases is what makes "the first value is the type" safe to
state.

Type 8, bookcase: its `0x74` holds the bookcase's number, value 8 of the `0x73` is the way the
Hero is turned to read it, and the game reads a shelf from inside the box facing within about
117° of it.

## `0x74`: what the region does

Every `0x73` is followed immediately by one `0x74`, 2,301 of 2,301. A `0x74` carries a
variable number of values: 16 different counts on the cartridge.

A record **changes map** when its destination slot is a string. By the published rule that is
slot 4, and it is the only slot any record marks as a string.

| values | records | of them, a destination in slot 4 | destination names |
|---:|---:|---:|---:|
| 0 | 360 | 0 | |
| 1 | 812 | 0 | |
| 3 | 113 | 0 | |
| 4 | 45 | 0 | |
| 5 | 3 | 0 | |
| 6 | 22 | 0 | |
| 7 | 239 | 0 | |
| 8 | 2 | 0 | |
| 9 | 1 | 0 | |
| 10 | 204 | 0 | |
| 14 | 2 | 0 | |
| 15 | 58 | 0 | |
| **21** | **2** | **2** | 1 |
| **22** | **5** | **5** | 2 |
| **23** | **18** | **18** | 15 |
| **24** | **415** | **415** | 190 |
| total | 2,301 | **440** | |

The four doorway shapes carry **440** map changes, 415 of them with 24 values. Both figures
equal the published European counts, and the destination slot is a string on 440 of 440 and
on no other shape.

Slots of a doorway `0x74`:

| column | slot | meaning | status |
|---|---:|---|---|
| `destination` | 4 | the map it leads to, by map code | proved |
| `arrival_x`, `arrival_y`, `arrival_z` | 7, 8, 9 | where the party arrives in that map | proved |
| `arrival_facing` | 10 | the facing there, radians | proved |
| `tail_present` | 11 onwards | a marker and then three more positions | **not established** |
| — | 0, 1, 2, 3, 5, 6 | integers | **not established** |

Positions are in the units `.bmdj` placements use, and angles are radians with no scale.

The 1,861 `0x74` records with no destination (all the other shapes) do something other than
change map. **What they do is not established**, and no shape of theirs is named here.

## `0x72`: the other doorway form

Twenty-five values, and it is live: **978 records** on this release. The published European
counts are 106 maps that carry both forms, 315 that carry only `0x72` and 23 that carry only
the `0x74` form; this driver counts the records, not that split.

| column | slot | meaning | status |
|---|---:|---|---|
| `volume_x`, `volume_y`, `volume_z` | 0, 1, 2 | the trigger volume's centre | proved |
| — | 3, 4, 5 | width, height, depth (whole sizes) | proved |
| — | 6 | the volume's turn | proved |
| — | 7 | an integer flag, 0 or 1 | **not established** |
| `destination` | 8 | the map it leads to; the only string slot | proved |
| — | 9, 10 | two integers | **not established** |
| `arrival_x`, `arrival_y`, `arrival_z` | 11, 12, 13 | where the party arrives | proved |
| `arrival_facing` | 14 | the facing there | proved |
| tail | 15 to 24 | a marker and three more positions | **not established** |

The type map is the same on all 978 records: one string, at slot 8, everything else numeric.
That is the strongest single check on this form: a coordinate that happened to land on a string
offset would break it.

## Where the two forms meet

Both describe a doorway with a volume, a destination and an arrival, and the arrival is always
three slots past the destination in both. Where both describe one door they do not coincide:
the `0x73` trigger stands one raw unit from the `0x72` one and is one unit deeper, and the two
agree on the angle.

Two `0x72` records store `0xFFFFFFFF` where the destination goes, a doorway with no
destination (published reading, and this driver sees 976 named against 978 records).

## Evidence for this USA release

Driver: `tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1`.

| check | result |
|---|---|
| area files decoded | 1,350 (669 `.amdj`, 681 `.ambl`) |
| files refused | 0 |
| `.bmbl` files | 667 |
| start points (`0x6E`, four floats) | 667, exactly one per `.bmbl` |
| `0x73` records | 2,301, every one nine values: integer then eight floats |
| `0x73` followed by `0x74` | 2,301 of 2,301, and no `0x74` without a `0x73` |
| region type histogram | equals the published European table, all 12 counts |
| type-3 regions in maps | 22 in 15, as published |
| type-8 regions in maps | 163 in 64, as published |
| `0x74` shapes with a string slot | 4 (21, 22, 23, 24 values), always at slot 4, never two |
| map-changing `0x74` records | 440, of them 415 with 24 values |
| `0x72` records | 978, every one the published type map |
| arrival slots typed float | 440 of 440 `0x74`, 978 of 978 `0x72` |
| records marking the destination slot a string | 1,418 (440 `0x74` + 978 `0x72`) |
| doorways that name a map | 1,416 (2 `0x72` records have no destination) |

The driver exits 0 only when those shape rules hold, so a release whose bytes break one of them
fails the check instead of quietly producing a table.

## Columns for the viewer

- `link-regions.csv`: `area, source, member, index, region_type, centre_x, centre_y, centre_z,
  size_x, size_y, size_z, angle, angle_2`.
- `link-transitions.csv`: `area, source, member, index, form, shape_argc, destination,
  arrival_x, arrival_y, arrival_z, arrival_facing, tail_present`.
- `map-start-points.csv`: `area, source, member, x, y, z, facing`.

`form` says which record carried the doorway, `0x72` or `0x74`. `shape_argc` is how many values
that record held, so a reader can tell the four doorway shapes apart without assuming their
order.

## Not established

- The purpose of `0x73`'s second angle.
- The meaning of region types 0, 1, 4, 5, 6, 9, 10, 11 and 12.
- What the 1,861 `0x74` records without a destination do, and the 16 shapes they come in.
- Slots 0, 1, 2, 3, 5 and 6 of a doorway `0x74`, and slots 7, 9 and 10 of a `0x72`.
- The tail of both forms: the marker and three positions after the arrival.
- What "once-only flags" a region carries are set by.

## Reproduce

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/readers/placement/Invoke-DqixAreaScriptInventory.ps1 -RomPath <rom> -Out <dir>
```

It reads the census by header name and only those byte ranges, writes five files into `-Out`,
and exits 0 only when every check above holds.
