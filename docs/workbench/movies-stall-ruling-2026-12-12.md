# Movies: the stall ruling, 2026-12-12

Probe: `DQIXAssetExplorer.exe -MoviePace`, log `pace4.log`.

## The ruling

The "stall at 60 frames" was **my harness, twice over**, and behind it sits a real defect that is the
opposite of a stall.

### 1. Harness fault: `Pump(ms, ...)` returns as soon as the condition holds

`Pump(500, delegate { return true; })` returned in **0 to 1 ms**. My sampling loop never waited, so
every "frames after 1.5 s" number was a reading at the same instant. Two runs reported a stall that
did not exist. A timed sample must use `Thread.Sleep`.

### 2. Measured with a real 500 ms wait

```
PACE pipe: 1196 frame(s) in 0.93 s (1288.6 fps); container says 12 fps at 256x192
PACE player  510 ms: frames=309  playing=True
PACE player 1025 ms: frames=733  playing=True
PACE player 1528 ms: frames=1154 playing=True
PACE player 2031 ms: frames=1196 playing=True
PACE player 2535 ms: frames=1196 playing=True
PACE player 4063 ms: frames=1196 playing=True
PACE player stop: playing=False in 1 ms
PACE expected: 12 fps means 4 s shows about 48 frames
```

The decoder produces the whole movie, 1,196 frames, in **0.93 s**. The player shows all 1,196 frames
in about **2 s**. At 12 fps, 4 s should show about **48** frames.

**So playback is not paced at all.** A 99.67-second movie plays through in two seconds, far too fast
to watch. That is a **P1 defect** for Agent 1, and it is the reverse of a stall.

### 3. Second finding, small

After the last frame the player still reports `playing=True` until Stop is pressed, because the child
process ends but the flag is not cleared.

## Where the reader stops

It does not stop. It reads every frame as fast as the pipe gives them. Nothing throttles the reader to
the container's 12 fps.

## What Agent 1 needs

1. Pace the reader to `movie.Fps`: a frame is presented every 1/fps seconds, or the reader blocks
   when it is ahead of the clock. The frame timer is already set to `1000 / fps`; the reader is what
   ignores it.
2. Clear `playing` when the child process exits, and say `end of movie` in the status line.

## Probe rules added

- `Pump(ms, condition)` is a wait **for** a condition, never a timed sample. Use `Thread.Sleep` for
  elapsed time.
- `Button.PerformClick()` does nothing in a window that was never shown. Raise `Click` by reflection.
- Two `PlayMovie` buttons exist; take the one inside `MoviesPage`.
- A leftover probe window holds `DQIXAssetExplorer.exe` open. `taskkill /IM DQIXAssetExplorer.exe /F`
  before a build, or the copy step fails with MSB3027.
