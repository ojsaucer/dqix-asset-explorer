# Models: first open after the cache bump, 2026-12-12

## What was done

With the owner's approval, three cache folders were removed from
`dqix-ws-nops2/.../b-7cba6c682658/VIEWER_USER_DATA/model-cache`: those holding `eb0000.nsbmd`,
`eb0010.nsbmd` and `eb0100.nsbmd`. The page then opened them again and the probe timed each open.

## The numbers

| model | time | what it was |
|---|---|---|
| `eb0000.nsbmd` | **1,062 ms** | first open with no cache, which converts and parses the model |
| `eb0000.nsbmd` again | 1,172 ms | second open of the same file, cache present |
| `eb0010.nsbmd` | **5,000 ms** | first open with no cache |

A third first-open number for `eb0100.nsbmd` was **not** measured: the probe stops as soon as it finds
a model that is skinned and moving, and `eb0010` was that model. `eb0100`'s cache folder was deleted,
and it rebuilds on the next open.

An earlier run of the same probe, with the same folders deleted, timed `eb0000` at 704 ms, so the
same first open ranged 0.7 to 1.1 s across two runs.

## What this means for a user

After the cache version bump, a model that is not in the cache costs about **1 s** to open when it is
a small model with few shapes, and about **5 s** for a model with more shapes and animations. A model
already in the cache opens in about the same second. The whole `-ControlChecks` run, index included,
stayed inside its usual 4.5-minute window.

## Probe corrections in this turn

- One `EXPORT CHECKS: start` line had been added to four probe branches by a broad text replace. It is
  now only in the export checks branch, so other probes no longer print a line about export checks.
- The skinned-and-moving search no longer prints "none" after it has found the file.

## Still one workspace deep

One workspace (`dqix-ws-nops2`, build `b-7cba6c682658`), three files, two of them timed. Textures and
sprites are not started.
