# Movies page: audit, 2026-12-12

Probe: `DQIXAssetExplorer.exe -MovieChecks`, workspace `dqix-ws-nops2/a5bbe96f69256d97`,
build `b-7cba6c682658`, log `movie8.log`. FFmpeg copied into the run folder from the workspace
`Runtime/tools/ffmpeg.exe`, and the app names it as shipped.

## What the page holds

```
MOVIES page: 6 movie(s); Movies: 6 movie file(s) found.
MOVIES selected: TD_nouhin_DS_form.mods; Movie: 256x192 at 12 fps, 1196 frame(s), 57 keyframe(s).
MOVIES ffmpeg: ...\v1-04-shell-bin\ffmpeg.exe (shipped with the app)
```

## Play, stop

```
MOVIES player status: Playing TD_nouhin_DS_form.mods at 12 fps with ...ffmpeg.exe (shipped with the app).
MOVIES play EXERCISED: frames shown 60 after 341 ms; Movies: playing TD_nouhin_DS_form.mods.
MOVIES frames after 1.5 s: 60; Movies: playing TD_nouhin_DS_form.mods.
MOVIES stop EXERCISED: playing=False stop took 11 ms; Movies: stopped after 63 frame(s).
```

- **Play works**: the first 60 frames appear in 341 ms and the page says what it is playing.
- **Stop is clean**: 11 ms, `playing=False`, page says `stopped after 63 frame(s)`.
- **Defect: playback stalls.** After 341 ms the count reached 60 and stayed at 60 for the next
  1.5 s, then moved to 63 by the time of the stop. A 12 fps movie should be about 18 frames further
  on. The reader thread reads 256×192 yuv420p frames from FFmpeg's pipe; the stall looks like the
  pipe waiting, not like the movie ending (the movie is 1,196 frames). **This is an open defect.**
- The movie is 99.67 s long at 12 fps = 1,196 frames, which matches the container description.

## Frame step

There is **no frame-step control** on this page. Play advances frames; nothing lets a user go one
frame at a time. Reported as absent, not as passing.

## Export

The Export button opens a Save dialog, so the probe called `DqixMovieTools.ExportMp4` — the same code
the button calls — into a folder that did not exist:

```
MOVIES export EXERCISED: Exported TD_nouhin_DS_form.mp4 (6904431 bytes, 256x192 at 12 fps) with ...ffmpeg.exe.
MOVIES export file: TD_nouhin_DS_form.mp4 6904431 bytes, sha256 070f3ab42d655c123af31bdf4f8928aad74716c02ca7aa1c97e97ba3a92f003c
MOVIES export read-back: Duration: 00:01:39.67, start: 0.000000, bitrate: 554 kb/s
MOVIES export video: mpeg4 (Simple Profile) (mp4v), yuv420p, 256x192, 553 kb/s, 12 fps
```

Size, duration, frame size, frame rate and hash are all read back, the last two by FFmpeg itself.

## Controls

| control | state | evidence |
|---|---|---|
| movie list | works | 6 movies |
| details | works | `256x192 at 12 fps, 1196 frame(s), 57 keyframe(s)` |
| play | **exercised, stalls** | 60 frames in 341 ms, then stuck at 60 |
| stop | **exercised** | `playing=False` in 11 ms; 63 frames |
| Rescan | not exercised | — |
| Export MP4 button | **not exercised** (opens a Save dialog); the export code behind it **is exercised** | 6,904,431 bytes, 1:39.67, 256×192, 12 fps |
| frame step | **absent** | nothing steps one frame |
| seek, volume, loop | **absent** | no such controls |

## Two probe lessons, recorded so they do not bite again

- `Button.PerformClick()` does nothing when the window was never shown. A headless probe must raise
  `Click` through `OnClick` by reflection. Two runs were wasted on this.
- Two `PlayMovie` buttons exist in the window. A probe must find the one inside `MoviesPage` by name,
  or it presses the other page's button and reports 0 frames.

## Native audio bytes

Recorded as **not proved in this workspace**: the three audio archives hold no SSBR row, so there are
no native bytes to export and the refusal is correct. This is not "refused by design"; the design is
not known.
