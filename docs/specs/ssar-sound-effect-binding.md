# SSAR sound-effect binding

Settled from the retail `se_norm.sdat` and `se_btl.sdat` and from
`docs/workbench/sound-effects-2026-12-11.md`. This is the format the app's `DqixSseqArchive`
already reads; the spec states what the file guarantees and how an entry is named, measured and
exported.

## Container

An SDAT lists sound archives in its INFO section. Row `i` of the sequence-archive table names a
FAT file id; a row with a blank id is an unused list row (638 across the two retail files) and is
not an archive. If the row names a FAT file, that file is an SSAR.

## SSAR layout (little endian)

| Offset | Size | Meaning |
|---:|---:|---|
| 0x00 | 4 | `SSAR` |
| 0x10 | 4 | `DATA` |
| 0x18 | 4 | absolute offset of the command area |
| 0x1C | 4 | record count |
| 0x20 | 12 × count | record table |

Record `n` at `0x20 + 12n`:

| Offset | Size | Meaning |
|---:|---:|---|
| +0 | 4 | command offset, relative to the command area; `0xFFFFFFFF` = hole |
| +4 | 2 | bank (an SBNK file id) |
| +6 | 1 | volume |
| +7 | 1 | channel priority |
| +8 | 1 | player priority |
| +9 | 1 | player |
| +10 | 2 | padding |

A record is a hole when its relative offset is `0xFFFFFFFF`, or when offset, bank and the four
bytes at +6..+9 are all zero. Holes are counted per archive and are never entries.

## Binding

- The **sequence** an entry plays is the command bytes from `commandArea + relative` to the next
  used record's start (or to the end of the table data). The bytes are read by `DqixSseq`.
- The **bank** is the record's own 16-bit bank field. It is not the SEQARC index: 47 of 1,900
  records differ, so a reader that uses the archive index gets the wrong bank on those 47.
- Two records with identical command bytes are the same sequence. The second and later
  occurrences are duplicates: they are listed, flagged `duplicate` and given `duplicate_of`, and
  they are not counted again in the distinct total. Retail counts: 1,900 used, 808 duplicates,
  1,092 distinct, 18 of the duplicates across the two families.

## Name

An SSAR stores no name. The `.sadl` files name waves, samples and sequences by index for the
player, and no join from a `#define` name to an SSAR record is proved, so no name is invented.

Every entry is named by position: `<family>/SEQARC<bank>/SE<record>` (`family` is the SDAT file
name without extension, `record` is three digits). This is stable across runs and unique.

## Length and export

The renderer converts the sequence's tick range through its tempo map, adds its 400 ms tail, and
renders 32,768 Hz mono 16-bit PCM. An export at or under 1,800,000 ms writes a complete WAV whose
statement says `(complete)`. Above the ceiling nothing is written and the refusal carries both
numbers: truncation never happens.

A record whose tick range runs to millions of ticks from one step is a reader fault, not a long
sound: the 25 retail cases all land near 8,323,072 (`0x7F0000`) ticks and are refused. A
corrected tick walk must prove its new length before those 25 are exported.

## Tests

`tests/audio/Test-DqixSoundEffectAudit.ps1` builds a synthetic SSAR (two used records, two holes)
and checks the layout above, the bank binding, the naming, the hole count and the non-SSAR
refusal, with no ROM. The file-by-file run is
`tests/audio/Invoke-DqixSoundEffectAudit.ps1`; it writes only to its output folder.
