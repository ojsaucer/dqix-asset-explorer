# Workspace contract (V1.0, Phase A proposal)

Status: proposal for Agent 01, 2026-12-11, branch `v1/01-infrastructure`. The type exists and is
proven by `tests/v1-01/Test-DqixWorkspaceContract.ps1`. Nothing is wired into the application yet:
`Program.cs`, startup, preparation and the probe modes still build their own paths. That wiring is
the next Phase B step.

The directive requires one user-defined destination folder for all application-managed data, no
AppData or system TEMP use, no settings or diagnostics beside the executable, and support for an
existing workspace that must keep working.

## 1. The contract

`workspace.json` sits at the workspace root. It is small and holds no asset data:

```json
{
  "SchemaVersion": 1,
  "Kind": "dqix-workspace",
  "Layout": "adopted-in-place",
  "Created": "2026-12-11T09:12:44Z",
  "Folders": {
    "Viewer": "VIEWER_USER_DATA",
    "Cache": "startup-cache",
    "Settings": "preferences"
  }
}
```

A workspace made fresh under the contract has no `Folders` map, and these folders:

| Folder | Holds |
| --- | --- |
| `Roms/<sha16>/Original` | ROM identity only (`rom-identity.json`). The ROM stays where the user put it and is never copied or changed. |
| `Roms/<sha16>/Archives` | Archive containers read out of the ROM. |
| `Roms/<sha16>/Decoded/{Textures,Sprites,Models,Animations,Maps,Audio,Movies,Fonts,Text,GameData}` | Decoded native data, one folder per family. |
| `Roms/<sha16>/Manifests` | Catalogs, receipts and stage manifests. |
| `Roms/<sha16>/Builds/<generation>` | One prepared generation per attempt, named `b-` and twelve hex characters. |
| `Exports` | The one place the user is allowed to export into inside the workspace. |
| `Cache` | Catalog cache, thumbnails, previews, model index. |
| `Settings` | `Viewer` (selections, layout, theme), preferences, window state. |
| `Runtime` | Materialised native dependencies and the process runtime folder (see the single-executable experiment). |
| `Diagnostics` | Logs, probe output, self-test reports and pictures. |
| `Staging` | Temporary work of an export or a generation being written. |

Generation rule: a preparation writes a new `b-<id>` folder under `Staging` (or beside the previous
generation), verifies it, then activates it by writing the ROM scope's `prepared-workspace.json`
pointer. The previous generation stays until the new one is verified. Activation is one atomic file
replacement, so an interrupted preparation leaves the previous working generation in place.

## 2. The type that owns it

`src/DqixDesktop/Workspace/WorkspaceContract.cs`:

- `DqixWorkspaceContract.Inspect(root)` reads a workspace and returns `WorkspacePaths`. It writes
  nothing. It refuses a missing root, an unknown `SchemaVersion`, and a map that names a folder
  outside the workspace.
- `DqixWorkspaceContract.Adopt(root)` writes `workspace.json` once, with `AtomicFile.WriteNew`, and
  moves nothing. A second call changes nothing.
- `RomScope`, `Decoded`, `Generation`, `NewGenerationName`, `ExistingBuilds`, `Inside`, `Under`
  complete the rule set. `Inside`/`Under` use the existing canonical-path check, so a junction
  cannot make a path look as if it were inside the workspace.
- `WorkspacePaths.Mapped` names every folder that came from an older layout, so a report can show
  exactly which names are still in use.

Every other component must take its paths from one `WorkspacePaths` instance. No component may
build a root from `AppContext.BaseDirectory`, `GetCurrentDirectory`, `GetTempPath` or a special
folder.

## 3. The existing workspace: read as it is, adopt in place

Decision: **the old layout is read as-is, and adoption is a one-way write of `workspace.json` that
moves and copies no prepared data.**

Why:

- A prepared workspace is tens of gigabytes of verified data. A copy would double it, and a move
  would invalidate every absolute path that the checkpoint, stage receipts and manifests already
  record.
- `Inspect` proves the old layout keeps working without any change: it maps the folders that exist
  and returns them.
- Adoption adds one small file. Its map records the real folder names, so later code reads and
  writes the same bytes in the same places.
- It is reversible: delete `workspace.json` and the workspace is exactly what it was. A build that
  never reads the file still works.
- It cannot silently redirect: a map entry that leaves the root is refused, and an unknown schema is
  refused rather than guessed.

### The real workspace `C:\Users\johnn\Desktop\dqix-ws-nops2`

Measured today (read only, no file was added):

| Path today | Content today | After adoption |
| --- | --- | --- |
| `dqix-ws-nops2\` | workspace root | root, plus `workspace.json` |
| `a5bbe96f69256d97\` | ROM scope, hash `a5bbe96f69256d973c…` | keeps this name: the resolver returns an existing scope where it is. `Roms\<sha16>` is used only for a ROM the workspace does not hold yet |
| `a5bbe96f69256d97\rom-identity.json` | schema 1, `dqix-rom-scope` | `Roms\<sha16>\Original\rom-identity.json` logically; stays |
| `a5bbe96f69256d97\b-7cba6c682658\` | the prepared generation | `Roms\<sha16>\Builds\b-7cba6c682658` logically; stays |
| `…\b-7cba6c682658\checkpoint\viewer-checkpoint.json` | activation record, 15,680 assets / 20,578 occurrences | unchanged |
| `…\b-7cba6c682658\UNPACKED`, `TEXTURE_*`, `FONT_MASK_LIBRARY`, `SYMBOL_LIBRARY_ROM` | decoded families | unchanged; read through the checkpoint |
| `…\b-7cba6c682658\startup-cache\` | catalog cache, build lock | mapped to `Cache` |
| `VIEWER_USER_DATA\` | `selections`, `preferences` | mapped to `Settings\Viewer` |
| `preferences\viewer-preferences.json` | `{"SchemaVersion":1,"DarkMode":false}` | mapped to `Settings` |
| `startup-cache\` | `catalog.bin`, `build.lock` | mapped to `Cache` |
| `a5bbe96f69256d97\export-probe\` | probe output from an earlier run | stays; new exports go to `Exports` |

New work in this workspace uses the contract names (`Exports`, `Diagnostics`, `Staging`,
`Runtime`). Old folders keep their names, and the map in `workspace.json` says so. The ROM scope
rule is the same: a scope that exists keeps its place, so adoption changes no path of prepared data.

The suite proves, on a mock of this exact shape and on the real folder:

1. `Inspect` on the real workspace reports `legacy`, resolves `startup-cache`, `preferences`,
   `VIEWER_USER_DATA` and the one `b-` generation, and adds no file.
2. `Adopt` adds exactly one file; every other path, length and hash is unchanged.
3. After adoption every resolved path is the same as before, and the existing build is still found.
4. Deleting `workspace.json` returns the workspace to the legacy reading with nothing lost.

## 4. Writes this contract must close

`tests/v1-01/Audit-DqixWrites.ps1` prints one CSV row per write site in the compiled tree: 462 rows
across 124 compiled files before the wiring, 445 rows across 125 files after it (same day). The
table below is the state before; every row is now closed. The audit after the wiring reports **0**
sites in the system TEMP folder, **0** in AppData, **18** references to the folder beside the exe
(down from 33) and **0** current-directory roots.

| Site | What it writes | Where |
| --- | --- | --- |
| `Workspace/WorkspaceLocator.cs:32-33` | the whole default data root | `%LOCALAPPDATA%\DQIXAssetExplorer`, or `%TEMP%\DQIXAssetExplorer` when AppData is empty |
| `DqixRomImport.cs:69` | a ROM scope root when none is given | `%LOCALAPPDATA%\DqixViewer\<sha16>` |
| `DqixTextureViewer.cs:3057` | saved selections | `%LOCALAPPDATA%\DqixTextureViewer\Selections` |
| `DqixTextureViewer.cs:1930` | an archive member copied out for preview | `%TEMP%\dqix-member-<id>` (no cleanup) |
| `DqixMovieTools.cs:167` | the partial MP4 while FFmpeg runs | `%TEMP%\dqix-mp4-<id>.part.mp4` |
| `DqixTextureViewer.cs:4474` | the GUI self-test report and pictures | `%TEMP%\dqix-selftest-<time>` |
| `Program.cs:230` | the repair-dialog picture when `-Out` is absent | `%TEMP%\dqix-repair-dialog.png` |
| `Program.cs:369,450,497,814,1077,1170,1246` | `SELFTEST.txt`, probe folders and coverage CSV | beside the executable |

Each of these becomes a folder of the `WorkspacePaths` instance: `Diagnostics` for reports and
probe pictures, `Staging` for partial files and copied members, `Settings\Viewer` for selections,
`Cache` for the catalog and model index. The diagnostic probe modes also get a required
`-Workspace` argument instead of a default beside the executable.
