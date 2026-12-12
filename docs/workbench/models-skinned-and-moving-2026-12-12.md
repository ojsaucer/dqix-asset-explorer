# Models: one file that is skinned and moving, 2026-12-12

## The file

The probe opens clip-carrying models and tests two conditions: the preview has a per-vertex skin
table (`CanPlay`), and the exported animation has a channel that is not scale. Cap: 40 models,
with a count of what it tried.

```
MODELS clip 1: scale skinned (03b85e4c...)
MODELS clip 2: translation scale skinned (6468a4b9...)
MODELS skinned and moving: ...\clip-2\eb0010.gltf channels translation scale (tried 2 model(s), 2 with a skin table)
CONTROL CHECKS: 0 problem(s)
```

The file is **`eb0010.gltf`**, from container `data\bin\btarc.nsarc`, the second clip-carrying model
tried.

## Read back from the file

| item | value |
|---|---|
| meshes | 7, every one with `JOINTS_0` and `WEIGHTS_0` |
| materials | 7 |
| skins | 1 |
| joints | 9, all named |
| joint names | `out, a1_flash1, c1_flash3, d1_line1, e1_line2, f1_flash4, g1_ring01, h1_ring02, zure` |
| animation | `eb0010`, 8 channels: 7 scale, 1 translation |
| weight sum per vertex | minimum 1.000000, maximum 1.000000 |

So one file now carries named joints, per-vertex skin on every mesh, and a channel that is not
scale.

## The static reason, in the file summary

A shape written without skin weights now says, in the summary a user reads:

> (n shape(s) written without skin weights: no JOINTS_0 or WEIGHTS_0; this model carries no
> per-vertex skin data, so its shapes are written static)

No binding is invented. A model without per-vertex weights stays static, as the owner ruled.

## What the cache bump costs a user — not measured

The first open after the bump was timed by pressing the page's own "Rebuild derived cache" button on
three models. The first press returned in 0 ms and the run then stopped making progress, which is what
a modal dialog looks like from a headless check. The button is not usable without a person in front
of it, so I have **no measurement** for how long a first open takes after the cache bump. The probe
line was removed and the reason is recorded here. The only number I have is the whole check run after
the bump, which finished in the same 4.5-minute window as before, where the index takes about
4 minutes.

## Still one workspace deep

- One workspace (`dqix-ws-nops2`, build `b-7cba6c682658`), one file (`eb0010`), read back once.
- Textures and sprites are not started.
