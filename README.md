# DQIX Asset Explorer

Version 0.8.0.

A viewer and exporter for **Dragon Quest IX** (Nintendo DS, USA `YDQE`) assets.

- It is one portable Windows exe.
- Apicula and FFmpeg are built in.
- No install is needed. No other tools are needed.

## What you need

- 64-bit Windows (Windows 10 or 11).
- Your own legally obtained Dragon Quest IX ROM (USA `YDQE`, `.nds`).
- About 2.15 GB of free disk space for one prepared workspace.
- A short folder path for the exe and workspace. Windows still limits long paths.

Nothing is uploaded. The app only reads the ROM. It never changes the ROM. No game
assets are included.

## How to start

1. Get the latest exe from the [GitLab releases page](https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/releases).
2. Put the exe in a folder you own. Do not put it in `Program Files` or a synced folder.
3. Run `DQIXAssetExplorer.exe`.
4. Pick your ROM. Keep the ROM outside your workspace folder.
5. Pick a workspace folder.
6. Wait for preparation. The first run takes 40 to 75 minutes. Later opens are fast
   because they reuse the prepared workspace.

You can also prepare from a command line:

```powershell
DQIXAssetExplorer.exe -Prepare "D:\Games\dqix.nds" -Workspace "D:\DQIXData" -NoOpen
DQIXAssetExplorer.exe -Workspace "D:\DQIXData"
```

## What you can do

- **All Files tab**: see every file found in your ROM, including unknown and refused files.
- **2D and 3D maps**: browse maps and open map models.
- **Models and animations**: view models, poses, and animation clips.
- **Textures**: view textures and save them as PNG images.
- **Audio**: listen to audio and save WAV files.
- **Movies**: watch movies and export MP4 files.
- **Fonts**: view font glyphs and masks.
- **Gameplay tables**: read typed records and export CSV or JSON.
- **Exports**: write out original files and common formats, such as PNG, WAV, MP4,
  OBJ, and glTF.

## Known limits

These numbers come from the audit on commit `5cd920e8`.

- **Models**: 8,804 models were checked. 8,481 look clean in the rest view. 117 show
  pink (a documented exception). 31 are invisible data. 175 are refused; 155 of those
  are rigs with no mesh.
- **Thumbnails**: 57 list thumbnails are blank.
- **Animations**: animations are withheld for 1,121 models.
- **Maps**: 43 map textures are missing in 30 areas. 219 of 669 3D maps have no 2D link.
- **Packages**: package export writes raw member files only. There is no archive writer
  and no re-import.
- **Certification**: nothing is Certified.
- The tool is not a game runtime and does not write to the ROM. It supports only the
  USA `YDQE` ROM family.

## Get it and report a problem

- Releases: <https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/releases>
- Issues: <https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/issues>

When you report a problem, include your Windows version, the app version, and the steps
that show the problem.

## Build from source

Use Windows PowerShell 5.1 (`powershell.exe`), not PowerShell 7 (`pwsh`).

```powershell
git clone https://gitlab.com/ojsauce-group2/dqix-asset-explorer.git
cd dqix-asset-explorer
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Publish-DqixSingleFile.ps1 -Output dist
```

Read [DEPENDENCIES.md](DEPENDENCIES.md) for build tools. To run the ROM-free checks:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1
```

More documents: [docs/README.md](docs/README.md), [docs/user/RELEASE_NOTES.md](docs/user/RELEASE_NOTES.md),
and [AGENTS.md](AGENTS.md).

## License

MIT. See [LICENSE](LICENSE).

---

This is an unofficial project. It is not affiliated with Nintendo, Square Enix, or Level-5.
