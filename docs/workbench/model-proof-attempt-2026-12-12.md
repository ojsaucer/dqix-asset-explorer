# Model control proof on the acceptance workspace, 2026-12-12

The owner asked for proof that orbit, zoom, play, pause, frame step, speed and the glTF export work on
a real model. This is what happened on the acceptance workspace.

## Workspace used

`C:\Users\johnn\Desktop\v1-acceptance\ws-clean`, build `a5bbe96f69256d97/b-251d452f2153`. It has
`Cache/ModelIndex` (8.9 MB, one `.idx` file) and a real game tree in `UNPACKED` (`chara`, `enemy`,
`effect`, `map`).

## What the check found

Run 1, workspace pointed at the build folder:

```
MODELS index 0 context(s)
MODELS loaded a model: False (no context in this workspace)
MODELS orbit EXERCISED moves the camera: False
MODELS zoom EXERCISED moves the camera: False
MODELS reset EXERCISED returns to the default view: True
MODELS wireframe EXERCISED on: True, textured after: True
MODELS background EXERCISED changes: dark to light
MODELS play EXERCISED: False, now showing pause: False
MODELS frame step: not exercised, this model has no clip frames
MODELS speed EXERCISED: False, speed now 1
MODELS glTF export: not exercised, Load a model before exporting glTF.
```

The index pass ran for about ten minutes and ended with zero contexts. The same run pointed at the
workspace root (`.../a5bbe96f69256d97`) had not finished the index pass after 280 seconds, so no line
was printed at all.

## What this means

- **The seven controls are not proven.** Orbit, zoom, play, pause, frame step, speed and the glTF
  export were not exercised on a real model. The model page is not finished, and this note must not be
  read as saying it is.
- **The index pass is the blocker.** It either finishes with no contexts or does not finish inside ten
  minutes on this workspace. My check waits 300 seconds for the index and 240 seconds for the model;
  the first is enough to get zero contexts, and not enough to prove anything when the pass is slow.
- **Nothing was changed to make the check pass.** The check reports an unproven control as unproven.

## What would move this forward

1. A build whose `Cache/ModelIndex` already lists its contexts, so the check reads an index instead of
   building one.
2. Or a run with a longer window (the check's waits are 300 s for the index and 240 s for the model),
   so a slow index pass can be told apart from an empty one.

## State of the type list

Models is the only type started. Textures and sprites, audio, movies, maps, text and tables, archives
and unknown files are not started.
