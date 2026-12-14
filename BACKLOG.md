# Backlog

Open work that no agent has closed. One line per item, with the owner and what would prove it done.
This file is a record, not a plan: an item leaves only when its proof exists.

## Movies (Agent 2, resource engineering)

1. **Sound is a named limit.** No path reads a movie's audio: the container walk does not skip audio
   blocks, the exporter passes `-an`, and the player maps video only. All six retail movies are silent.
   Done when a synthetic or retail MODS file with audio is either refused by name at the reader or
   handled end to end, and a suite proves it.
2. **Player proved on one movie only.** `-MovieProbe` was run on `xenlon_OP_A.mods`. The other five were
   exported and decoded, not played. Done when each of the six paints frames in a headless run.
3. **Windowed acceptance is not run.** The Movies page, Play, Stop and Export were not clicked. Agent 4
   owns this run.
4. **Colour is unproved.** `DqixMoviePlayer` applies the YCgCo inverse to FFmpeg's `yuv420p` output. No
   frame was compared with the game's picture, and FFmpeg may already have converted the colour space.
   Done when one frame of one movie is compared with a captured game frame, or the double conversion is
   ruled out.
5. **Picture fidelity is unproved.** The MP4 is a `-q:v 3` re-encode. No MP4 frame was compared with the
   source's own decoded frame beyond having the same count and timing.

## Carried from other records

- `docs/release/STATUS.md` "Open tasks" holds the cross-category items; they are not repeated here.
- `docs/workbench/post-release-backlog.md` holds the older workbench list.
