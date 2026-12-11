# Font banks: the `fi` and `fd` headers

Format spec for `data\data\pack_lv5\fi_s7.bin`, `fi_me.bin`, `fd_s7.bin` and `fd_me.bin`, written to
be read outside this C# tree. Status: proved against the shipped decoder
(`DqixFontMaskExtractor.cs`, `ParseProportional`) and measured on all four real files on 2026-12-11.
Evidence: `tests\v1-01\Probe-DqixFontHeaders.ps1`.

All multi-byte values are little-endian.

## 1. Two files, one glyph set

A font bank is a pair. The `fi` file holds the index: one record per glyph and one spacing record per
pair. The `fd` file holds one shared bit sheet of 12-row glyphs. The `fi` name selects the bank (`s7`
or `me`); the `fd` name must match it.

## 2. `fi` header (24 bytes)

| Offset | Size | Field | `s7` | `me` |
| --- | --- | --- | --- | --- |
| 0x00 | 4 | ASCII `1.1\0` | — | — |
| 0x04 | 4 | glyph count | 245 | 242 |
| 0x08 | 4 | spacing pair count | 22 | 105 |
| 0x0C | 4 | byte offset of the spacing table | 24 | 24 |
| 0x10 | 4 | byte offset of the glyph table | 112 | 444 |
| 0x14 | 4 | byte offset of the key strings | 2,072 | 2,380 |

`pairOffset` comes straight after the 24-byte header in both banks, so the spacing table starts where
the header ends.

## 3. `fd` header (16 bytes)

| Offset | Size | Field | `s7` | `me` |
| --- | --- | --- | --- | --- |
| 0x00 | 4 | ASCII `1.0\0` | — | — |
| 0x04 | 2 | sheet width in bits | 1,312 | 1,600 |
| 0x06 | 2 | glyph height in rows | 12 | 12 |
| 0x08 | 4 | byte size of the sheet | 1,968 | 2,400 |
| 0x0C | 4 | byte offset of the sheet | 16 | 16 |

The sheet starts directly after the 16-byte header in both banks.

## 4. Rules, checked on both banks

| Rule | `s7` | `me` |
| --- | --- | --- |
| `pairOffset >= 24` | 24 | 24 |
| `entries == pairOffset + pairs * 4` | 24 + 88 = 112 | 24 + 420 = 444 |
| `keys == entries + count * 8` | 112 + 1,960 = 2,072 | 444 + 1,936 = 2,380 |
| `keys <= file length` | 2,072 ≤ 3,128 | 2,380 ≤ 3,473 |
| `height == 12` | 12 | 12 |
| `widthBits % 8 == 0` | 1,312 | 1,600 |
| `size == widthBits / 8 * height` | 164 × 12 = 1,968 | 200 × 12 = 2,400 |
| `pixels + size == file length` | 16 + 1,968 = 1,984 | 16 + 2,400 = 2,416 |

The three tables do not overlap, and the key strings fill the rest of the `fi` file. The sheet fills
the rest of the `fd` file.

Measured files:

| File | bytes | SHA-256 |
| --- | --- | --- |
| `fi_s7.bin` | 3,128 | `accf0fa7b564810d87be7300371f8a2e3158277fee07f8a6981b18047d305e7f` |
| `fd_s7.bin` | 1,984 | `a56c428f23c0b297eb0e17a0ee39858e1f2507cc586a3ab7d1b80bfba986b9e6` |
| `fi_me.bin` | 3,473 | `d4801e978bd6925ecc6371c460f8aac0201eb8f59a014fe4065231eb78b9b66f` |
| `fd_me.bin` | 2,416 | `96ace349b86b5fa6799ef74cd023281fb499c41126a0fc6e358225a53333897f` |

## 5. Glyph record and spacing record

Glyph record, 8 bytes at `entries + index * 8`:

| Offset | Size | Field |
| --- | --- | --- |
| +0 | 4 | byte offset of the key string |
| +4 | 1 | glyph width in pixels, signed |
| +5 | 1 | flags; the low 6 bits are the key byte length |
| +6 | 2 | bit offset of the glyph inside its sheet row, signed |

The key at the stored offset is `flags & 63` bytes, contains no NUL, and is followed by a NUL.

Spacing record, 4 bytes at `pairOffset + index * 4`:

| Offset | Size | Field |
| --- | --- | --- |
| +0 | 1 | left glyph index |
| +1 | 1 | right glyph index |
| +2 | 1 | delta, signed |
| +3 | 1 | unread byte |

The shipped reader reads a `u16` "key" from bytes +0 and +1 as well as the two indices from the same
two bytes. Both readings fit the same bytes; the split is not proved, so keep all four bytes.

A glyph is drawn from the sheet: row `y` of the sheet, bit `bitOffset + x`, most significant bit
first. The bit is `1` where the glyph is filled. The `fd` file stores no colour.

## 6. Unproved

- The two high bits of the flags byte (`0xC0`). No glyph needs them to be read.
- The meaning of the `u16` key that shares the two spacing indices.
- The byte at spacing `+3`.
- The meaning of any key string. The decoder keeps the raw bytes and assigns no character.
- Whether the sheet width is also its display width. The sheet is read one row of `widthBits`
  pixels at a time; no other geometry is claimed.

## Where the app reads them

All four are read by the app, not only by tests. The preparation stage `fonts` runs
`DqixFontMaskExtractor.Extract` on `fi_s7.bin`, `fi_me.bin`, `fd_s7.bin`, `fd_me.bin` and
`font_lv5.gp2`, and writes `FONT_MASK_LIBRARY` (`src\DqixDesktop\Preparation\ResourceStages.cs`,
`RunFonts`). The viewer then has a `Fonts` section (`src\DqixDesktop\DqixTextureViewer.cs`, around line
1386) whose browser reads that package through `DqixFonts.cs`. This is a code path, not a run: the app
was not started for this note.

## For the port

Do not treat these files as scripts or as text. Read the two headers with the rules in section 4 and
refuse a pair that breaks one. Report the key as raw bytes. Draw a glyph only as an occupancy mask,
because the file holds no colour and no character mapping.

## What a viewer needs

A font view needs the bank name, the glyph count, the pair count and one mask per glyph. Colour and
character identity come from outside these files, so the viewer must not invent them.
