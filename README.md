# DQIX Asset Explorer

A Windows desktop viewer for inspecting Dragon Quest IX textures, sprites, maps,
and supported 3D models. It preserves original asset identities and distinguishes
native images from derived previews and unverified palette contexts.

**Work in progress.** Supports the USA `YDQE` ROM family; hash-bound evidence may
reject other revisions or modified ROMs. No ROM or extracted game asset is included.
Use your own legally obtained ROM. This is an unofficial project, not affiliated
with Nintendo, Square Enix, or Level-5.

## Requirements

- Windows with **Windows PowerShell 5.1** and .NET Framework (use `powershell.exe`,
  not PowerShell 7 / `pwsh`).
- The pinned Apicula Windows executable described in [DEPENDENCIES.md](DEPENDENCIES.md).
  Public binary bundles include it; source checkouts and source-only bundles do not.
- Several GB of free space for private, locally generated data. Preparation can
  take a while and does not imply complete coverage of every game format.

## Run

From a prepared binary bundle, double-click `Open-DqixTextureViewer.cmd`. On first
run select your ROM. Data is prepared under `%LOCALAPPDATA%\DqixViewer`, separate
from application code. Nothing is uploaded and the ROM is never modified.

For explicit, window-free preparation:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Prepare-DqixWorkspace.ps1 -RomPath "D:\Games\dqix.nds" -NoGui
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Start-DqixTextureViewer.ps1 -RomPath "D:\Games\dqix.nds"
```

Pass `-Workspace` to use a different dedicated data root. Selection is bound to
the full ROM hash (short directory labels are checked against full-hash receipts).
Multiple prepared ROMs require an explicit ROM or checkpoint;
the launcher never picks an arbitrary recursive search result. Verified stages
can resume. An interrupted/unverified stage is retained; `-Force` starts a new
preparation without deleting the earlier build. Do not edit generated manifests.

## Limits

- First-run setup builds supported Nitro textures and 2D source assets, not the
  entire historically reviewed private library. Opaque resources remain explicit.
- Fonts and Battle UI depend on separately prepared evidence packages and may be
  unavailable. They are not copied from a developer's private workspace.
- Model renders and PNG/GIF preview exports are inspection derivatives, not
  certified in-game rendering or replacement-ready assets. Inspection timing is
  approximate. Candidate palettes remain unverified.
- No ROM write-back, equipped-player assembly, or full-game completeness claim.

## Test and package

Run tests from a **source checkout**; test scripts and their private outputs are
not included in portable application bundles.

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPublicReadiness.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixCleanRoom.ps1 -RomPath "D:\Games\dqix.nds"
.\Build-DqixRelease.ps1 -OutputPath "D:\Releases\dqix-new" -Zip
```

The first command uses synthetic fixtures without a ROM. The clean-room gate
builds an isolated binary bundle, requires a nonempty validated catalog, and runs
the actual launcher validator. It must pass before claiming a working release.
Each preparation-stage receipt records hashes and action/total timings. The
clean-room test allows 120 minutes per child process by default; use
`-TimeoutMinutes` to set an explicit limit for a slower machine. A timeout is a
failed gate, not permission to skip stages or activate partial output.
Outputs must be fresh; packaging never deletes an existing directory or archive.
`-SourceOnly` creates a code-only bundle. The explicit release allowlist excludes
ROMs, private packages, generated assets, tests/receipts, and unrelated tools.

The longer viewer/research notes (`DQIX-VIEWER-README.md` in the source repository) contain historical private
experiments and are not first-run instructions. Do not publish local logs or test
artifacts without reviewing them for paths and game data.

## License

Authored project code is [MIT licensed](LICENSE). Third-party notices are in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). Neither license grants rights
to game data or derived images.
