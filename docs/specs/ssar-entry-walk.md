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

## Open discrepancy against the certified table

The certified table records 15,070 notes over the same 1,900 rows (9,766 over its 1,092 distinct
records) and 6,188,127 ms of rendered duration. Today's reader gives 14,329 notes and 5,429,173 ms
by the sequence's own tempo. The gap is 741 notes and 758,954 ms, and it is the same under both walk
rules, so it does not come from the walk. The table's `length_ms` column sums to 2,193,197,103 and
holds one value of 87,037,733 ms, so that column is not a rendered duration and cannot be compared
directly. The note gap stays an open defect of the reader against that table until it is explained;
it is not hidden and the table was not edited.
