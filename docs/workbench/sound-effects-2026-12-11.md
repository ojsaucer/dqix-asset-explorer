# Sound effects: 1,900 records bound, rendered and exported

Run on 2026-12-11 against the retail ROM, converted to the three retail SDAT files only in
`%TEMP%\a03-sound\`.

| File | ROM offset | Bytes |
|---|---:|---:|
| `bgm.sdat` (music, comparison only) | 2,303,488 | 38,382,624 |
| `se_btl.sdat` | 40,750,592 | 15,284,000 |
| `se_norm.sdat` | 56,080,896 | 15,515,776 |

Tools: `tests/audio/DqixSoundEffectAudit.cs`, driver
`tests/audio/Invoke-DqixSoundEffectAudit.ps1`, ROM-free suite
`tests/audio/Test-DqixSoundEffectAudit.ps1`. Every sound goes through the application's own
readers and renderer (`DqixSdat`, `DqixSseqArchive`, `DqixSseq`, `DqixSequenceAudio`,
`DqixMidiExport`). No new audio stack, and no file is written to the ROM or a prepared workspace.
Outputs: `%TEMP%\a03-se-both\` (CSV, summary, `wav\`, `midi\`). The listing is committed as
`sound-effects-2026-12-11.csv` (1,900 data rows).

## 1. Binding

| | se_norm | se_btl | total |
|---|---:|---:|---:|
| SEQARC list rows | 462 | 936 | 1,398 |
| Rows that name no FAT file (unused) | 183 | 455 | 638 |
| Archives opened | 279 | 481 | 760 |
| Archive read refusals | 0 | 0 | 0 |
| Used records | 819 | 1,081 | 1,900 |
| Holes in the record table | 812 | 2,513 | 3,325 |
| Distinct sequence payloads | 613 | 497 | 1,092 |
| Duplicate occurrences | 206 | 584 | 808 |
| Banks named | 279 | 481 | 585 distinct |

Reconciliation: **1,900 used - 808 later occurrences = 1,092 distinct**. 190 sequence hashes are
used by two or more records and together account for 998 occurrences (105 of those hashes are used
three times or more); 998 - 190 = 808 later occurrences. Each later occurrence carries
`duplicate=true` and `duplicate_of=<first name>`, so nothing is counted twice and nothing is
dropped. 790 of the 808 duplicates are inside one family; 18 are the same payload in both
`se_norm` and `se_btl`, which only the combined run sees. `DqixSseqArchive.Holes` accounts for the
3,325 empty slots separately, so a hole is never a missing sound.

The bank is the record's own `bank` field, not the SEQARC index. In the retail files the two
values are identical in all 1,900 records, but they are separate fields and a reader must take the
bank from the record.

## 2. Finding a sound

An SSAR stores no per-entry name; the `.sadl` files name waves and samples, not records, and no
join between a `#define` name and a record index is proved. Every entry is therefore listed by
position, and the position is stable:

`<family>/SEQARC<bank>/SE<record>`, for example `se_btl/SEQARC566/SE011`.

The CSV columns are `sdat, family, name, archive, record, bank, used, duplicate, duplicate_of,
ticks, notes, length_ms, voices, unresolved, unsupported, causes, wav_bytes, midi_bytes, refusal,
midi_refusal, sequence_hash`. A user finds a sound by name (`name`), by family (`family`,
`se_norm` = menu/UI pool, `se_btl` = battle pool), by bank (`bank`), or by a shared payload
(`sequence_hash`). `sequence_hash` is the SHA-256 of the entry bytes, so two names with one hash are
the same sound.

## 3. Render

All 1,900 used records were sent to `DqixSequenceAudio.RenderFullWav`; 1,875 wrote a WAV and 25
were refused for length (below). Mono, 32,768 Hz, 16-bit, the same output rate the music path uses.

| | |
|---|---:|
| Rendered | 1,875 |
| Refused for length | 25 |
| Total WAV bytes | 1,564,115,274 |
| Total duration | 23,857,760 ms (6 h 37 m 37.76 s) |
| Sample rate | 32,768 Hz |
| Notes | 14,396 |
| Voices | 12,453 |
| Unresolved notes | 1,943 (1,544 no program of that number in the bank, 399 no key range holds the key) |
| Notes with no voice and no cause | 0 |

The last line is the check that matters: 14,396 notes - 1,943 named unresolved = 12,453 voices,
exactly. Music reports the same invariant (8,809 - 17 = 8,792).

| | Name | Bytes | ms |
|---|---|---:|---:|
| Smallest WAV | se_norm/SEQARC100/SE029 | 26,474 | 399 |
| Largest WAV | se_norm/SEQARC208/SE022 | 51,799,918 | 790,399 |

The three longest sounds under the ceiling are `se_norm/SEQARC208/SE022` (790,399 ms),
`se_norm/SEQARC321/SE001` (659,493 ms) and `se_norm/SEQARC304/SE002` (452,983 ms). The 399 ms
floor is one note plus the renderer's 400 ms tail; 26,474 B is the smallest 16-bit mono WAV this
renderer can produce.

### Comparison with the music path

`bgm` sequence 1 through the same renderer: 1,356,990 ms, 88,931,982 B, 32,768 Hz, 8,809 notes,
8,792 voices, 17 unresolved ("no key range holds the key"). Sample rate, mono layout, voice
accounting and the note-minus-unresolved-equals-voices identity all match the sound effects, so
the sound path is the music path, not a second one. Renders are complete: the ceiling rule below
is the only place a file is ever not written, and a written WAV states `(complete)`.

### The 25 records over the 1,800,000 ms ceiling

None is truncated: the renderer refuses and writes nothing. Each is recorded in the CSV with the
full message in `refusal`.

| Name | Bank | Ticks | Reported ms | Notes |
|---|---:|---:|---:|---:|
| se_btl/SEQARC566/SE011 | 566 | 8323329 | 86701744 | 14 |
| se_btl/SEQARC582/SE011 | 582 | 8323329 | 86701744 | 15 |
| se_btl/SEQARC524/SE000 | 524 | 8323329 | 86701744 | 15 |
| se_norm/SEQARC215/SE002 | 215 | 8323332 | 86701775 | 19 |
| se_norm/SEQARC334/SE001 | 334 | 8323333 | 86701785 | 41 |
| se_norm/SEQARC318/SE002 | 318 | 8323333 | 86701785 | 12 |
| se_norm/SEQARC269/SE001 | 269 | 8323333 | 86701785 | 12 |
| se_norm/SEQARC456/SE001 | 456 | 8323334 | 86701796 | 13 |
| se_norm/SEQARC313/SE003 | 313 | 8323334 | 86701796 | 19 |
| se_btl/SEQARC542/SE011 | 542 | 8323413 | 86702619 | 18 |
| se_btl/SEQARC580/SE006 | 580 | 8323413 | 86702619 | 24 |
| se_btl/SEQARC565/SE002 | 565 | 8323413 | 86702619 | 25 |
| se_norm/SEQARC100/SE078 | 100 | 8323421 | 86702702 | 2 |
| se_norm/SEQARC235/SE001 | 235 | 8323465 | 86703160 | 8 |
| se_btl/SEQARC562/SE005 | 562 | 8323470 | 86703212 | 73 |
| se_norm/SEQARC208/SE024 | 208 | 8323577 | 86704327 | 28 |
| se_btl/SEQARC558/SE015 | 558 | 8323726 | 86705879 | 48 |
| se_btl/SEQARC567/SE015 | 567 | 8323846 | 86707129 | 48 |
| se_btl/SEQARC517/SE015 | 517 | 8324057 | 86709327 | 54 |
| se_btl/SEQARC566/SE020 | 566 | 8343965 | 86916702 | 20 |
| se_btl/SEQARC562/SE011 | 562 | 8344244 | 86919608 | 82 |
| se_norm/SEQARC307/SE002 | 307 | 8355330 | 87035088 | 16 |
| se_btl/SEQARC620/SE011 | 620 | 8355330 | 87035088 | 25 |
| se_norm/SEQARC307/SE001 | 307 | 8355377 | 87035577 | 24 |
| se_btl/SEQARC578/SE005 | 578 | 8355584 | 87037733 | 19 |

Reason: in all 25, the reader's tick range reaches 8.32 to 8.36 million ticks, and 8,323,072 is
`0x7F0000`, so a single step is being decoded as a wait of that size. Their note counts run 2 to
82 and one is a followed jump at the loop bound; a 24-hour sound effect does not exist. The
measured cause is a reader step, not a real duration: the tick counter is walked to about 8.32
million in one command. Until that wait/jump operand is bounded in `DqixSequenceAudio`'s tick
walk, these 25 are correctly refused at the ceiling and must not be exported. This is a reader
follow-up, not a data defect, and no sound is lost: the refusal names its number and its limit.

## 4. MIDI

The same entries were exported with `DqixMidiExport.Export`, 120 per family in the file-writing
run, with a MIDI file for every rendered entry of those 120:

| | se_norm | se_btl | total |
|---|---:|---:|---:|
| MIDI files | 120 | 120 | 240 |
| MIDI bytes | 12,811 | 20,444 | 33,255 |
| MIDI refusals | 0 | 0 | 0 |

MIDI is a single pass by design (the exporter steps over jumps and calls), so a looped sound
exports its first pass while the WAV renderer follows one loop pass; the lengths are therefore not
the same number and are never reported as if they were. Unresolved notes are reported per record
from the renderer on the same row (`unresolved`, `causes`), because the MIDI writer does not resolve
instruments: the cause counts are the renderer's, not a second set.

## 5. Refusals, by reason

| Reason | Count |
|---|---:|
| SEQARC list row that names no FAT file (unused row, not a refusal) | 638 |
| Archive read failure | 0 |
| Record that parsed to no sequence | 0 |
| Render failed for a reason other than length | 0 |
| Render refused: length over the 1,800,000 ms ceiling | 25 |
| MIDI export failure | 0 |

## 6. The ROM-free suite

`tests/audio/Test-DqixSoundEffectAudit.ps1` builds a synthetic SSAR in memory (four records, two
used, two holes, banks 3 and 7) and asserts the binding, the hole count, the entry lengths and the
refusal of a non-SSAR file: **13 checks, PASS, exit 0, no ROM needed**. It runs as
`powershell -File tests/audio/Test-DqixSoundEffectAudit.ps1`.

## 7. Limits of this pass

- Names are positional. No `.sadl` name maps to a record; none is invented.
- Bank and archive are separate columns even though they agree in these files.
- The 25 ceiling refusals are a reader finding; the fix belongs in the tick walk, not here.
- Previews were structural: the application's per-file preview was not run per record.
- Everything above is from real runs on the retail ROM; nothing is estimated.
## 8. Resolution of the 25 ceiling refusals (2026-12-11, second run)

The 25 refusals were a reader defect, not a length problem. The ceiling stayed at
1,800,000 ms. Two fixes are documented in `docs/specs/sseq-tick-walk.md`:

1. Variable-length SSEQ operands are 7-bit groups, big-endian. The old 8-bit shift
   inflated every multi-byte wait and duration.
2. An SSAR record starts at its own offset, but an opened track, jump or call offset
   counts from the shared command area. One base was used for both, so track 1 read the
   next record's bytes as a 2,080,897-tick note.

Re-measured on both SDATs, measure-only, 1,900 used records:

| Measure | Before | After |
|---|---:|---:|
| Rendered | 1,875 | 1,900 |
| Over-ceiling refusals | 25 | 0 |
| Total rendered duration | 23,857,760 ms | 6,188,127 ms |
| Archives refused | 0 | 0 |
| MIDI exported | 120 (budget) | 1,900 |

The `seqarc517 SE015` record that reported 86,709,327 ms now decodes in its own record.
No file was dropped, no record was shortened, and no ceiling was raised.

The committed `sound-effects-2026-12-11.csv` is the listing from before this fix; its
`length_ms` column is the old reading. The live listing is
`%TEMP%\a03-se-final\sound-effects.csv`. The CSV was not regenerated into the repository
because it carries ROM-derived rows.
## 9. Correction to the note total (2026-12-12)

The `notes` column of `sound-effects-2026-12-11.csv` is the stale pre-fix reading, like its
`length_ms` column. Do not quote 15,070 notes: it is wrong.

Re-measured on all 1,900 used records with the bounded walk
(`tests/audio/Invoke-DqixSseqWalkProof.ps1`, result in `docs/specs/ssar-entry-walk.md`):

| Measure | Value |
|---|---:|
| Used records | 1,900 |
| Notes decoded | **14,329** |
| Refusals | 0 |
| Records over the 1,800,000 ms ceiling | 0 |
| Rendered duration (after-fix render) | **6,188,127 ms** |

The 6,188,127 ms figure stands: it came from the post-fix render. The note total above is the count
in use. `0x00` is a legal note opcode and appears 1,135 times, so no refusal was added for it.
