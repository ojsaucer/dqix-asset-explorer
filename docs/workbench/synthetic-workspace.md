# Synthetic ROM-free test workspace (Agent 4)

A small workspace folder for automated UI and Linux testing of the Avalonia app. It needs **no ROM**
and contains **no Dragon Quest IX data**. Every name, number, palette and image is a synthetic test
fixture. `synthetic-workspace-manifest.json` labels the folder as synthetic, and the catalog rows
use clearly synthetic names (`Synthetic Quad`, `Synthetic Cube`, `synthA_00`).

It is built from the committed QA-05 fixtures in `tests/qa/synthetic` (one quad model, one 8x8
texture bank, one still animation clip) plus generated catalog rows and 32x32 synthetic PNG tiles.
The catalog files use the same layout that `PreparedWorkspaceCatalogService` already reads:
`TEXTURE_LIBRARY/assets.csv`, `SEMANTIC_INDEX/semantic-index.json` with its verified manifest,
`TEXTURE_EXPORT/files.csv`, `FONT_MASK_LIBRARY/manifest.json` and `checkpoint/viewer-checkpoint.json`.

## Create the workspace

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\New-DqixSyntheticWorkspace.ps1 `
  -OutputPath J:\dqix-synthetic-workspace-2026-12-31\workspace\dqix-synthetic-workspace
```

- The target must be absent or empty. `-Force` replaces an existing folder only when it carries the
  `dqix-synthetic-workspace` manifest kind.
- The generator checks the three QA-05 fixture hashes against `tests/qa/synthetic/MANIFEST.json` before
  it copies them.
- Output is deterministic: no timestamps and fixed file order. Two runs give the same paths, sizes
  and SHA-256 hashes.
- On the reference machine (2027-01-01): 20 files, 49,614 bytes, generation 2.3 s wall-clock including
  PowerShell startup (script timer about 0.1 s). Workspace size is under 50 KB.
- Everything is written with LF line endings and UTF-8 without BOM. PNGs are written with stored
  deflate blocks, so the bytes do not depend on a compiler or graphics library.

## Contents

| Path | Purpose |
|---|---|
| `synthetic-workspace-manifest.json` | Synthetic label, generator name, fixture sources, per-file sizes and SHA-256 |
| `TEXTURE_LIBRARY/assets.csv` | Three synthetic texture rows (`synthA_00`, `synthA_01`, `synthB_00`) with synthetic palettes and sources |
| `TEXTURE_LIBRARY/thumbnails/*.png`, `textures/*.png` | 32x32 synthetic 4-colour mosaic tiles |
| `TEXTURE_EXPORT/files.csv` | Six synthetic inventory rows: two models, two texture banks, two animation clips |
| `SEMANTIC_INDEX/semantic-index.json` | Two synthetic monster entities, `monster:9001` Synthetic Quad (`synthA`) and `monster:9002` Synthetic Cube (`synthB`), with a tiny metadata statistics set |
| `SEMANTIC_INDEX/semantic-index.manifest.json` | Complete-manifest contract with the synthetic placeholder ROM hash and output hash |
| `checkpoint/viewer-checkpoint.json` | Minimal checkpoint carrying only the synthetic ROM hash for the semantic manifest check |
| `FONT_MASK_LIBRARY/manifest.json` | Empty synthetic font mask list |
| `UNPACKED/synthetic/<code>.nsbmd`, `.nsbtx`, `.nsbca` | Copies of the QA-05 synthetic fixture bytes under synthetic model codes |
| `SYNTHETIC_WORKSPACE.txt` | Plain-text warning that the folder holds no game data |

The synthetic placeholder ROM hash is SHA-256 of the text `dqix-synthetic-workspace:no-rom`. It is
not a game hash. Model and texture resources are marked `Confidence: synthetic`, not `verified`, so
the app does not present them as verified game relationships.

## Gate test and evidence

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\agent4\Test-DqixSyntheticWorkspace.ps1
```

The gate suite creates two workspaces in the shared external test output root, proves byte-for-byte
determinism and the under-one-minute limit, checks the manifest and catalog hashes, then runs the
real Avalonia offscreen probe against one workspace. The probe:

1. clears `DQIX_WORKSPACE` and uses `--workspace <folder>` (no ROM is read or named);
2. opens the workspace with `MainWindowViewModel` and `PreparedWorkspaceCatalogService`;
3. waits for the monster list (two items), selects `monster:9001` Synthetic Quad and opens the
   Statistics tab;
4. renders `MainWindow` at 150% to a `RenderTargetBitmap` (`1350x850`), saves the PNG and checks real
   pixels: unique colours, non-background percent and saturated synthetic tile pixels;
5. switches to the Preview tab to record what the native model host reports.

Evidence from the 2027-01-01 Windows run is in `J:\dqix-synthetic-workspace-2026-12-31\`:
`probe\synthetic-workspace-statistics.png`, `probe\synthetic-workspace-preview-tab.png`,
`probe\report.json` and `logs\`.

Measured on the reference machine (Release build, .NET SDK 10.0.405):

| Measure | Value |
|---|---|
| Workspace size | 20 files, 49,614 bytes |
| Generation time | 2.3 s wall including PowerShell startup |
| App open to list (in-process, `InitializeAsync`) | 543 ms (570 ms and 727 ms on repeat runs) |
| First rendered frame (open, list, select, window show, thumbnail load, render and pixel check) | 6.1 s (8.6 s and 7.8 s on repeat runs); `RenderTargetBitmap.Render` alone 0.6–1.1 s |
| Capture | 1350x850 PNG; 4,174 distinct colours; 10.46% non-background sampled pixels; 8,465 colourful pixels |

The app emits one expected catalog warning for this small fixture: the canonical embedded item index
matched 0 workspace item rows against its expected 1,178. The monster, texture, model, animation and
all-files categories load normally.

## Model preview limitation (honest scope)

The synthetic workspace opens, lists assets and captures a rendered interface frame. It does **not**
render a native GPU 3D preview frame, because the native model host in `MainWindow` first opens the
full preparation checkpoint through `StartupService` (verified catalog manifests, preparation
identity, database schema, bundled sources) and only then loads an `UNPACKED` model package. The
synthetic workspace intentionally carries only a minimal checkpoint for the semantic-manifest check.
On the Preview tab the app shows:

`Model preview unavailable: The prepared checkpoint does not name a readable manifest directory: The checkpoint names no manifest directory.`

The QA-05 model, texture bank and clip are present under `UNPACKED/synthetic/` so a future renderer
test can use them once the model-loading path can start from a synthetic catalog. On the Statistics
tab the same unavailable message is drawn over the top of the detail content in this build; the
Preview tab shows it cleanly. The working scope here is catalog open, asset list, selection, UI render
capture and pixel validation.

## Launch the app against it on Windows

Build the Avalonia app in Release, then start it with the synthetic workspace and an isolated
preferences file:

```powershell
dotnet build .\src\DqixAvalonia\DqixAvalonia.csproj -c Release
.\src\DqixAvalonia\bin\Release\net10.0-windows\DQIXAssetExplorer.Avalonia.exe `
  --workspace J:\dqix-synthetic-workspace-2026-12-31\workspace\dqix-synthetic-workspace `
  --prefs J:\dqix-synthetic-workspace-2026-12-31\launch-preferences.json `
  --category monsters --select monster:9001 --tab Statistics
```

Windows PowerShell 5.1 is required only for the repository's PowerShell suites; the app and probe
use the .NET 10 SDK. On this machine the SDK is at `%LOCALAPPDATA%\dotnet10\dotnet.exe`; the
`C:\Program Files\dotnet` copy is SDK 5 and fails with `NETSDK1045`.

For the headless capture run the probe directly:

```powershell
dotnet run --project .\tests\agent4\DqixSyntheticWorkspaceProbe -c Release --no-launch-profile -- `
  J:\dqix-synthetic-workspace-2026-12-31\workspace\dqix-synthetic-workspace `
  J:\dqix-synthetic-workspace-2026-12-31\probe `
  J:\dqix-synthetic-workspace-2026-12-31\probe\report.json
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
- **OpenGL for tests.** A GL context is not needed for this workspace's UI capture. For later GPU
  tests, use the EGL seam (`IGlContext`): prefer the Mesa surfaceless platform
  (`EGL_PLATFORM=surfaceless`, 1x1 pbuffer fallback), and allow Mesa software GL (`llvmpipe`,
  `LIBGL_ALWAYS_SOFTWARE=1`) **only for diagnostic and automated tests**. Production interactive
  rendering must still require hardware acceleration and fall back cleanly when EGL/GL 3.3 core is
  missing.
- **Same checks.** Run the generator twice, compare hashes, then run the probe and assert the report:
  two monsters, `monster:9001` selected, `notBlank` true with the same pixel thresholds, capture PNG
  saved and hashed. The captured pixels will differ between Windows and Linux font/driver stacks;
  compare structure and color presence, not exact PNG hashes.
