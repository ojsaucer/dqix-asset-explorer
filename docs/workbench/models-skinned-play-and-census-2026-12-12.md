# Models: a skinned clip in motion, and the context census, 2026-12-12

## 1. Play, pause and speed proved on a skinned model

The check now walks the clip-carrying contexts until it finds one the page can really play
(`CanPlay`: a chosen clip and a mesh whose skin table exists), then measures what the clip does to the
vertices the viewport draws. Real run on `b-7cba6c682658`:

```
MODELS skinned model with a clip: data\bin\btarc.nsarc > .svn\text-base\eb0000.chr.svn-base > eb0000.nsbmd / 03b85e4c...f6b6 after 1 clip-carrying context(s)
MODELS pose motion: 48 of 48 vertices moved between frame 0 and frame 10, largest move 26.192
MODELS play button: 1 found, enabled=True, can play=True
MODELS play EXERCISED: True, now showing pause: True
MODELS pause EXERCISED: True
MODELS frame step EXERCISED: True (frame 2 to 3 of 10)
MODELS speed EXERCISED: True, speed now 2
MODELS glTF export EXERCISED: True (...\eb0000.gltf, 24 triangles)
CONTROL CHECKS: 0 problem(s)
```

All seven control sets are now exercised, none read from state:

| control | how it was proved |
|---|---|
| orbit | camera position changed |
| zoom | camera position changed |
| reset | camera returns to the default view |
| wireframe / textured | toggle on, textured restored |
| background | dark changed to light |
| play / pause | button press, then the page showed pause, then play |
| frame step | frame 2 to 3 of 10 |
| speed | 1x to 2x |
| glTF export | file written, read back: 3 meshes, 3 materials, 2 textures, 1 skin, bin 2,784 bytes |

Note for the owner: the glTF file for `eb0000` has **0 skinned meshes and 3 unskinned ones**, although
the same model poses in the viewport. The exporter's `WeightsFor(shape)` cannot resolve the blend that
`DqixModelSkin` resolves. The file is honest (the summary says how many shapes are unskinned), but the
exporter is weaker than the viewer for the same model.

## 2. Context census: 8,806 against 13,114

`-ControlChecks` now prints a `CENSUS` line per context, so the counts come from the index itself:

```
CENSUS contexts 8806, distinct model files 8789, occurrence rows admitted 9221,
       metadata rows resolved 4095, sources 8806
```

Per container, from the 8,806 context lines:

| container | contexts |
|---|---|
| data\pack_lv5\chara_pd.gp2 | 1,119 |
| data\pack_lv5\chara_pc.gp2 | 796 |
| data\pack_lv5\enemy.gp2 | 602 |
| data\map\D04M02.amdj | 39 |
| data\map\M03.amdj | 36 |
| data\map\M11.amdj | 29 |
| data\map\F06.amdj, F34.amdj, F18.amdj, F02.amdj | 28, 27, 27, 27 |
| data\bin\btarc.nsarc | 24 |
| 2,599 containers in total | 8,806 |

What the numbers say:

- The Models page lists **one entry per model file named by a texture occurrence**: 8,806 entries over
  8,789 distinct file paths. Seventeen paths are used by two entries.
- 19 contexts come through `.svn\text-base\...svn-base` copies inside the archives, which name the
  same model as the normal member.
- The page's unit is a model file, not a use of it. 13,114 is the count the ledger calls "model
  occurrences". Its occurrence rows that the index admitted are 9,221, so 13,114 is not that measure
  either. **Not proved**: what 13,114 counts. It cannot be the page's unit, because the index has
  8,789 distinct files.

What a user should see on the Models page: **8,806 models**, with the per-container breakdown above
available as the "why". Calling the number 13,114 on the page would over-count by 4,308.

## 3. The two copies of `DqixModelResources.cs`

Only `src/DqixDesktop/DqixModelResources.cs` is compiled. Both copies carry the same change, and
`Test-DqixHelperDrift.ps1` passes for that pair: 0 differing lines, 0 hunks.

The drift test still fails on a **different** pair, `DqixTextureViewer.cs` (2,294 differing lines, 107
hunks, reviewed 2,020 in 86). That drift is in the tree at commit `df54c68` and was not made this
turn. The baseline was not refreshed.

## Checks that are still one workspace deep

- Every model check ran only on `dqix-ws-nops2/a5bbe96f69256d97`, build `b-7cba6c682658`.
- The skinned model proved is the first one the index offers (`eb0000`); other bodies, enemies and
  player parts are untried.
- The glTF read-back is one file.
- The census is one workspace.
