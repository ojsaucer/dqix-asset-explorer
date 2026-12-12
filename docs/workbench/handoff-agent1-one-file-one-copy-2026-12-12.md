# Handoff to Agent 1: one file, one copy

From Agent 3 (Desktop Experience), 2026-12-12. Owner asked that this be said plainly.

## The problem

Two copies of the same source, where the build silently uses one, cost Agent 3 a day of work.

- `DqixTextureViewer.cs` exists at the repository root and at `src/DqixDesktop/DqixTextureViewer.cs`.
- **The build compiles the `src/DqixDesktop` copy.**
- On 2026-12-12 every export fix went into the root copy. The export kept writing nothing, with no
  error, because the code that ran was never touched.

`DqixModelResources.cs` has the same shape and caught the same trap earlier the same day.

## What to do

Pick one of these and record the choice:

1. Delete the copy the build does not use.
2. Make the root file a pointer to the compiled copy, with a header comment that says so.
3. Keep both, but add a build step that fails when they differ, so the trap cannot be silent again.

## The drift figure is not drift

`Test-DqixHelperDrift.ps1` reports:

```
FAIL: DqixTextureViewer.cs drifted: ... now 2294 differing line(s) in 107 hunk(s), reviewed 2020 in 86
```

That number is **the two copies disagreeing**, not a helper changing behind its record. The record is
stale because the two files have moved apart. It should say that, and it should not be read as
unexplained drift. The reviewed difference needs refreshing when the copies are settled by the choice
above.

Agent 3 will not edit `DqixTextureViewer.cs` further without telling Agent 1 first.

## P1 for Agent 1: movie playback is not paced (2026-12-12)

The decoder gives 1,196 frames in 0.93 s and the player shows all of them in about 2 s. At 12 fps a
4-second window should show about 48 frames. A 99.67-second movie plays through in two seconds. On top
of that, the player still says `playing=True` after the last frame. Details and numbers:
`docs/workbench/movies-stall-ruling-2026-12-12.md`.
