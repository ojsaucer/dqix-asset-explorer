# Models: clip attachment, glTF unskinned shapes, converter message, 2026-12-12

## 1. glTF export of a shape with no skin weights — fixed and proven

`DqixModelResources` refused the whole export with "Shape 0 has no usable skin blend". It now writes
that shape without `JOINTS_0` and `WEIGHTS_0`, as a static mesh, counts it in
`Result.UnskinnedShapes`, and adds one sentence to the export summary:

> (n shape(s) written without skin weights: no JOINTS_0 or WEIGHTS_0)

Run on the real workspace:

```
MODELS glTF export EXERCISED: True
  (...\eb0400.gltf, 2 triangles)
```

The file exists and is not empty. A second run wrote `eb0000.gltf` with 24 triangles. Both are models
whose shapes have no skin blend, which the old code refused outright.

## 2. Clip attachment — the clip is attached; the play button needs skin

The earlier report said a context that lists one clip loads a model with no clips. That was wrong. The
model does load its clip:

```
MODELS clips on the chosen model: 1, withheld=0, materialClips=0, patternClips=0
MODELS clips loaded by the preview: 1
MODELS frame step EXERCISED: True (frame 0 to 1 of 99)
```

Frame stepping works once a clip is chosen in the clip box, which the check now does. What stays grey
is Play and the speed buttons, because `UpdateAnimationControls` enables them only when
`Poseable(mesh)` is true, and these models have no skin weights. The eight next candidates with clips
that the check tried were the same.

Fixed on the page: a grey Play button and grey speed buttons now carry a plain reason — "This model
has no skin weights, so its clip cannot be played." and "The speed only applies to a playable clip."
Before this, they were grey and silent.

Still open: `Poseable` is false for every clip-carrying model the check reached. Either these are
genuinely unskinned models, or the pose test is too strict. That must be settled before play, pause
and speed can be called working.

## 3. Converter message — fixed

A missing converter now throws:

> The model converter is missing from the application folder: <path>\apicula-latest-windows\apicula.exe.
> The Models page needs it to read a model. Reinstalling the application restores it.

instead of "model list could not load".

## 4. Contexts against known models — not finished

8,806 contexts against 13,114 models is still unexplained. The count per source was not produced in
this turn and must not be called right until it is.

## Control results after the changes

| control | result |
|---|---|
| orbit | exercised, camera moved |
| zoom | exercised, camera moved |
| reset | exercised |
| wireframe / textured | exercised |
| background | exercised |
| frame step | exercised, frame 0 to 1 of 99 |
| glTF export | exercised, file written with meshes |
| play, pause, speed | **not proven**: the button is grey because `Poseable` is false |

## A note on copies

`DqixModelResources.cs` exists twice: at the repository root and in `src/DqixDesktop`. The project
compiles the copy in `src/DqixDesktop`; an edit to the root copy alone has no effect. Both copies now
carry the glTF and converter changes.
