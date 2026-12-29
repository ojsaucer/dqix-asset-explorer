# Native pixel-difference cause: candidate stage and thumbnail

Date: 2026-12-29
Branch: `work/agent1-native-decode-2026-12-29`
Prepared workspace: `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
Large captures: `J:\dqix-native-pixel-diff-cause-2026-12-29`

## Finding

The two reported differences do not share a root cause. The full candidate-stage count is primarily a filename-sequence comparison after Apicula omits nine candidate identities. The thumbnail split is at UV input: the native mesh and the Apicula DAE mesh disagree on a subset of V coordinates before the same shared rasterizer runs. No product or rendering source was changed in this investigation.

## Full candidate stage

The retained paired capture on J: contains 21,136 native PNGs and 21,127 Apicula PNGs. Numeric names (`iNNNNNNN.png`) are emission-order IDs, not stable resource identities. At the same numeric name, 7,204 rows have the same candidate identity and 13,923 have different identities. The first divergence is `i0007205.png`: Apicula has `d_m702_00`, while native has `d_m701_00`. The earlier pixel pass counted 13,901 differing same-name pairs; 22 of the 13,923 different-identity pairs happen to have equal decoded pixels. Thus the 13,901 count is not 13,901 mismatches for the same resource.

All nine Apicula omissions are explained by two causes:

| Cause | Missing candidate identities | Apicula evidence |
| --- | --- | --- |
| Quoted palette reference | `d_m701_00` (`d_m701.nsbmd`, palette field `d_m700_00$82$cc$`) | `info` review says palette lookup attempted as `'"d_m700_00$82$cc$"'`, then reports no unambiguous material/pattern palette reference. |
| Unsupported model render command | `z038a_00`, `z038a_01`, `z038a_f_00`, `z038a_f_01`, `z038c_00`, `z038c_01`, `z038c_f_00`, `z038c_f_01` | Four context logs fail respectively for `z038a`, `z038a_f`, `z038c`, and `z038c_f` with `unknown render command opcode: 0x48`. Each model has two referenced texture candidates. |

These omissions shift later numeric names. For example, native emits `mapt_142` through `mapt_150` at `i0021128.png` through `i0021136.png`; Apicula's lower sequence numbers hold the same tile resources. A same-name pixel comparison at the first divergence is consequently comparing different resources: at `i0007205.png`, the first pixels are Apicula `#FF948C94` and native `#FF31425A`. This is a name/identity pairing defect in the comparison, plus nine real Apicula candidate omissions. It is not evidence that those two decoders produced different pixels for one shared candidate.

There is no model-to-raster boundary in this stage. `CandidateNitro` inspects Nitro metadata, resolves texture/palette references and writes decoded source images; it does not make a model part list or rasterize a model. Per-part draw order and vertex data therefore cannot explain the candidate-stage PNG count. The stage's source and output manifest identities are the appropriate comparison boundary.

## Thumbnail boundary: `em0010.nsbmd`

I instrumented `GenerateMaster` for one model, source SHA-256 `a3c39687eaba3b02a8116995570091d9126f29e4a44860800dd593416132c0ea`. The native interpretation mesh and the mesh read from Apicula's DAE each contain 11 parts in the same material order. The canonical output is 256×256; it differs at 10,572 pixels. Both generator paths use the shared pose/rasterizer implementation after their respective mesh inputs are prepared.

| Part | Material | Triangles native / Apicula | Texture pixels | UVs native / Apicula | Changed UV components | V pairs equal to `1 - native V` | Position max delta | Alpha / culling / visibility |
| ---: | --- | ---: | --- | ---: | ---: | ---: | ---: | --- |
| 0 | `Material380` | 8 / 8 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 1 | `Scene_Material` | 12 / 12 | untextured flat white | 0 / 220 | 0 | 0 | < 5.47e-7 | equal; hidden in both |
| 2 | `Material25_copy` | 4 / 4 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 3 | `Material26_copy` | 4 / 4 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 4 | `Material27_copy` | 4 / 4 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 5 | `Material25` | 16 / 16 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 6 | `Material26` | 16 / 16 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 7 | `Material27` | 16 / 16 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 8 | `Material373` | 8 / 8 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 9 | `Material374` | 8 / 8 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |
| 10 | `Material375` | 8 / 8 | equal | 220 / 220 | 36 | 36 | < 5.47e-7 | equal |

All 11 per-part index arrays match, so the order of triangles within each part is the same; part order and triangle counts also match. On all 10 textured parts, native and Apicula resolve 34×34 RGBA textures with equal pixel-byte SHA-256 values. The DAE names are base64-encoded forms of the native texture names (for example `bWVyYW1pXzIAAAAAAAAAAA==` for `merami_2`); the resolved texture bytes still match. The 36 changed UV components per textured part are 18 V coordinates, each equal to `1 - native V`. One example at UV entry 16 is native V `0.029411764705882353` versus Apicula V `0.97058823529411764`. The maximum position component delta is `5.46875e-7`, consistent with the native values being written to DAE at lower decimal precision; no position component differs by more than `1e-6`.

Polygon alpha, double-sided state and hidden-node state match per part. Both mesh `SourceColors` lists are empty; the hidden `Scene_Material` is flat white in both paths. Camera centers/radii differ only by roughly `1e-7` from the same geometry precision. The evidence therefore places the meaningful input split at the UV stream, not texture/palette selection, part ordering, indices, transparency or culling. It does not prove that applying a UV transform would make every pixel equal; this report makes no such fix or parity claim.

## Evidence location and limits

- Full candidate outputs, `candidates.csv`, review rows and Apicula logs: `J:\dqix-native-pixel-diff-cause-2026-12-29\stage-capture-1`. These contain generated images and remain on J:, not in Git.
- Thumbnail PNGs and raw per-part capture: `J:\dqix-native-pixel-diff-cause-2026-12-29\thumbnail-em0010-boundary-7`. These remain on J:, not in Git.
- Compact committed evidence: [evidence.json](../../artifacts/native-pixel-diff-cause-2026-12-29/evidence.json). It records the candidate identities/reasons and the thumbnail per-part measurements.
- Reproduction/inspection scripts: `scripts/Capture-DqixCandidateParityInputs.ps1`, `scripts/Inspect-DqixCandidateParityCapture.ps1`, `scripts/Inspect-DqixCandidateMissingReferenceReasons.ps1`, `scripts/Inspect-DqixThumbnailRenderInputs.ps1`, and `scripts/Make-DqixPixelDiffCauseEvidence.ps1`.

This is one thumbnail model boundary capture, not a 40-model root-cause classification. The 13,901 candidate-stage pixel count is retained as a previous same-numeric-name measurement; the fresh candidate capture reproduces the identity divergence and all nine omission causes. No ROM bytes were written, no app was built, and no full gate was run.
