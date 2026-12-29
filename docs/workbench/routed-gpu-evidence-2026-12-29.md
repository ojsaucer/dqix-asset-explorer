# Routed GPU Evidence — 2026-12-29

## Parity harness setup

`scripts/Test-DqixRoutedGpuParity.ps1` fixes the prior harness setup faults:

- Temporary decoded-model cache is under the prepared workspace's
  `VIEWER_USER_DATA/routed-parity-*` directory, so it remains within the workspace.
- The harness creates that directory through `DqixViewerStartup.PrivateWorkspaceFolder`,
  which establishes the required current-user ACL before model loading.
- `DQIX_COMPILE_CACHE` points to a persistent compile cache containing atomically published
  helper assemblies. The no-cache path had produced `BadImageFormatException` while loading
  `dqix-symbols-nocache.dll`; the cached helper load succeeded.

The parity run completed and returned exit code 0. Model and map data were read from the
prepared workspace; generated caches were removed after the run. No ROM was written.

## Fresh pixel parity

GPU output was compared pixel-for-pixel with the software rasterizer at 877×195 for static
models and 1034×212 for maps. Similarity is `1 - differing pixels / total pixels`; the
accepted floor is 0.90.

| Routed preview | Sample | Similarity | Differing pixels | Mean absolute channel difference |
| --- | --- | ---: | ---: | ---: |
| Large static model | `chara_sub/e001` | 0.99872 | 219 | 0.0324 |
| Large static model | `chara_sub/s002` | 0.99970 | 52 | 0.0117 |
| Large static model | `chara_sub/s003` | 0.99994 | 11 | 0.0022 |
| Large static model | `chara_sub/s010` | 0.99993 | 12 | 0.0031 |
| Large static model | `chara_sub/s011` | 0.99968 | 55 | 0.0228 |
| Map | `B01M05` | 0.99164 | 1832 | 0.1821 |
| Map | `Z01M01` | 0.99521 | 1051 | 0.0960 |
| Map | `D04M02` | 0.99824 | 386 | 0.0746 |
| Map | `S03` | 0.99324 | 1481 | 0.0979 |
| Map | `Z05M01` | 0.99491 | 1116 | 0.0599 |

All ten samples used the GPU renderer successfully and exceeded the 0.90 floor.

## Model routing checks

The parity harness exercised the browser's `GpuRenderingRequested` method with a real decoded
model result and `DQIX_RENDER_BACKEND=auto`:

| Runtime case | Selected backend | Diagnostic reason | Result |
| --- | --- | --- | --- |
| `chara_sub/e001`, 596 triangles and 6 parts, no active playback | GPU | `GPU selected: large complex static preview (596 triangles, 6 parts)` | Passed |
| Same model with active animation | Software | `software selected: animation playback is active` | Passed |

The map UI routing checks remain as recorded by commit `e73c909`: automatic map preview uses
GPU; `software` and `opengl` environment overrides choose their requested backend; a forced
GPU initialization failure draws with software and records the failure reason.
