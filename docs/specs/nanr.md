# NANR (NBAN) cell animation bank

Format spec for sprite cell animations: which cell is shown on each frame. Status: **structure measured
on two retail files; semantics not proved.** The app has no reader for this format, so nothing below
comes from a decode. Read it as a layout note for the port, not as a verified decoder.

## 1. Header

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | Bytes `RNAN`, which is `NANR` in reverse order (as `RECN` is for `NCER`). |
| 0x04 | 2 | `0xFEFF`. |
| 0x06 | 2 | Version, `0x0100`. |
| 0x08 | 4 | File size. Equals the real length. |
| 0x0C | 2 | Header size, `0x10`. |
| 0x0E | 2 | Section count. `3` in both files. |

Sections follow the 16-byte header, each with a 4-byte stamp and a u32 size, and are chained in order.
The stamps are stored reversed: bytes `KNBA` are the animation bank `ABNK`; `LBAL` (labels) and
`TXEU` (names) read the same both ways.

## 2. ABNK, as the bytes show

Both files carry one animation bank of 60 bytes, with a label count of 1 and a label table offset of
`0x28` from the bank start. Inside the bank, three u32 values appear at +8, +0x0C and +0x10 and behave
like offsets from the bank start (`0x18`, `0x28`, `0x30` in both files). After them the bank holds a
short record that starts with `01 00 00 00 00 00` and later a `0x00EF` value and a `0xCCCC` padding
pattern.

What can be said without a decoder:

- The bank is one animation, not a list of them, in these two files.
- The label section names the animation: `cursor` in `tmap_field_obj.NANR`, `CellAnime0` in
  `tmap_ufix_obj.NANR`.
- The same three counters (`1`, `1`) appear at the same offsets in both files, so they are likely a
  frame count and a track count, but no reader proves which is which.

## 3. Measured cases

| File | Size | SHA-256 | Sections | Label |
| --- | --- | --- | --- | --- |
| `data\ani\tmap_field_obj.NANR` | 107 | `a0530b5cccf5bd45e2de333ec16f6d1eade318ecc5df5ef3291b75dcad48530c` | ABNK 60, LBAL 19, TXEU 12 | `cursor` |
| `data\ani\tmap_ufix_obj.NANR` | 111 | `30249884bd91f10bc9d4e13e7b1495f09991b6f488405a0cdbb61cfb402d10ca` | ABNK 60, LBAL 23, TXEU 12 | `CellAnime0` |

Header of the first, 0x00-0x1F:
`52 4e 41 4e ff fe 00 01 6b 00 00 00 10 00 03 00 4b 4e 42 41 3c 00 00 00 01 00 01 00 18 00 00 00`.

Both files differ by one byte inside the animation record (`0xEF BE 06 00` against `0xEF BE 00 00`), so
the format is not proven by two samples that are nearly the same.

## 4. What would prove it

A reader that turns one bank into a list of (frame, cell) steps, checked against a cell bank (`ncer.md`)
and against the game's own drawing. Until then the port must treat the record as unknown and keep the
raw bytes.

## 5. Unproved

- Every field inside `ABNK` except its size and section stamps.
- Whether an `ABNK` can hold more than one animation, and how the three offsets are used.
- Frame rate, looping and playback.

## For the port

Do not decode this format yet. Preserve `ABNK`, `LBAL` and `TXEU` as opaque regions and keep the label,
so a later reader can be written against real files. The app currently does not read NANR at all.
