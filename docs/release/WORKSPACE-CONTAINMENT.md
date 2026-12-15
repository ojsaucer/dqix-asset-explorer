# Workspace containment audit

> Historical audit record from 2026-12-12. Its code counts and run measurements keep
> that date; current release state is in `docs/release/STATUS.md`.

Goal: every generated resource, cache, runtime support file and diagnostic stays inside the user's
workspace. Only an export the user asked for goes to a destination the user chose.

## Method

1. Source scan: every `Directory.*` and `File.*` write call in `src/DqixDesktop` (211 calls, 22 files),
   each read with the variable that supplies its path.
2. One observed run: the exe started windowed against a prepared workspace, left open for 31 s with the
   catalog loaded, then closed. A snapshot of every outside folder was taken before and after.

## The observed run (2026-12-12, worktree `dqix-wt-a1`)

| Place | Before | After | Verdict |
|---|---|---|---|
| Exe folder (`bin\Release\net10.0-windows`) | 19 files, 4,579,056 bytes | 19 files, 4,579,056 bytes | unchanged |
| Desktop | 72 entries | 72 entries, same names | unchanged |
| Documents | 74 entries | 74 entries, same names | unchanged |
| `%LOCALAPPDATA%\DQIXAssetExplorer` | 3 files, 5,350 bytes | 3 files, 5,350 bytes | unchanged |
| `<workspace>\Diagnostics` | absent | absent | nothing written |
| `<workspace>\Runtime\tools` | - | 2 files, 141,149,184 bytes | inside the workspace |
| `<workspace>\Runtime\bundle` | - | 15 files, 24,647,736 bytes | inside the workspace |
| `<workspace>\Staging` | - | 0 files | inside the workspace |
| New folders in `%TEMP%` | - | `v1-a3-shell` | not this app (another agent's shell probe) |

The window painted during that run: handle 11274166, title `DQIX private library - original images and
previews`, no early exit.

## Every write site, by file

| File | Sites | Path comes from | Verdict |
|---|---:|---|---|
| `DqixModelResources.cs` | 47 | `Paths.CacheRoot`, `PendingOf`, `ReceiptOf`, the workspace layout | inside the workspace |
| `Program.cs` | 38 | `Paths.Diagnostics`, `Runtime\tools`, the export destination named by the user | inside, or the user's choice |
| `DqixTextureViewer.cs` | 19 | `Paths.ViewerUserData`, the export folder picked in the dialog | inside, or the user's choice |
| `Preparation/PreparationTransaction.cs` | 16 | the build folder and its `.staging-*` siblings | inside the workspace |
| `Preparation/TextureStage.cs` | 13 | `outputRoot`, a stage folder of the build | inside the workspace |
| `Preparation/LibraryStage.cs` | 9 | the stage output folder | inside the workspace |
| `Preparation/TwoDStage.cs` | 8 | `context.Output` | inside the workspace |
| `Preparation/PrepareService.cs` | 8 | the scope and build folders | inside the workspace |
| `Workspace/RuntimeLayout.cs` | 7 | `<workspace>\Runtime\tools` | inside the workspace |
| `DqixViewerStartup.cs` | 7 | `Paths.ViewerUserData` (locks, atomic part files) | inside the workspace |
| `DqixTextureExport.cs` | 7 | the export folder, plus `INCOMPLETE.txt` marker inside it | the user's choice |
| `Shell/DqixShellLayout.cs` | 6 | the workspace layout | inside the workspace |
| `Preparation/CheckpointStage.cs` | 4 | the checkpoint folder of the build | inside the workspace |
| `Preparation/CandidateStage.cs` | 4 | the candidates folder and `images/`, `logs/` | inside the workspace |
| `Preparation/AtomicFile.cs` | 4 | the target file and its `.part`/`.tmp` sibling | inside the workspace |
| `DqixResearchStore.cs` | 4 | the project folder beside the research store | inside the workspace |
| `Preparation/MapStage.cs` | 3 | the maps stage folder | inside the workspace |
| `Preparation/ContextStage.cs` | 3 | the context stage folder | inside the workspace |
| `Preparation/StageManifest.cs` | 1 | the manifest path given on the command line | the caller's path; the build passes the build folder |
| `Preparation/ResourceStages.cs` | 1 | the font package folder | inside the workspace |
| `Preparation/MetadataStage.cs` | 1 | the metadata stage folder | inside the workspace |
| `Preparation/CandidateNitro.cs` | 1 | the candidates work folder | inside the workspace |

211 sites in 22 files. No site writes beside the exe, into the current directory, into the system TEMP
root, into Documents or onto the Desktop unless the user chose that folder as an export destination.

## Rules that hold in code

- `ProtectExports` refuses an export destination inside the code folder, the app folder or the ROM
  folder, so a user cannot overwrite the shipped exe or the source ROM.
- The guarded library (My Documents, Desktop, the app folder, the current folder, the workspace) is
  compared against the export destination and refused when it matches.
- The single-file bundle extracts into `<workspace>\Runtime\bundle`, never the system TEMP root.

## Open

The scan gives each site a file and a line and names the variable that supplies its path. Two sites read
a path from an argument (`-Out`, `-WritePreparationManifest`); both are the caller's choice by design, and
the build passes a folder inside the build. Not yet done: an observed run for each of the 22 files'
paths, which needs a full preparation on this machine and is the remaining part of this audit.
