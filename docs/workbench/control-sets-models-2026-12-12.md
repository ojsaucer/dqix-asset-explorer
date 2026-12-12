# Control set 1 of 7: Models, 2026-12-12

The model page is the first of the seven viewer kinds reworked to one shape. Its control row now holds
the directive's twelve controls in one order, and `-ControlChecks` proves each one by calling it and
reading the state back.

## The row, left to right

Fit, Reset, DS screen, Lighting, Wireframe, **Textured** (new), **Background** (new), Skeleton,
Rotate left, +, -, the export buttons, and **Export glTF with dependencies...** (new).

## What was added

1. **Textured** (`TexturedModel`): sets the wireframe off, so the view goes back to filled triangles
   with the model's own textures. It is grey with "Choose a model first." until a model is loaded.
2. **Background** (`BackgroundModel`): cycles the three plain backgrounds the renderer already has —
   dark, light, grey — and says which one is on. Grey until a model is loaded, same reason.
3. **Export glTF with dependencies...** (`ExportModelGltf`): calls the existing glTF export, which
   writes the model, its bin and the images it needs. It is grey when the export is not possible, with
   the export's own reason in the accessibility text, so it never looks ready and then throws.

## What was already there

Orbit (drag), pan (middle or shift drag), zoom (wheel and the two buttons), fit, reset, lighting,
wireframe, skeleton, animation choice, play and pause on one button, frame step, speed (0.25 to 4), the
256 by 192 limit, still export and animated GIF export.

## The check

`-ControlChecks` on the model page prints the live report and calls each control:

```
MODELS report: orbit=drag pan=middle-or-shift-drag zoom=wheel-and-buttons fit=True reset=True
  lighting=False wireframe=False skeleton=False textured=True background=dark animation=False
  play=True pause=False step=True speed=1x limits=0-triangles-256x192 export=True-gltf-False
MODELS missing: none
MODELS reset returns to the default view: True
MODELS wireframe on: True, textured after: True
MODELS background changes: dark to light
CONTROL CHECKS: 0 problem(s)
```

Seventeen control names are now required by `DqixModelBrowser.RequiredControls`; a missing one fails the
check.

## What is disabled, and why

- **Textured and Background** are grey until a model is loaded: "Choose a model first."
- **glTF export** is grey whenever the model has no readable clip and mesh pair; the reason comes from
  `GltfUnavailableReason`.
- **Pause** is the same button as Play, so it is grey while nothing is playing; its state is reported as
  `pause=False` when the model is paused or absent.

## What the check does not prove

- **Orbit and zoom are unproven here**: this workspace has no model index (`MODELS index 0 context(s)`),
  so the camera does not move. The check says `SKIP orbit and zoom, this workspace has no model index`
  instead of passing them.
- **Play, pause, step, speed and the glTF export** are reported from their live state but not exercised
  with a real clip, for the same reason.
- Everything is one workspace deep: `b-7cba6c682658` on this machine.

## Other checks after the change

```
AUDIT: 15 pages, 535 working, 101 disabled, 3202 hidden, 0 problem(s)
SCALE CHECKS: 0 finding(s)
EXPORT CHECKS: 0 problem(s)
```
