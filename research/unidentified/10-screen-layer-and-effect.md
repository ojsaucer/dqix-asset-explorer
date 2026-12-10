# Group 10 — Screen layers and effect tables (`.lia`, `.beff`)

**Count:** 141 files, 128,272 bytes.

| Extension | Files | Bytes | First four bytes | State |
| --- | ---: | ---: | --- | --- |
| `.lia` | 38 | 80,844 | `LI5\0` (`0x4C493500`) | explained (magic and role), body undecoded |
| `.beff` | 103 | 47,428 | `0x24000000` (first word = a table size) | unexplained |

## `.lia` — screen layer definitions

**Where:** `data/ani/lay_*.gp2` (`lay_dama.gp2`, `lay_rrb.gp2`, …), one member per language
(`lay_dama_de.lia` … `lay_dama_it.lia`), plus 8 loose under `UNPACKED`.

**Evidence**

1. **A four-character magic unique to the group:** `LI5\0`, in all 38 files.
2. **A second block tag right after it:** `NDS\0` at `0x08`, then three ascending size words
   (`0x658`, `0xCE8`, `0xD28`) and a small count (`0x39` = 57). A magic, a type tag and a size
   table is a container, not a raw stream.
3. **It carries script text.** The body holds `#define LAY_`, `LAY_ITEMEQ_PRM3` and `AL3` — the
   same kind of define list as `.sadl` (group 12), inside a binary frame.
4. **The repo names the role and the gap.** `Export-Dqix2D.ps1` and `TwoDStage.cs` treat `.lia` as
   "LIA", and the tool's own detail text says: "Individual screen layer; `.lia` positioning and
   game-screen composition are not decoded."

**What it is:** the layer definition for one 2D screen or menu screen — which tiles go where.
**What it is not:** an image (no pixels), and not the same thing as the `.ncer` cell layout that
indexes tiles (group 7). It composes cells; it does not define them.

**Unlock:** `.lia` positioning is the last missing piece before the tool can show a whole screen
instead of one extracted layer at a time. 38 files, but they gate the 2D family's completeness.

## `.beff` — unexplained

**Where:** `data/effect/*.chr` packages (`b006010.beff` beside `b006010.chr`), `data/bin/btarc.nsarc`,
and one loose file. Names pair with effect ids: `em0200.beff`, `ev_feather.beff`.

**Evidence gathered**

1. First word is a table size, the same value in many files: 24 (0x24) for `em0200.beff`,
   0x24 for `em0210.beff`. After it comes a run of ascending words that look like offsets
   (`0x34`, `0x64`, `0x6C`, `0x84`, `0x88`, `0x90`, `0x9C`, `0xA8`, `0xB4`, `0x19C`).
2. The names pair with an effect model (`.chr`), and the files are small (100–600 bytes).
3. No Nitro magic, no LZ10 wrapper, no readable strings.

**What it is not:** not a model, not a texture, not a package (no `NARC`/`GPC`), and not text.

**State: unexplained.** It sits beside effect models and looks like a table of effect parameters,
but nothing in the bytes proves what the rows mean.

**The one experiment that settles it:** resolve the offset table completely. If `0x24` is the
table byte size, entry 0 must start at `0x24` and the last entry must point at a record that ends
at the file end. Then compare the records of `em0200.beff` and `em0210.beff`, which are the same
size (580 bytes) — the differing fields are the effect's own numbers.
