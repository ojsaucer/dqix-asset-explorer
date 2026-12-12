# Owner test: fresh machine and offline

Date: 2026-12-12. Branch `v1/01-infrastructure`. The owner runs this test. The agent does not run it.

## Files to take

- `artifacts\DQIXAssetExplorer.exe` — **136,659,968 bytes**, SHA-256
  `5913aecdfa0040e7d8ac85539fa333cfbe46727f7c8f69bdcef53f9bf61054ca`.
- The retail USA ROM, kept read-only in place. Do not copy it into the test folder.
- Nothing else. Do not copy `Runtime`, `UNPACKED`, FFmpeg, Apicula or the .NET runtime.

## Folder to run in

A new empty folder: `C:\DqixAcceptance`. Put the exe there. Use a new workspace
`C:\DqixAcceptance\ws`, not a prepared build from this machine.

## First command

Open Command Prompt, then run these two lines:

```
cd /d C:\DqixAcceptance
certutil -hashfile DQIXAssetExplorer.exe SHA256
```

Expected: `5913aecdfa0040e7d8ac85539fa333cfbe46727f7c8f69bdcef53f9bf61054ca`.

## Steps, in order

1. **Prepare.** Run:
   ```
   DQIXAssetExplorer.exe -Workspace "C:\DqixAcceptance\ws" -Prepare "C:\path\to\Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds"
   ```
   Expected: exit code 0. These appear under `ws`: `Runtime\app\<hash>\DQIXAssetExplorer.exe`,
   `Runtime\tools\ffmpeg.exe`, `Runtime\tools\apicula-latest-windows\apicula.exe`, `UNPACKED` and
   `Diagnostics`.
2. **No outside writes.** Before step 1, note the file count in `%TEMP%` and `%LOCALAPPDATA%`.
   After it, the counts must be the same. Expected: the same count.
3. **Open the build.** Run:
   ```
   DQIXAssetExplorer.exe -Workspace "C:\DqixAcceptance\ws"
   ```
   Expected: the window opens and the Models panel lists models. Open one model.
4. **One export.** Export that model as glTF to `C:\DqixAcceptance\ws\Exports\model-check`.
   Expected: the folder holds `*.gltf`, `*.bin` and `images\` if the model has textures.
5. **Second start.** Close the window. Start the same command again.
   Expected: exit 0; `Runtime\app` still holds one application folder with the same hash; no second
   folder appears. This step also covers the second open of a prepared build through the one file:
   this machine's sandbox blocks that write to `Runtime\app`, so only the owner can check it.
6. **Offline.** Disconnect the network. Repeat steps 3 and 4.
   Expected: the window opens and the export writes the same files; no download and no network error.
7. **Stop a movie export.** Start an MP4 export of one `.mods` file, then stop it.
   Expected: no `.mp4` at the destination and no `movie.part.mp4` left under `Staging`.
8. **Check the stop rule for textures.** Export a texture selection, then stop it.
   Expected: the output folder holds only `export-report.json`; no PNG, no empty folder.

If a step fails, record the step number, the exact message and the `ws\Diagnostics` folder. Send
those three items. Do not send the ROM.
