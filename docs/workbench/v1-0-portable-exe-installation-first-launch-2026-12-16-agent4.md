# Portable Windows exe installation and first launch (V1.0, Agent 4, 2026-12-16)

Status: draft instructions for the future standalone portable exe. No exe was
built or packaged by this task. Source reviewed at canonical
`add919b5bcd68ae4545c72757e74419bd6472402`; paths below are the current code's
layout. If a build changes the layout, update this doc before release.

## 1. What you need

| Item | Requirement |
| --- | --- |
| PC | Windows 10 or Windows 11, 64-bit (x64). Standard user; no administrator rights and no installer are needed. |
| Exe | One self-contained `DQIXAssetExplorer.exe` (single-file build). No .NET SDK, .NET runtime install, Git, PowerShell helper scripts or repository folder is needed. |
| Disk | About 4 GB free for a fresh preparation, plus space for exports. Preparation writes only inside the workspace you choose. |
| ROM | A retail Nintendo DS ROM of Dragon Quest IX as a read-only file. The current QA ROM is 268,435,456 bytes, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`. The ROM stays where it is; the app never writes to it or copies it. |
| Workspace | A new empty folder, or an existing prepared workspace you are allowed to write to. Use a local drive path, not a UNC network path and not a junction/symbolic-link path. Never use Jay's accepted workspace (`C:\Users\johnn\Desktop\v1-acceptance\ws-a2\...`) for fresh writes. |
| Network | None needed at run time. |
| Fresh exe verification | Check the size and SHA-256 against the build receipt, and run `-Version` before first launch. |

Do not put the exe inside the ROM folder, inside the workspace, or inside a
source repository. Put it in its own writable folder, for example
`C:\DQIX\app\DQIXAssetExplorer.exe`.

## 2. Verify the exe and ROM before launch

In PowerShell (or `cmd`), from the exe folder:

```powershell
Get-Item .\DQIXAssetExplorer.exe | Select-Object FullName, Length, LastWriteTime
(Get-FileHash .\DQIXAssetExplorer.exe -Algorithm SHA256).Hash
.\DQIXAssetExplorer.exe -Version
```

`-Version` prints:

```text
DQIX Asset Explorer 1.0.0+<source commit>
path: <exe path>
sha256: <exe SHA-256>
```

The printed `sha256` must match the file hash and the build receipt. If
Windows SmartScreen appears for the unsigned test build, verify the hash
first; do not click through a hash mismatch. Record the ROM path, size and
SHA-256 too; keep the ROM read-only.

## 3. Choose how to start it

Recommended: name the workspace on the command line or in a shortcut.

```powershell
.\DQIXAssetExplorer.exe -Workspace "C:\DQIX\workspace"
```

You can also set `DQIX_WORKSPACE` (or `DQIX_VIEWER_WORKSPACE`) before starting.
A shortcut should carry the same `-Workspace` argument. This avoids the
folder picker and writes nothing beside the exe.

When no workspace is named, the app resolves one in this order
(`WorkspaceLocator.Resolve`):

1. `-Workspace <folder>`;
2. `DQIX_WORKSPACE`, then `DQIX_VIEWER_WORKSPACE`;
3. a `workspace.json` record in `%LOCALAPPDATA%\DQIXAssetExplorer\` with `"Kind": "dqix-last-workspace"` (the record written by the folder picker);
4. an older `workspace.json` record beside the exe with the same kind, kept readable for upgrades;
5. a prepared `DQIX_DATA` folder beside the app;
6. a marked portable layout (`dqix-portable.json` with `"applicationDirectory": "app"` beside an `app` folder);
7. a `workspace.json` contract file in the app folder.

If none applies, a windowed launch opens a folder picker; choosing a folder
writes the small `workspace.json` record in the app user-data folder
`%LOCALAPPDATA%\DQIXAssetExplorer\` so the next start does not ask again.
Nothing is written beside the exe. An older beside-exe record is still read
when present and is not deleted or moved automatically. Use `-Workspace` if
no user-data record is wanted. If `-Workspace` names a missing folder, the
app prints one sentence and exits with code 2.

Headless modes (`-Prepare`, `-ValidateOnly`, `-SelfCheck`, probes) never wait
for a folder picker: without a workspace they print one sentence and exit 2
(or exit 10/11 for an unexpected crash).

## 4. First launch and preparation

A fresh workspace has no decoded data yet, so the first task is preparation
from the ROM. There are two equivalent ways:

### Option A: headless first preparation (recommended for a clean-room run)

Create the empty workspace folder first, then run:

```powershell
New-Item -ItemType Directory -Path "C:\DQIX\workspace"
.\DQIXAssetExplorer.exe -Prepare "D:\roms\dqix.nds" -Workspace "C:\DQIX\workspace" -NoOpen
```

- `-NoOpen` stops after preparation; omit it to open the window at the end.
- Use forward-slash quoting as shown if paths contain spaces.
- Expect exit code 0, a line `Complete: True`, 12 `stage-*.json` receipts in
  the new build folder, and no `INCOMPLETE.txt`.
- A fresh preparation takes about 33-55 minutes on a normal machine (allow up
  to 120 minutes and make sure the PC does not sleep). Keep the ROM read-only
  and do not touch the workspace while it runs.
- Verify the prepared workspace before opening the window:

```powershell
.\DQIXAssetExplorer.exe -ValidateOnly -Workspace "C:\DQIX\workspace"
.\DQIXAssetExplorer.exe -SelfCheck -Workspace "C:\DQIX\workspace"
```

`-ValidateOnly` exits 0 with `startup ok (Ready)`. `-SelfCheck` exits 0 with
`SELF-CHECK: all sections opened`.

### Option B: windowed first launch

Start `DQIXAssetExplorer.exe -Workspace "C:\DQIX\workspace"` (or double-click
after choosing the workspace). With no prepared checkpoint in the workspace,
the in-app ROM picker opens; choose the ROM and let it prepare. When
preparation completes, the window opens on the library.

## 5. Where files go

Everything the app manages lives under the workspace you choose. A fresh
workspace prepared by the current single-file build uses the legacy prepared
layout (a ROM scope folder named by the first 16 hex characters of the ROM
SHA-256, with a `b-<12hex>` build generation inside):

| Path | Contents |
| --- | --- |
| `<workspace>\<romhash16>\b-<12hex>\` | Prepared build folder: `checkpoint\viewer-checkpoint.json`, stage receipts (`stage-*.json`), decoded data families, `UNIVERSAL_INVENTORY\universal-inventory.json`, `TEXTURE_CONTEXT`, and other build outputs. |
| `<workspace>\Runtime\tools\apicula-latest-windows\apicula.exe` | Embedded Apicula converter, materialized on first use (pinned SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`). |
| `<workspace>\Runtime\tools\ffmpeg.exe` | Embedded movie decoder, materialized on first use (pinned SHA-256 `6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d`). |
| `<workspace>\Runtime\contract\`, `Runtime\code\` | Embedded contract JSON files and helper code the preparation/model readers use. |
| `<workspace>\Runtime\bundle\` | Base folder where a single-file run extracts its bundled runtime when restarted or launched with `DOTNET_BUNDLE_EXTRACT_BASE_DIR` inside the workspace. The exe sets this base when it restarts itself with a known workspace; a shortcut/launcher can set `DOTNET_BUNDLE_EXTRACT_BASE_DIR=<workspace>\Runtime\bundle` to avoid the host's initial temporary unpack before managed code runs. |
| `<workspace>\startup-cache\` | Catalog startup cache by default (unless `-CacheDirectory <folder>` is passed). |
| `<data folder>\VIEWER_USER_DATA\model-cache\` | Model preview cache. The "data folder" is the prepared workspace path recorded in the checkpoint (normally the build folder); the startup log prints the resolved `Cache:` path. |
| `<workspace>\VIEWER_USER_DATA\selections\` | Saved viewer selections. |
| `<workspace>\VIEWER_USER_DATA\preferences\viewer-preferences.json` | Legacy display-theme and map-area-auto-select store. Still read when present; written only when the workspace contract store is unavailable. When `<workspace>\workspace.json` exists, both settings are saved in its `Preferences` section. |
| `<workspace>\VIEWER_USER_DATA\preferences\shell-layout.json` | Window size/placement, splitter sizes, navigation width and last section; written when the window closes. |
| `<workspace>\workspace.json` | Optional workspace contract. Only created by the explicit `-AdoptWorkspace -Workspace <folder>` command or workspace upgrade; an existing workspace is read in place. Its `Preferences` section holds `DarkMode` and, after the first viewer save, `MapAreaAutoSelect`; an older file with only `DarkMode` is read and upgraded on save without losing legacy preferences. |
| `<workspace>\Staging\...` | Temporary member copies (`Staging\members\<guid>`) and movie part files (`Staging\movies\...`); swept at the next start after a crash. |
| `<workspace>\Diagnostics\` | Refusal notes (`refusal.txt`), self-test reports/pictures, and startup crash logs (`startup-error.txt`) when a workspace is known. |
| `%LOCALAPPDATA%\DQIXAssetExplorer\workspace.json` | First-run folder-picker record (`Kind: dqix-last-workspace`), written only when the picker chooses the workspace. Nothing is written beside the exe. |
| `%LOCALAPPDATA%\DQIXAssetExplorer\Diagnostics\startup-error.txt` | Fallback crash log only when a fatal crash happens with no usable workspace. No normal data, settings, cache or exports go to AppData or system TEMP. |

With `-Workspace`, no settings or state file is written beside the exe. The
folder-picker choice is kept in the app user-data folder, never beside the
exe (section 3). Exports go only to a folder you choose in the export dialog;
the workspace's own `Exports` folder is allowed, while the workspace, app
folder and prepared builds are refused. When `-RomPath` or `-Prepare` names
the ROM, the exact ROM file is refused too, and so is the ROM's parent folder
as an export destination (including folders inside it). Other folders on the
same drive remain allowed unless they are inside another protected root
(audit R3, decision implemented).

## 6. What to expect on first launch

1. **Fresh workspace, windowed:** folder picker (if no `-Workspace`), then the
   ROM picker; while preparing, the picker reports progress in the workspace.
   At the end the main window opens on **All Files** (the default section).
2. **Fresh workspace, `-Prepare -NoOpen`:** the console shows preparation
   progress and `Complete: True`; no window opens. Then start with
   `-Workspace` as above.
3. **Existing prepared workspace:** the window opens directly on All Files,
   with the catalog loaded from `UNIVERSAL_INVENTORY\universal-inventory.json`.
   No folder picker is shown when `-Workspace` is named or the workspace
   record exists.
4. **Missing inventory:** the All Files status names the expected
   `UNIVERSAL_INVENTORY\universal-inventory.json` path and the workspace used.
   `Build inventory...` appears only if the ROM path is in the session
   (`DQIX_ROM`/`DQIX_ROM_PATH`).
5. **First close:** window layout is saved to
   `<workspace>\VIEWER_USER_DATA\preferences\shell-layout.json` (or the
   workspace contract's preferences location when one exists). Closing the
   window ends the process; check Task Manager if you suspect a leftover
   `DQIXAssetExplorer.exe`.

## 7. Common refusals and recovery

| Symptom | Meaning / action |
| --- | --- |
| `The workspace folder is not there: <path>` and exit 2 | Create the folder or correct `-Workspace`; do not point at a file. |
| Exit 2 `No prepared workspace was found.` | Run `-Prepare <rom> -Workspace <folder> -NoOpen` or use the windowed ROM picker. |
| `Cannot read <path>...` / corrupt checkpoint | Headless prints one plain sentence and exits 2; windowed startup shows the same plain sentence in one dialog and exits 2 after OK. Choose a valid prepared workspace or prepare it again; the workspace `Diagnostics\refusal.txt` holds the detail. |
| Export refused: reparse point / UNC / protected location | Choose a normal local folder outside the ROM, workspace, app folder and prepared builds. |
| Read-only workspace or missing write permission | Give the workspace folder write permission or choose another local folder. |
| `No workspace was chosen...` | Pass `-Workspace <folder>` or set `DQIX_WORKSPACE`. |
| Window does not open / missing runtime dialog | Verify you have the self-contained single-file exe matching the receipt and that it is not blocked by antivirus; re-check `-Version`. |

Do not delete a prepared workspace while the app is running. To remove it,
close the app first and delete only the workspace folder you created. Never
delete or overwrite Jay's accepted workspace or the ROM.
