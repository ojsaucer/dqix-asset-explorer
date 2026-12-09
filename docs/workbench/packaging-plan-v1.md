# V1.0 packaging plan

Status: plan only. Nothing here has been started, and no release build has been run.
Owner decision needed: whether `tools/ffmpeg` is shipped or left as a user-supplied download.

## What ships

The release bundle built by `Build-DqixRelease.ps1` from `dqix-release-files.json`, which must contain
exactly these and nothing else:

- The launchers: `Start-DqixTextureViewer.ps1`, `Open-DqixResearchWindow.ps1`,
  `Prepare-DqixWorkspace.ps1`, `Clear-DqixPreparationBuilds.ps1`, `Build-DqixRelease.ps1`.
- The application scripts and every root `*.cs` helper that `CompileAll2.ps1` loads.
- `apicula-latest-windows/apicula.exe` — the model converter the viewer calls. It is already pinned by
  `DqixModelResources.ConverterSHA256`, so a bundle can prove the copy it ships.
- `data/` reviewed metadata: `reference-index/`, catalogs and contracts. No ROM-derived bytes.
- `docs/workbench/completion-status.md` and `docs/workbench/v1-release-audit.md`, so the reader sees
  the same requirement scores the build was made against.

## Dependency checks at launch

- Windows PowerShell 5.1 (`powershell.exe`), 64-bit. The viewers refuse to start under `pwsh`.
- .NET Framework 4.8 with WPF assemblies, for `Add-Type` and the preview canvases.
- `apicula.exe` present and its SHA-256 equal to `ConverterSHA256`. A mismatch stops model and map
  views with a clear message rather than drawing something else.
- FFmpeg, only for movie playback and MP4 export: looked up by `DqixMovieTools.Locate()`, version 4.4 or
  later. When it is absent, the movie buttons say what to install and everything else still works.
- No game file is needed until the user prepares a workspace from their own ROM.

## What must not ship

- Any ROM, any `*.nds`, and anything under `DQIX_DATA/` — prepared workspaces, unpacked assets,
  `TEXTURE_EXPORT` PNG libraries, caches, receipts and test evidence directories.
- `tools/ffmpeg` (39 MB of binaries): treat FFmpeg as user-supplied. It is gitignored today, and the
  licence notice below covers the user installing their own build.
- `.git`, `RELEASE_BUNDLE*` working folders, `exit.json` and other scratch files left in the tree.
- Any file whose name is not in `dqix-release-files.json`: the allowlist is default-deny.

## Licence notices

- **FFmpeg** (LGPL 2.1+, not shipped): the notice must say FFmpeg is not included, that the user
  installs a build of 4.4 or later, and where the tool looks for it. If a build is ever shipped, its
  LGPL text and source offer go beside it, and the build must be the shared-library or a compliant
  static build.
- **apicula** (shipped binary): its licence text and copyright line go in `THIRD-PARTY-NOTICES.txt`,
  with the version, the pinned SHA-256 and the upstream project URL.
- **LibMobiclip** is not vendored and not shipped. `DqixMobiclip.cs` is the repository's own
  header-only reader; no third-party source is copied into the tree.
- The tool's own licence notice, unchanged from the repository.

## Release checklist

1. In the **source tree**, `CompileAll2.ps1` prints `compile ok`. The bundle itself has no
   `CompileAll2.ps1`: helpers compile at run time through `Initialize-DqixViewerStartup.ps1` from a
   prepared checkpoint, so the bundle check is `Verify-DqixDependencies.ps1` plus a launch against a
   workspace, not a compile.
2. `Test-DqixPublicReadiness.ps1` passes — the gate is run, not edited.
3. `Test-DqixTestRegistry.ps1` agrees with `tests/registry.json` for every root `Test-Dqix*.ps1`.
4. `Test-DqixExportSafety.ps1` reports its full assertion count (49 at the time of writing).
5. `Build-DqixRelease.ps1` writes a bundle; diff its file list against `dqix-release-files.json` and
   confirm no ROM-derived path, no `*.nds`, no `tools/ffmpeg`, no test evidence.
6. Confirm `ConverterSHA256` matches the shipped `apicula.exe`, and that the FFmpeg notice states it is
   not included.
7. Start the viewer from the bundle with no workspace: it must explain that a ROM is needed, not fail.
8. Prepare a workspace from a clean ROM, open each section, and confirm the map view and its export
   button work (this is the one step that needs a real machine and a real ROM).
9. Record the bundle hash and the checklist results in `docs/workbench/completion-status.md`.

## Bundle measured on 2026-12-09

Built with `Build-DqixRelease.ps1 -OutputPath <temp folder>` (no zip, not source-only):

- **124 files, 5.1 MB**: 39 `*.ps1`, 70 `*.cs`, `apicula-latest-windows/apicula.exe`, `data/`,
  `DEPENDENCIES.md`, `README.md`, `THIRD-PARTY-NOTICES.txt`.
- `GameAssetsIncluded` reports **False**; a search of the bundle for `*.nds`, `DQIX_DATA` and
  `ffmpeg*` finds **nothing**; no `INCOMPLETE.txt` remains.
- `sha256(apicula.exe)` is `b546d359…85d54d98597d8` and equals `DqixModelResources.ConverterSHA256`, so
  the pinned converter is the one shipped.
- `THIRD-PARTY-NOTICES.txt` names apicula (commit `3d4e91e`, 0BSD) and states it is the only bundled
  third-party executable.

Two findings that change this plan:

1. **The bundle has no `CompileAll2.ps1`.** Helpers are compiled by `Initialize-DqixViewerStartup.ps1`
   from a prepared checkpoint, so checklist step 1 is a source-tree check, not a bundle check. It was
   run in the source tree (`compile ok`); inside the bundle there is nothing to run.
2. **No document in the bundle mentions FFmpeg.** `DqixMovieTools` looks for it at runtime, but the
   three shipped documents say nothing about FFmpeg being user-supplied. The FFmpeg notice this plan
   asks for does not exist yet, and that is an open item before any release.

Checklist steps 1, 5 and 6 passed. Step 2 (the gate), step 7 (viewer with no workspace), step 8 (a
real ROM) and step 9 (recording the result) were not run.
