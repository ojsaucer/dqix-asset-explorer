# Audio page: complete audit, 2026-12-12

Probe: `DQIXAssetExplorer.exe -AudioChecks`, workspace `dqix-ws-nops2/a5bbe96f69256d97`,
build `b-7cba6c682658`. Logs `audio5.log` and `audio6.log`.

## What the page holds

```
AUDIO page: 3 archive(s), 3 stream(s), 723 sample(s), 82 bank(s), 726 row(s)
AUDIO sequences: archive 0 has 82 sequence row(s); play enabled False, MIDI enabled False
```

"Play enabled False" is read **before** a sequence is chosen. The buttons enable once a used
sequence row is selected, and sequence 0 is unused.

## Read-backs

```
play:            playing=True state=playing after 220 ms; Playing decoded stream: STRM #0 ... (8500 ms, 32728 Hz).
stop:            playing=False state=idle, stop took 24 ms; Audio stopped.
selection change: playing=False state=idle; STRM #1 ... The previous sound stopped when the selection changed.
pause:           paused=True state=paused
resume:          playing=True state=playing; Resumed at 10 ms.
export WAV:      selected.wav 1112796 bytes, 2 channel(s), 32728 Hz, 16-bit, 8.500 s
                 sha256 438f46f5f22e314df0c3f491ccccde3063663e201fff83a5d573e1f8ec083ce2
sequence play:   playing=True state=playing; Rendering Sequence 1 (bounded preview) on a worker...
sequence WAV:    sequence.wav 88931982 bytes, 1 channel(s), 32768 Hz, 16-bit, 1356.990 s
                 sha256 9dabb12c634f2a04af9af2540b0ba3d623e74009f00d0bbeca682034cb0bb3d6
                 rendered 8792 of 8809 note(s), 17 unresolved, 1 unsupported instrument, complete
sequence MIDI:   sequence.mid 73399 bytes, starts MThd, 17 track(s), 8809 note(s), 56 tempo event(s)
                 sha256 8c628a5fd4fe20bed44530e1c6b5695189831430b958a64fbd02caa0da1abbaa
native export:   NOT AVAILABLE - these archives hold no SSBR row, so there are no native bytes to export
AUDIO CHECKS: 0 problem(s)
```

## Two fixes made this turn

- **Audio exports create their folder.** All seven export methods call `PrepareDestination` before
  writing, so a folder the user types is made, or the failure says why. Proved by writing into
  `new/selected.wav`, `sequence/sequence.wav` and `midi/sequence.mid`, none of which existed.
- **A zero-byte native export no longer reports success.** It used to write 0 bytes and say
  "Exported native selected.bin (0 bytes)". Now it says the row stores no native bytes of its own.
- **The stopped sentence now reaches the line.** A second selection update used to overwrite it; the
  fact is now kept in `stoppedBySelection` and appended to whatever the line says next. Read back
  above.

## Controls

| control | state | evidence |
|---|---|---|
| archive list | works | 3 archives |
| row list | works | 726 rows: 3 streams, 723 samples |
| bank summary | works | 82 banks |
| play | exercised | playing in 220 ms |
| stop | exercised | idle in 24 ms |
| selection change while playing | exercised | idle; sentence read back |
| pause | exercised | `paused=True state=paused` |
| resume | exercised | `playing=True`, resumed at 10 ms |
| export WAV | exercised | 1,112,796 bytes, stereo, 32,728 Hz, 8.500 s, hash above; folder created |
| export native bytes | **refused, correctly** | no SSBR row in these 3 archives, so nothing to export; the refusal names the reason |
| sequence list | works | 82 rows in `bgm` archive |
| play sequence | exercised | playing; sequence 1 of 82 |
| export sequence WAV | exercised | 88,931,982 bytes, mono, 32,768 Hz, 1,356.99 s, hash above |
| export MIDI | exercised | 73,399 bytes, MThd, 17 tracks |
| live scope, shortcuts | absent | no such controls |

## Still open

- No SSBR row exists in this workspace, so the native-bytes export is proved only as a refusal. A
  workspace that holds an SSBR would prove the write.
- Sequence 0 of this archive is unused, and the page says so when Play is pressed. A user must pick a
  used row; the message names the reason, but the list does not mark used rows.
