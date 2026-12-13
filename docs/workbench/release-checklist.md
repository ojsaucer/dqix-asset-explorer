# Release checklist: one file, a fresh machine, a user's own ROM

What to follow on a PC that has never run this tool. Every path is the user's own choice except the
workspace folder, which the user picks and the tool never guesses.

## 1. What the user must have

| Item | Detail |
| --- | --- |
| Windows | Windows 10 or 11, 64-bit. Nothing else is installed. |
| ROM | Dragon Quest IX: Sentinels of the Starry Skies, **USA (YDQE)**, as a clean `.nds` file. The SHA-256 must be `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`. |
| Disk | About 2.15 GB free on the workspace drive for one prepared workspace. Source: the QA preparation receipt `prepare-c.txt` for build 61bcbff4, a 2.15 GB measured peak; the download and the exports need their own room. |
| Time | First preparation 20 to 40 minutes. It can be stopped and resumed; completed stages are reused. |
| Network | Needed once, to download the one file. The tool itself needs none. |

## 2. What the app needs from the machine

- Nothing installed: no .NET runtime, no PowerShell, no FFmpeg, no administrator rights.
- Only the one file `DQIXAssetExplorer.exe`. The FFmpeg licence and build note, the Apicula licence
  and source note, and the .NET licence and third-party notices are published beside it and must stay
  beside it while the user reads them; they are not needed to run.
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

## 4. Fresh-machine and offline run, step by step

This is the approved owner test on the owner's own Windows machine. It is not a clean-room run and no
separate clean-room environment is started.

1. Copy `DQIXAssetExplorer.exe` and its six notice files into an empty folder, for example
   `C:\Users\<you>\Desktop\dqix`. Disconnect the network now and keep it off for steps 2 to 8.
2. Double-click the exe. If a folder dialog appears, choose an empty folder for the data, for example
   `D:\dqix-data`. The launcher unpacks itself into `<workspace>\Runtime\app` (about 5 seconds, with a
   progress window) and starts the app.
3. The app asks for the ROM when no prepared build is found. Choose your clean USA `.nds` file.
4. Wait for preparation. The window shows the stages. A completed stage is reused on the next run.
5. When preparation finishes, the viewer opens. Check the title bar names the ROM hash and the build.
6. Export one of each kind: a texture (PNG), a model (DAE and PNG), a map, a symbol, an audio clip,
   and a movie (MP4). Each dialog refuses to overwrite an existing file.
7. Close the app. Look at the workspace: `Runtime`, `Staging`, `Diagnostics`, `Exports`, and the build
   folder. `Staging` must be empty of files.
8. Start the app again, still offline. It must open the prepared build without preparing it again.

### Pass criteria

A pass has all of these, with the network off for steps 2 to 8:

- The app starts from the one file with no .NET, PowerShell, Apicula or FFmpeg installed by the user.
- The title bar names the expected ROM hash and a prepared build; preparation reaches the viewer.
- Every export in step 6 opens, and the model's DAE and PNG files both exist.
- The download folder still holds exactly the exe and six notices; the workspace holds the writes.
- `%TEMP%` has no new `.net` or `DQIXAssetExplorer` entry; the app wrote nothing to AppData,
  LocalAppData or the profile; the download folder and install folder are unchanged.
- Step 8 opens the same build with no preparation and no network.

A failure is any of: a missing-runtime or download error, a prompt for .NET or a tool, a write outside
the workspace, an export that does not open, or a second preparation in step 8. Record the step
number, the exact message and the workspace `Diagnostics` folder.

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

Expected: **136,647,680 bytes**, SHA-256
`09ccb4b24187a43c99ada09bb0d98c15a806fd0ef1cacc5dec74721246a782b6` for this build, one file in the
download folder, no `.net` or `DQIXAssetExplorer` entry in `%TEMP%`, and six notice files beside the
download: `FFmpeg-LICENSE.txt`, `FFmpeg-NOTICE.txt`, `Apicula-LICENSE.txt`, `Apicula-SOURCE.txt`,
`DotNet-LICENSE.txt` and `DotNet-THIRD-PARTY-NOTICES.txt`.

## 6. If something fails

1. Keep the workspace. It holds `Diagnostics`, the stage records and the manifests.
2. Write down the step number above, the exact message, and the file the app named.
3. Send the workspace `Diagnostics` folder and the last 50 lines of the app log if one was requested.
4. Do not delete the build. A failed build is refused, not overwritten, and it is the main evidence.
