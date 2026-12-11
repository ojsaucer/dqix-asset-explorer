# Release checklist: one file, a fresh machine, a user's own ROM

What to follow on a PC that has never run this tool. Every path is the user's own choice except the
workspace folder, which the user picks and the tool never guesses.

## 1. What the user must have

| Item | Detail |
| --- | --- |
| Windows | Windows 10 or 11, 64-bit. Nothing else is installed. |
| ROM | Dragon Quest IX: Sentinels of the Starry Skies, **USA (YDQE)**, as a clean `.nds` file. The SHA-256 must be `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`. |
| Disk | About 3 GB free on the workspace drive: 137 MB for the download, about 1.5 GB for the prepared build, and the exports. |
| Time | First preparation 20 to 40 minutes. It can be stopped and resumed; completed stages are reused. |
| Network | Needed once, to download the one file. The tool itself needs none. |

## 2. What the app needs from the machine

- Nothing installed: no .NET runtime, no PowerShell, no FFmpeg, no administrator rights.
- Only the one file `DQIXAssetExplorer.exe`. The FFmpeg licence and its build note and the Apicula
  licence and source note are published beside it and must stay beside it while the user reads them;
  they are not needed to run.
- A folder the user picks as the workspace. Everything the app writes goes there.

## 3. What it must never write

| Place | Rule |
| --- | --- |
| The ROM | Read only. No write-back of any kind. |
| Beside the download | Nothing. The download folder keeps exactly the files the user copied. |
| `%TEMP%` and `%TMP%` | Nothing. Temporary work goes to `<workspace>\Staging`. |
| `%LOCALAPPDATA%`, `%APPDATA%`, the user profile | Nothing. |
| The registry, services, scheduled tasks | Nothing. |
| Anywhere outside the chosen workspace | Nothing. |

`Release-DqixSingleFile.ps1` checks these rules on every release build and fails when one breaks.

## 4. Fresh-machine run, step by step

1. Copy `DQIXAssetExplorer.exe` into an empty folder, for example `C:\Users\<you>\Desktop\dqix`.
2. Double-click it. If a folder dialog appears, choose an empty folder for the data, for example
   `D:\dqix-data`. The launcher unpacks itself into `<workspace>\Runtime\app` (about 5 seconds, with a
   progress window) and starts the app.
3. The app asks for the ROM when no prepared build is found. Choose your `.nds` file.
4. Wait for preparation. The window shows the stages. A completed stage is reused on the next run.
5. When preparation finishes, the viewer opens. Check the title bar names the ROM hash and the build.
6. Try one export of each kind you care about: a texture (PNG), a model (DAE and PNG), a map, a
   symbol, an audio clip, and a movie (MP4). Each dialog refuses to overwrite an existing file.
7. Close the app. Look at the workspace: `Runtime`, `Staging`, `Diagnostics`, `Exports`, and the build
   folder. `Staging` must be empty of files.
8. Run the app again. It must open the prepared build without preparing it again.

## 5. What to check after the run

```powershell
# The download you were given
Get-FileHash .\DQIXAssetExplorer.exe -Algorithm SHA256
(Get-Item .\DQIXAssetExplorer.exe).Length

# Nothing was written beside it
Get-ChildItem . -File

# Nothing is left in the system temporary folder by this app
Get-ChildItem $env:TEMP -Filter '.net' -ErrorAction SilentlyContinue
Get-ChildItem $env:TEMP -Filter 'DQIXAssetExplorer' -ErrorAction SilentlyContinue
```

Expected: the size and SHA-256 printed by `Release-DqixSingleFile.ps1` for this release, one file in
the download folder, no `.net` or `DQIXAssetExplorer` entry in `%TEMP%`, and four notice files beside
the download: `FFmpeg-LICENSE.txt`, `FFmpeg-NOTICE.txt`, `Apicula-LICENSE.txt` and `Apicula-SOURCE.txt`.

## 6. If something fails

1. Keep the workspace. It holds `Diagnostics`, the stage records and the manifests.
2. Write down the step number above, the exact message, and the file the app named.
3. Send the workspace `Diagnostics` folder and the last 50 lines of the app log if one was requested.
4. Do not delete the build. A failed build is refused, not overwritten, and it is the main evidence.
