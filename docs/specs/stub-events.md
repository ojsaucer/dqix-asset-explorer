# Event scripts (SB2)

Format note for event scripts. Status: **container and header measured; the command stream is not
decoded.** The app has no reader for this format, so this is a layout note, not a decoder.

## 1. Where a script lives

Event archives are `GPC2` containers under `data\event\` and `data\event_lv5\`. One archive is one
event:

| Member | Content |
| --- | --- |
| `ev01130.stb` | the script, stamp `SB2\0` |
| `ev01130_en.bin`, `_fr.bin`, `_de.bin`, `_it.bin`, `_es.bin` | the text of that event, one per language |

The `.bin` members carry the same count/offset/length header as the script tables: the English member
of the measured event reads `03 00 00 00 40 00 00 00 89 00 00 00 02 00 00 00`. Whether those three
entries decode as instructions was **not** tested; the visible strings are plain ASCII. An earlier
version of this note called them "text with a small header", which overstated what was checked.

## 2. SB2 header (as the bytes show)

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | `SB2\0`. |
| 0x04 | 4 | Word, `0x1500` in the measured file. |
| 0x08 | 4 | Offset, `0x58` in the measured file. |
| 0x0C | 4 | Count or size, `0x40` in the measured file. |
| 0x10 | 4 | Small count, `3` in the measured file. |
| 0x14 | up to 0x40 | Zero fill in the measured file. |

The rest of the file is the script. It is not a Nitro container: there is no byte-order mark and no
section table.

## 3. Measured case

`ev01130.gp2` (six members), script `ev01130.stb`:

| Measure | Value |
| --- | --- |
| decoded size | 9,928 bytes |
| SHA-256 | `29fa8069d9fb44d04cc735b2bf66de7bb70b0e9f150df41aa9accafbb6e1108d` |
| header 0x00-0x3F | `53 42 32 00 00 15 00 00 58 00 00 00 40 00 00 00 03 00 00 00`, then zeros |
| language members | 5 (`en`, `fr`, `de`, `it`, `es`) |

The English text member is 208 bytes and starts with `03 00 00 00 40 00 00 00 89 00 00 00 02 00 00 00`,
then a control table and the strings. A visible string is `<ALL_RECOVER=1,1,999`, so the text is
plain ASCII inside a small container.

## 4. What would prove it

A disassembly of one script that is also seen to run in the game, or a published opcode list with a
checksum. Until one exists, no opcode is named here.

## 5. Unproved

- The meaning of every header word after the stamp.
- The opcode set, the operand widths and the jump targets.
- How the language member is linked to a text command in the script.

## For the port

Keep `.stb` bytes opaque and store the `SB2` header fields as they are. Read the language members as
text, because their strings are usable today. The app does not read event scripts at all.
