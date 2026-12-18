# Model export fidelity evidence (2026-12-18)

> Follow-up: the glTF geometry parity defect recorded below was fixed on branch `work/agent1-gltf-geometry`; see `docs/workbench/model-gltf-geometry-parity-2026-12-18.md`.

Branch: `work/agent1`. Canonical base: `8859a5e4a67528529e542826899d4a671d9e8714` (`gitlab-dqix/release/v1.0-integration`, fetched and checked with `git ls-remote`; `1ac2645d5f3423e8c9b94c4bee9aec4e31eeab25` is an ancestor of it).
Scope: portable textured OBJ bundles, validated glTF textures/materials, production binding reuse, named exceptions, Blender validation against the app preview, regression tests.
Constraints kept: `v0.8` untouched; no exe build; raw export path untouched; no guessed texture associations; binding rules shared with Agent 2/3 not relaxed.

## Completed

### Code changes

- `DqixModelResources.cs` and its exact mirror `src/DqixDesktop/DqixModelResources.cs`:
  - OBJ export now writes a portable bundle: `.obj`, `.mtl`, real PNG texture files with safe relative filenames, `.bundle.json` and `.skeleton.json`. Normalized `vt` UVs (`u, 1-atlasV`) are written; every material writes `d 1.000000`; textured materials write `map_Kd` and, only when alpha is present, `map_d`; untextured materials carry the named refusal reason instead of a guessed map.
  - OBJ bundle bindings reuse production rules through `ResolveGameRuleExportBindings` / `ResolveExportBindings`. The compatibility fallback is limited to production static-evidence parser errors and is named in the manifest warnings.
  - Compact NSBMD node rotations now decode all nine Nitro pivot-matrix forms and the negate flags (previously a Y-axis-only approximation).
  - Shape GPU `MTX_RESTORE` (0x14) and `MTX_SCALE` (0x1B) commands are parsed; per-vertex restored matrix-stack slots and post-scale vectors are applied to OBJ positions and normals. Matrix-stack expressions for restored slots are snapshotted when the render script draws the shape, and their inverse binds are collected/loaded before evaluation.
  - Signed 10-bit vertex coordinates and 10-bit normal components are sign-extended (fixes `z013010`'s `-0.5` decoded as `15.5`); `RestWorld` no longer multiplies child translation by child scale; OBJ geometry uses the preview-space evaluator (linear scale only, translation unscaled).
- `DqixModelPreview.cs`: GUI `ExportGltf` reuses `resources.ResolveExportBindings`.
- glTF export: production provenance/content hashes recorded in material extras; alpha mode only when the texture carries transparency; external images written under `images/` with a `.bundle.json` manifest carrying file hashes.
- Regression tests extended in `Test-DqixGltfExternalTexture.ps1`, `Test-DqixGltfExport.ps1` and `Test-DqixModelAutoLoad.ps1` for OBJ bundle contents, relative paths, safe uncommon filenames, alpha `map_d`, refusal reasons, manifest hashes and glTF material metadata.
- The 117 pink models remain named exceptions; the full model list and reasons are in `docs/workbench/model-viewer-pink-textures-2026-12-18.md`. Breakdown: 183 materials / 117 models = 114 materials / 56 models proved area chain lacks the name; 60 / 53 no unique or identical bank copy; 7 / 6 non-printable raw name with no own TEX0; 1 / 1 unsupported rotation (`S14M04E1`); 1 / 1 missing palette (`M12M0303`).

### Commands used

```bash
# compile (cached)
DQIX_COMPILE_CACHE='C:/Users/johnn/Desktop/dqix-wt/agent1/TEXTURE_LIBRARY_V2.work/agent1-obj-2026-12-18/compile-cache' \
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File 'TEXTURE_LIBRARY_V2.work/agent1-obj-2026-12-18/compile.ps1'

# regression tests (each run in the worktree)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixGltfExternalTexture.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixGltfExport.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixExportSafety.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixModelAutoLoad.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixHelperDrift.ps1

# 8-case OBJ + glTF exports (hash list in cases16.log)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File 'TEXTURE_LIBRARY_V2.work/agent1-obj-2026-12-18/export_cases.ps1'

# app preview through the real cached model index + LoadThumbnail + DqixModelRasterizer
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File 'TEXTURE_LIBRARY_V2.work/agent1-obj-2026-12-18/app_preview_render_all.ps1' -OutRoot 'C:\Users\johnn\AppData\Local\Temp\dqix-blender-out2'

# Blender 3.6.23 import/render matrix (7 OBJ + 7 glTF)
bash TEXTURE_LIBRARY_V2.work/agent1-obj-2026-12-18/run_blender2.sh
```

Scratch logs and images are under the gitignored `TEXTURE_LIBRARY_V2.work/agent1-obj-2026-12-18/` and `C:/Users/johnn/AppData/Local/Temp/dqix-blender-out2/`.

## Verified

### Tests (all exit 0)

| Test | Result |
| --- | --- |
| `Test-DqixGltfExternalTexture.ps1` | 35 checks pass |
| `Test-DqixGltfExport.ps1` | 38 glTF export assertions pass |
| `Test-DqixExportSafety.ps1` | 22 export safety assertions pass |
| `Test-DqixModelAutoLoad.ps1` | 259 checks pass |
| `Test-DqixHelperDrift.ps1` | 18 checks pass, 5 helper pairs equal (including the resource mirror) |

### Exports, geometry and hashes

All 8 cases exported OBJ and glTF successfully. OBJ bounds match the app preview exactly for all 8 cases (size deltas 0.000; B01M05N1 center delta 0.001 is preview rounding).

| Case | Preview center | Preview size | OBJ size delta | Preview parts / triangles | OBJ PNGs | OBJ warnings |
| --- | --- | --- | --- | --- | --- | --- |
| eb0000 | (-0.942,-0.609,1.650) | (31.663,29.761,0.229) | (0,0,0) | 3 / 24 | 2 | none |
| s106 | (0.000,-8.512,0.012) | (22.828,261.930,82.383) | (0,0,0) | 2 / 236 | 2 | none |
| B01M05N1 | (0.000,35.313,0.000) | (280.000,50.625,276.266) | (0,0,0) | 2 / 40 | 2 | none |
| B01M1601 | (0.000,14.000,0.000) | (207.273,26.000,207.273) | (0,0,0) | 1 / 16 | 0 | named refusal `Game-rule binding refused: the proved area chain does not carry f01sta01` |
| z017b | (0.482,4.665,2.263) | (10.811,13.642,14.787) | (0,0,0) | 3 / 149 | 3 | none |
| z013010 | (0.000,0.000,0.000) | (1.000,1.000,0.000) | (0,0,0) | 1 / 2 | 1 | none |
| S04M0003 | (-5.764,9.267,-8.312) | (7.038,6.533,5.296) | (0,0,0) | 3 / 104 | 1 | 2 named refusals (`Game-rule binding refused`; `External binding refused: more than one archive carries s04m00lef01`) |
| ev155000800 | (0.088,29.392,-0.267) | (141.385,55.414,140.993) | (0,0,0) | 28 / 1321 | 7 | none |

Vertex-level cross-check against the cached apicula DAE for the two repaired geometry cases: `z017b` 279 OBJ vertices vs 279 DAE positions, max nearest distance 0.00000; `z013010` 4 vs 4, max nearest distance 0.00000.

Artifact hashes (SHA-256, from `cases16.log`):

| Case | Source | Source SHA-256 | OBJ SHA-256 | MTL SHA-256 | OBJ bundle SHA-256 | Textures |
| --- | --- | --- | --- | --- | --- | --- |
| eb0000 | `eb0000.nsbmd` | `7d3a1803ee289d6f964a637e318a04eb4d21f7c7676a5ee87d91a50ea65ad28d` | `` | `` | `` | 2 |
| s106 | `s106.nsbmd` | `24de1cbf23a6fe0c822978f0745a016a5ea15d4148d890ef703294c87db32663` | `` | `` | `` | 2 |
| B01M05N1 | `decoded.nsbmd` | `1db3bab653947109dc6cc4a106494c007b364c7c25bd69fc9442c700df37489f` | `` | `` | `` | 2 |
| B01M1601 | `decoded.nsbmd` | `be62568f2d6dbc59c253c264a7ffd9202865ba979c09b7930a7b8b65fb2373d1` | `` | `` | `` | 0 |
| z017b | `z017b.nsbmd` | `722ff3c8a90fa785e35640b50051434c1a6ebd1d619a2b9ad0005f0b52e42ec3` | `` | `` | `` | 3 |
| z013010 | `z013010.nsbmd` | `f2874b9be2967790f3eae2146592556ba47e297e3c7a9af3f82aa471c940ac22` | `` | `` | `` | 1 |
| S04M0003 | `decoded.nsbmd` | `1d679074c14becd28725ddc33a0b6c41201bb15be804888a6a8be2050d8460e3` | `` | `` | `` | 1 |
| ev155000800 | `ev155000800.nsbmd` | `b37e9fb35acd4e80838b0e0e49b3fc6342e9edcf28c50921f8ce20ea169644b4` | `` | `` | `` | 7 |

OBJ texture file hashes:

| Case | File | Bytes | SHA-256 |
| --- | --- | --- | --- |
| eb0000 | `eb0000_3.png` | 735 | `bd033d7e161a348f49d4e143410cf984800b5fe9eaa3f0af21fe244c6655d51f` |
| eb0000 | `eb0000_4.png` | 618 | `df1c3d32b950c665342d4afb1f086cf195bf2a9e0f862892ba43e8be1e7f40f0` |
| s106 | `s106_00.png` | 3457 | `dd5c207c0962a54410f30c761584a6c6badbe94822ca8b947ec6898939dbb21e` |
| s106 | `s106_01.png` | 3548 | `5a91cfa404605e828de529ec7bafd680d309e1721ffbc86eb2bfdff9321eef82` |
| B01M05N1 | `f03sky01.png` | 4098 | `ca9ab175d2e993fe8de8e0413995b37400da604bb9764fdb366827ea9acc4e5f` |
| B01M05N1 | `f03sta01.png` | 7341 | `d92eff73d930bef15782e299e5566cbf69b860cc825d628a4f421112d450a0f4` |
| z017b | `z017___00.png` | 603 | `a710b6f4e57a298aeb62230e61caf149655be0efa3d52058cbf800b170c5517d` |
| z017b | `z017___01.png` | 335 | `6e7a3ea8fb93574c4818d53e8e59e1ee9e0634dea83b0df1cede780927c6930c` |
| z017b | `z017___02.png` | 307 | `1116b5ca75ff6d92d4ad91dcb7e3ec278a0769b3848201b450cdb641805433ae` |
| z013010 | `__013010_1.png` | 914 | `d913310f06073f68c3db7c0c4005600ac352f0586602257e02876870d7e13a6b` |
| S04M0003 | `s04m00tre02.png` | 4321 | `58c7d2d225d133aa7d6f8c266ff5231f77f499f6d2e6fa80833f5c5abeeb1b1b` |
| ev155000800 | `ev155000800_1.png` | 265 | `26ead4df8ed8b9660faeeaf50b9f2c651db443d46eb0fd40f8f9029ce0f2e50c` |
| ev155000800 | `ev155000800_2.png` | 265 | `1c21cbced6b4ad1ab6a20d382a561c41e167eee0fbb39baae70cccc754745be9` |
| ev155000800 | `ev155000800_3.png` | 267 | `cfdb29fa97b0dcf9279c8c316169f7462e6e21ae94f52a6d6ba526f4b8427957` |
| ev155000800 | `ev155000800_4.png` | 265 | `b34dc4c163956896482720479fc949aa26c4d1965aaf8e0b59189b943bd1d549` |
| ev155000800 | `ev155000800_5.png` | 266 | `42e13703991e0ff9f3c956aa2a7ea8d27bfe1cdd7b1e42af803b05ac56dd1390` |
| ev155000800 | `ev155000800_6.png` | 265 | `83796c0fccc674fefacccb6dc0f4ea38d0c507fc34910de7ae73efda5487b4f6` |
| ev155000800 | `ev155000800_7.png` | 265 | `c2ffb889afa735af0a4c990bf6c90db04aa6804c5b7ea94fda75273bdee9f968` |

glTF hashes and counts:

| Case | glTF | glTF SHA-256 | BIN | BIN SHA-256 | Images | Materials |
| --- | --- | --- | --- | --- | --- | --- |
| eb0000 | `eb0000.gltf` | `6ef97cec6f2924ef9a0adc1120d5d65137d75de96566e1428a115c9fb32ed791` | `eb0000.bin` | `749939973864cd00f0fbc614d2fb66dd3cf5dcc1d7a0335583b9be319c89b7bd` | 2 | 3 |
| s106 | `s106.gltf` | `4e9b7e258f6916d960d84eaf5f8721eed854c65c8f5fff5bebc19c6261a328e8` | `s106.bin` | `84dd00525b274141ed9ae9087d186ccb2e25c851f824cef14c97c7efc363b182` | 2 | 2 |
| B01M05N1 | `decoded.gltf` | `a2c734ab5b1b5642ee1c5648b9cf10a2cab0c929976c8ce5b9fdcbc85678c970` | `decoded.bin` | `b34aa521493d6aab5c7c7e5281d0c7d35200f23dd6e75685151d245f1be9dee5` | 2 | 2 |
| B01M1601 | `decoded.gltf` | `4a231149ba7f07a5eed309ea5bf4eb1801b4ebe8a49ef64bb5cb64e331751907` | `decoded.bin` | `6d86883a227ba330fbbc4ef1199b6c2b68043bbb9960047225f1825697b2ce16` | 0 | 1 |
| z017b | `z017b.gltf` | `cd974c5d5651151dc0679ad9363e95174e7e52ebb8b084b8f11df8e317636d5c` | `z017b.bin` | `c3e20dff250ed1ed63d2a951afb1e8df4954639714a1f11ddda599032490c557` | 3 | 3 |
| z013010 | `z013010.gltf` | `fe21928a4523083cbe380521c2041a882d266e9999b14cad298c42a760e92f6e` | `z013010.bin` | `5e434034a3f8a9bb29d95c4c69f7740cda50147520136edf33f52b4ab80e9c20` | 1 | 1 |
| S04M0003 | `decoded.gltf` | `9826533b52810e0b890e6c22dce27a9086bd6ef857d84ec054a0a6538b72979c` | `decoded.bin` | `56407aa626cf06bdc0d73e21b29b91d38868093f7cd4a25a7ab386e505d907f4` | 1 | 3 |
| ev155000800 | `ev155000800.gltf` | `2e248f08cf8cc534a2c4f47c2b425fd1362b01c630277da81a1e8086eefea873` | `ev155000800.bin` | `49af3e2f55369b4a01a77494302366a2a3bb5c202607ac1ad3b79a34fa813af5` | 7 | 28 |

For example, `ev155000800` raw-RGBA content hashes recorded in the OBJ manifest (all 28 materials bind 7 unique textures):

- Material280: `7fac692bf10110d173c7583def2ddb4d7bf6cf7b6e0cfcb2212468e8d6facb0e`
- Material290: `a03d2355b53140ddb60b264c84ce3edede46ac1ec398e1663b8f72425fd17a27`
- Material291: `3efa3c92fdb7472fae71be220423d22e34669149e90e192f5e3cbf7cc93ae159`
- Material292: `9ee13bd8b14cb1606b26dbfbc8b10e9ccf63ab5d1d3e8257aa7b898718756f2e`
- Material293: `b4ee464ec9b9656c2fcb863fafe34f9a1eb5a57b4ac3f922782339eae60bf03d`
- Material294: `e5045ba22c6a6130fba73d3cf081465bcf537ec9391da3b8063fb05d884acd5d`
- Material295: `9e31b9d7581f3ca7675f6581eef80c2a8b2762529e29542d72368111f743b69f`
- Material303: `7fac692bf10110d173c7583def2ddb4d7bf6cf7b6e0cfcb2212468e8d6facb0e`
- Material304: `a03d2355b53140ddb60b264c84ce3edede46ac1ec398e1663b8f72425fd17a27`
- Material305: `3efa3c92fdb7472fae71be220423d22e34669149e90e192f5e3cbf7cc93ae159`
- Material306: `9ee13bd8b14cb1606b26dbfbc8b10e9ccf63ab5d1d3e8257aa7b898718756f2e`
- Material307: `b4ee464ec9b9656c2fcb863fafe34f9a1eb5a57b4ac3f922782339eae60bf03d`
- Material308: `e5045ba22c6a6130fba73d3cf081465bcf537ec9391da3b8063fb05d884acd5d`
- Material309: `9e31b9d7581f3ca7675f6581eef80c2a8b2762529e29542d72368111f743b69f`
- Material310: `7fac692bf10110d173c7583def2ddb4d7bf6cf7b6e0cfcb2212468e8d6facb0e`
- Material311: `a03d2355b53140ddb60b264c84ce3edede46ac1ec398e1663b8f72425fd17a27`
- Material312: `3efa3c92fdb7472fae71be220423d22e34669149e90e192f5e3cbf7cc93ae159`
- Material313: `9ee13bd8b14cb1606b26dbfbc8b10e9ccf63ab5d1d3e8257aa7b898718756f2e`
- Material314: `b4ee464ec9b9656c2fcb863fafe34f9a1eb5a57b4ac3f922782339eae60bf03d`
- Material315: `e5045ba22c6a6130fba73d3cf081465bcf537ec9391da3b8063fb05d884acd5d`
- Material324: `9e31b9d7581f3ca7675f6581eef80c2a8b2762529e29542d72368111f743b69f`
- x1: `7fac692bf10110d173c7583def2ddb4d7bf6cf7b6e0cfcb2212468e8d6facb0e`
- x2: `a03d2355b53140ddb60b264c84ce3edede46ac1ec398e1663b8f72425fd17a27`
- x3: `3efa3c92fdb7472fae71be220423d22e34669149e90e192f5e3cbf7cc93ae159`
- x4: `9ee13bd8b14cb1606b26dbfbc8b10e9ccf63ab5d1d3e8257aa7b898718756f2e`
- x5: `b4ee464ec9b9656c2fcb863fafe34f9a1eb5a57b4ac3f922782339eae60bf03d`
- x6: `e5045ba22c6a6130fba73d3cf081465bcf537ec9391da3b8063fb05d884acd5d`
- x7: `9e31b9d7581f3ca7675f6581eef80c2a8b2762529e29542d72368111f743b69f`

### Preview and production binding parity

Preview rerun: exit 0, 8,804 model contexts read from the saved index in 2,491 ms; all 8 cases loaded and rendered.

- GUI vs game-rule binding rows: identical for `eb0000`, `s106`, `B01M05N1`, `z017b`, `z013010`, `ev155000800`; `B01M1601` and `S04M0003` differ only by extra preview refusal diagnostic text. Content/status/alpha/size/texture name agree; named refusal reasons preserved.
- OBJ bundle manifest vs GUI bindings: content hashes and textured/untextured status match for all cases. For models whose textures are the model's own TEX0, the manifest label is `the model's own TEX0` while preview GUI labels them `canonical asset ...` (same content hash); unresolved cases differ only by added preview diagnostics. This is wording, not a texture mismatch.

### Blender 3.6.23 validation

Matrix completed: 14/14 imports and renders exit 0 (`BLENDER2_DONE`).

| Case | OBJ verts / tris / materials / images (links) | glTF verts / tris / materials / images (links) | Preview |
| --- | --- | --- | --- |
| eb0000 | 48 / 24 / 3 / 2 (3) | 48 / 24 / 3 / 2 (3) | gold shards, textured match |
| s106 | 356 / 236 / 2 / 2 (2) | 356 / 236 / 2 / 2 (2) | gold/red sword, textured match |
| B01M05N1 | 80 / 40 / 2 / 2 (2) | 80 / 40 / 2 / 2 (2) | purple ring, textured match |
| B01M1601 | 32 / 16 / 1 / 0 (0) | 32 / 16 / 0 / 0 (0) | white untextured arc; no texture, named refusal |
| z017b | 279 / 149 / 3 / 3 (3) | 279 / 149 / 3 / 3 (3) | OBJ bag monster matches preview; glTF textures/materials load, geometry differs (see Defects) |
| z013010 | 4 / 2 / 1 / 1 (1) | 4 / 2 / 1 / 1 (1) | pink textured plane, OBJ/glTF match bounds and texture |
| S04M0003 | 208 / 104 / 3 / 1 (1) | 208 / 104 / 1 / 1 (1) | 1 textured base + 2 named untextured parts; app preview shows pink indicator, Blender default light grey for untextured parts |
| ev155000800 | 1669 / 1321 / 28 / 7 (28) | 1669 / 1321 / 28 / 7 (28) | pink/purple gradient, textured match |

Inspected renders: `eb0000`, `s106`, `B01M05N1`, `B01M1601`, `z017b`, `z013010`, `S04M0003`, `ev155000800`. Every glTF/OBJ image reference exists on disk and every material with a bound texture has a base-color image link. `eb0000.mtl` confirms normalized `vt` values, `d 1.000000`, and `map_Kd`/`map_d` relative filenames.

## Remaining

- Full 96,568 / 96,568 raw-export hash verification was not rerun in this pass (raw-export path untouched; verification needs the ROM/workspace outputs).
- The GUI executable/window was not opened; app preview was rendered headlessly through the real cached model index, `LoadThumbnail` and `DqixModelRasterizer`.
- glTF geometry parity with the preview/OBJ remains open (see Defects); this pass validates glTF textures, materials and image references.

## Measurements

- 8 representative cases exported; 8,804 cached model contexts read in 2,491 ms.
- Export durations in `cases16.log`: OBJ 18–10,081 ms (B01M05N1 first export includes library work; others mostly <1 s), glTF 15–421 ms.
- Preview load times from `preview_all4.log`: eb0000 576 ms, s106 248 ms, B01M05N1 7,308 ms, B01M1601 851 ms, z017b 284 ms, z013010 271 ms, S04M0003 226 ms, ev155000800 3,026 ms.
- Blender matrix: 14 imports/renders, 512 px each, all exit 0.

## Defects

- **glTF geometry convention (pre-existing, not changed):** glTF exports raw model-space geometry with skin weights. Blender auto-fit bounds differ from app preview by the historical x32/translation convention for all skinned cases. For `z017b`, the pivot-rotation fix removed the huge inverse-bind blow-up, and all 3 textures/materials bind and render; however sub-primitives that use shape GPU `MTX_RESTORE` slots are not re-weighted per vertex in `JOINTS_0/WEIGHTS_0`, so parts of the glTF still look distorted. OBJ geometry is exact to preview for the same case.
- **Untextured material display:** app preview uses its pink missing-texture indicator; Blender renders untextured OBJ/MTL parts with a default light grey material. The manifest and MTL comment keep the named refusal reason; no texture is substituted.
- `z013010` Blender renders look slightly soft because the 34x34 texture is magnified on a 1x1 plane using Blender's linear filtering, while the app preview uses nearest sampling; bounds and texture match.
- No new synthetic regression fixture was added specifically for pivot-rotation/GPU-restore/sign-16 decoding; those fixes are verified by the real `z017b`/`z013010` exports, DAE vertex comparison, preview bounds and Blender matrix. Existing regression suites cover the bundle/texture/material contract.

## Integration

- Production binding shared logic reused; GUI glTF export routes through `ResolveExportBindings`.
- Canonical base includes Agent 3 thumbnail cache changes (HashMemo, cache-hit atlas work), Agent 4 metadata fix, and Agent 2 map merge; no Agent 2/4 files were edited, and Agent 3's canonical changes were preserved.
- Branch `work/agent1` based directly on `gitlab-dqix/release/v1.0-integration` at `8859a5e` (which contains `1ac2645`); no conflicts to resolve at rebase time.
- Only changed files are staged: the two `DqixModelResources.cs` copies, test files, `DqixModelPreview.cs` and this evidence doc.

## Next action

- Review and merge `work/agent1` into `release/v1.0-integration`.
- If glTF geometry parity is required, schedule a follow-up that applies preview-space skinning and per-vertex GPU restore matrices to glTF weights, without changing the existing animation/skin contract blindly.
- Rerun the 96,568 raw-export hash verification when the ROM/output workspace is available.

## Blockers

- GUI window visual confirmation not available in this headless pass.
- glTF geometry fidelity to preview remains a known follow-up defect; texture/material validation is complete.
