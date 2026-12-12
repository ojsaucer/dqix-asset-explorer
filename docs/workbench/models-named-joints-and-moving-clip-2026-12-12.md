# Models: named joints, a clip that moves, and the probe fix, 2026-12-12

## 1. Joints carry their names

Two faults kept the names away, and both are fixed:

1. The mesh merge copied every skin array except the joint names, so every loaded mesh had none.
2. The cache key did not change when the mesh gained the field.

The cache version is now `dqix-animated-dae-10-joint-names`. What the bump costs: the mesh cache
rebuilds once per context the page opens. The whole `-ControlChecks` run after the bump finished
inside the same 4.5-minute window as before, where the index takes about 4 minutes, so the rebuild of
the models the probe touches stayed under a minute. I did not time the first open of every model in
the workspace, which is where a user would feel it.

Read back from the file:

```
skin joints(25): out, BA_model1, kem15, BA_model11, kem11, BA_model12, kem12, BA_model13, kem13,
BA_model14, kem14, BA_model2, kem2, BA_model5, kem5, BA_model8, kem8, ma_pil1a, ma_pil1a1,
tubu1, tubu2, tubu3, tubu4, tubu5, tubu6
```

## 2. A clip that translates and rotates

`eb0000` is scale only. The probe now exports clip-carrying contexts until it finds one whose
channels include rotation and translation:

```
MODELS clip 1: scale
MODELS clip 2: translation scale
MODELS clip 3: translation rotation scale
MODELS moving clip: ...\clip-3\eb0100.gltf channels translation rotation scale
```

Read back from `eb0100.gltf`:

| item | value |
|---|---|
| meshes / materials | 24 / 17 |
| skin joints | 25, all named |
| animation | `eb0100`, 44 channels: 14 translation, 14 rotation, 16 scale |
| skinned meshes | **0 of 24** |

So the file with the moving clip is not skinned, and the file that is skinned has a scale-only clip.
The preview mesh for `eb0100` carries no skin table, which is the same table the export prefers, so
the export writes those 24 shapes static and says so.

## 3. The `-ExportChecks` probe

- `Main` now replaces the console with an auto-flushed writer, so a run cut off at a time cap keeps
  every line it reached.
- The mode prints `EXPORT CHECKS: start, opening the window off screen` before it does anything, and
  `EXPORT CHECKS: waiting up to 120 s for the Gameplay table rows` before the first wait.
- The window is shown at `(-6000, -6000)`, so it cannot be seen. I did not confirm whether a dialog
  opens off screen; the probe still has no line after the waits that would prove it.

## Still one workspace deep

- One workspace (`dqix-ws-nops2`, build `b-7cba6c682658`), one model per claim.
- The named-joint read-back and the moving-clip read-back are two different files.
- Textures and sprites are not started.
