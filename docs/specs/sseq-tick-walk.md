# SSEQ tick walk: variable-length values and the SSAR base (COV-07)

Status: fixed in `DqixAudioInventory.cs` on branch `v1/03-census`. Two defects made 25
sound effects run past the export ceiling. Both were in the reader, not in the ceiling.
The 1,800,000 ms ceiling is unchanged.

## 1. Variable-length values are 7 bits per byte, big-endian

An SSEQ operand with the high bit set continues into the next byte. The value is built
from 7-bit groups:

```
value = 0
loop: b = next byte
      value = (value << 7) | (b & 0x7F)
      if (b & 0x80) == 0: done
```

The old code shifted by 8 and masked only the low byte, so a two-byte value such as
`81 02` became 33,026 instead of 258. The tick range of many sequences was therefore far
too large. The reader now throws when a value would need more than four bytes (above
`0x0FFFFFFF`), which is the format limit.

## 2. An SSAR record starts at its own offset, but its track offsets count from the command area

`DqixSseq.Parse` had one base for two different things: where track 0 begins, and where an
opened track, jump or call offset counts from. For a standalone SSEQ both are the DATA
offset, so nothing was wrong. For an SSAR record they differ:

- track 0 begins at the record's own start;
- a `0x93`/`0x94`/`0x95` target counts from the shared command area start
  (`DqixSseqArchive.CommandOffset`).

With one base, track 1 of `se_btl` SEQARC524 SE000 started 16 bytes late and read the
next record's bytes as `7F 3D FF 81 01` — a note whose three-byte duration decoded to
2,080,897 ticks (36 s at 120 BPM). The parser now takes `startBase` and `dataBase`
separately; a standalone file passes the same value for both.

## 3. Measured effect

Whole-corpus audit (`tests/audio/Invoke-DqixSoundEffectAudit.ps1` equivalent, both SDATs,
1,900 used records, measure-only, no WAV written):

| Measure | Before | After |
|---|---:|---:|
| Used records | 1,900 | 1,900 |
| Rendered | 1,875 | 1,900 |
| Over-ceiling refusals | 25 | 0 |
| Total rendered duration | 23,857,760 ms | 6,188,127 ms |
| Archives refused | 0 | 0 |
| Holes | 3,325 | 3,325 |
| Distinct sequences | 1,092 | 1,092 |

The same record now decodes as 3 ticks / 4 events / 2 notes (SEQARC542 SE005 is unchanged
at 3 ticks). No record was dropped, and no ceiling was raised.

## 4. Test change

`Test-DqixSseqRender.ps1` built its long synthetic wait as `80 81 80 20`, which only
exceeds the ceiling under the old 8-bit reading. The wait is now written in the documented
7-bit form `80 84 80 00` = 65,536 ticks. Three such waits plus the note durations give
196,752 ticks = 2,049,500 ms at 120 BPM, so the test still proves a sequence longer than
1,800,000 ms and the refusal path, and stays inside the reader's per-track tick budget.
The assertion is unchanged: 40/40 checks pass.

## 5. ROM-free check

`Test-DqixSseqRender.ps1` passes 40/40 (tracks, notes, call/return, jump loop, tempo,
instrument switch, unsupported program counted, preview and export caps).
`tests/audio/Test-DqixSoundEffectAudit.ps1` passes 13/13 (binding, holes, banks, the
refusal of a non-SSAR file). It does not exercise the tick walk; the ROM run above does.
