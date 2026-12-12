# Models page: corrected diagnosis and first real model run, 2026-12-12

## Correction to the earlier note

The earlier note said the viewer resolved 268 rows out of a 15,680-row catalog. That was wrong. The
"Resolved rows" line is a counter of rows the app has materialised so far, not a total. With the
counter fixed to print the real table sizes:

```
Catalog rows: assets 15680, occurrences 20578
Resolved rows: 15948, map rows: 268
```

The catalog is complete. Nothing is lost in the resolution, and there is no row limit, batch size or
early exit to fix. I withdraw the P1 on that basis.

## What actually kept the Models page empty

The index pass threw:

```
Preview unavailable: model list could not load.
Could not find a part of the path '...\apicula-latest-windows\apicula.exe'.
```

`DqixModelResources.BuildIndex` calls `VerifyCode`, which needs the bundled converter next to the
application. My test folder did not have it, so every model run ended with zero models. With
`apicula-latest-windows` copied beside the executable, the same build on the same workspace gives:

```
MODELS index 8806 context(s)
MODELS loaded a model: True
```

8,806 model contexts against the 13,114 models the explorer counts. The gap is expected to be contexts
per distinct native model source rather than per file, and needs its own count to be explained; it is
not zero and the page is no longer empty.

**P1 status: withdrawn.** The Models page works when the converter is present. The real defect that
remains is that a missing converter is reported as "model list could not load" instead of a sentence a
user can act on, and that the check has to run from a folder that holds the converter.

## The seven controls

```
MODELS orbit      EXERCISED moves the camera: True
MODELS zoom       EXERCISED moves the camera: True
MODELS reset      EXERCISED returns to the default view: True
MODELS wireframe  EXERCISED on: True, textured after: True
MODELS background EXERCISED changes: dark to light
MODELS play       EXERCISED: False
MODELS frame step not exercised, this model has no clip frames
MODELS speed      EXERCISED: False
MODELS glTF export FAILED: Shape 0 has no usable skin blend, so JOINTS_0 cannot be written.
```

Two real defects, not check faults:

1. **Play, pause, frame step and speed stay grey on a model that has a clip.** The chosen context
   reports one animation, yet the loaded mesh has no clips (`animation=False`, the frame box has no
   frames), so every animation button is disabled. `SelectContext` loads the model without its clip,
   while clicking the row in the list may attach it. This needs one more look at the selection path.
2. **glTF export fails on this model**: "Shape 0 has no usable skin blend, so JOINTS_0 cannot be
   written." A shape without skin weights is refused instead of being written unskinned. That is a
   real export limitation and it is not the user's fault.

## What changed in the check

- It prints the catalog table sizes and the model error text.
- It starts the index itself, picks a context that has a clip, and waits for the page to be idle
  before clicking.
- It fails when a workspace with `chara` or `enemy` lists no model, and the message names the reason.

## Not done

Fixing the clip attachment and the glTF skin refusal, then proving play, pause, step, speed and glTF.
The six remaining control sets are not started.
