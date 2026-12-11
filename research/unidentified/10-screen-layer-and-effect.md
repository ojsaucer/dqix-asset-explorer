# Group 10 — Screen layers and effect tables (`.lia`, `.beff`)

**Count:** 141 files, 128,272 bytes.

| Extension | Files | Bytes | First four bytes | State |
| --- | ---: | ---: | --- | --- |
| `.lia` | 38 | 80,844 | `LI5\0` (`0x4C493500`) | named (magic, blocks, role); body undecoded |
| `.beff` | 103 | 47,428 | `0x24000000` (the word `36`) | **unexplained**; structure partly measured |

## `.lia` — screen layer definitions

**Where:** `data/ani/lay_*.gp2` (`lay_dama.gp2`, `lay_rrb.gp2`, …), one member per language
(`lay_dama_de.lia` … `lay_dama_it.lia`), plus 8 loose under `UNPACKED`.

**Evidence**

1. **A four-character magic unique to the group:** `LI5\0`, in all 38 files.
2. **A second block tag right after it:** `NDS\0` at `0x08`, then three ascending size words
   (`0x658`, `0xCE8`, `0xD28`) and a small count (`0x39` = 57).
3. **It carries script text.** The body holds `#define LAY_`, `LAY_ITEMEQ_PRM3` and `AL3` — the same
   kind of define list as `.sadl` (group 13), inside a binary frame.
4. **The repo names the role and the gap.** `Export-Dqix2D.ps1` and `TwoDStage.cs` treat `.lia` as
   "LIA", and the tool's own detail text says: "Individual screen layer; `.lia` positioning and
   game-screen composition are not decoded."

**What it is:** the layer definition for one 2D screen — which cells go where.
**What it is not:** an image, and not the cell layout itself (that is `.ncer`, group 7). It composes
cells; it does not define them.

**Unlock:** `.lia` positioning is the last missing piece before the tool can show a whole screen
instead of one extracted layer at a time. 38 files, but they gate the 2D family's completeness.

## `.beff` — experiment run, still unexplained

**Where:** `data/effect/*.chr` packages (`b006010.beff` beside `b006010.chr`), `data/bin/btarc.nsarc`,
and one loose file. Names pair with effect ids: `em0200.beff`, `ev_feather.beff`.

### The experiment

I was asked to resolve the offset table at `0x24` and check that the last entry reaches the file end.

**Result: the table is at `0x04`, and `0x24` is its size in bytes.** All 103 files open with the word
`36`. The 36 bytes after it are nine `u32` values, ascending and inside the file — so the table holds
nine offsets, and it ends at `0x28`, not `0x24`. After the table come three more words (in
`em0200.beff`: `412`, `1`, `6`), and the first offset in the table is `52`, i.e. the table end plus
12.

The last offset is `180` in a 580-byte file, so the flat "each offset points at a record that runs to
the next offset, and the last runs to the end" reading fails. The offsets point at nested offset
lists (the data at offset 52 is itself a run of ascending offsets `200`, `208`, `216`, …), and the
region from `412` to the file end is plain IEEE floats: `1.0` (`0x3F800000`) repeats dozens of times,
next to `0.577…`, `6.0`, `2.0`.

**The two 580-byte files do differ**: `em0200.beff` and `em0210.beff` share the whole table and
every float, which is what you would expect of two effect types with identical parameters.

### What is now known, and what is not

- Known: `0x00` = table size in bytes (36 in all 103 files); nine offsets follow, ascending, inside
  the file; `0x28` holds a byte offset into a float region; the body is offset lists plus float
  parameters; there is no image, no `NARC`, no `LZ10` wrapper and no readable text.
- Not known: what the nine offsets mean, what the floats parameterise, and whether the record count
  is fixed at nine for a reason.
- Not claimed: that this is an "effect parameter table". It sits beside effect models and holds
  floats, which is consistent with that, and consistency is not proof.

### The second experiment: the nine offsets as section starts

I treated the nine offsets as section starts, measured every section, and diffed two files of
different size.

**Result 1: there are only 14 distinct header groups in 103 files**, and 79 of them share one header
(`52,100,108,132,136,144,156,168,180 | 456`). So the nine offsets are a fixed layout, not per-effect
data.

**Result 2: sections 0…6 sit at fixed positions and do not move between files.** In
`b006020.beff` (456 bytes) and `ev_feather.beff` (416 bytes) the first seven offsets are identical
(`52, 100, 108, 132, 136, 144, 156`); only the last two move (`168 → 164`, `180 → 172`).

**Result 3: each section has its own shape.** Measured on `b006020.beff`:

| Section | Bytes | Content |
| --- | ---: | --- |
| s0 `[52,100)` | 48 | three ascending offsets `200, 208, 216` — into the tail |
| s1 `[100,108)` | 8 | one offset `272`, then `0x00010001` |
| s2 `[108,132)` | 24 | offsets `280, 288, 296` |
| s3 `[132,136)` | 4 | one word, `12850` (`0x3232`) |
| s4 `[136,144)` | 8 | `40`, then `0x00010000` |
| s5 `[144,156)` | 12 | `320, 328, 769` |
| s6 `[156,168)` | 12 | `352, 368, 513` |
| s7 `[168,180)` | 12 | `0, 400, 2` |
| s8 `[180,456)` | 276 | offsets `424, 432, 440`, then 8-byte `(u32 id, float value)` pairs |

**Result 4: the tail record shape is `(u32, float)`.** At `180` the bytes read `90 01 00 00`
(`400`), `98 01 00 00` (`408`), `01 01 01 01`, then `01 00 00 00 | 00 00 80 3f` repeated: an id of
`1` beside a float `1.0` (`0x3F800000`), then further `1.0`s and zeros. So the tail is a list of id
and value pairs, and the sections above it hold the offsets that reach them.

**State: unexplained.** The structure is now mapped — 52-byte header, seven fixed tables, a tail of
`(u32 id, float value)` pairs — but what the ids index is not decoded, and neither is why the layout
is fixed at nine sections. The one experiment left: read `s8`'s pairs as (parameter id, value) and
compare them with the `.chr` model beside the file. If the ids match the model's own material or
bone indices, the ids are a model join; if they are dense from 1, they are a fixed parameter list.

## The one experiment left for `.beff`

The earlier note stands: follow one offset chain to its end and print the float block beside the
effect model it names. If the nine entries map one-to-one onto the `.chr` package's own members, the
table is an index; if not, the nine is a fixed parameter slot list and the names come from somewhere
else.
