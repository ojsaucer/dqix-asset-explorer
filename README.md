# DQIX Asset Explorer

A Windows desktop viewer for inspecting **Dragon Quest IX** textures, sprites,
maps, and supported 3D models. It preserves original asset identities and keeps
native images clearly separate from derived previews and unverified palette
contexts.

> **Work in progress.** Supports the USA `YDQE` ROM family. Hash-bound evidence
> may reject other revisions or modified ROMs. **No ROM or extracted game asset
> is included.** Use your own legally obtained copy. This is an unofficial
> project and is not affiliated with Nintendo, Square Enix, or Level-5.

---

## 1. What you need

| Item | Required? | Notes |
|---|---|---|
| Windows 10/11 | Yes | |
| Windows PowerShell 5.1 | Yes | Use `powershell.exe`, **not** PowerShell 7 (`pwsh`). |
| .NET Framework | Yes | Ships with Windows. |
| Your own DQIX ROM (USA `YDQE`) | Yes | `.nds` file. Never modified by this tool. |
| Free disk space | Yes | Several GB for the locally generated data. |
| Apicula converter | Bundled | Included in binary releases. Source checkouts need a pinned install (see [DEPENDENCIES.md](DEPENDENCIES.md)). |

## 2. Install

### Option A — Easy (binary release, recommended)

1. Download the latest `RELEASE_BUNDLE_CLEAN.zip` from the [Releases page](https://github.com/ojsaucer/dqix-asset-explorer/releases).
2. Extract the zip to a folder you own, e.g. `C:\Tools\DQIX Asset Explorer\`.
   - **Do not** put it inside `Program Files` or a synced/cloud folder.
3. That's it. No installer, no registry changes.

### Option B — From source

1. Clone the repository:
   ```powershell
   git clone https://github.com/ojsaucer/dqix-asset-explorer.git
   cd dqix-asset-explorer
   ```
2. Install the pinned Apicula tool (see [DEPENDENCIES.md](DEPENDENCIES.md)).
3. Build a binary bundle:
   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-DqixRelease.ps1 -OutputPath .\RELEASE_BUNDLE -Zip
   ```
4. Use the resulting `RELEASE_BUNDLE\` (or its zip) as in Option A.

## 3. First run

1. Double-click **`Open-DqixTextureViewer.cmd`**.
2. On first launch a dialog asks for your ROM. Select your `.nds` file.
3. The tool prepares data under `%LOCALAPPDATA%\DqixViewer` (separate from the
   application folder). **Nothing is uploaded and the ROM is never modified.**
4. Preparation takes roughly **20–40 minutes** the first time. A progress window
   shows each stage. Please don't close it.
5. When finished the viewer opens automatically. Later launches are fast.

### Command-line (window-free) preparation

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Prepare-DqixWorkspace.ps1 `
    -RomPath "D:\Games\dqix.nds" -NoGui
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Start-DqixTextureViewer.ps1 `
    -RomPath "D:\Games\dqix.nds"
```

- Use `-Workspace` to point at a different dedicated data root.
- Selection is bound to the full ROM hash, so multiple prepared ROMs need an
  explicit ROM or checkpoint path.
- Verified stages can resume. An interrupted or unverified stage is retained;
  add `-Force` to start a fresh build without deleting the previous one.
- **Do not edit generated manifests.**

## 4. Using the viewer

- Browse **Textures**, **Sprites**, **Maps**, **Models**, and **Fonts/Battle UI**
  from the tabs. **Symbols** is available when an optional, separately prepared symbol
  evidence package is installed; the public bundle does not include one.
- Search is shared across sections; texture picks stay shared while font and
  Battle UI picks are separate.
- Native images, derived previews, and unverified palette contexts are labelled
  distinctly — only native images are trusted source assets.
- Model renders and PNG/GIF preview exports are inspection derivatives, not
  certified in-game rendering or replacement-ready assets.

## 5. Troubleshooting

| Problem | What to try |
|---|---|
| "No prepared checkpoint" | Run preparation first (step 3) or pass `-CheckpointPath`. |
| Preparation seems stuck | It is probably still inspecting textures. Wait; a timeout is a failed gate, not a reason to skip. |
| Wrong/modified ROM rejected | Only the USA `YDQE` family is supported; hash-bound evidence rejects other revisions. |
| Fonts, Battle UI, or Symbols unavailable | They depend on separately prepared evidence packages and may be missing. This is expected and not an error. |
| Viewer won't start after a crash | Re-run `Prepare-DqixWorkspace.ps1 -Force` for a fresh build; previous output is retained. |
| Antivirus blocks the exe | Apicula is a third-party tool; see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). |

## 6. Limits

- First-run setup builds supported Nitro textures and 2D source assets, not the
  entire historically reviewed private library. Opaque resources stay explicit.
- Model renders and preview exports are inspection derivatives with approximate
  timing. Candidate palettes remain unverified.
- No ROM write-back, equipped-player assembly, or full-game completeness claim.
- Several GB of free space required; preparation can take a while.

## 7. For developers (source checkout)

Tests run from a source checkout; test scripts and their private outputs are
**not** included in portable application bundles.

```powershell
# Synthetic, ROM-free readiness (fast):
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPublicReadiness.ps1

# Full clean-room gate (needs a ROM, ~20-40 min):
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixCleanRoom.ps1 -RomPath "D:\Games\dqix.nds"

# Package a release:
.\Build-DqixRelease.ps1 -OutputPath "D:\Releases\dqix-new" -Zip
```

The clean-room gate builds an isolated binary bundle, requires a nonempty
validated catalog, and runs the actual launcher validator. It must pass before
claiming a working release. Each preparation receipt records hashes and
action/total timings. The gate allows 120 minutes per child process by default
(`-TimeoutMinutes` to change). A timeout is a failed gate, not permission to
skip stages. Outputs must be fresh; packaging never deletes an existing
directory or archive. `-SourceOnly` creates a code-only bundle. The explicit
release allowlist excludes ROMs, private packages, generated assets, tests,
receipts, and unrelated tools.

Longer viewer/research notes live in `DQIX-VIEWER-README.md` (historical
private experiments) and are not first-run instructions. Do not publish local
logs or test artifacts without reviewing them for paths and game data.

## License

Authored project code is [MIT licensed](LICENSE). Third-party notices are in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). Neither license grants
rights to game data or derived images.