# Empty-geometry refusals (E1): diagnosis of the 155 contexts

Date: 2026-12-22
Branch: `work/q4c-empty-geometry`, based on `release/v1.0-integration` `a3340cb8192bce98b395579456d0bff37c27de01` (version 0.8.0).
Scope: read-only research. No product code change, no build, no exe, no GUI window.
Input: the 155 E1 contexts from the model audit on `5cd920e8` (`J:\q1b-model-audit\5cd920e8\`).
Raw evidence and probe scripts: `J:\q4c-empty-geometry\` (data) and `J:\q4c-empty-geometry\scripts\` (scripts).
Pinned converter: `apicula-latest-windows\apicula.exe`, commit `3d4e91e`, SHA256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`.

## Completed

- Read the prior notes and specs: `docs/specs/nsbmd.md`, `docs/workbench/nitro-animation-format-notes.md`, `DQIX-MODEL-ANIMATION-RESEARCH.md`, `ASSET-COVERAGE-NSB-MODEL-COMPATIBILITY-RESEARCH.md`, `ASSET-COVERAGE-DECOMP-RESEARCH-2026-10-22.md`, `ASSET-COVERAGE-PLAYER-ANIMATION-CAMERA-EXPORT-RESEARCH.md`, and the prior render audit docs.
- Read the local decompilation (`C:\Users\johnn\Desktop\Code Projects\dq9recomp\dqix-decomp`): `src\Graphics\Model3D.cpp` and `src\World\Object3D.cpp`, for NSBMD loading and CHR animation staging.
- Extracted the 155 E1 contexts from the audit results. Every one is inventory-only (`admitted=0`) with `fullError` = `Empty geometry: the converter exported no mesh...`.
- Parsed the native NSBMD binary for all 155 files with a direct parser: header, MDL0 section, model header, node/material/shape dictionaries, render commands, and counts.
- Ran the pinned apicula on all 155 files: `info`, plain `convert`, and the product-shaped `convert` with the attached BCA files and `--all-animations` (150 contexts). Captured exit code, stderr, stdout, DAE size, and DAE contents.
- Probed all 151 BCA and 2 BMA sibling members with apicula `info`: frame count, object count, animated node count, and moved node names.
- Cross-checked all container members with `TEXTURE_EXPORT\files.csv` and the extracted workspace copy. Checked for sibling BMD0 files, nested containers, and related-name models.
- Built the cause buckets, the full 155-row table (`J:\q4c-empty-geometry\e1-classified.tsv`), and 21 byte-proven examples (`J:\q4c-empty-geometry\examples-proof.json`).
- Wrote this doc and pushed the branch to `origin` and `gitlab-dqix`.

## Verified

### Short answer

All 155 are real, valid, node-only NSBMD models with **zero shapes, zero materials, zero vertices**. The mesh does not exist in the source. It is not hidden in another member and it is not a converter loss. Apicula correctly writes a meshless 365-byte DAE and exits 0. The most common cause is a camera-path rig: 88 of 155 contexts (56.8%) hold `eye` + `lookat` nodes for a BCA camera path. No fix can recover a visible mesh for any of the 155 without inventing geometry, which is forbidden.

### 1. Does apicula write a meshless DAE?

Yes. For all 155, plain `convert` exits 0 with empty stderr, writes `1 DAE, 0 PNGs`, and the DAE is 365 bytes with 0 `<geometry>`, 0 `<mesh>`, 0 `<node>`, 0 `<animation>`. Stdout reports `Got 1 model, 0 textures, 0 palettes, 0 animations` and `Num Pieces: 0`, `Materials (0 total)` in `info`.

The product path is the same. For the 150 contexts with a BCA, `convert` with the staged BCA inputs and `--all-animations` exits 0 on all 150. Stdout reports 1 animation input, but the output DAE is still 365 bytes with 0 geometry and 0 animations. There is no mesh or skin to attach clips to, so apicula writes none.

### 2. Does the raw model contain geometry?

No. All 155 files:

- BMD0 model file, version 2, declared size equals actual size, one section only: `MDL0`. One model dictionary entry.
- Model header starts at offset 0x44 in all 155 files.
- At 0x5B..0x5D (model header `m+0x17..0x19`): node count is nonzero (1 to 12), material count is `00`, shape count is `00`.
- At 0x68 (`m+0x24`): the four u16 counts (vertices, polygons, triangles, quads) are all zero: `00 00 00 00 00 00 00 00`.
- At 0x70 (`m+0x2C`): all 12 bounds bytes are zero.
- No material dictionary and no shape dictionary exist.
- The render command stream has 0 shape draws and 0 material binds in all 155. The opcodes are only bone/NOP/end commands: 148 files have `26 ... 26 ... 01`, 5 have `06 ... 01`, and 2 have `06`, `26`, `46`, `00`, `01`. No `0x05` shape draw and no `0x04` material bind appears anywhere.
- Native file sizes are 252 to 760 bytes, median 368 bytes. A real model file is many kilobytes.

### 3. Is the mesh in a different member of the same container, or a sibling file?

No, for all 155.

- 150 contexts have sibling rows in the same extracted container: 151 `BCA0` animation files, 151 `bcfg` files, 2 `BMA0` material animation files, and **0 `BMD0` files**. The context's container holds exactly one BMD0: the zero-shape model itself.
- 5 contexts have no sibling rows: 1929 (`ev21592c000.chr` holds only that BMD0), 6285 (`chara_mp.gp2 > mp0200sp.chr` holds only that BMD0), and the three decoded map roots 3722, 3773, 6209.
- Map roots: 3722 is `data\map\F06.amdj > F06M0000.nsbmd`; 3773 is `data\map\F07.amdj > F07M5200.nsbmd`; 6209 is `data\map\Z02M01.amdj > Z02MO01A.nsbmd`. Each `.amdj` container does hold other map-piece BMD0 models that convert fine (F06.amdj: 28 contexts, 27 OK; F07.amdj: 24 contexts, 23 OK; Z02M01.amdj: 18 contexts, 17 OK). Those are separate map pieces, not the mesh of this root node. Each root member is a 252-byte file with 1 node and no shapes.
- 16 contexts have a related-name BMD0 elsewhere (the 3 decoded map roots match unrelated `decoded.nsbmd` files by leaf name and are not counted). 10 of the 16 point to other E1 rigs: 44, 46, 41, 43, 45, 47 (`ms07_shinra_ew` / `ms06_jspark`), 56 and 55 (dancer pair), 1914 and 1926 (event variants). The other 6 point to clean base mesh contexts for the same monster or character: 1889 to `b022a`, 1890 to `b023a`, 1891 to `z000d`/`z000d_f`, 1892 to `z034b`/`z034b_f`, 1899 to `z083b`/`z083b_f` (indexes 8265/8266/8306/8307/8497/8498/8794/8795), and 51 to `ms10_daijya`/`ms10_daijya_eff2` (indexes 52/53). Those are different models in different contexts, not a missing mesh for the rig. No E1 context has a sibling or related model that provides its own surface.

### 4. Is the context really an animation-only member wrongly listed as a model?

No. All 155 context members start with `BMD0` and carry one model entry with a model name, a node dictionary, and a valid render command stream. None points to a BCA, BMA, BTA, or BTP member. The animations are siblings of the model, never the context member itself.

### 5. Why do 151 of them block a BCA context?

The index attaches same-container animations to a model context when the container holds exactly one BMD0. All 150 contexts that have animations meet that rule. They carry 151 BCA members: 147 contexts have 1 BCA, 1 context (232) has 2 BCA, and 2 contexts (1055, 1056) have 1 BCA plus 1 BMA. The other 5 have none.

All 151 BCA are structurally valid node-transform clips:

- `Num Objects` equals the model node count for 151 of 151 clips.
- Frame counts are 10 to 614.
- 148 of 151 clips move at least one node. 3 are constant-only: 56 (`ms_dancer_c2.nsbca`), 1055 (`ev004_stone2.nsbca`), 1056 (`ev004_stone3.nsbca`).
- Moved nodes are rig nodes: `eye` 86, `lookat` 82, `cns` 51, `eff01` 42, `roll` 22, `pos` 19, `weapon` 6, `foot` 2, `cmr00` 2, `pos1` 2, and others.

So the BCA is blocked because the loader refuses the model first. `DqixModelGeometry.Read` line 361 throws `Empty geometry: the converter exported no mesh...` before clip parsing. Even without that check, apicula writes 0 animations for a 0-geometry model, and the BCA only moves marker nodes that have no mesh to draw. The 2 BMA files (1055, 1056) name a material (`ev004_stone2`, `ev004_stone3`) in their MAT0 dictionary, but the model has 0 materials, so the target does not exist.

### Cause buckets

| Bucket | What the nodes are | Models | Groups | BCA contexts / BCA members | BMA | No animation |
| --- | --- | ---: | --- | ---: | ---: | ---: |
| CAMERA | Camera-path rig: `eye` + `lookat`, usually `cmr00` root; some also `roll`, `pos`, `foot`; map camera rigs use `MxxI00/CxxI00/TxxI00/D12I00/X02I00` and `M05_Camera_Set` | 88 | Characters 33, Monsters 5, Event 32, Maps 18 | 87 / 87 | 0 | 1 (1929) |
| FX_ANCHOR | Effect anchor/emitter rig: `out`, `cns`, `eff01`, `out2`, `effect_null` | 56 | Effects 56 | 56 / 56 | 2 (1055, 1056) | 0 |
| ATTACH_ANCHOR | Attachment anchor rig: `global/weapon` or `root/pos1..3` | 7 | Characters 7 | 7 / 8 | 0 | 0 |
| MAP_ROOT | Map root marker node: `F06M0000`, `world_root`, `Z02MO01A` | 3 | Maps 3 | 0 / 0 | 0 | 3 |
| POS_TABLE | Position table model: 9 nodes `pos_00/b1..b4/f1..f4` | 1 | Characters 1 | 0 / 0 | 0 | 1 (6285) |
| **Total** | | **155** | | **150 / 151** | **2** | **5** |

Group totals: Characters 41, Effects 56, Monsters 5, Event 32, Maps 21.
Family totals: `chara` 37, `chara_sub` 1, `effect` 56, `enemy` 5, `event_lv5` 32, `map` 21, `pack_lv5` 3.
Node counts: 1 node ×5, 2 ×8, 3 ×54, 4 ×81, 5 ×4, 6 ×1, 9 ×1, 12 ×1.

CAMERA sub-patterns: 61× `cmr00/eye/roll/lookat`, 3× `cmr00/eye/lookat`, 3× `cmr00/eye/roll/foot/lookat`, 1× `cmr00/eye/lookat/pos`, 17× map camera rig, 1× `M05_Camera_Set` rig, 1× `cmr00/eye/roll/lookat/p_1..p_8`.
Monster camera rigs: 1889 `b022a_c`, 1890 `b023a_c`, 1891 `z000d_c`, 1892 `z034b_c`, 1899 `z083b_c`.
FX_ANCHOR sub-patterns: 49× `out/cns/eff01`, 2× `out/eff01` (1724, 1825), 2× `out2` (1055, 1056), 1× `out/cns_tr/eff001` (1440), 1× `position_out/cns/effect_null` (1537), 1× `out/cns/rot/eff01` (1771).
ATTACH_ANCHOR: 6× `global/weapon` (42, 44, 45, 46, 47, 6286), 1× `root/pos1/pos2/pos3` (232).
Map camera rigs: C01I00, C02I00, C04I00, D12I00, M01I00, M02I00, M03I00, M05I00, M07I00, M08I00, M09I00, M10I00, M11I00, M12I00, M13I00, T01I00, T02I00, X02I00 (18).

### Most common cause and the fix that recovers the most

- Most common cause: intentional zero-geometry rig models. The largest single role is the **camera-path rig: 88 of 155 (56.8%)**. The single most common node tuple is `out/cns/eff01`: 49 of 155.
- Fix that recovers the most: **none recovers a mesh or thumbnail**. Every route recovers 0 visible models, because 0 shapes exist in every source file. The only productive change is a loader-side classification for the 155 contexts: detect `shapeCount == 0` before running apicula and report "node-only rig / no standalone mesh" instead of the generic converter error. That explains all 155 and keeps the refusal, but produces 0 previews. Placeholder geometry is forbidden and is not proposed.

### Fix routes per bucket

| Bucket | Models | Fix route | Models recovered (mesh previews) | Safe output |
| --- | ---: | --- | ---: | --- |
| CAMERA | 88 | Meaningful empty data. Correctly refused. Loader-side class "node-only camera rig"; optionally list nodes and BCA clip data as text. | 0 | Refusal plus rig classification; no thumbnail pixels possible |
| FX_ANCHOR | 56 | Meaningful empty data. Correctly refused. Same loader-side class "node-only effect anchor rig". | 0 | Refusal plus rig classification; no thumbnail pixels possible |
| ATTACH_ANCHOR | 7 | Meaningful empty data. Correctly refused. Same loader-side class "node-only attachment anchor". | 0 | Refusal plus rig classification; no thumbnail pixels possible |
| MAP_ROOT | 3 | Meaningful empty data. Correctly refused. Map root marker; other members of the same `.amdj` already convert as separate map pieces. Grouping fix recovers 0. | 0 | Refusal plus "map root marker" classification |
| POS_TABLE | 1 | Meaningful empty data. Correctly refused. Position table model with no surface. | 0 | Refusal plus "position table" classification |

Route totals: meaningful empty data / classification 155 explained with 0 recovered; native mesh read path 0 (no shapes to read); grouping or member fix 0 (0 sibling BMD0); converter change 0 (apicula output is already correct and pinned). No route with a mesh result exists.

### Worked examples (21)

Fields: `m` is the model header offset. `@0x5B..0x5D` is node/material/shape count. `@0x68` is vertex/polygon/triangle/quad u16 counts. `@0x70` is bounds. Render commands are at `m + renderCommandsOffset`. All DAE rows have 0 geometries, 0 meshes, 0 animations, exit 0, empty stderr.

```
36 | CAMERA | ms00_moon_c.nsbmd (364 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x110 = 26 00 00 00 00 26 01 00 00 01 | nodes cmr00/eye/roll/lookat | BCA: ms00_moon_c.nsbca 101 f / 4 obj / moves eye+lookat | apicula DAE 365 B, geometry 0, animations 0
38 | CAMERA | ms01_gslash_c.nsbmd (320 B) | m=0x44; bytes @0x5B..0x5D = 03 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0xe8 = 26 00 00 00 00 26 01 00 00 01 | nodes cmr00/eye/lookat | BCA: ms01_gslash_c.nsbca 76 f / 3 obj / moves eye+lookat | apicula DAE 365 B, geometry 0, animations 0
40 | CAMERA | ms03_impact_c.nsbmd (392 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x12c = 26 00 00 00 00 26 01 00 00 01 | nodes cmr00/eye/roll/lookat | BCA: cut_01.nsbca 94 f / 4 obj / moves eye+lookat | apicula DAE 365 B, geometry 0, animations 0
1890 | CAMERA | b023a_c.nsbmd (404 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x138 = 26 00 00 00 00 26 01 00 00 01 | nodes cmr00/eye/roll/lookat | BCA: b023a_c.nsbca 19 f / 4 obj / moves eye+lookat | apicula DAE 365 B, geometry 0, animations 0
1900 | CAMERA | cam.nsbmd (368 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x114 = 26 00 00 00 00 26 01 00 00 01 | nodes cmr00/eye/lookat/pos | BCA: cam.nsbca 47 f / 4 obj / moves eye+lookat+pos | apicula DAE 365 B, geometry 0, animations 0
1906 | CAMERA | ev01000ec000.nsbmd (412 B) | m=0x44; bytes @0x5B..0x5D = 05 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x13c = 26 00 00 00 00 26 01 00 00 01 | nodes cmr00/eye/roll/foot/lookat | BCA: ev01000ec000.nsbca 36 f / 5 obj / moves eye+roll+foot+lookat | apicula DAE 365 B, geometry 0, animations 0
1929 | CAMERA | ev21592c000.nsbmd (404 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x138 = 26 00 00 00 00 26 01 00 00 01 | nodes cmr00/eye/roll/lookat | BCA: none | apicula DAE 365 B, geometry 0, animations 0
2816 | CAMERA | C01I00.nsbmd (396 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x130 = 26 00 00 00 00 26 01 00 00 01 | nodes C01I00/eye/lookat/pos | BCA: C01I00.nsbca 46 f / 4 obj / moves eye+lookat+pos | apicula DAE 365 B, geometry 0, animations 0
4677 | CAMERA | M05I00.nsbmd (492 B) | m=0x44; bytes @0x5B..0x5D = 06 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x184 = 26 00 00 00 00 26 01 00 00 01 | nodes M05_Camera_Set/M05I00/eye/lookat/pos/pos_ctr | BCA: M05I00.nsbca 46 f / 6 obj / moves eye+pos+pos_ctr | apicula DAE 365 B, geometry 0, animations 0
482 | FX_ANCHOR | b006011.nsbmd (344 B) | m=0x44; bytes @0x5B..0x5D = 03 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x104 = 26 00 00 00 00 26 01 00 00 01 | nodes out/cns/eff01 | BCA: b006011.nsbca 21 f / 3 obj / moves cns | apicula DAE 365 B, geometry 0, animations 0
1537 | FX_ANCHOR | z009021.nsbmd (336 B) | m=0x44; bytes @0x5B..0x5D = 03 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0xfc = 26 00 00 00 00 26 01 00 00 01 | nodes position_out/cns/effect_null | BCA: z009021.nsbca 26 f / 3 obj / moves cns+effect_null | apicula DAE 365 B, geometry 0, animations 0
1771 | FX_ANCHOR | z065221.nsbmd (412 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x140 = 26 00 00 00 00 26 01 00 00 01 | nodes out/cns/rot/eff01 | BCA: z065221.nsbca 24 f / 4 obj / moves cns+eff01 | apicula DAE 365 B, geometry 0, animations 0
1055 | FX_ANCHOR | ev004_stone2.nsbmd (252 B) | m=0x44; bytes @0x5B..0x5D = 01 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0xb0 = 06 00 00 00 01 | nodes out2 | BCA: ev004_stone2.nsbca 106 f / 1 obj / moves none; BMA ev004_stone2.nsbma (MAT0 target name, model materials 0) | apicula DAE 365 B, geometry 0, animations 0
44 | ATTACH_ANCHOR | ms07_shinra_ew.nsbmd (336 B) | m=0x44; bytes @0x5B..0x5D = 02 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x100 = 26 00 00 00 00 26 01 00 00 01 | nodes global/weapon | BCA: cut_01.nsbca 87 f / 2 obj / moves weapon | apicula DAE 365 B, geometry 0, animations 0
6286 | ATTACH_ANCHOR | mp0208bw.nsbmd (312 B) | m=0x44; bytes @0x5B..0x5D = 02 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0xe8 = 26 00 00 00 00 26 01 00 00 01 | nodes global/weapon | BCA: attack1a.nsbca 22 f / 2 obj / moves weapon | apicula DAE 365 B, geometry 0, animations 0
232 | ATTACH_ANCHOR | s065b.nsbmd (496 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x194 = 26 00 00 00 00 26 01 00 00 01 | nodes root/pos1/pos2/pos3 | BCA: ren_in.nsbca 17 f / 4 obj / moves pos1+pos2+pos3; ren_out.nsbca 14 f / 4 obj / moves pos1 | apicula DAE 365 B, geometry 0, animations 0
3722 | MAP_ROOT | decoded.nsbmd (252 B) | m=0x44; bytes @0x5B..0x5D = 01 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0xb0 = 06 00 00 00 01 | nodes F06M0000 | BCA: none | apicula DAE 365 B, geometry 0, animations 0
3773 | MAP_ROOT | decoded.nsbmd (252 B) | m=0x44; bytes @0x5B..0x5D = 01 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0xb0 = 06 00 00 00 01 | nodes world_root | BCA: none | apicula DAE 365 B, geometry 0, animations 0
6209 | MAP_ROOT | decoded.nsbmd (252 B) | m=0x44; bytes @0x5B..0x5D = 01 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0xb0 = 06 00 00 00 01 | nodes Z02MO01A | BCA: none | apicula DAE 365 B, geometry 0, animations 0
6285 | POS_TABLE | mp0200sp.nsbmd (620 B) | m=0x44; bytes @0x5B..0x5D = 09 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x1f0 = 26 00 00 00 00 26 01 00 00 01 | nodes pos_00/b1/b2/b3/b4/f1/f2/f3/f4 | BCA: none | apicula DAE 365 B, geometry 0, animations 0
1889 | CAMERA | b022a_c.nsbmd (404 B) | m=0x44; bytes @0x5B..0x5D = 04 00 00; counts @0x68 = 0000000000000000; bounds @0x70 = 000000000000000000000000; render cmds @0x138 = 26 00 00 00 00 26 01 00 00 01 | nodes cmr00/eye/roll/lookat | BCA: b022a_c.nsbca 21 f / 4 obj / moves eye+lookat | apicula DAE 365 B, geometry 0, animations 0
```

Notes on examples:
- 44 `ms07_shinra_ew` and 42/45/46/47 are 4 different `ms07_shinra_ew` containers plus `ms06_jspark_ew`; each is its own E1 rig with the same `global/weapon` pattern.
- 1889 `b022a_c` is a monster camera rig; the base monster mesh `b022a.nsbmd` is a separate, clean, non-E1 context (idx 8265).
- 1055 `ev004_stone2` has 1 node (`out2`), a constant BCA, and a BMA whose material name does not exist in the model.
- 3722, 3773, 6209 have only 1 node and the shortest render stream (`06 00 00 00 01`).
- 6285 `mp0200sp` has 9 nodes but 0 shapes, 0 materials, and no animation.

### Full table (all 155)

Columns: audit index, bucket, group, member file, node names, counts, attached BCA clips. Every row has shapes 0, materials 0, vertices 0. BMA is noted where present. Raw TSV: `J:\q4c-empty-geometry\e1-classified.tsv`.

| idx | Bucket | Group | Member | Nodes | Shapes / materials / vertices | BCA clips (frames / objects / moved nodes) |
| ---: | --- | --- | --- | --- | --- | --- |
| 36 | CAMERA | Characters | ms00_moon_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms00_moon_c.nsbca(101f,4obj,moves=eye+lookat) |
| 37 | CAMERA | Characters | ms01_gbreak_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms01_gbreak_c.nsbca(92f,4obj,moves=eye+lookat) |
| 38 | CAMERA | Characters | ms01_gslash_c.nsbmd | cmr00/eye/lookat | 0 / 0 / 0 | ms01_gslash_c.nsbca(76f,3obj,moves=eye+lookat) |
| 39 | CAMERA | Characters | ms03_bung_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | cut_01.nsbca(133f,4obj,moves=eye+lookat) |
| 40 | CAMERA | Characters | ms03_impact_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | cut_01.nsbca(94f,4obj,moves=eye+lookat) |
| 41 | CAMERA | Characters | ms06_jspark_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | cut_01.nsbca(75f,4obj,moves=eye+lookat) |
| 43 | CAMERA | Characters | ms07_shinra_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms07_shinra_c.nsbca(89f,4obj,moves=eye+lookat) |
| 48 | CAMERA | Characters | ms08_gthrow_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms08_gthrow_c.nsbca(131f,4obj,moves=eye+lookat) |
| 49 | CAMERA | Characters | ms08_squall_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms08_squall_c.nsbca(149f,4obj,moves=eye+lookat) |
| 50 | CAMERA | Characters | ms09_shining_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms09_shining_c.nsbca(95f,4obj,moves=eye+lookat) |
| 51 | CAMERA | Characters | ms10_daijya_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | cut_01.nsbca(136f,4obj,moves=eye+lookat) |
| 54 | CAMERA | Characters | ms12_smash_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms12_smash_c.nsbca(103f,4obj,moves=eye+roll+lookat) |
| 55 | CAMERA | Characters | ms_dancer_c1.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms_dancer_c1.nsbca(49f,4obj,moves=cmr00+eye+roll+lookat) |
| 56 | CAMERA | Characters | ms_dancer_c2.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms_dancer_c2.nsbca(47f,4obj,moves=) |
| 57 | CAMERA | Characters | ms_gnebula_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | skill.nsbca(65f,4obj,moves=eye) |
| 58 | CAMERA | Characters | ms_gold_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms_gold_c.nsbca(82f,4obj,moves=eye+roll+lookat) |
| 61 | CAMERA | Characters | ms_ookami_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms_ookami_c.nsbca(57f,4obj,moves=cmr00+eye+lookat) |
| 62 | CAMERA | Characters | ms_sht_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ms_sht_c.nsbca(72f,4obj,moves=eye+lookat) |
| 63 | CAMERA | Characters | sp001c000a.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp001c000a.nsbca(234f,4obj,moves=eye+roll+lookat) |
| 64 | CAMERA | Characters | sp_batobuto_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_batobuto_c.nsbca(91f,4obj,moves=eye+roll+lookat) |
| 65 | CAMERA | Characters | sp_ken_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_ken_c.nsbca(136f,4obj,moves=eye+roll+lookat) |
| 66 | CAMERA | Characters | sp_mahoken_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_mahoken_c.nsbca(78f,4obj,moves=eye+lookat) |
| 67 | CAMERA | Characters | sp_mase_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_mase_c.nsbca(118f,4obj,moves=eye+lookat) |
| 68 | CAMERA | Characters | sp_masetou_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_masetou_c.nsbca(191f,4obj,moves=eye+lookat) |
| 69 | CAMERA | Characters | sp_palasou_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_palasou_c.nsbca(65f,4obj,moves=eye+lookat) |
| 70 | CAMERA | Characters | sp_ren_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_ren_c.nsbca(104f,4obj,moves=eye+lookat) |
| 71 | CAMERA | Characters | sp_sen_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_sen_c.nsbca(38f,4obj,moves=eye+lookat) |
| 72 | CAMERA | Characters | sp_senren_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_senren_c.nsbca(118f,4obj,moves=eye+lookat) |
| 73 | CAMERA | Characters | sp_supa_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_supa_c.nsbca(139f,4obj,moves=eye+lookat) |
| 74 | CAMERA | Characters | sp_tabi_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | skill.nsbca(54f,4obj,moves=eye+lookat) |
| 75 | CAMERA | Characters | sp_tabisupa_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_tabisupa_c.nsbca(66f,4obj,moves=eye+roll+lookat) |
| 76 | CAMERA | Characters | sp_tou_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | sp_tou_c.nsbca(45f,4obj,moves=eye+lookat) |
| 1889 | CAMERA | Monsters | b022a_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | b022a_c.nsbca(21f,4obj,moves=eye+lookat) |
| 1890 | CAMERA | Monsters | b023a_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | b023a_c.nsbca(19f,4obj,moves=eye+lookat) |
| 1891 | CAMERA | Monsters | z000d_c.nsbmd | cmr00/eye/roll/lookat/p_1/p_2/p_3/p_4/p_5/p_6/p_7/p_8 | 0 / 0 / 0 | z000d_c.nsbca(61f,12obj,moves=eye+lookat+p_1+p_2+p_3+p_4+p_5+p_6+p_7+p_8) |
| 1892 | CAMERA | Monsters | z034b_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | z034b_c.nsbca(30f,4obj,moves=eye+lookat) |
| 1899 | CAMERA | Monsters | z083b_c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | z083b_c.nsbca(33f,4obj,moves=eye+lookat) |
| 1900 | CAMERA | Event | cam.nsbmd | cmr00/eye/lookat/pos | 0 / 0 / 0 | cam.nsbca(47f,4obj,moves=eye+lookat+pos) |
| 1901 | CAMERA | Event | ev01000ac000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev01000ac000.nsbca(182f,4obj,moves=eye+roll+lookat) |
| 1902 | CAMERA | Event | ev01000bc000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev01000bc000.nsbca(147f,4obj,moves=eye+lookat) |
| 1903 | CAMERA | Event | ev01000c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev01000c000.nsbca(580f,4obj,moves=eye+lookat) |
| 1904 | CAMERA | Event | ev01000cc000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev01000cc000.nsbca(86f,4obj,moves=eye+lookat) |
| 1905 | CAMERA | Event | ev01000dc000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev01000dc000.nsbca(264f,4obj,moves=eye+lookat) |
| 1906 | CAMERA | Event | ev01000ec000.nsbmd | cmr00/eye/roll/foot/lookat | 0 / 0 / 0 | ev01000ec000.nsbca(36f,5obj,moves=eye+roll+foot+lookat) |
| 1907 | CAMERA | Event | ev03060c000.nsbmd | cmr00/eye/lookat | 0 / 0 / 0 | ev03060c000.nsbca(59f,3obj,moves=eye+lookat) |
| 1908 | CAMERA | Event | ev03170c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev03170c000.nsbca(14f,4obj,moves=eye+lookat) |
| 1909 | CAMERA | Event | ev03210c000.nsbmd | cmr00/eye/lookat | 0 / 0 / 0 | ev03210c000.nsbca(84f,3obj,moves=eye+lookat) |
| 1910 | CAMERA | Event | ev04020c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev04020c000.nsbca(252f,4obj,moves=eye+roll+lookat) |
| 1911 | CAMERA | Event | ev05500c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev05500c000.nsbca(614f,4obj,moves=eye+roll+lookat) |
| 1912 | CAMERA | Event | ev05500c000a.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev05500c000a.nsbca(202f,4obj,moves=eye+lookat) |
| 1913 | CAMERA | Event | ev05500c000b.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev05500c000b.nsbca(212f,4obj,moves=eye+roll+lookat) |
| 1914 | CAMERA | Event | ev05500c000c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev05500c000c.nsbca(202f,4obj,moves=eye+roll+lookat) |
| 1915 | CAMERA | Event | ev05520c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev05520c000.nsbca(490f,4obj,moves=eye+roll+lookat) |
| 1916 | CAMERA | Event | ev07500c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev07500c000.nsbca(43f,4obj,moves=eye+roll+lookat) |
| 1917 | CAMERA | Event | ev07510c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev07510c000.nsbca(40f,4obj,moves=eye+roll+lookat) |
| 1918 | CAMERA | Event | ev13540c000.nsbmd | cmr00/eye/eff/roll/lookat | 0 / 0 / 0 | ev13540c000.nsbca(62f,5obj,moves=eye+eff+lookat) |
| 1919 | CAMERA | Event | ev14510c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev14510c000.nsbca(98f,4obj,moves=eye+roll+lookat) |
| 1920 | CAMERA | Event | ev14520c000.nsbmd | cmr00/eye/roll/foot/lookat | 0 / 0 / 0 | ev14520c000.nsbca(62f,5obj,moves=eye+lookat) |
| 1921 | CAMERA | Event | ev14520c000b.nsbmd | cmr00/eye/roll/foot/lookat | 0 / 0 / 0 | ev14520c000b.nsbca(94f,5obj,moves=eye+roll+foot+lookat) |
| 1922 | CAMERA | Event | ev14540c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev14540c000.nsbca(52f,4obj,moves=eye+lookat) |
| 1923 | CAMERA | Event | ev15500c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev15500c000.nsbca(273f,4obj,moves=eye+roll+lookat) |
| 1925 | CAMERA | Event | ev18000c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev18000c000.nsbca(77f,4obj,moves=eye+lookat) |
| 1926 | CAMERA | Event | ev18000c000c.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev18000c000c.nsbca(77f,4obj,moves=eye+lookat) |
| 1927 | CAMERA | Event | ev18000c000d.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev18000c000d.nsbca(92f,4obj,moves=eye+roll+lookat) |
| 1928 | CAMERA | Event | ev18000c000x.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev18000c000x.nsbca(233f,4obj,moves=eye+lookat) |
| 1929 | CAMERA | Event | ev21592c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | - |
| 1930 | CAMERA | Event | c02cam.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | c02cam.nsbca(15f,4obj,moves=eye+lookat) |
| 1931 | CAMERA | Event | ev29515c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev29515c000.nsbca(62f,4obj,moves=eye+roll+lookat) |
| 1932 | CAMERA | Event | ev29518c000.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | ev29518c000.nsbca(37f,4obj,moves=eye+roll+lookat) |
| 2816 | CAMERA | Maps / environments | C01I00.nsbmd | C01I00/eye/lookat/pos | 0 / 0 / 0 | C01I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 2948 | CAMERA | Maps / environments | C02I00.nsbmd | C02I00/eye/lookat/pos | 0 / 0 / 0 | C02I00.nsbca(47f,4obj,moves=eye+lookat+pos) |
| 3070 | CAMERA | Maps / environments | C04I00.nsbmd | C04I00/eye/lookat/pos | 0 / 0 / 0 | C04I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 3392 | CAMERA | Maps / environments | D12I00.nsbmd | D12I00/eye/lookat/pos | 0 / 0 / 0 | D12I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 4424 | CAMERA | Maps / environments | M01I00.nsbmd | M01I00/eye/lookat/pos | 0 / 0 / 0 | M01I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 4506 | CAMERA | Maps / environments | M02I00.nsbmd | M02I00/eye/lookat/pos | 0 / 0 / 0 | M02I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 4576 | CAMERA | Maps / environments | M03I00.nsbmd | M03I00/eye/lookat/pos | 0 / 0 / 0 | M03I00.nsbca(100f,4obj,moves=eye+pos) |
| 4677 | CAMERA | Maps / environments | M05I00.nsbmd | M05_Camera_Set/M05I00/eye/lookat/pos/pos_ctr | 0 / 0 / 0 | M05I00.nsbca(46f,6obj,moves=eye+pos+pos_ctr) |
| 4708 | CAMERA | Maps / environments | M07I00.nsbmd | M07I00/eye/lookat/pos | 0 / 0 / 0 | M07I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 4739 | CAMERA | Maps / environments | M08I00.nsbmd | M08I00/eye/lookat/pos | 0 / 0 / 0 | M08I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 4794 | CAMERA | Maps / environments | M09I00.nsbmd | M09I00/eye/lookat/pos | 0 / 0 / 0 | M09I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 4911 | CAMERA | Maps / environments | M10I00.nsbmd | M10I00/eye/lookat/pos | 0 / 0 / 0 | M10I00.nsbca(47f,4obj,moves=eye+pos) |
| 4955 | CAMERA | Maps / environments | M11I00.nsbmd | M11I00/eye/lookat/pos | 0 / 0 / 0 | M11I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 5038 | CAMERA | Maps / environments | M12I00.nsbmd | M12I00/eye/lookat/pos | 0 / 0 / 0 | M12I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 5104 | CAMERA | Maps / environments | M13I00.nsbmd | M13I00/eye/lookat/pos | 0 / 0 / 0 | M13I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 5662 | CAMERA | Maps / environments | T01I00.nsbmd | T01I00/eye/lookat/pos | 0 / 0 / 0 | T01I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 5734 | CAMERA | Maps / environments | T02I00.nsbmd | T02I00/eye/lookat/pos | 0 / 0 / 0 | T02I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 5873 | CAMERA | Maps / environments | X02I00.nsbmd | X02I00/eye/lookat/pos | 0 / 0 / 0 | X02I00.nsbca(46f,4obj,moves=eye+lookat+pos) |
| 6284 | CAMERA | Characters | mp0200sc.nsbmd | cmr00/eye/roll/lookat | 0 / 0 / 0 | mp0200sc.nsbca(81f,4obj,moves=eye+lookat) |
| 482 | FX_ANCHOR | Effects | b006011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b006011.nsbca(21f,3obj,moves=cns) |
| 493 | FX_ANCHOR | Effects | b007211.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b007211.nsbca(24f,3obj,moves=cns) |
| 500 | FX_ANCHOR | Effects | b008111.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b008111.nsbca(22f,3obj,moves=cns+eff01) |
| 530 | FX_ANCHOR | Effects | b014051.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b014051.nsbca(15f,3obj,moves=cns+eff01) |
| 537 | FX_ANCHOR | Effects | b015031.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b015031.nsbca(22f,3obj,moves=cns) |
| 567 | FX_ANCHOR | Effects | b020041.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b020041.nsbca(20f,3obj,moves=cns+eff01) |
| 574 | FX_ANCHOR | Effects | b021041.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b021041.nsbca(19f,3obj,moves=cns+eff01) |
| 596 | FX_ANCHOR | Effects | b023101.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b023101.nsbca(18f,3obj,moves=cns) |
| 607 | FX_ANCHOR | Effects | b100041.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b100041.nsbca(24f,3obj,moves=cns+eff01) |
| 614 | FX_ANCHOR | Effects | b101041.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b101041.nsbca(25f,3obj,moves=cns+eff01) |
| 620 | FX_ANCHOR | Effects | b102031.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b102031.nsbca(20f,3obj,moves=cns+eff01) |
| 627 | FX_ANCHOR | Effects | b103041.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b103041.nsbca(26f,3obj,moves=cns+eff01) |
| 633 | FX_ANCHOR | Effects | b104041.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b104041.nsbca(26f,3obj,moves=cns+eff01) |
| 641 | FX_ANCHOR | Effects | b105041.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b105041.nsbca(23f,3obj,moves=cns+eff01) |
| 650 | FX_ANCHOR | Effects | b106051.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b106051.nsbca(19f,3obj,moves=cns+eff01) |
| 658 | FX_ANCHOR | Effects | b107061.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b107061.nsbca(23f,3obj,moves=cns+eff01) |
| 667 | FX_ANCHOR | Effects | b108061.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b108061.nsbca(25f,3obj,moves=cns+eff01) |
| 682 | FX_ANCHOR | Effects | b109041.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b109041.nsbca(24f,3obj,moves=cns+eff01) |
| 693 | FX_ANCHOR | Effects | b110051.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b110051.nsbca(17f,3obj,moves=cns+eff01) |
| 706 | FX_ANCHOR | Effects | b111101.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b111101.nsbca(31f,3obj,moves=cns+eff01) |
| 717 | FX_ANCHOR | Effects | b112081.nsbmd | out/cns/eff01 | 0 / 0 / 0 | b112081.nsbca(19f,3obj,moves=cns+eff01) |
| 995 | FX_ANCHOR | Effects | et2501.nsbmd | out/cns/eff01 | 0 / 0 / 0 | et2501.nsbca(35f,3obj,moves=cns+eff01) |
| 1055 | FX_ANCHOR | Effects | ev004_stone2.nsbmd | out2 | 0 / 0 / 0 | ev004_stone2.nsbca(106f,1obj,moves=); BMA ev004_stone2.nsbma |
| 1056 | FX_ANCHOR | Effects | ev004_stone3.nsbmd | out2 | 0 / 0 / 0 | ev004_stone3.nsbca(106f,1obj,moves=); BMA ev004_stone3.nsbma |
| 1440 | FX_ANCHOR | Effects | ev999993321.nsbmd | out/cns_tr/eff001 | 0 / 0 / 0 | ev999993321.nsbca(10f,3obj,moves=cns_tr+eff001) |
| 1533 | FX_ANCHOR | Effects | z008111.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z008111.nsbca(19f,3obj,moves=cns+eff01) |
| 1537 | FX_ANCHOR | Effects | z009021.nsbmd | position_out/cns/effect_null | 0 / 0 / 0 | z009021.nsbca(26f,3obj,moves=cns+effect_null) |
| 1549 | FX_ANCHOR | Effects | z013011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z013011.nsbca(23f,3obj,moves=cns+eff01) |
| 1573 | FX_ANCHOR | Effects | z023011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z023011.nsbca(18f,3obj,moves=cns+eff01) |
| 1585 | FX_ANCHOR | Effects | z026011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z026011.nsbca(19f,3obj,moves=cns+eff01) |
| 1603 | FX_ANCHOR | Effects | z030011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z030011.nsbca(22f,3obj,moves=cns+eff01) |
| 1608 | FX_ANCHOR | Effects | z031011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z031011.nsbca(24f,3obj,moves=cns) |
| 1612 | FX_ANCHOR | Effects | z032021.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z032021.nsbca(18f,3obj,moves=cns+eff01) |
| 1617 | FX_ANCHOR | Effects | z033111.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z033111.nsbca(25f,3obj,moves=cns+eff01) |
| 1633 | FX_ANCHOR | Effects | z037211.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z037211.nsbca(13f,3obj,moves=cns+eff01) |
| 1635 | FX_ANCHOR | Effects | z038111.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z038111.nsbca(22f,3obj,moves=cns+eff01) |
| 1639 | FX_ANCHOR | Effects | z039021.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z039021.nsbca(22f,3obj,moves=cns+eff01) |
| 1651 | FX_ANCHOR | Effects | z041231.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z041231.nsbca(22f,3obj,moves=cns+eff01) |
| 1660 | FX_ANCHOR | Effects | z043211.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z043211.nsbca(24f,3obj,moves=cns+eff01) |
| 1673 | FX_ANCHOR | Effects | z048011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z048011.nsbca(14f,3obj,moves=cns+eff01) |
| 1683 | FX_ANCHOR | Effects | z049231.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z049231.nsbca(24f,3obj,moves=cns+eff01) |
| 1693 | FX_ANCHOR | Effects | z051111.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z051111.nsbca(17f,3obj,moves=cns) |
| 1707 | FX_ANCHOR | Effects | z053011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z053011.nsbca(14f,3obj,moves=cns+eff01) |
| 1714 | FX_ANCHOR | Effects | z054011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z054011.nsbca(15f,3obj,moves=cns+eff01) |
| 1724 | FX_ANCHOR | Effects | z056111.nsbmd | out/eff01 | 0 / 0 / 0 | z056111.nsbca(28f,2obj,moves=eff01) |
| 1736 | FX_ANCHOR | Effects | z059121.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z059121.nsbca(24f,3obj,moves=cns+eff01) |
| 1744 | FX_ANCHOR | Effects | z060111.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z060111.nsbca(22f,3obj,moves=cns+eff01) |
| 1758 | FX_ANCHOR | Effects | z064011.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z064011.nsbca(26f,3obj,moves=cns) |
| 1771 | FX_ANCHOR | Effects | z065221.nsbmd | out/cns/rot/eff01 | 0 / 0 / 0 | z065221.nsbca(24f,4obj,moves=cns+eff01) |
| 1793 | FX_ANCHOR | Effects | z069131.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z069131.nsbca(21f,3obj,moves=cns+eff01) |
| 1817 | FX_ANCHOR | Effects | z072231.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z072231.nsbca(18f,3obj,moves=cns+eff01) |
| 1825 | FX_ANCHOR | Effects | z073221.nsbmd | out/eff01 | 0 / 0 / 0 | z073221.nsbca(20f,2obj,moves=eff01) |
| 1856 | FX_ANCHOR | Effects | z079221.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z079221.nsbca(25f,3obj,moves=cns) |
| 1860 | FX_ANCHOR | Effects | z080121.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z080121.nsbca(26f,3obj,moves=cns+eff01) |
| 1871 | FX_ANCHOR | Effects | z081141.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z081141.nsbca(22f,3obj,moves=cns) |
| 1884 | FX_ANCHOR | Effects | z084021.nsbmd | out/cns/eff01 | 0 / 0 / 0 | z084021.nsbca(19f,3obj,moves=cns) |
| 42 | ATTACH_ANCHOR | Characters | ms06_jspark_ew.nsbmd | global/weapon | 0 / 0 / 0 | cut_01.nsbca(75f,2obj,moves=weapon) |
| 44 | ATTACH_ANCHOR | Characters | ms07_shinra_ew.nsbmd | global/weapon | 0 / 0 / 0 | cut_01.nsbca(87f,2obj,moves=weapon) |
| 45 | ATTACH_ANCHOR | Characters | ms07_shinra_ew.nsbmd | global/weapon | 0 / 0 / 0 | cut_01.nsbca(51f,2obj,moves=weapon) |
| 46 | ATTACH_ANCHOR | Characters | ms07_shinra_ew.nsbmd | global/weapon | 0 / 0 / 0 | cut_02.nsbca(10f,2obj,moves=weapon) |
| 47 | ATTACH_ANCHOR | Characters | ms07_shinra_ew.nsbmd | global/weapon | 0 / 0 / 0 | cut_03.nsbca(27f,2obj,moves=weapon) |
| 232 | ATTACH_ANCHOR | Characters | s065b.nsbmd | root/pos1/pos2/pos3 | 0 / 0 / 0 | ren_in.nsbca(17f,4obj,moves=pos1+pos2+pos3);ren_out.nsbca(14f,4obj,moves=pos1) |
| 6286 | ATTACH_ANCHOR | Characters | mp0208bw.nsbmd | global/weapon | 0 / 0 / 0 | attack1a.nsbca(22f,2obj,moves=weapon) |
| 3722 | MAP_ROOT | Maps / environments | decoded.nsbmd | F06M0000 | 0 / 0 / 0 | - |
| 3773 | MAP_ROOT | Maps / environments | decoded.nsbmd | world_root | 0 / 0 / 0 | - |
| 6209 | MAP_ROOT | Maps / environments | decoded.nsbmd | Z02MO01A | 0 / 0 / 0 | - |
| 6285 | POS_TABLE | Characters | mp0200sp.nsbmd | pos_00/b1/b2/b3/b4/f1/f2/f3/f4 | 0 / 0 / 0 | - |

## Remaining

- No open research question on the 155 contexts.
- Open product decision (not in this task): whether the Models tab should show a distinct "node-only rig, no mesh" state for these 155 instead of the generic "Empty geometry" converter error. This is a classification and label change only. It cannot make a thumbnail.
- No change was made to the accepted workspace or ROM. No product code, build, exe, or GUI was touched.

## Measurements

- E1 contexts: 155. All inventory-only (`admitted == 0`). All `fullError` contains `Empty geometry: the converter exported no mesh`.
- Groups: Characters 41, Effects 56, Monsters 5, Event 32, Maps 21.
- Buckets: CAMERA 88, FX_ANCHOR 56, ATTACH_ANCHOR 7, MAP_ROOT 3, POS_TABLE 1.
- Native model: all BMD0 v2, one `MDL0` section, model header at 0x44, 1 model entry.
- Shapes per model: 0 (all 155). Materials: 0. Vertices: 0. Polygons: 0. Triangles: 0. Quads: 0. Bounds: all zero.
- Node counts: 1 to 12 (distribution above).
- Render commands: 0 shape draws and 0 material binds in all 155. Opcode sets: `{00,01,26}` ×148; `{00,01,06}` ×5; `{00,01,06,26,46}` ×2.
- Native file size: min 252 B, max 760 B, median 368 B, total 58,056 B.
- Sibling members across 150 containers: 151 BCA0, 151 bcfg, 2 BMA0, 0 BMD0. 5 contexts have no siblings. One container (4955, M11I00.chr) has two bcfg files (`M11I00.bcfg`, `T00I00.bcfg`).
- BCA: 151 files across 150 contexts; 147 contexts with 1, 1 context (232) with 2, 2 contexts with 1 BCA + 1 BMA, 5 with none.
- BCA checks: 151/151 `Num Objects` equals model node count; frames 10 to 614; 148/151 move at least one node; 3 constant-only (56, 1055, 1056).
- BMA: 2 (1055, 1056), material name present in MAT0 dictionary, model material count 0.
- Apicula plain convert: 155/155 exit 0, stderr empty, `Wrote 1 DAE, 0 PNGs`, DAE 365 B, 0 geometry, 0 mesh, 0 nodes, 0 animations.
- Apicula product-shaped convert with BCA + `--all-animations`: 150/150 exit 0, 365 B DAE, 0 geometry, 0 animations.
- Map containers holding a root E1 context: F06.amdj 28 contexts (27 OK), F07.amdj 24 (23 OK), Z02M01.amdj 18 (17 OK).
- Related-name BMD0: 16 E1 contexts have one elsewhere; 10 point to other E1 rigs; 6 point to separate clean base mesh contexts (5 monster `_c` rigs and `ms10_daijya_c`), which are different models. The 3 decoded map roots also show name matches only because every map piece leaf is named `decoded.nsbmd`; those are unrelated.

## Defects

- No converter defect. Apicula faithfully reports 0 pieces and writes a geometry-less DAE for a geometry-less model. It exits 0 and writes no misleading mesh.
- No loader defect in the refusal. `DqixModelGeometry.Read` correctly refuses a DAE with 0 geometries. It does not guess geometry.
- One classification/UX gap: 155 valid node-only rig contexts are reported with the generic "Empty geometry" converter message. The loader also stages BCA files and runs apicula for them, although `shapeCount == 0` could be detected from the native header first. This costs work but does not change the result. 0 models become previewable from fixing it.
- Data notes, not product defects: 3 BCA clips are constant-only (56, 1055, 1056); 2 BMA target absent materials (1055, 1056).
- This diagnosis changes nothing in the workspace or ROM.

## Integration

- Doc committed on branch `work/q4c-empty-geometry` (from `a3340cb`), pushed to `origin` and `gitlab-dqix`. Not merged to `release/v1.0-integration`; Master integrates.
- No product code, build, exe, or GUI change in this branch. No change to `C:\Users\johnn\Desktop\dqix-wt\master`.
- Evidence: `J:\q4c-empty-geometry\e1-classified.tsv`, `full-table.md`, `examples-proof.json`, `nsbmd-parsed.json`, `apicula-probe.json`, `apicula-anim-probe.json`, `bca-probe.json`, `e1-buckets.json`, `related-bmd.json`, and scripts in `J:\q4c-empty-geometry\scripts\`.
- Pinned converter remains required and unchanged.

## Next action

- Accept the 155 as correctly refused: node-only rigs with no mesh. Do not schedule a converter or native mesh fix for them for the thumbnail goal; it recovers 0.
- Optional small product item for Master: in the model loader, read the native `shapeCount` byte and return a specific "Node-only rig (no mesh)" classification before calling apicula. This explains all 155 with one accurate message and avoids needless converter calls. It does not add a preview.
- For the phase goal (every model previewable with working thumbnails), continue in Jay's order: thumbnails, small converter items, then the non-E1 refusal buckets (E4 concave quad 12, E3 no output opcode 0x48 4, E5 invalid number 3, E6 cache limit 1), then pink and withheld animations. The 155 E1 contexts cannot yield a mesh preview without placeholder geometry, which is forbidden.

## Blockers

- No blocker for this diagnosis.
- For any preview of the 155: there is no geometry in the source and no safe fix creates one. Needs a product decision on how to label these contexts (the refusal is already correct). Not a data recovery problem.
