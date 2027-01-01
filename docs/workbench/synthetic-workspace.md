# Synthetic ROM-free test workspace (Agent 4)

A small workspace folder for automated UI and Linux testing of the Avalonia app. It needs **no ROM**
and contains **no Dragon Quest IX data**. Every name, number, palette and image is a synthetic test
fixture. `synthetic-workspace-manifest.json` labels the folder as synthetic, and the catalog rows
use clearly synthetic names (`Synthetic Quad`, `Synthetic Cube`, `synthA_00`).

The default **full** mode writes the extra checkpoint parts the native model host needs, so the
real app can open the workspace, select `monster:9001`, open Preview and render a real 3D frame of a
synthetic model with a texture and a clip. The `-Minimal` switch keeps the old fast UI-only layout
for tests that do not need the model host.

## Create the workspace

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\New-DqixSyntheticWorkspace.ps1 `
  -OutputPath J:\dqix-synthetic-workspace-2026-12-31\workspace\dqix-synthetic-workspace

# Old minimal UI-only layout (20 files; Preview shows the explicit checkpoint message):
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\New-DqixSyntheticWorkspace.ps1 `
  -OutputPath J:\dqix-synthetic-workspace-2026-12-31\minimal\workspace -Minimal
```

- The target must be absent or empty. `-Force` replaces an existing folder only when it carries the
  `dqix-synthetic-workspace` manifest kind.
- The generator checks the QA-05 fixture hashes against `tests/qa/synthetic/MANIFEST.json` before it
  uses the fixtures.
- Output is deterministic: no timestamps and fixed file order. Two full runs give the same paths,
  sizes and SHA-256 hashes.
- On the reference machine (2027-01-01): full mode writes **43 files, 3,888,533 bytes** (~3.8 MB);
  script timer 2.1–4.0 s, wall-clock 3.7–3.8 s including PowerShell startup (2 measured runs).
  Minimal mode writes 20 files, 51,754 bytes; script timer 1.3–3.5 s.
- Everything is written with LF line endings and UTF-8 without BOM. PNGs are written with stored
  deflate blocks, so the bytes do not depend on a compiler or graphics library.

## Contents (full mode)

| Path | Purpose |
|---|---|
| `synthetic-workspace-manifest.json` | Synthetic label, full/minimal mode, generator name, fixtures, bundled source/tool entries, per-file sizes and SHA-256 |
| `TEXTURE_LIBRARY/assets.csv` | Three synthetic texture rows (`synthA_00`, `synthA_01`, `synthB_00`) with synthetic palettes and sources |
| `TEXTURE_LIBRARY/thumbnails/*.png`, `textures/*.png` | 32x32 synthetic 4-colour mosaic tiles |
| `TEXTURE_EXPORT/files.csv` | Six synthetic inventory rows: two models, two texture banks, two animation clips. Each model/container member names its synthetic `Parent` so the clip attaches |
| `SEMANTIC_INDEX/semantic-index.json` | Two synthetic monster entities, `monster:9001` Synthetic Quad (`synthA`) and `monster:9002` Synthetic Cube (`synthB`), with a tiny metadata statistics set |
| `SEMANTIC_INDEX/semantic-index.manifest.json` | Complete-manifest contract with the synthetic placeholder ROM hash and output hash |
| `checkpoint/viewer-checkpoint.json` | Full synthetic checkpoint: `Status validated`, `ArtifactValidated true`, `PublicationPerformed false`, `ManifestDirectory MANIFESTS`, `DataWorkspace .`, `CanonicalAssets 3`, `Occurrences 1`, input/manifest hashes and `Synthetic true` |
| `MANIFESTS/assets.csv` | Three synthetic asset rows for the startup service (header + 3 rows) |
| `MANIFESTS/occurrences.csv` | One synthetic occurrence row whose canonical path matches the first asset (header + 1 row) |
| `prepared-database.json` | Synthetic `dqix-prepared-database` schema manifest, `SchemaVersion 2`, matching placeholder ROM hash and data fingerprint |
| `preparation-identity.json` | Synthetic `dqix-preparation-identity` naming one `synthetic` stage in `checkpoint` |
| `stage-synthetic.json` | Synthetic stage receipt with the matching stage key |
| `preparation-run.json` | Synthetic `dqix-preparation-run` record, complete, no game stage ran |
| `Runtime/code/` | Eleven authored helper source files copied unchanged from this repository (`DqixModelResources.cs`, `DqixModelGeometry.cs`, `DqixModelRaster.cs`, etc.) |
| `Runtime/contract/` | Three authored contract metadata JSON files copied unchanged from `data/` |
| `Runtime/tools/apicula-latest-windows/` | Pinned repo converter `apicula.exe` with its `LICENSE.txt` and `SOURCE.txt`; the app verifies its SHA-256 before use |
| `FONT_MASK_LIBRARY/manifest.json` | Empty synthetic font mask list |
| `UNPACKED/synthetic/<code>.nsbmd`, `.nsbtx`, `.nsbca` | Synthetic model, QA-05 texture bank copy and synthetic idle clip for `synthA` and `synthB` |
| `SYNTHETIC_WORKSPACE.txt` | Plain-text warning that the folder holds no game data |

The synthetic placeholder ROM hash is SHA-256 of the text `dqix-synthetic-workspace:no-rom`. It is
not a game hash.

The semantic index marks each monster's model resource `Confidence: verified` and gives its
`Record` as `UNPACKED/synthetic/<code>.nsbmd;sha256=<hash>` because the native model host only
loads a body model whose resource is `verified` with a file hash. This is a synthetic fixture
relation, not game data or a game preparation proof; the file name and hash are synthetic. Texture
and animation resources keep their synthetic records.

### Synthetic model, texture and clip

The generator builds a small Nitro model and clip so the existing native converter and model host
can load it with no ROM:

- **Model** (`synthA.nsbmd`, `synthB.nsbmd`, 1,176 bytes): `BMD0` container with `MDL0` geometry and
  an embedded `TEX0`. One node `root`, one piece `body` with a two-triangle synthetic quad, one
  material `skin` paired with texture `unit` and palette `colors`. The embedded `TEX0` is copied
  from the committed QA-05 `unit.nsbtx` bank with the palette block length set to 512 bytes and the
  palette record offset set relative to the palette block, so the 8x8 4bpp texture decodes to opaque
  grey (`RGB 132,132,132`, last texel transparent). The render script omits `LoadMatrix` so the
  skeleton has one joint and the attached clip resolves. synthB.nsbmd sets its MDL0 info-block name to cube, so it has its own SHA-256 and the two synthetic monsters resolve to distinct renderer contexts; the geometry, material, texture and clip stay the same.
- **Texture bank** (`synthA.nsbtx`, `synthB.nsbtx`, 708 bytes): unchanged byte copy of the QA-05
  `unit.nsbtx` fixture.
- **Clip** (`synthA.nsbca`, `synthB.nsbca`, 140 bytes): rebuilt standard `BCA0` container with one
  joint info block and one animation clip named `idle` (4 frames, one object, constant translation
  curves; the QA-05 clip data is zeroed so the pose is the rest pose).
- The pinned Apicula converter reports `Got 1 model, 1 texture, 1 palette, 1 animation` and writes one
  DAE and one PNG. The real model host loads it on the native path as one part, one texture, two
  triangles, one attached animation and one clip, and selects
  `GPU selected: animated model preview (2 triangles, 1 parts)`.

### Minimal mode

`-Minimal` keeps the old 20-file layout: no `MANIFESTS`, `Runtime`, database schema, preparation
identity or preparation run. Its checkpoint is the old minimal object with only the synthetic ROM
hash. It still contains the same synthetic model, texture bank and clip files under `UNPACKED`, but
Preview reports:

`Model preview unavailable: The prepared checkpoint does not name a readable manifest directory: The checkpoint names no manifest directory.`

The minimal capture is byte-identical to the old UI-only gate capture. Use it for fast UI tests
that do not load the model host.

## Gate test and evidence

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\agent4\Test-DqixSyntheticWorkspace.ps1
```

The gate suite (98 checks, `Gate: true`, ROM-free) creates two full workspaces and one minimal
workspace in the shared external test output root, proves byte-for-byte full determinism and the
under-one-minute limit, checks the manifest, checkpoint parts, bundled files, synthetic model/clip
bytes and catalog hashes, then runs the real Avalonia offscreen probe against the full workspace.
The full probe:

1. clears `DQIX_WORKSPACE` and uses `--workspace <folder>` (no ROM is read or named);
2. opens the workspace with `MainWindowViewModel` and `PreparedWorkspaceCatalogService`;
3. waits for the monster list (two items), selects `monster:9001` Synthetic Quad and opens the
   Statistics tab;
4. renders `MainWindow` at 150% to a `RenderTargetBitmap` (`1350x850`), saves the PNG and checks real
   pixels: unique colours, non-background percent and saturated synthetic tile pixels;
5. switches to Preview, waits for the native model host to render the synthetic model, verifies one
   rendered part, one texture, two triangles, one attached animation, one clip and the GPU backend,
   saves `synthetic-workspace-preview-tab.png`, crops the viewport to
   `synthetic-workspace-preview-frame.png`, and checks the crop pixels and SHA-256.

The minimal probe checks the old UI-only open/list/select/capture path and the explicit checkpoint
message.

Evidence from the 2027-01-01 Windows run is in `J:\dqix-synthetic-workspace-2026-12-31\`:
`workspace\dqix-synthetic-workspace` (clean full workspace), `determinism\full-run1`,
`determinism\full-run2`, `logs\generator-run1.log`, `logs\generator-run2.log`,
`probe\run1\report.json`, `probe\run2\report.json`, the capture PNGs under `probe\run1\` and
`probe\run2\`, `minimal\`, and `logs\gate-test.log`.

Measured on the reference machine (Release build, .NET SDK 10.0.11, two clean full probe runs,
two generator runs and the gate run):

| Measure | Value |
|---|---|
| Workspace size | 43 files, 3,888,533 bytes (~3.8 MB); minimal 20 files, 51,754 bytes |
| Generation time | 2.15 s and 3.96 s script timer; 3.75 s and 3.82 s wall-clock (full); minimal 1.3–3.5 s script timer |
| App open to list (in-process `InitializeAsync`) | 614 ms / 452 ms in the two clean evidence runs (range 394–846 ms across repeats) |
| First rendered frame (Statistics, window show, thumbnails, render and pixel check) | 8.55 s / 8.16 s clean runs (gate 12.9 s; range 5.0–14.2 s across repeats) |
| First rendered 3D model frame (open through Preview frame presented) | 11.37 s / 11.67 s clean runs (gate 15.97 s; range 11.4–29.6 s across repeats; cold J: cache runs were slower) |
| Statistics capture | 1350x850 PNG; 3,564 distinct colours; 9.85% non-background sampled pixels; `notBlank=true` |
| Preview tab capture | 1350x850 PNG; 3,786 distinct colours; 13.70% non-background sampled pixels; `notBlank=true` |
| 3D viewport crop (`synthetic-workspace-preview-frame.png`) | 767x319 PNG; 316 distinct colours; **16.34% non-background** sampled pixels; 414 colourful pixels; `notBlank=true`; same SHA-256 `a69995be…` in both clean runs |

The viewport crop shows the grey synthetic quad on the dark viewport background with the Preview
status `1 parts · 1 textures · GPU · animated model preview (2 triangles, 1 parts)` and the `Idle`
clip chip. The app emits one expected catalog warning for this small fixture: the canonical embedded
item index matched 0 workspace item rows against its expected 1,178. The monster, texture, model,
animation and all-files categories load normally.

## Launch the app against it on Windows

Build the Avalonia app in Release, then start it with the synthetic workspace and an isolated
preferences file:

```powershell
dotnet build .\src\DqixAvalonia\DqixAvalonia.csproj -c Release
.\src\DqixAvalonia\bin\Release\net10.0-windows\DQIXAssetExplorer.Avalonia.exe `
  --workspace J:\dqix-synthetic-workspace-2026-12-31\workspace\dqix-synthetic-workspace `
  --prefs J:\dqix-synthetic-workspace-2026-12-31\launch-preferences.json `
  --category monsters --select monster:9001 --tab Preview
```

Windows PowerShell 5.1 is required only for the repository's PowerShell suites; the app and probe
use the .NET 10 SDK. On this machine the SDK is at `%LOCALAPPDATA%\dotnet10\dotnet.exe`; the
`C:\Program Files\dotnet` copy is SDK 5 and fails with `NETSDK1045`.

For the headless capture run the probe directly (fourth argument `full` or `minimal`):

```powershell
dotnet run --project .\tests\agent4\DqixSyntheticWorkspaceProbe -c Release --no-launch-profile -- `
  J:\dqix-synthetic-workspace-2026-12-31\workspace\dqix-synthetic-workspace `
  J:\dqix-synthetic-workspace-2026-12-31\probe `
  J:\dqix-synthetic-workspace-2026-12-31\probe\report.json full
```

## What a future Linux build needs to do the same

Nothing here was executed on Linux. The current Avalonia project and probe target `net10.0-windows`,
reference `DqixDesktop` (WinForms, WPF, `System.Drawing`, WGL/`opengl32.dll`) and use WinForms for
the folder picker. The Linux port (Agent 1/2 work) must first retarget the Avalonia app to a shared
`net10.0` core and remove the WinForms/WPF/WGL dependencies; see
`docs/workbench/linux-readiness-2026-12-29.md` and `docs/workbench/rendering-egl-design-2026-12-29.md`.

When that build exists, the same synthetic workspace and probe steps apply with these environment
rules:

- **No ROM and no game environment.** Leave `DQIX_WORKSPACE` unset and pass `--workspace <folder>`;
  pass `--prefs <file>` (for example under `$XDG_CONFIG_HOME` or the test run folder) so tests do not
  write to a user's real preferences. `PreferencesService` and `WorkspaceDiscovery` use
  `Environment.GetFolderPath(LocalApplicationData)`; on Linux that resolves under `$HOME`/`XDG`.
- **.NET 10.** Install the .NET 10 SDK/runtime, set `DOTNET_ROOT` if it is outside the default path,
  and run the probe with the same argument list. The probe must be retargeted from `net10.0-windows`
  to the Linux build's target framework.
- **Display or offscreen surface.** The probe only needs an offscreen surface: `UsePlatformDetect`
  with `RenderTargetBitmap` works under a virtual X11/Wayland display (`xvfb-run -a` or a headless
  compositor) when Avalonia's X11 backend requires one. Once Avalonia.Headless is adopted, the same
  window can render with the headless Skia surface and no display server. No window has to be shown
  on a physical screen.
- **OpenGL for tests.** A GL context is not needed for the UI capture, but the full-mode 3D frame
  needs the Linux model renderer. Use the EGL seam (`IGlContext`): prefer the Mesa surfaceless
  platform (`EGL_PLATFORM=surfaceless`, 1x1 pbuffer fallback), and allow Mesa software GL
  (`llvmpipe`, `LIBGL_ALWAYS_SOFTWARE=1`) **only for diagnostic and automated tests**. Production
  interactive rendering must still require hardware acceleration and fall back cleanly when EGL/GL
  3.3 core is missing.
- **Converter on Linux.** The bundled converter under `Runtime/tools/apicula-latest-windows/` is a
  Windows executable. A Linux port must bundle or resolve its own Apicula/EGL-native path; the
  generator's bundled tool copy does not make Apicula run on Linux.
- **Same checks.** Run the generator twice, compare hashes, then run the full probe and assert the
  report: two monsters, `monster:9001` selected, `notBlank` true for the UI and viewport captures,
  `MODEL_RENDERED`, one rendered part/texture/triangle pair/clip, three-digit non-background
  percentage on the viewport crop, capture PNGs saved and hashed. The captured pixels will differ
  between Windows and Linux font/driver stacks; compare structure and colour presence, not exact PNG
  hashes. Use `-Minimal` with the `minimal` probe mode for fast UI-only jobs.

## What the synthetic workspace does not prove

- It does **not** contain or stand in for a Dragon Quest IX ROM, prepared game workspace, real model,
  real texture or real clip. The ROM hash is a synthetic placeholder.
- It does **not** prove that a real prepared workspace loads or that product code paths used by real
  workspaces changed. No product source was changed for this workspace; the native model host,
  converter, verification and renderer run exactly as before on real workspaces.
- The synthetic model is deliberately tiny: one node, one piece, two triangles, one material, one
  8x8 4-bit texture, one four-frame constant clip. It does not exercise real skeleton hierarchies,
  skinning weights, multiple materials, texture animation, pattern/material tracks, texture banks
  with many palettes, large clips, GPU memory limits or real model verification failures.
- The gate's synthetic `verified` model resource proves only that the host accepts the fixture's
  synthetic model pointer and hash; it is not evidence that real game model relationships are
  verified.
- It does **not** prove the Linux app, EGL renderer, bundled converter on Linux or headless
  Avalonia. Only Windows/X11-free offscreen Windows runs were measured here.
- The generated PNG thumbnails and UI captures are synthetic; UI font/driver differences will
  change exact capture hashes on another machine.
- Known defect outside this work: on the **Statistics** tab, catalog/statistics labels overlap the
  detail rows in this build (visible in the Statistics capture). It is reported for Agent 3 to fix
  in the Statistics view; it was not changed here, and the Preview tab is clean.
