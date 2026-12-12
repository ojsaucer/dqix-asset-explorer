# Models: the export now writes the viewer's skin, and the units, 2026-12-12

## 1. The exporter uses the viewer's skin path

`DqixGltfExport.Export` takes the preview's own mesh as an optional skin source. For each shape it
reads the per-vertex influence table the viewport draws with, matches each joint to a model node by
inverse bind matrix, and writes `JOINTS_0` and `WEIGHTS_0` per vertex. Shapes with no table still
fall back to the shape blend or to a static mesh, and the summary says which happened.

The page hands over `CurrentResult.Mesh`, so the export and the viewport use one skin.

### Export of `eb0000`, read back from the file

```
glTF 2.0: 7 node(s), 3 mesh(es), 1 skin(s), 4 joint(s), 48 vertex(es), 24 triangle(s),
1 animation(s) with 4 channel(s) (3 shape(s) skinned from the preview's own blend),
2 image(s) and 3 material(s), 3 of 3 mesh(es) textured,
6574 byte(s) of JSON and 3936 byte(s) of binary.
```

Read back with a parser, not with the app's own summary:

| item | value |
|---|---|
| meshes | 3, each with `JOINTS_0` and `WEIGHTS_0` |
| skin | 1 |
| joints in the skin | 4 |
| inverse bind matrices | present, accessor 0 |
| weight sum per vertex, mesh 0 | minimum 1.000000, maximum 1.000000 |
| animations | 1 (`eb0000`) |
| channels in the animation | 4, all on `scale` |
| materials / textures / images | 3 / 2 / 2 |
| vertices / triangles | 48 / 24 |

The clip on this model changes scale only, so four scale channels are the whole animation. That is
the clip's content, not a loss.

## 2. The numbers a user sees, with their units

| number | unit | where it comes from |
|---|---|---|
| 8,806 | model files | one entry per model file named by a texture occurrence |
| 8,789 | distinct file paths | the same entries, 17 files are used by two entries |
| 9,221 | occurrence rows admitted by the index | rows that name a model |
| 2,599 | containers | archives and map files that name the models |
| 13,114 | model occurrences, older census | a different unit, still not reproduced by any count here |

A user should quote **8,806 model files**. The page says "N matching / 8,806 model files (one entry
per file named by a texture occurrence)".

## 3. For Agent 1

`Test-DqixHelperDrift.ps1` reports `DqixTextureViewer.cs` at **2,294 differing lines in 107 hunks**
against the pinned **2,029 in 88**: the divergence grew by 265 lines and 19 hunks. That pair is not
mine and I did not re-pin it. `DqixModelResources.cs` passes: 0 differing lines, 0 hunks.

## Still one workspace deep

- Export read-back: one model (`eb0000`), one clip, workspace `dqix-ws-nops2`, build `b-7cba6c682658`.
- Inverse bind matrix matching assumes the preview's cache holds the matrices; a mesh cached without
  them would fall back to a static shape and say so in the summary.
- The texture, sprite and other type control sets are not started.
