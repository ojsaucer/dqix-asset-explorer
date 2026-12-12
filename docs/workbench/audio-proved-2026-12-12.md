# Audio page: controls, playback, export, 2026-12-12

Probe: `DQIXAssetExplorer.exe -AudioChecks`, workspace
`dqix-ws-nops2/a5bbe96f69256d97`, build `b-7cba6c682658`, log `audio3.log`.

## What the page holds

```
AUDIO page: 3 archive(s), 3 stream(s), 723 sample(s), 82 bank(s), 726 row(s)
```

## Read-backs

```
AUDIO selected: row 0 of 726 - STRM #0: PCM8, 32728 Hz, 2 channel(s), 278188 sample(s), 8.5 s, one-shot
AUDIO play EXERCISED: playing=True state=playing after 237 ms;
  Playing decoded stream: STRM #0 ... (8500 ms, 32728 Hz).
AUDIO stop EXERCISED: playing=False state=idle stop took 25 ms; Audio stopped.
AUDIO selection change while playing EXERCISED: playing=False state=idle;
  STRM #1: ... 163.5 s, one-shot
AUDIO export EXERCISED: Exported selected.wav (1112796 bytes).
AUDIO export file: selected.wav 1112796 bytes, 2 channel(s), 32728 Hz, 16-bit, 8.500 s
AUDIO export hash: 438f46f5f22e314df0c3f491ccccde3063663e201fff83a5d573e1f8ec083ce2
AUDIO CHECKS: 0 problem(s)
```

- **Play** starts in 237 ms and the page says `Playing decoded stream: … (8500 ms, 32728 Hz)`.
- **Stop** leaves `playing=False state=idle` and says `Audio stopped.` No hang: the window answered in
  25 ms and the run finished.
- **A selection change while playing** leaves `playing=False state=idle`. No worker kept running.
- **Export** writes a 16-bit stereo 32,728 Hz WAV, 1,112,796 bytes, 8.500 s. The export is 16-bit even
  though the source stream is PCM8: the page decodes to a standard WAV, and the status says so.

## The page's own words

| action | status line |
|---|---|
| select a row | the row's label, e.g. `STRM #0: PCM8, 32728 Hz, 2 channel(s), 278188 sample(s), 8.5 s, one-shot` |
| play | `Playing decoded stream: … (8500 ms, 32728 Hz).` |
| stop | `Audio stopped.` |
| selection change while playing | the new row's label only. I added a sentence that says the previous sound stopped; it did not appear in the read-back, because something later overwrote the line. **Set in code, not observed.** |
| export | `Exported selected.wav (1112796 bytes).` |

## Controls

| control | state | evidence |
|---|---|---|
| archive list | works | 3 archives |
| row list (streams, samples, raw) | works | 726 rows: 3 streams, 723 samples |
| bank summary | works | 82 banks |
| play | **exercised** | playing in 237 ms |
| pause / resume | not exercised | — |
| stop | **exercised** | idle in 25 ms |
| selection change while playing | **exercised** | idle, no worker left |
| export WAV | **exercised** | 1,112,796 bytes, stereo, 32,728 Hz, 8.500 s, hash above |
| export native bytes | not exercised | — |
| sequence list, play sequence, export sequence WAV, export MIDI | present, not exercised | sequences live in the same page; no sequence was opened this turn |
| live scope, keyboard shortcuts | **absent** | no such controls |

## Open

- The "previous sound stopped" sentence is not visible in the read-back. Small defect: find what
  writes the status line after a selection change.
- `ExportSelectedWavTo` still refuses a folder that does not exist (`DqixExportRules.RequireNewFile`
  and a plain `File.WriteAllBytes`). The probe made its own folder. A user who types a new folder path
  will be refused; the texture and sprite exports now create the folder. This one does not.
