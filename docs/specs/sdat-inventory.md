# SDAT inventory: the audio population, measured

Reader: `tests/readers/coverage/Invoke-DqixSdatInventory.ps1`. It parses each `.sdat` with the
application's own reader (`DqixSdat.Read`) and counts the INFO lists and the wave archives. It does
not decode or render audio; the app already does that.
Measured 2026-12-12 on the USA release, ROM SHA-256 `a5bbe96f…59b32`.

## Why this file exists

The census lists **3 `audio` rows** and **4 `sound-defines` rows** and does not open SDAT. So the
audio population was invisible: three files stood for the whole soundtrack. It is not three.

## Counts

| file | bytes | sequences | sequence archives | banks | wave archives | samples | streams |
|---|---|---|---|---|---|---|---|
| `bgm.sdat` | 38,382,624 | **82** | 0 | 82 | 59 | **723** | 3 |
| `se_btl.sdat` | 15,284,000 | 0 | **936** | 936 | 5 | **835** | 0 |
| `se_norm.sdat` | 15,515,776 | 0 | **462** | 462 | 3 | **543** | 0 |
| **total** | 69,182,400 | **82** | **1,398** | **1,480** | **67** | **2,101** | **3** |

**5,131 entries** in total, added to the capability matrix as family `audio-entry`.

The `.sadl` define files are a second, independent count of the same content:

| file | lines | `#define` | prefixes |
|---|---|---|---|
| `bgm.sadl` | 259 | 258 | BANK 60, BG 48, GRP 64, ME 19, PLAYER 8, WAVE 59 |
| `se_btl.sadl` | 2,535 | 2,534 | EN 116, GRP 481, PLAYER 5, SE 1,081, SEQ 481, SP 364, SY 1, WAVE 5 |
| `se_norm.sadl` | 1,666 | 1,665 | GRP 279, PLAYER 6, SE 819, SEQ 279, SP 271, SR 7, SY 1, WAVE 3 |
| `sound_data.sadl` | 8 | 0 | an include list of the three above |
| **total** | 4,468 | **4,457** | |

Cross-check: `se_btl.sadl` names **1,081** `SE` entries, and the sound-effect audit used **1,081**
records of `se_btl.sdat`. Two independent readers agree on that number.

## The 17 unresolved notes: a limit of the data, not our reader

Music sequence 1 renders 8,809 notes; **17** do not resolve because "no key range holds the key".

`Invoke-DqixKeyRangeGaps.ps1` checks the bank that sequence 1 uses (bank entry 1):

- **20 programs, all 20 read, 0 unsupported record types.**
- **4 programs leave keys empty**: program 0 has **88** keys with no definition, program 19 has
  **103**, program 21 has **122**, program 22 has **124**. Summed over the four: **437 empty keys**.
- No note failed for a missing sample, an empty wave slot or an undecodable sample.

So the notes fall into key gaps that **the bank itself declares**. The DS would render silence there
too. This is a property of the instrument data, not a gap in our bank reading, and nothing is
patched to hide it.

## The 1,075,884 ms sequence: also the data

Music sequence 1 is **17.9 minutes** long at 32,768 Hz mono 16-bit, which is **70,509,440 bytes**.
That is arithmetic on real values, not a defect: the export ceiling exists, reports itself, and
refuses instead of cutting. The ceiling is **not** raised to hide the length.

## What stays open

- The 5,131 entries are counted as list entries. The record layout inside a bank is read (the
  render proves it), but a bank's instrument *meaning* is not exported anywhere.
- The census still sees 3 audio rows. This spec is the count of record; the census needs an SDAT
  reader or the audio family stays under-counted by 5,131.
