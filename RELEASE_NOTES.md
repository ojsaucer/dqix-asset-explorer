# Dragon Quest IX Asset Explorer V0.8

> Current status (2026-12-15): latest artifact head `44ad09b`, pipeline
> `3203959894`, artifact `C:\ci\artifacts\DQIXAssetExplorer-44ad09b6033a.exe`
> (299,832,150 bytes, SHA-256
> `9a56467c9e0d1ddcd0077964fbc79a9c7c8ad824d0b5448794f70613718bdcf7`). It contains
> the receipt metadata, JUnit gate report and CI separation from `6ed0f54`, plus All
> Files acceptance work from `13e6191`. Directive baseline artifact: `915b7ac8` (code
> commit `be5faea` plus documentation only), pipeline `3201808107` (#105), artifact
> `DQIXAssetExplorer-915b7ac8ee0d.exe` (299,823,958 bytes, SHA-256
> `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`). Release
> truth: `docs/release/STATUS.md`, `docs/release/BUILD-RECEIPT.md` and
> `docs/release/RELEASE-EVIDENCE-CHECKLIST.md`; documentation map: `docs/README.md`.

## What this is

A read-only browser and export tool for the USA Dragon Quest IX ROM (`YDQE`). It looks inside the
game's files and lets you see what they hold and write them out again. It never writes to the ROM.

You can open packages, models, textures, animation clips, audio, text tables, movies and map
archives. For a family the tool does not understand, it still shows the size and the first four
bytes, and it can copy the file out unchanged.

V0.8 is a browsing tool, not a game. It has no runtime, no engine and no ROM patching. Editing game
data is out of scope.

## Prerequisites

- Windows with PowerShell 5.1 (`powershell.exe`, not `pwsh`).
- Your own copy of the USA Dragon Quest IX ROM (`.nds`).
- About 2.15 GB of free disk space for one prepared workspace. Source: the QA preparation receipt `prepare-c.txt` for build 61bcbff4, a 2.15 GB measured peak.
- The first preparation takes about 40 to 60 minutes on a clean reference (55.36 minutes measured in `docs/release/BUILD-RECEIPT.md`). Later launches reuse the prepared workspace; no fast-start guarantee is made.

## How to run it

Get the portable exe named in
[docs/release/RELEASE-EVIDENCE-CHECKLIST.md](docs/release/RELEASE-EVIDENCE-CHECKLIST.md)
from the canonical GitLab repository `https://gitlab.com/ojsauce-group2/dqix-asset-explorer`.
Prepare the workspace once. Replace the path with your own ROM:

```powershell
DQIXAssetExplorer.exe -Prepare "D:\Games\dqix.nds" -Workspace "D:\DQIXData" -NoOpen
```

Then start the viewer:

```powershell
DQIXAssetExplorer.exe -Workspace "D:\DQIXData"
```

You can also start the viewer with no workspace path. It asks for a prepared workspace.
The All Files page lists every universal inventory entry; see the
[Universal Inventory and All Files workflow](docs/workbench/universal-inventory-all-files-2026-12-15.md)
for what it can and cannot guarantee.

## What it supports

| What you have | What the tool shows | What it exports |
| --- | --- | --- |
| Packages: `NARC`, `GPC1`, `GPC2`, nested, LZ10 | each member with stored and decoded size, its format, and whether it was decompressed | one member, or the whole package, into a folder you choose |
| 3D models: `BMD0`, including map models inside `.amdj` | node, shape and material counts, textures and palettes, matching clips, and a skinned render of a posed frame | the original `.nsbmd`, or OBJ + MTL + PNG textures + skeleton JSON; posed frames as OBJ and JSON |
| Textures: `BTX0`/`NSBTX` and the ones inside models | size, format (PLTT4/16/256, A3I5, A5I3, DIRECT, 4x4), palette count, and which palette the material names | the original `.nsbtx`, or one PNG per texture |
| Animation: `BCA0` clips and the `BTP0`/`BMA0` family | frame count, per-channel values, and the pose it makes on a model | original bytes, clip JSON, posed mesh |
| Audio: `SDAT` banks (`SWAR` samples, `STRM` streams) | one row per item with codec and length, grouped by archive | original bytes, or WAV |
| Text: `str_*.bin` string tables | string count, block size, encoding, and the strings in order | original bytes, UTF-8 text, JSON |
| Movies: `MODS` | frame count, size, rate, codec, keyframe table; preview and playback through the bundled FFmpeg Mobiclip decoder | the original container, frame-table JSON, one native slice per keyframe span, and MP4 (`256x192` or `768x576`, BT.601) |
| Map archives: `.ambl` / `.amdj` | each member named for what it is: geometry block, `.dat` text, texture set with its count; `.amdj` models open like any model | members as original bytes, plus the model and texture exports above |
| Universal Inventory / All Files | every discovered entry with source location, identification and extraction availability; unknown and refused resources stay visible | original bytes where available; gaps and refused container rows are reported, not hidden |
| Anything else | its size and four signature bytes, and that there is no reader for it | its original bytes, unchanged |

## Fixed in this release

- **An image from another archive never resolved in a saved glTF.** The writer compared the material's
  short name against the bank's padded 16-byte raw name, so the two never matched. A model whose
  image lives in another archive exported untextured even though the window showed it. Both copies
  of the writer now compare the readable names, and a new rom-free suite builds a model and a bank
  from bytes and checks the four cases: no bank, one bank, a doubled name and a missing name. The
  models that still export no image are a separate limit, below.

## Known limits

- **A saved glTF takes a missing image only from a bank a rule picked.** The rules are the model's
  own `TEX0`, a bank beside the model, the area's load record, and one bank that carries the exact
  name. A name that two or more banks carry, with no record to settle it, stays unbound. 9,679 of the
  12,948 models with a mesh now carry an image, and no model lost one.
- **3,429 models still export no image, and this is not unfinished work.** 160 of them declare no
  material record at all, so the file has no texture name to hang an image on. 3,269 declare
  materials, and every texture name they use is held by two or more banks (14,552 names; 24 are held
  by none and 0 by exactly one), while their area record does not settle which bank to use. The tool
  reports the gap, file by file, and never puts in a guessed image.
- **`BMBL` map geometry is not interpreted.** The bytes export, but the tool does not show map
  layout. Map models inside `.amdj` are fully supported, so this is narrower than it sounds.
- **Movies use one decoder and carry no sound.** Preview and MP4 export use the bundled FFmpeg
  Mobiclip decoder; no second decoder was compared. The movie container carries audio codec 0 in all
  six retail files and the exporter passes `-an`, so sound is not exported.
- **Text strings have no slot binding.** Strings come out in table order. The tool does not know
  which string belongs to which menu or dialogue slot.
- **Universal Inventory is not a completeness proof.** Schema v1 leaves partly discovered,
  valid-source-location and unexplored summary fields for the next revision; unknown rows
  (8,574 on the retail ROM) and refused rows (309) remain explicit. The five `tdata` PAC
  containers `fat:7514!0..4` are parsed as `CountOffset` with 17 children each (85 child rows
  present), so `PDR = 0` for this producer and they are not refused rows. The directive
  baseline exe `915b7ac8` predates the new inventory receipt fields; the latest exe `44ad09b`
  includes them. The accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY`; a
  fresh preparation is needed for real-ROM inventory evidence.
- **Windowed acceptance is limited.** Jay's 2026-12-15 visual check accepted the Movies cycle on
  `aed6aa4` by name and SHA-256. Other screens are covered by automated tests; no full windowed
  acceptance of every screen was recorded on `44ad09b` (or the baseline `915b7ac8`).

## Not supported

Script disassembly, game logic, NPC behaviour, collision, map reconstruction, ROM writing, and
regions other than the USA image.

## Where to look next

- `docs/README.md`: documentation map (current records, technical notes and historical records).
- `docs/release/STATUS.md` and `docs/release/BUILD-RECEIPT.md`: current release state and artifact receipt.
- `docs/release/CHANGELOG.md` and `docs/release/BACKLOG.md`: changes and open work.
- `docs/workbench/load-metrics-2026-12-15.md`: fixed load metric names and measurements.
- `docs/workbench/feature-status.md` and `docs/workbench/v1-release-audit.md`: historical snapshots, not current state.

## Gameplay data as typed records

Script text tables (`str_*.bin`) open as typed rows with named fields: table, instruction, opcode,
parameter, meaning, byte offset, string index, encoding, text and evidence. Each field has a declared
type in the panel heading and in the export schema. The same rows export as CSV and JSON in one fixed
field order, with a schema note that names every field and its type. A field whose meaning is not
proved says `unknown` and is typed raw; no label is guessed. The export reads its own CSV back and
compares every field before it reports success.

## Long operations can be cancelled

The catalog load (27 seconds on the full prepared workspace) and the gameplay read and export now run
on a worker. A Cancel button stops each one. A cancelled catalog load keeps the list that was already
shown, and a cancelled export deletes the folder it made, so no half-written export is left behind.
The window keeps answering while they run.

## Single-file build

`Build-DqixSingleFile.ps1` publishes the viewer as one executable. It keeps its
temporary folders inside the workspace. Its files must be listed in
`dqix-release-files.json`, and `Test-DqixSingleFile.ps1` checks the bundle.
