# SSAR entry walk: entry-bounded by default

Status: measured on 2026-12-12 against the retail USA ROM's two sound archives. The default rule is
entry-bounded with followed targets. The shared-command-area walk stays a diagnostic mode and never
feeds an export.

## Rule

- Track 0 starts at the record's own offset and the walk stops at the record's boundary
  (`entry.End`), which the next used record or the end of the command area defines.
- A jump, call or track-open target is followed wherever it points, so a shared sub-sequence is still
  read. A track opened outside the record is counted in `SharedAreaTracks` and `SharedAreaNotes` as a
  diagnostic.
- A note that starts outside the record's own region is not that record's note. An invented note is
  worse than a missing one for an evidence tool.

Entry point: `DqixSseq.ReadArchiveEntry(archive, index, source)` is bounded;
`ReadArchiveEntry(archive, index, source, true)` is the diagnostic shared-area walk.

## Measurement

Driver: `tests/audio/Invoke-DqixSseqWalkProof.ps1`. It reads `se_norm.sdat` and `se_btl.sdat` from
an unpacked build, walks every used record twice, and compares with
`docs/workbench/sound-effects-2026-12-11.csv`.

Command:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\audio\Invoke-DqixSseqWalkProof.ps1 -Sound <UNPACKED>\data\data\sound -Out %TEMP%\dqix-sseq-walk
```

| Measure | Entry-bounded | Shared-area |
| --- | --- | --- |
| Used records walked | 1,900 | 1,900 |
| Notes decoded | 14,329 | 14,329 |
| Ticks to milliseconds | 5,429,173 | 5,429,173 |
| Records with no notes | 22 | 22 |
| Refusals | 0 | 0 |
| Shared-area tracks opened | 0 | 0 |

- Both rules give the same result on all 1,900 retail records. No retail SE archive opens a track
  outside its record, so the shared-area walk adds no note on this corpus.
- Entry-bounded therefore drops no note that the shared walk keeps: the difference is 0 notes and
  0 ms over 1,900 records.
- The 1,800,000 ms ceiling is unchanged and no record exceeds it.

## Reconciliation of the totals

The committed `docs/workbench/sound-effects-2026-12-11.csv` is the listing from *before* the
2026-12-11 tick-walk fix; its own work note says so. Its `length_ms` column sums to 2,193,197,103
with one value of 87,037,733 ms, and its `notes` column sums to 15,070. Both are the old reading:
one 8-bit operand shift and one base for the record start and the shared command area.

- **15,070 notes was wrong.** It came from the stale listing, not from the fixed reader.
- **The correct note total is 14,329**, measured today on all 1,900 used records under both rules.
- **6,188,127 ms stays correct as a rendered-duration figure**, because it was re-measured after the
  fix by the audit's own render (1,900 records, 0 over the ceiling). It is not a sum of `length_ms`.
- Today's tick-to-millisecond conversion gives 5,429,173 ms for the same records. That figure is a
  tempo-derived length and differs from the rendered length, which includes sample release tails. It
  is not used for any claim.

So the committed table must not be quoted for note counts or durations. The number in use is the one
measured here: 1,900 used records, 14,329 notes, 0 refusals, 0 over the 1,800,000 ms ceiling.

## Opcode `0x00`

`0x00` appears 1,135 times as a command in the 1,900 used retail records. It decodes as a note event:
key 0, velocity from the next byte, then a variable-length duration. It is read, not refused, and no
refusal was added. The three `0` notes in the synthetic pool of `Test-DqixAudioBrowser.ps1` are that
same note event on bytes inside the fixture's last record, not a decoder fault.
