# Dragon Quest IX Asset Explorer V1.0

## What this is

A read-only browser and export tool for the USA Dragon Quest IX ROM (`YDQE`). It looks inside the
game's files and lets you see what they hold and write them out again. It never writes to the ROM.

You can open packages, models, textures, animation clips, audio, text tables, movies and map
archives. For a family the tool does not understand, it still shows the size and the first four
bytes, and it can copy the file out unchanged.

V1.0 is a browsing tool, not a game. It has no runtime, no engine and no ROM patching. Editing game
data is out of scope.

## Prerequisites

- Windows with PowerShell 5.1 (`powershell.exe`, not `pwsh`).
- Your own copy of the USA Dragon Quest IX ROM (`.nds`).
- About 2 GB of free disk space for the prepared workspace.
- The first preparation takes 20 to 40 minutes. Later launches use the same workspace and are fast.

## How to run it

Prepare the workspace once. Replace the path with your own ROM:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Prepare-DqixWorkspace.ps1 -RomPath "D:\Games\dqix.nds"
```

Then start the viewer:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Start-DqixTextureViewer.ps1 -RomPath "D:\Games\dqix.nds"
```

You can also start the viewer with no ROM path. It asks for a prepared workspace.

## What it supports

| What you have | What the tool shows | What it exports |
| --- | --- | --- |
| Packages: `NARC`, `GPC1`, `GPC2`, nested, LZ10 | each member with stored and decoded size, its format, and whether it was decompressed | one member, or the whole package, into a folder you choose |
| 3D models: `BMD0`, including map models inside `.amdj` | node, shape and material counts, textures and palettes, matching clips, and a skinned render of a posed frame | the original `.nsbmd`, or OBJ + MTL + PNG textures + skeleton JSON; posed frames as OBJ and JSON |
| Textures: `BTX0`/`NSBTX` and the ones inside models | size, format (PLTT4/16/256, A3I5, A5I3, DIRECT, 4x4), palette count, and which palette the material names | the original `.nsbtx`, or one PNG per texture |
| Animation: `BCA0` clips and the `BTP0`/`BMA0` family | frame count, per-channel values, and the pose it makes on a model | original bytes, clip JSON, posed mesh |
| Audio: `SDAT` banks (`SWAR` samples, `STRM` streams) | one row per item with codec and length, grouped by archive | original bytes, or WAV |
| Text: `str_*.bin` string tables | string count, block size, encoding, and the strings in order | original bytes, UTF-8 text, JSON |
| Movies: `MODS` | frame count, size, rate, codec, keyframe table | the original container, frame-table JSON, and one native slice per keyframe span |
| Map archives: `.ambl` / `.amdj` | each member named for what it is: geometry block, `.dat` text, texture set with its count; `.amdj` models open like any model | members as original bytes, plus the model and texture exports above |
| Anything else | its size and four signature bytes, and that there is no reader for it | its original bytes, unchanged |

## Fixed in this release

- **An image from another archive never resolved in a saved glTF.** The writer compared the material's
  short name against the bank's padded 16-byte raw name, so the two never matched. A model whose
  image lives in another archive exported untextured even though the window showed it. Both copies
  of the writer now compare the readable names, and a new rom-free suite builds a model and a bank
  from bytes and checks the four cases: no bank, one bank, a doubled name and a missing name. The
  4,510 models that carry no material record are a separate limit, below.

## Known limits

- **A saved glTF takes a missing image only through a material the model already carries.** When a
  material names an image the model's own file does not hold, the writer takes that image from the
  build's archives by unique exact name, and refuses a name that two archives carry. That covers the
  window preview, the OBJ export and the glTF export with one rule. It does not cover the 4,510
  models that name a texture and carry no material record at all: there is nothing in the file to
  hang an image on, so their saved glTF stays untextured. A first pass over 600 models of that group
  found no case the archive library could serve, and no case where an image was invented. This is a
  named waiver for V1.0. Evidence: `C:\Users\johnn\Desktop\dqix-release-out\selftest-blocker6-scan.log`
  (600 models, 0 with a material record and no image in the file).
- **2,666 models still name a texture they do not show, and 24 of them name one that no archive
  carries.** Of the 4,510 models that named a texture their own file does not embed, 1,844 now
  bind it from the build's texture archives by exact name (`DqixNsbtxLibrary`). The other 2,641
  name textures that two or more archives carry (11,554 names, mostly map scenes), so the rule
  refuses to pick one; 24 name textures no archive carries (58 names). The tool reports the gap
  and never puts in a guessed image.
- **`BMBL` map geometry is not interpreted.** The bytes export, but the tool does not show map
  layout. Map models inside `.amdj` are fully supported, so this is narrower than it sounds.
- **Movies have no picture.** The tool shows the container, the frame table and keyframe slices. It
  does not decode Mobiclip video into pixels.
- **Text strings have no slot binding.** Strings come out in table order. The tool does not know
  which string belongs to which menu or dialogue slot.
- **No human has looked at the screens yet.** Every panel is covered by automated tests only. If a
  panel looks wrong, that is new information, not a surprise.

## Not supported

Script disassembly, game logic, NPC behaviour, collision, map reconstruction, ROM writing, and
regions other than the USA image.

## Where to look next

- `docs/workbench/feature-status.md`: the full format summary and the change log.
- `docs/workbench/v1-release-audit.md`: family-by-family verdict and the release blockers.
- `docs/workbench/post-release-backlog.md`: work held back from V1.0, with size and risk.
- `docs/workbench/gui-pass-checklist.md`: the short on-screen check that closes V1.0.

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
