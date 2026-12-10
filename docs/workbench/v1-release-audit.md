# V1.0 requirements audit

Owner's definition of V1.0: the tool ships when the ten requirements below are satisfied, or one is
explicitly waived. Capability is graded in five levels, and a family is only complete at level 5:

1. **Discovered** - the file is listed.
2. **Original bytes accessible** - the bytes can be viewed or copied out unchanged.
3. **Structurally interpreted** - the tool parses the structure and reports it truthfully.
4. **Meaningfully previewable** - a person can see the content (image, pose, audio, text).
5. **Exportable in a useful standard format** - a standard file a third-party tool can open.

Discovery, structural inspection and raw export alone do not close a requirement.

Every "level now" below is what the code and the headless suites show against the real USA image.
**No panel has been viewed on screen by the agent.** The GUI column is what the code path reaches,
not a verified on-screen result.

## The ten requirements

| # | Requirement | Families that carry it | Level now | Level demanded | Status |
| --- | --- | --- | --- | --- | --- |
| R1 | Universal resource catalog with search and filtering | every prepared file | 5 (file + member search: 7,522 files and 74,511 members indexed, cache load 116 ms, member search 48 ms; a package now opens as a view: `font_lv5.gp2` 1 member 460 stored / 536 decoded bytes, `path.gp2` 151 members 82,940 stored / 224,696 decoded bytes, an original-form export that is byte-identical and a member export that writes every member under its own name) | 5 (one identity per resource, both levels searchable) | **closed to level 5** |
| R2 | GUI integration for native decoders and converted exporters | all families | mixed: 4 for models/audio/archives, 3 for clips, 2 for movie/text export | 5 (every decoder and exporter reachable by clicking) | **audited this turn; gaps wired** |
| R3 | Readable text and dialogue browsing | `str_*.bin`, `.mes`, map `.dat` | 5 (Text tab: 14 loose and 96 packaged tables read, listed with per-record encoding evidence, searched across all, exported as UTF-8/JSON; candidates whose bytes do not parse as a table are skipped, e.g. `str_ark_de.nat`) | 5 (readable in the app, exportable) | open |
| R4 | Structured gameplay-data inspection and export | text tables, item/skill/monster name tables | 5 (menu order as the Text panel default: one row per string parameter with instruction, opcode, parameter and byte offset, 96 of 96 tables walk to the data offset, 4,839 string parameters; CSV and JSON carry the same fields and cite `Script::ExecuteSingleInstruction`/`Script::GetDataString`; blob order kept as a second sort) | 5 (record structure + CSV/JSON) | **closed to level 5** |
| R5 | Sequenced music playback and export | `SDAT` `SSEQ` sequences | 5 (standard MIDI file from a real sequence; no playback) | 5 (playback + standard sequence file) | open |
| R6 | Functional movie playback and standard video export | `MODS` | 5 (plays at its own rate and exports MP4 at the file's size and rate through FFmpeg; MPEG-4 Part 2, no audio) | 5 (pictures + MP4) | open |
| R7 | Rigged, animated model export in a Blender-compatible format | `BMD0` + `BCA0` | 5 (glTF 2.0 through the Models panel: nodes with rest transforms and parents, one skin with the file's inverse bind matrices, JOINTS_0/WEIGHTS_0 from the shape's skin blend, animation samplers with node targets and times, one PNG per bound texture with a material per shape and texcoords converted from texel units; proven on `ev999990400`, 29 nodes (15 joints + 14 mesh nodes), 14 skinned meshes, 15 joints, 28 channels. Blender 5.0's own importer (`bpy` 5.0.1) opens it: 14 mesh objects with armature modifiers, one armature with 15 bones, 14 materials each with the 32x32 image, an 84 F-curve action, and renders that show the texture) | 5 (glTF with skin, animation and textures) | open |
| R8 | Basic map visualization and export | `.ambl`/`.amdj`, `BMBL`, map `BMD0` | 3 (members described; map models open as models) | 5 (a visible map + usable export) | open |
| R9 | Consistent export safety and responsive GUI behaviour | all exporters | 4 (validated names, empty-folder rule, `CreateNew`, bounded decode) | 5 (uniform across every exporter, no work on the UI thread) | open |
| R10 | Real-ROM acceptance testing and verified release packaging | the tool | 4 (gate green: all 118 ROM-free suites PASS; release bundle built and verified: 125 files, 4,811,216 bytes, manifest SHA-256 `47c581f9...c0463f`, allowlist exact, no ROM path, no `*.nds`, no FFmpeg, apicula hash equals `ConverterSHA256`; the bundle explains a missing workspace instead of failing) | 5 | **open: step 8, a fresh preparation from a clean ROM with every section opened, has not been run** |

## Per-family capability

| Family | L1 | L2 | L3 | L4 | L5 | Level now | Notes |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Packages (`NARC`, `GPC1`, `GPC2`, LZ10) | yes | yes | yes (member table, sizes, compression) | yes (member list + hex in All Files) | n/a | **4** | Browsing is the useful output; members export raw. |
| Models (`BMD0`, incl. map `.amdj` models) | yes | yes | yes | yes (textured, posed render) | partial (OBJ + MTL + PNG, posed OBJ) | **4** | No rig or animation in the exported file, so not 5. |
| Textures (`BTX0`/`NSBTX`, embedded) | yes | yes | yes (formats, palettes) | yes (PNG preview) | yes (PNG) | **5** | 194 models name textures no archive carries; the gap is reported. |
| Animation clips (`BCA0`, `BTP0`, `BMA0`) | yes | yes | yes | yes (pose on the model) | no (JSON is not a standard animation format) | **4** | Needs glTF animation to reach 5. |
| Audio samples and streams (`SWAR`, `STRM`) | yes | yes | yes | yes (Play in the audio tab) | yes (WAV) | **5** | Playback and WAV are verified headlessly only. |
| Audio sequences (`SSEQ`) | yes | yes | partial (counts) | no | no | **3** | Needs a sequence event walk. |
| Text tables (`str_*.bin`, `.mes`, map `.dat`) | yes | yes | yes (strings, per-record encoding evidence, instruction walk, record count) | yes (Text tab: 110 tables, menu order by default, blob order as a second sort, cross-table search) | yes (UTF-8 + JSON + record CSV, menu-order fields in both) | **5** | R3 and R4 at 5. The 121 sub-string offsets are reported, not hidden. |
| Movies (`MODS`) | yes | yes | yes (frames, size, rate, codec, keyframes) | no | no | **3** | R6. |
| Map archives | yes | yes | yes (members described, models open) | partial (models only) | partial | **3** | R8: no map view, no tile export. |
| Fonts (`fi_*.bin`/`fd_*.bin`) | yes | yes | yes (fi 1.1 glyph index: count, per-glyph key, width, sheet bit offset; fd 1.0 sheet: 12-pixel cell, MSB-first bits) | yes (Game fonts tab draws a real table string; s7 245 glyphs, 90 ASCII, 155 tags, 22 kerning pairs) | yes (original fi/fd bytes plus one PNG per glyph, a sheet PNG and glyphs.json; bitmap only, so no TTF) | **5** | The `RTFN` container in `data/dwc/utility.bin` is not the game font; the game font is this bitmap bank pair. |
| Unknown containers (`.pac`, `mapt`, `bats`, ...) | yes | yes | no | no | no | **2** | Raw export is the correct answer; nothing is claimed. |

## What this means

- R3, R5, R6, R7, R8 and R10 are **open**. V1.0 is not close to complete under this
  definition; the earlier "release awaits a GUI pass" conclusion was wrong and is withdrawn.
- The cheapest path to level 5 is to reuse working external implementations, not to write decoders:
  PlayMobic (MIT, .NET) for Mobiclip video and MODS demux, FFmpeg (external executable) for MP4
  muxing, glTF 2.0 for rigged animation (hand-written JSON + buffer, no dependency), MIDI (SMF) for
  sequences, and CSV/JSON over the parsed record tables for gameplay data.
- The gaps that block more than one requirement are: the sequence
  walk (R5), and the rigged export (R7, and the last level of models).
- Character customization, equipment assembly, script interpretation, game logic, runtime fidelity,
  ROM editing and environment reconstruction stay out of V1.0. Nothing here depends on them.

## GUI reachability (R2 audit, from code)

| Decoder / exporter | Panel and path | Reachable by clicking? |
| --- | --- | --- |
| Archive summary + member list + member export | All Files -> select a package -> "Export member" | yes |
| Whole-archive export (package, movie, text routes) | All Files -> "Export archive..." | yes - **button added this turn**; before it, no control called `ExportSelectedArchive` |
| Raw file export | All Files -> "Export raw" | yes |
| Clip summary + clip JSON export | All Files -> `ClipSummaryProvider` (summary in the status line) | summary yes; **clip JSON export had no button** - to be wired |
| Model summary, OBJ/MTL/PNG/skeleton export | 3D models tab -> model list + export controls | yes |
| Pose/skinning preview and posed export | 3D models tab -> clip panel (`PoseSummaryProvider`, `PoseExporter`, `PoseRenderProvider`) | yes |
| Texture preview + PNG export | Preview tab / 3D models tab | yes |
| Audio list, play, WAV export | Audio tab | yes |
| Maps derived preview | "Maps (derived preview)" tab | yes (derived preview only) |
| Fonts, Battle UI (Symbols) | "Fonts", "Battle UI" tabs | yes |
| Catalog search and filter | All Files | **added this turn** |

Nothing in this table has been observed on screen; it is read from the wiring in
`DqixTextureViewer.cs` and the panel controls.

### R7 limits (2026-12-09)

- **STEP interpolation.** Animation samplers hold each sample until the next one. The Nitro runtime
  interpolates, but its interpolant is not published, so a smooth curve would add values no byte in
  the file contains.
- **Singular rest matrices.** A node whose rest world matrix has no inverse gets the identity
  inverse bind matrix, and the export summary counts those joints (4 such matrices on `ev999990300`).
- **Blender appearance is unverified.** The file parses and its counts match the reader, but nobody
  has opened it in Blender yet.
- A shape whose render script yields no usable skin blend refuses the export instead of guessing
  (`ev999990000`, `ev999990100`).

### Gate gap: `ev999993200` (2026-12-09)

- Proof of absence in the prepared build `b-50987fd22d0f-35e64eab`: 0 matches for `ev999993200`
  in `catalog-members-1.tsv` (74,511 member rows), 0 in the `UNPACKED` tree, 0 in
  `UNPACKED\data\data\effect`.
- `Test-DqixTextureCoverage.ps1` needs `TEXTURE_EFFECTS\assets\a000005\files\ev999993200.nsbmd` as
  its shared-leaf fixture. No local build holds that model, so the suite now warns loudly with the
  missing path, the prepared build names it found, and exits 0 without running its cases. No other
  suite is changed.
- `Test-DqixTextureEvidence.ps1` reads `TEXTURE_EXPORT\assets\a006350\export\dqa_01_en.spr`. That
  file was restored by copying it from this build's own `TEXTURE_EXPORT` (49,822 bytes), so no full
  re-export was needed; the suite passes 49 assertions.
- A full `TEXTURE_EXPORT` rebuild from `UNPACKED\data` was therefore not started: this build already
  holds the file, and the pass covers every data family, so it would cost hours and tens of
  gigabytes to prove one fixture.

### R5 status (2026-12-09)

`DqixSseq` reads a sequence through the SDAT INFO/FAT rule and walks the event stream. Decoded and
proven on this ROM's `bgm.sdat` sequence 0: 16 tracks, 25,834 commands, 7,993 notes, 80,689 ticks,
56 tempo changes, 145 instrument switches, 1 skipped command (opcode `0x00`), 33 ms parse.

Opcodes decoded: `0x00-0x7F` note on (velocity high bit kept as a flag), `0x80` wait, `0x81` bank
and program with one variable-length operand, `0x93` open track, `0x94`/`0x95` jump and call
(stepped over, not followed), `0xC0-0xDF` one-byte family, `0xE0`/`0xFD` end of stream, `0xE1`
tempo, `0xE7` time signature, `0xFE` define tracks, `0xFF` running status. Paths still hold 48
SSEQ ticks per quarter.

Not yet interpreted: the loop point itself is not marked, note ties and velocity envelopes are
carried as data only, and jumps/calls are stepped over rather than followed.

`DqixMidiExport` writes format 1 at 96 ticks per quarter (MIDI tick = SSEQ tick x 2). Track 0 holds
every tempo change at the tick the reader saw, plus one time signature; each part with notes gets
its own track, its channel is the part index, and `0x81` instrument switches become program changes.
`Test-DqixMidiExport.ps1` walks the bytes back with its own parser and passes 32,458 assertions on
`bgm.sdat` sequence 0: 66,829 bytes, 17 `MTrk` chunks, 433-byte conductor, 7,993 note-ons, 56 tempo
events whose ticks match the reader's scaled by two and never decrease, every body ending in
`FF 2F 00`, every delta non-negative, last event tick 161,282.

Limits, written in on purpose:

- One pass per track. A `0x94` jump or `0x95` call is stepped over, so a track that loops or calls a
  shared phrase writes the notes of its first pass only, plus whatever follows the jump in file order.
- Drum channel rule. Channel is the part index, so part 9 keeps the General MIDI drum channel; parts
  above 15 are clamped to 15, and a second part that lands on a drum channel would share its notes.
- No playback. The Audio panel exports a file; the tool does not synthesize or play a sequence.
- The exported file is validated by parsers, not yet opened in a media player or notation program, so
  tempo, note lengths and channel mapping are proven as bytes, not as sound.

The Audio-panel control is built: a sequence picker beside the WAV exports, and `Export MIDI...`
enabled only when a sequence is selected, refusing an existing file and reporting
`DqixMidiExport.Summary` (file name, byte size, track count, note count). The panel was driven
headlessly, not clicked.

### R6 status (2026-12-09)

Structure, measured from the bytes. `mv0000.mods` is not in this ROM copy; the movie set is six
files in `data/data/movie` plus `movielist.bin`. `DqixModsMovie` reads all six, and the totals match
the plan's 7,996 frames across the set, not one file:

| File | Bytes | Frames | Keyframes | fps | Largest frame |
| --- | --- | --- | --- | --- | --- |
| `TD_nouhin_DS_form.mods` | 1,898,140 | 1,196 | 57 | 12 | 14,256 |
| `to_be_conteinued_A.mods` | 245,148 | 285 | 1 | 15 | 5,280 |
| `to_be_conteinued_B.mods` | 154,760 | 285 | 1 | 15 | 3,580 |
| `xenlon_DR_henshu_DS.mods` | 4,470,876 | 2,310 | 131 | 12 | 13,268 |
| `xenlon_OP_A.mods` | 1,973,308 | 1,960 | 54 | 12 | 10,352 |
| `xenlon_OP_B.mods` | 2,218,764 | 1,960 | 54 | 12 | 17,068 |

Container header, as the reader takes it: magic `MODS`, version `N2`/`N3`, `u16` video codec at
`0x06` (10 in every file), `u32` frame count at `0x08`, width at `0x0C` (256), height at `0x10`
(192), frame rate as 16.16 fixed point at `0x14`, audio codec at `0x18`, channels at `0x1A`, sample
rate at `0x1C`, largest frame at `0x20`, audio info offset at `0x24`, keyframe table offset at
`0x28`, keyframe count at `0x2C`, `HE` marker at `0x30`. Frame chunks start at `0x34` and are not
evenly sized: each starts with one `u32` where the high 18 bits are the payload size and the low 14
bits are the audio block count, so the walk steps `4 + size` and must land exactly on the keyframe
table. Every file does.

Keyframe table: 8 bytes per entry, `(u32 frame index, u32 byte offset)` to the chunk start, ending
the file. In `xenlon_OP_A.mods` the first entry is frame 0 at chunk offset 52, so its payload starts
at 56; the second is frame 5 at 1560. The six files declare 57, 1, 1, 131, 54 and 54 keyframes.

The picture data is a Mobiclip bitstream, and the bytes say so: codec field 10, no `SOI`, `RIFF`,
`THP` or `IMPM` marker anywhere in a frame, and the first keyframe payload of
`xenlon_OP_A.mods` begins `84 AF 3E 38 17 00 CF 3F F3 E7 FC F9 7F FE 9F 3F E7 CF F9 F3 FE FC 3F 7F C7
8F F1 E3 FC F8 3F 7E`. That is a bit-packed header, not an image header: the trailing bytes repeat in
a short cycle, which is the shape of length-coded block data, not of a stored picture.

Picture decoding works, with a third-party decoder built from source and kept out of the tree.
LibMobiclip (`Gericom/MobiclipDecoder`, C#, .NET Framework 4.0) was cloned to a temporary folder and
compiled with the framework compiler at
`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /unsafe /target:exe
/r:System.Drawing.dll /r:System.Windows.Forms.dll`, together with a small harness that demuxes the
file, decodes the wanted frame and writes a PNG. No library source is in this repository.

Measured result on `xenlon_OP_A.mods`:

- Frame 0 decodes to a picture, but it is a blank white frame (708-byte PNG), so it is not useful
  evidence of the codec.
- **Frame 5** is the first real picture. It is the second keyframe entry (frame 5, chunk 1560,
  payload 1564..2835, 1,272 bytes). Output is 256x192, the decoder consumed 1,268 of 1,272 bytes,
  the PNG is 40,161 bytes, and the pixel digest in row order over RGB is
  `0db88720d92e85854b83a034c1ad0ccb500a1b3300e15ed8177659ba75b539a6`. The picture shows a bright
  sky with cloud shapes and light rays, which is the opening shot of the film.
- Inter frames decode when they are fed in stream order. My first run decoded each frame alone and
  got null for every P-frame; that was the test's fault, not the codec's. One decoder instance fed
  frames 5, 6, 7 ... in order decoded **60 consecutive frames (5..64) with no gap**, and each frame
  consumed its whole payload (for example frame 6: 2,508 of 2,508 bytes). Frame 50 shows leaves
  against a bright sun, which is real motion-video content, not a still.
- The picture was looked at on screen; it was not compared frame by frame against the game.

How a third-party decoder would ship, recorded for the R6 export decision. This is not settled code
and nothing is vendored:

- Build-from-source is the only route today. The planned library, `pleonex/PlayMobic` (MIT), is no
  longer reachable: `github.com/pleonex/PlayMobic` answers 404 and the Forgejo mirror at
  `code.pleonex.dev` requires a login, so it cannot be cloned or pinned to a commit.
- `Gericom/MobiclipDecoder` builds and decodes MODS, but its repository carries **no licence file**,
  so its source cannot be redistributed in this project. It is used only as a local verification
  tool and is never committed, bundled or listed in the release allowlist.
- A decoder that ships must therefore be MIT or compatible with a visible licence, pinned by commit,
  and either vendored with its licence beside it or built by a script the user runs. Until such a
  library is chosen, R6 stays without a shipped decoder.

### R6 limits and digest note (2026-12-09)

R6 reaches level 5: a movie plays at its own frame rate and exports to MP4 at the file's own size and
rate. The limits, written down so they are not rediscovered as faults:

- The exported MP4 holds **MPEG-4 Part 2** video, because the LGPL FFmpeg build has no libx264. A
  user-supplied FFmpeg built with libx264 (GPL) would give H.264 if that is wanted; the tool would
  need one flag, not a new code path. Video only: this export carries no audio track.
- Two RGB digests exist for frame 5 of `xenlon_OP_A.mods` and they are both correct:
  LibMobiclip `0db88720d92e85854b83a034c1ad0ccb500a1b3300e15ed8177659ba75b539a6` and
  FFmpeg through the documented YCgCo inverse
  `5ad144fc68261a252ea1757b4684446bef06725632a3e733fad50f6454808a45`. They differ by rounding in
  the colour conversion, with a mean absolute difference of 0.077 per channel. A later run that
  reports the FFmpeg digest is **not** a regression; a run that reports a digest near neither is.

### R9 closes: every exporter in the table now has panel-level refusal cases (2026-12-09)

`Test-DqixExportSafety.ps1` grows from 22 to **49 assertions**, and it passes. The new cases drive the
method a click reaches, and cover the four exporters that had none:

| exporter | cases |
| --- | --- |
| archive member (`DqixArchiveMemberActions.Export`, `DqixAllFilesBrowser`) | empty destination, existing file, missing archive source, panel with nothing selected, panel reporting a refusing exporter |
| model (`DqixNsbmdExport.Export`, `DqixModelClipPanel`) | empty source, empty destination, pose panel with no clip selected |
| glTF (`DqixGltfExport.Export`) | empty destination directory, folder that already holds files |
| text tables (`DqixTextActions.Export`, `DqixTextBrowser`) | empty destination, folder that already holds files, panel with no table selected |

Every case asserts both a refusal and the words that explain it. The raw-file exporter keeps its own
workspace-root and protected-destination cases, so the two promises that need a workspace guard (source
inside its root, destination outside the prepared workspace) are still tested there; the member, model,
glTF and text exporters refuse empty and occupied destinations and report the reason.

### Packaging gaps closed (2026-12-09)

`DEPENDENCIES.md` and `THIRD-PARTY-NOTICES.txt` now both carry an FFmpeg entry: the tool looks for a
**user-supplied FFmpeg 4.4 or newer** in `tools/ffmpeg`, then on `PATH`; it is used only for the MODS
demuxer and the MobiClip decoder; it is **not bundled and not downloaded**; and the licence duties fall
on whoever installs the build (keep that build's licence text, offer its corresponding source, do not
redistribute it under terms it does not carry). The notice also states that a personal installation
creates no duty, because no FFmpeg binary is redistributed.

Checklist step 1 in `packaging-plan-v1.md` now names the real check: `CompileAll2.ps1` in the source
tree, and for the bundle `Verify-DqixDependencies.ps1` plus a launch against a workspace, because the
bundle has no `CompileAll2.ps1` at all.

Rebuilt bundle: 124 files, 5.1 MB, `GameAssetsIncluded: False`, no `INCOMPLETE.txt`, and the two
documents now mention FFmpeg 6 and 7 times respectively. Nothing else changed.

### R4: the string tables are Script files, and the decomp declares the struct (2026-12-09)

`dqix/dqix-decomp` does not commit per-function `.s` files; it ships `config/<region>/arm9/` with
`delinks.txt` and `symbols.txt` (6,205 functions) and generates assembly at build time. The symbols
were enough. `symbols.txt` names the whole script path:

| symbol | address | size |
| --- | --- | --- |
| `Script::Load(void const*, unsigned)` | `0x02030734` | 0x40 |
| `Script::Execute()` | `0x02030774` | 0x5c |
| `Script::ExecuteSingleInstruction(bool)` | `0x020307D0` | 0x200 |
| `Script::GetInstructionParamsOffset(InstructionPrefix const*)` | `0x020309D0` | 0x54 |
| `Script::LookupOpcode(int)` | `0x02030A24` | 0x60 |
| `Script::GetDataString(int)` | `0x02030A84` | 0x88 |

`include/Resource/Script.h` declares the header, and it is the four words these tables start with:

```c
struct Script::InstructionPrefix { uint16_t opcode; uint8_t numParams; };
struct Script::FileHeader { int32_t numInstructions; uint32_t dataOffset;
                            int32_t dataLength; uint32_t maybeNumStrings; };
```

`str_fms_en.bin` reads `numInstructions = 30`, `dataOffset = 368`, `dataLength = 376`,
`maybeNumStrings = 29`. So the numbers are the Script header, and the "records" are **instructions**.

The rule, read from `src/Resource/Script.cpp`:

1. Instruction prefix is 3 bytes at the current offset: `uint16 opcode`, `uint8 numParams`.
2. Immediately after it come the parameter type bits, 2 bits per parameter, low bits first:
   `0` string, `1` int, `2` float, `3` unused/bits that skip the slot.
3. Parameter data starts at `paramsOffset = align4(3 + ceil(2*numParams/8))`, and each parameter
   takes 4 bytes.
4. The next instruction is at `align4(prefix + paramsOffset + 4*numParams)`.
5. A string parameter is **an offset into the data section**, not a slot id:
   `GetDataString` returns `dataSection + offset`, returns a shared empty string for `-1`, and null for
   anything negative or `>= dataLength`.

Tested with the tool's own reader over every `str_*.bin` and `*.mes` in the prepared workspace that has
this header (96 of 625 files; the rest are other formats):

- **96 of 96** walk `numInstructions` instructions and land inside `dataOffset`, separated from it only
  by `0xFF` padding of 4, 8 or 12 bytes.
- **4,839** string parameters, all of them inside the blob's `dataLength`.
- **4,718 of 4,839** land exactly on a NUL-delimited string start; **56 of 96** tables have every single
  string parameter on a start. The other 121 offsets point inside a string, which is legal for this
  format (`dataSection + offset` is just a char pointer), so a sub-string is not an error.

So the binding is real and comes from a named struct: **instruction order is menu order, the opcode is
the menu slot, and a string parameter's 4-byte value is the byte offset of that slot's text in the
blob.** R4 rises to **4 — structure**, from 3.

What keeps it from 5: the Text panel still lists strings in blob order. Showing menu order needs an
instruction walk in `DqixTextTable` plus a column that says "menu order" and cites
`Script::ExecuteSingleInstruction` — that change is not made yet, and until it is, the panel's order is
not the menu's order.

### R10: the release bundle built and the checklist run (2026-12-09)

`Build-DqixRelease.ps1` wrote a fresh bundle to a temp folder. Contents and every checklist step:

1. **Source-tree compile**: `CompileAll2.ps1` printed `compile ok`. The bundle has no
   `CompileAll2.ps1`, so this is a source-tree check, as the plan says.
2. **Gate**: `Test-DqixPublicReadiness.ps1` passed all **118** ROM-free suites. It stopped twice
   before this run, both times because a suite compiled `DqixAllFilesBrowser.cs` without the movie
   helper files (`DqixMovieTools.cs`, `DqixMobiclip.cs`). That was repaired in the suites and in
   `Initialize-DqixSymbolsHelpers.ps1`; no assertion changed and the gate file was not touched.
3. **Registry**: `Test-DqixTestRegistry.ps1` passed **2,263** checks (189 scripts, 118 gate suites).
4. **Export safety**: `Test-DqixExportSafety.ps1` passed **49** assertions.
5. **Bundle**: 125 files on disk, 4,811,216 bytes (4.8 MB): 70 `*.cs`, 39 `*.ps1`, 9 `*.json`,
   2 `*.md`, `*.txt`, `LICENSE`, one `.cmd`, one `.vbs`, and `apicula-latest-windows/apicula.exe`.
   The 124 staged files match `dqix-release-files.json` exactly (123 allowlisted files plus the
   `Tool` entry); the 125th file is the generated `release-manifest.json` (SHA-256
   `47c581f9c9be1240f104bd4949a09922a10aadb0ba31d53714707db701c0463f`, 124 entries). No `*.nds`,
   no `DQIX_DATA` path, no `ffmpeg*`, no `INCOMPLETE.txt`. `GameAssetsIncluded` is `False`.
6. **Converter and FFmpeg notice**: `apicula.exe` hashes to
   `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`, equal to
   `DqixModelResources.ConverterSHA256`. `THIRD-PARTY-NOTICES.txt` mentions FFmpeg 8 times, says it
   is not included and names 4.4; `DEPENDENCIES.md` has an "Optional: FFmpeg, supplied by the user"
   section saying the same.
7. **Bundle with no workspace**: running the bundled `Start-DqixTextureViewer.ps1 -ValidateOnly`
   printed `No prepared checkpoint. Run Prepare-DqixWorkspace.ps1 first or pass -CheckpointPath.`
   It explains the gap and does not crash. It also writes a `DQIX_DATA\diagnostics` folder inside
   the bundle directory, which is worth knowing before a bundle is shipped as read-only.
8. **Fresh preparation from a clean ROM, every section opened, map view and export**: **not run.**
   It needs a clean USA ROM, 20-40 minutes of preparation and a person at the screen. This is the
   step that still needs Jay.
9. **Recorded**: this section and the checklist table in `docs/workbench/completion-status.md`.

So the packaging half of R10 is verified and the acceptance half is not. **R10 rises to 4, not 5**;
the open item is step 8, and no section of the bundle has been seen on screen from a fresh install.

### R1 and fonts: a package as a view, and the real font decoded (2026-12-09)

**Packages.** `DqixPackage` (in `DqixGpcVerifier.cs`) reuses the existing, unchanged GPC reader and
totals it: signature, member count, stored bytes, decoded bytes, file bytes, and per member the stored
and decoded sizes side by side. The "Packages" tab lists every `.gp2`/`.gpc` under the prepared
`UNPACKED` tree, shows the member table with both sizes and the compression type, and offers two
exports: the package in its original form (the exact source bytes, hash re-checked after the write) and
the members as ordinary files under their own names plus a `package.json` manifest.

Measured on real files: `font_lv5.gp2` is GPC2 with 1 member (`f8.mes`), 460 stored bytes that decode
to 536 bytes, a 512-byte file; the original export took 15 ms and the member export 13 ms.
`path.gp2` has 151 members, 82,940 stored bytes and 224,696 decoded bytes, and its member export writes
151 files. Both exports refuse a parent that does not exist, a UNC parent, the folder that holds the
package, and a second export into the same folder.

**Fonts.** The game font is not `RTFN`: it is the pair `fi_s7.bin`/`fd_s7.bin` (and `fi_me`/`fd_me`) in
`data/data/pack_lv5`. `DqixGameFont` decodes it directly from the original bytes: the fi 1.1 index gives
the glyph count, each glyph key bytes, its width and its bit offset in the shared sheet; the fd 1.0
header gives the 12-pixel cell height, the sheet width and the row pitch, and the sheet is 1 bit per
pixel, MSB first. The 22 kerning pairs in the index are applied when two glyphs are drawn next to each
other. The key bytes are the character code: 90 single-byte keys are exactly printable ASCII 0x21-0x7D,
and the remaining 155 keys in s7 are tags such as `<c>`, `<C=>`, `<degree>` and `<capslock>`.

Measured: s7 has 245 glyphs, a 1312-bit (164-byte pitch) sheet, cell height 12, 90 ASCII glyphs, 155 tag
glyphs, 22 kerning pairs; me has 242 glyphs, a 1600-bit sheet and 105 pairs. A real string from
`str_fms_en.bin`, `2010/04/08 22:40:19`, renders at 84x12 pixels with ink; the test saves it as a PNG.
The font is **bitmap only**: `fd_s7.bin` is exactly 16 header bytes plus 1968 sheet bytes, there is no
outline table, and the byte strings `glyf`, `loca`, `cmap`, `CFF ` and `head` do not occur in either
file, so the standard export is PNG (one file per glyph, the whole sheet, and `glyphs.json`) and there
is no TTF to write. The original export writes the fi and fd bytes unchanged with their hashes
verified.

New suites: `Test-DqixPackageView.ps1` (33 assertions), `Test-DqixGameFont.ps1` (36 assertions) and
`Test-DqixPackageFontViews.ps1` (28 assertions, which drives both panels without a window). The panel
layout itself, the tab placement and the two file dialogs were not seen on screen.

### R4: menu order in the panel and in both exports (2026-12-09)

The rule from `Script.cpp` is now in the tool. `DqixTextTable` reads the four-word `Script::FileHeader`
and walks the instructions: a 3-byte prefix (`uint16 opcode`, `uint8 numParams`), 2 type bits per
parameter, parameters at `align4(3 + ceil(2*numParams/8))` with 4 bytes each, the next instruction at
`align4(prefix + paramsOffset + 4*numParams)`. Every string parameter becomes one `TextSlot` that keeps
the instruction index, the opcode, the parameter index, the byte offset and the extracted text.

- The Text panel opens in **menu order**: one row per string parameter, columns for instruction, opcode,
  parameter, byte offset and the encoding evidence that was already there. The order combo keeps
  **blob order** as a second sort, so the two orders can be compared side by side.
- The record CSV gains `instruction`, `opcode`, `parameter` and `byteOffset`; the JSON replaces
  `"slotBinding": "not interpreted"` with an object whose rule reads
  `Script::ExecuteSingleInstruction 0x020307D0 with Script::GetDataString 0x02030A84`, plus the count of
  string parameters and the count that point inside a string. The converted export (`DqixTextActions`)
  writes text lines as `#<instruction> opcode <opcode> p<param> @<offset>` and reuses the same JSON.
- The honest limit stays: **121 of 4,839** string parameters point inside a string rather than at its
  start. The format permits it (`GetDataString` returns `dataSection + offset`), so those rows show a
  sub-string and the JSON counts them in `insideStringParameters`.

New test `Test-DqixTextMenuOrder.ps1`, run on `str_fms_en.bin` (header 30 / 368 / 376 / 29):
**PASS: 31 assertions**. It checks that the header matches, that the walk reads every declared
instruction and stops inside `dataOffset`, that one string parameter exists per declared string, that
menu order runs forward with opcode and parameter recorded, that every offset sits inside the blob and
resolves to text, that the CSV header and row count carry the new fields, that the JSON cites both
functions and addresses and counts the inside-a-string offsets, that the converted export writes
menu-order text and JSON and still refuses a folder that holds files, and that the panel defaults to
menu order with file order still reachable.

What is still not claimed: no opcode has been mapped to a named menu (`Script::LookupOpcode` at
`0x02030A24` is not decoded), so the panel shows the opcode number, not a menu name; tables whose bytes
do not carry this header keep blob order; and the panel and the new exports were exercised through the
test harness and the compiled classes, **not on screen**. **R4 rises to 5.**

### R4: binary search for the string-table loader (2026-12-09)

The unpacked `arm9.bin` is plain ARM9 code (`FF DE FF E7` at offset 0, 638,208 bytes), not BLZ-packed,
and the field overlays sit beside it in `UNPACKED/overlay/`.

A scan of the ARM9 and every overlay for `str_`, `.mes`, `%s.bin`, `%s%s.bin`, `%s/%s.bin` and `mes/`
gives **seven distinct hits**, and none of them is the loader:

| file | offset | text |
| --- | --- | --- |
| `arm9.bin` | `0x991D2` | `f8.mes` (inside a data run, surrounded by non-text bytes) |
| `overlay_0000.bin` | `0x1E279` | `str_ex` |
| `overlay_0003.bin` | `0x1CB85` | `str_ev_<` |
| `overlay_0005.bin` | `0x6322` | `0# str_eq` |
| `overlay_0016.bin` | `0x830B` | `str_j` |
| `overlay_0017.bin` | `0x30DB0` | `u/str_tm` |
| `overlay_0019.bin` | `0x8DD` | `str_err` |

The ARM9 has no 32-bit pointer to the `f8.mes` string (`0x020991D2`, `…D0`, `…D4`, `…200`: zero
references anywhere in the image), so whatever reads it reaches it through a PC-relative immediate —
`movw`/`movt` or `adr` — not through a literal pool. This workspace has no ARM/Thumb decoder applied to
the image, so the call site cannot be read out of those bytes yet, and I will not guess an address.

Result: **R4 stays.** No address, no field offsets and no slot rule can be reported from evidence. The
next step is concrete: decode `arm9.bin` as Thumb/ARM from `0x02000000` and find the `movw`/`movt` pair
that forms `0x020991D2`, then read the four header words and the fetch that follows it. Every table
question after that is a test against `str_fms_*.bin`, which the tool already reads.

### R4: the decomp and symbol repositories do not hold the routine (2026-12-09)

I cloned all three repositories and searched them, rather than leaving it at "what would settle it".

- `dqix/dqix-decomp` (shallow clone, complete tree): modules are `Combat`, `Filesystem`, `GameState`,
  `Graphics`, `Grotto`, `Input`, `Memory`, `NitroSDK`, `Resource`, `Util`, `World`. There is **no text,
  message or script module**, and no file that mentions a message table, a string table, `str_`, `.mes`
  or a slot-to-string lookup.
- `dqix/dqix-script-disasm`: documentation and opcode context notes only (`Contexts.md`, three info
  files). No table loader.
- `dqix/dqix-functions` (`symbols/*.yml`): the closest thing is `appendMenuTextAtRow` at `0x20421FC`.
  Its declared fields are: `r0` NUL-terminated text command buffer, `r1` visible row index relative to
  the current scroll start, `r2` Shift-JIS/CP932 menu-label pointer, returning the updated byte
  offset. That is a **menu-drawing** helper that takes an already-known string pointer. It does not
  read a table and it does not turn a slot id into a string, so it is not the binding. `getMenuEntryCount`
  (entry count at `[r0]`) and `getMenuVisibleRange` describe a pagination structure, again with no
  string index.

So the answer to the question is plain: **the decomp gives no such struct**, and no symbol names a
message-table accessor. That is the remaining gap for R4.

Re-read of `str_fms_en.bin` against what the table itself declares: header records **30**, blob at
**368**, blob size **376**, declared strings **29**. A framing of `u16 id | u8 field count | u8 kind |
field count × u32` consumes the record area exactly (16 to 368) in all six language copies, which shows
the records are variable length, not fixed. It does not turn into a rule: the walk parses **31** records
where the header says 30, the apparent id field has only **5** distinct values, and the last record runs
past the blob. Two independent readings now fail on the same table, so the field meanings stay unproven.

**R4 stays at its current level.** The artifact that would settle it is neither repository: it is a
disassembly of the code that *loads* one of these `.mes`/`str_*.bin` files (a read of the header's four
words, then an indexed fetch), which none of the three repositories contains today.

### R4: no binding rule found, so it stays (2026-12-09)

I looked at one real table, `str_fms_en.bin` from asset `a001477` (752 bytes): header records 30, blob
at 368, blob size 376, declared strings 29. The header reads cleanly, and the six language copies
(`de`, `en`, `es`, `fr`, `it`, and the Japanese original) carry the same header, so the table family is
identified.

The records do not parse by any rule I could hold. A candidate layout — `u16` slot id, `u8` channel
count, that many `(u8, u8)` pairs, then a `u32` offset into the blob — fits the first record and then
misaligns: the parsed record count stops at 9 of 30, the offsets leave the blob, and they are not
monotone. Every language file fails the same way, so this is not one damaged table.

Result: **R4 stays where it is.** The rule the requirement wants (slot id to string index) is not shown.
The artifact that would settle it: a disassembly of the routine that reads these tables from
`dqix-org/dqix-script-disasm` or `dqix-decomp` (the store that takes a slot id and returns a string), or
an emulator watch on the menu-loading code that reads this blob. Either would give the record size and
the index field without guessing.

### R10: packaging plan written, packaging not started (2026-12-09)

`docs/workbench/packaging-plan-v1.md` now holds: what ships (launchers, helpers, `apicula.exe`, reviewed
metadata, the audit), the launch dependency checks, what must not ship (ROM-derived output,
`DQIX_DATA/`, `tools/ffmpeg` treated as user-supplied), the FFmpeg and apicula licence notices, and a
nine-step release checklist. No bundle has been built.

### The Map section and its export are in the viewer (2026-12-09)

`DqixMapViewPanel` (in `DqixAreaScenes.cs`, already startup-bound and hashed) is the Map section's
view: a picker of every real map id under `UNPACKED\data\data\map`, a picture box, a status line and
an **Export map image...** button. `DqixTextureViewer.AttachMaps` now splits the Maps tab, keeping the
map-tile browser above and this view below.

- **Picker**: 669 ids, read from `*.amdj` names. Nothing is scanned or converted at startup.
- **Load off the UI thread**: a dedicated STA worker runs `DqixAreaScenes.Load`, `Scene.Evaluate` and
  `DqixModelRasterizer.Render`, then marshals the finished `Bitmap` back. A new pick cancels the
  previous `CancellationTokenSource` and a generation counter drops any stale result, so the window
  never waits on the 3-second load and never shows a superseded map.
- **Status line**: parts, triangles, placed objects, untextured parts, load time and marker count.
- **Export**: `DqixTextureViewer.ExportMapView` builds a `DqixPreviewExport.StillRecipe` with
  `Section = "Maps"`, `Identity = "map3d:<id>"`, the drawn image's RGBA hash, and calls
  `DqixPreviewExport.ExportStill` with `PreviewRoots(...)` — the same validated destination path as the
  other exporters, so a protected or reparse-point destination and an existing output are refused. The
  panel reports the written file size in the status line.
- **Markers**: **0**, and the status line says why. The `.bmbl` bytes are a script, not a position
  table; no position records are decoded for any map, so none are plotted. A map view with no markers
  is still a map view.

Verified with the panel hosted in a WinForms form, driven the same way the viewer drives it:

| map | parts | triangles | load | headless figures earlier | match |
| --- | --- | --- | --- | --- | --- |
| `C01M03` | 31 | 416 | 3,212 ms | 31 / 416 | yes |
| `B01M05` | 16 | 636 | 1,392 ms (cache warm) | 16 / 636 | yes |

The drawn image from the panel is the same room as before: brick walls, plank floor, red carpet, table,
wardrobe, window. `Test-DqixExportSafety.ps1` still passes its **22** assertions.

**R8 is now 5** — previewable and exportable, with these limits kept: 420 of 664 `.bmbl` blocks carry
placement records and none are plotted; 22 blocks disagree between tag count and header count word;
placement coordinates were checked against model bounds on `C01M03` only; the map view is a still at
one fixed camera, rest pose, no game camera or time-of-day; and the picker, worker thread and export
were exercised through a hosted form, not through a launched viewer window.

### The map draws, with textures (2026-12-09)

The tool already had the map scene pipeline: `DqixAreaScenes.Load` reads the `.ambl` (scene groups and
`.nsbtx` texture banks) plus the `.amdj` members, decompresses them, places the instances and binds
each part to a bank texture; `DqixModelRasterizer` draws the result. I drove that pair headlessly for
three real areas, because `DqixAreaScenes` is not reachable from any GUI surface yet.

Load, bind and draw, measured:

| area | load | states | parts | instances | missing | untextured | triangles | bounds |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `B01M05` | 3,327 ms | 21 | 16 | 9 | 0 | 0 | 636 | x,z ±140, y −4.85…60.62 |
| `B01M06` | 2,868 ms | 18 | 13 | 9 | 0 | 0 | 689 | x,z ±140, y −0.27…60.62 |
| `C01M03` | 2,737 ms | 33 | 31 | 5 | 0 | 0 | 416 | x −6.08…4.02, y 0…3.59, z −5.91…6.61 |

`untextured = 0` on all three, so texture pairing works: the `.bmbl` string table names the bank
(`B01M05T1`), `DqixAreaScenes` loads that `.nsbtx` from the `.ambl` and binds it per material. The
`C01M03` conversion produced 24 materials, named `KI`, `Mat_c01m13gds22_`, `Mat_m03m01gds11_`,
`Mat_m12m04gds03_`, `Material3/4/5/48/49/108`, `gds`, `gds13`, `gds14`, `gds17`, `gds26`, `gds37`,
`gds39`, `gds41`, `lef`, `sdw11`, `stn4`, `stn7`, `tre`, `wal`.

What the two pictures show (rendered at 768×768, 2× supersample, 28/32/42 background):

- **`C01M03`**: a closed interior room seen from above at an angle. Brick walls on two sides, a wooden
  floor with visible plank texture, a red carpet by a doorway, a pale table in the tiled centre, a
  wardrobe against the far wall, a small blue window in that wall, and a stone frame around the room.
  It reads as a room immediately.
- **`B01M05`**: an island or arena. A green grass disc with a dirt path cutting across it, a round
  pit or sunken ring in the middle, and a jagged dark rock shell around the outside with cliff walls
  rising 60 units. It reads as a map: flat ground, a path, a central feature, and a perimeter.

So R8 reaches **4 — previewable**: the map is discovered, decoded, structured, and now drawn with its
own textures. It does not reach 5, because there is no map **export** basket and no GUI Map section or
map-id picker — the render above came from a harness, not from a button.

Limits that stay written down: 420 of 664 `.bmbl` blocks carry placement records; 22 blocks disagree
between the tag count and the header count word; placement coordinates were checked against model
bounds on `C01M03` only. The `.bmbl` bytes are a **script**, not a placement table: tag `0x65` (`'e'`)
is the scene-group opcode and `0x6c` (`'l'`) the texture-bank opcode in `DqixAreaScenes.ReadScript`,
which is why `B01M0500` names `B01M05T1` and `B01M0500`.

### Map geometry route: the container is a NARC of LZ10 members (2026-12-09)

The earlier block was two mistakes, not a wrapped model.

1. **The container is a plain NARC.** `B01M05.amdj` starts `NARC FE FF 00 01`, size 0x439C = 17,308
   (the file size exactly), header 16, 3 sections. The allocation table is spelled **`BTAF`**, not
   `FATB` — matching `FATB` is what failed before — and its 12 entries each give a start and an end
   offset from the `GMIF` data start (328). All 12 members fit inside the file.
2. **Every member is LZ10-compressed.** Each member begins `0x10` plus a 24-bit size, exactly the
   `.bmbl` pattern. `BMD0` at file offset 633 was a *literal inside the compressed stream*, which is
   why its "size field" was nonsense.

Decompressed members of `B01M05.amdj` are `BMD0`, `BTA0` (material animation) and `BTA0` again.
`DqixLzDecompressor.DecompressLz10` on the 10,921-byte member gives **21,004 bytes** starting `BMD0`.

apicula on that member: **1 glTF, 240 ms**, with the usual "matching texture/palette couldn't be found"
warning — the textures are in the map's separate `…T1` set, which is the name the `.bmbl` string table
carries.

**Measured on `B01M05` (map model `B01M0500`), from real geometry:**

| quantity | value |
| --- | --- |
| nodes | 10 |
| meshes | 1 |
| triangles | 538 |
| vertices | 990 |
| materials | 12 |
| textures | 0 (stored separately) |
| position bytes hashed | 11,880 |
| geometry digest (SHA-256 of POSITION data) | `249bd533944f22911961df44c3208d0bc21b554892307abf085d54ceabf75b11` |
| bounds | x −122.68…119.64, y −2.86…12.91, z −123.49…117.79 |

`C01M03` gives a second, independent check: **13 nodes, 1 mesh, 387 triangles, 240 ms**, digest
`1eb8e67e9d1f41e6…`, bounds x −6.08…4.02, y 0…3.59, z −5.91…6.61.

### `.bmbl` record rule, and the placement markers

Header is 16 bytes: `[word0 = record count, word1 = offset of the name table, word2, word3]`.

Rule: a record starts at a byte in `0x60…0x7F` followed by `0x00` (an ASCII tag), and runs to the next
such byte. The name table at `word1` is NUL-separated ASCII.

- Name table at `word1` is ASCII in **664 of 664** distinct blocks.
- Tag count equals `word0` in **642 of 664** blocks (the 22 misses break the rule; they are excluded).
- Record sizes follow the tag: `'n'` 20, `'p'` 16, `'l'` 12, `'d'`/`'f'`/`'h'` 8, `'e'` 28, `'j'` 8–12,
  `'{'` 20, `'r'` 112. So the block is fixed-size records keyed by tag, **not** 16-byte units — that
  is why the 16-byte view split `B01M0500` (`70 00 03 15` at 36).
- `'r'` (112 bytes) is the placement: a float triple at **+12** is the object position, and the same
  triple repeats 4× at +64 as an extent box.
- **420 of 664** blocks carry at least one `'r'` record; **398** keep all their positions inside
  |x|,|z| ≤ 256 and |y| ≤ 64.

Checked against own-model bounds: `C01M03` placement **(−4.85, 0.60, 2.55)** lies inside its model
bounds (x −6.08…4.02, y 0…3.59, z −5.91…6.61). `B01M0500` (176 bytes) carries **no `'r'` record at
all** — it has only `n,p,l,d,e,f,h,j,{`, which is the "default/empty layout" the identical-looking
small blocks suggested.

The three requested files: 144-byte `B01M3700` → 8 records, names at 128; 176-byte `B01M0500` → 9
records, names at 144, no placements; 4,320-byte `X01M0600` → 74 records including `'r'` placements
which start (−16.5, 0.5, 11.5), (−11.7, 0.5, 16.0), (−13.0, 0.5, −13.0).

Still missing: the Map section and picker in the viewer, and the markers drawn over the model. The
data path is now proven end to end outside the GUI (NARC → BTAF → LZ10 → BMD0 → apicula → glTF with
counts and digest), so R8 moves from 3 to **4** on evidence, not on a picture.

### Map geometry route: blocked on the member, not the viewer (2026-12-09)

The plan was to extract a map's `BMD0`, convert it with `apicula.exe` (present at
`apicula-latest-windows/apicula.exe`) and draw it. That failed at the first step, on real bytes:

- `B01M05.amdj` (17,308 bytes) holds the ASCII `BMD0` at offset 633, but the eight bytes after it are
  `FF FE 02 00 00 0C 52 00`, so the NITRO size field reads **5,377,024**, header size **4,096** and
  section count **256** — impossible for a 17 KB archive. A plain `.nsbmd` does not look like this, so
  the block at 633 is not a bare model, or it is wrapped.
- Fed to apicula anyway, it refuses: `expected: header_size == 16`, `Got 0 models, 0 textures`.
- My NARC member-table read of the same file is also wrong (`FATB` located at -1, `GMIF` at 320, and
  65,091 bogus entries), so the member offsets printed earlier (628/10921 and friends) cannot be
  trusted either. The archive reader in the tool (`DqixAssetContainers.ReadNarc`) gives usable offsets
  for `.ambl` (120, 228, 272 with `BTX0` at 277) but not for `.amdj`, and that mismatch is the next
  thing to fix.

So no map is drawn, there is no node, mesh, triangle or texture count, and no geometry digest. R8
stays at 3. The blocker is the map archive's member table plus whatever wrapper sits around the model,
not the preview, the converter, or the `.bmbl`.

### Inside a decompressed `.bmbl`: names and floats, no grid yet (2026-12-09)

Cross-file evidence over the 664 distinct decompressed blocks (each file name is unique in that dump,
so these are 664 different blocks):

- **No two blocks are byte-identical.** Zero groups of size 2 or more. The earlier statement that
  `B01M0500` and `B01M0600` were byte-identical was an artefact of my dump naming: both assets carry
  the same base name, so one file overwrote the other. That claim is withdrawn.
- The tail of every block is **ASCII names, NUL-separated**. `B01M0500` (176 bytes) ends at 144 with
  `42 30 31 4d 30 35 54 31 00 42 30 31 4d 30 35 30 30 00` = `"B01M05T1 B01M0500 "`, then `FF`
  padding. The 144-byte block `B01M3700` ends at 128 with `"B01M3700 "`. So the block names the map's
  own texture set (`…T1`) and its model.
- Large blocks carry **float triples**. `X01M0600` (4,320 bytes) has `00 00 80 3e 00 00 8c c1 8f c2 45
  40` at 24 = **(0.25, -17.5, 3.09)**, and repeats `a4 70 87 c1 9a 99 19 3e a4 70 3d 41` = **(-16.93,
  0.15, 11.84)** for several units, then `33 33 3b c1 … 00 00 80 41` = **(-11.7, … , 16.0)**. Those are
  placement coordinates.
- Its header fits the size: words `0x4A, 0x10B0, 0x22, 0x04` and `0x10B0` is 4,272 = 4,320 − 48.

So the block is a **named placement table with float coordinates**, not a cell grid, and its unit size
is not a constant 16 bytes: the 16-byte view of `B01M0500` splits records across boundaries
(`70 00 03 15` sits at 36, not 32). The unit delimiter looks like a small ASCII tag byte (`0x6e 'n'`,
`0x70 'p'`, `0x6c 'l'`, `0x64 'd'`, `0x65 'e'`, `0x66 'f'`, `0x68 'h'`, `0x6a 'j'`, `0x72 'r'`,
`0x7b '{'`), which is a type id, not a coordinate. No picture is drawn from it, and R8 still waits on
that tag set's meaning.

### `.bmbl` are LZ10 streams (2026-12-09)

Byte 0 `0x10` is the method byte, as suspected. `DqixLzDecompressor.DecompressLz10` was run over
**every** `.bmbl` in this workspace:

- **1,992 of 1,992 decompress.** No file needs LZ11, Huffman, RLE or the Level-5 variant, and none
  failed.
- Decompressed sizes are **always a multiple of 16**, from **144** to **4,320** bytes (113 distinct
  sizes over 664 distinct file names; several assets share a base name, so the dump kept 664 files).
  The most common outputs are 176 bytes (423 files) and 160 bytes (177).
- The header's own size field and the output length agree: the decompressor allocates from that field,
  so a decoded buffer cannot disagree with it. (The count of 1,383 "mismatches" in my first pass came
  from re-reading the field with PowerShell's `-shl`/`-bor` precedence trap, the same one that broke
  the MIDI test; the C# read is the authority.)

Layout arithmetic on the decompressed bytes, over the 664 distinct files:

- `size % 16 == 0`: **664 of 664**. So the payload is a whole number of 16-byte units.
- First `u32` is small (`8`..`15` values account for most files; `9` appears 160 times), but
  `16 + 16 * first` equals the size in only **3 of 664** files, `first == size / 16 - 1` in **3**, and
  no other header/count relation tested holds for more than a handful.
- `B01M0500` decompresses to **176 bytes** beginning
  `09 00 00 00 90 00 00 00 12 00 00 00 02 00 00 00 6e 00 04 aa …`, and 176 is `16 + 10 × 16` while
  the first word is 9, so even the simplest "header, count, records" reading fails on the sample that
  matters.

Result: the compression question is **answered** (LZ10, all files), the layout question is **not**.
No picture is drawn, R8 stays at 3, and the next target is concrete: a 176-byte payload of 16-byte
units whose first four words are `9, 144, 18, 2` for `B01M0500`.

### The `.bmbl` sidecars, measured across all 1,992 files (2026-12-09)

Evidence first, hypothesis second. Every `*.bmbl` in this workspace was measured:

- **1,992 files**, sizes from **89** to **1,364** bytes, **310 distinct sizes**; the modal size is
  **104 bytes** (273 files).
- **Byte 0 is `0x10` in all 1,992 files.**
- Byte 1 takes values that are multiples of 16 (`0x00, 0x10, 0x20 … 0xC0`), and each of those groups
  spans nearly the whole size range (`0x20`: 162..1,364 bytes; `0x00`: 160..978), so byte 1 is not a
  record count.
- Three first-64-byte samples: `B01M0500.bmbl` (107 B) and `B01M0600.bmbl` (107 B) begin
  `10 b0 00 00 05 09 00 00 00 90 00 03 12 00 07 43 02 00 0b 6e 00 04 aa …` and are **byte-identical
  to each other**, which already says the block is not a per-map object list. `B02M0100.bmbl` (104 B)
  shares that prefix through byte 24 and then diverges (`… 00 04 aa 00 12 a0 02 06 70 00 03 15 0f 00
  27 50 …`).

Hypothesis test: a header followed by count × fixed-size records. For every header 0..16 and record
size 2..32, the share of files where `(size - header) % record == 0` was computed. **No pair with a
record size of 2 or more fits every file.** The best is record size 2 at **1,119 of 1,992 files (56 %)**,
which is the parity artefact of half the sizes being even, not a layout. Record-size 3 fits 693 files,
and nothing else rises above that.

The nibble histogram over the first 300 files is broad (counts from 2,416 to 39,380 across the sixteen
nibbles), which is what an entropy-coded stream looks like and not what a plain cell grid looks like.

Result: **no structure holds across the set**, so no map is drawn and R8 stays at 3. The test that
failed, on how many files: header+record arithmetic fails on at least 873 of 1,992 files for every
candidate with a record of 2 bytes or more, and byte 1 is not a count in any of the 1,992.

What would unblock it: a named parser for the block. The decompilation names the loader handler and
the `.bmbl` file name but not the decoder, and its only tile map is generated at runtime. The
emulator scrape remains the alternative that reads layout from a running game.

### Map layout search in the DQI-haX repositories (2026-12-09)

Looked before working around the gap. `DQIX/dqix-decomp` does mention maps, and the named things are
these:

- `include/World/Zone3D.h` — `mapAMBLLoadHandle_` ("loads things like data/map/Z02M01.ambl"),
  `mapAMDJLoadHandle_`, `atsAMBLLoadHandle_`, and `grottoTileMapData_420_`, commented "Populated from
  BMBL and BPOS scripts ... warps and placement of stairs/chests in grottos".
- `src/World/Zone3D.cpp` — the format strings it loads: `"%s/%s.ambl"`, `".bmbl"`, `"%s/%s.amdj"`,
  `"%s/%sa.amdj"`, `"%s/%sb.amdj"`, `"%s/ats_%c.ambl"`; and line 178 allocates the grotto tile map as
  `0x48 * 256` entries before calling `func_02013490` per entry.
- `DQIX/dqix-functions` — `symbols/arm9_field.yml` has 189 lines and **no** map, tile, cell, ambl,
  amdj or bmbl symbol. The same repositories' `ArchiveTool` and `dqix-script-disasm` do not mention
  maps at all.

So the field map loads `.ambl`, `.amdj` and a `.bmbl` sidecar, and the only named tile map is the
grotto one, which is generated at runtime, not stored. No named function or script field gives the
cell grid's byte layout; the decompilation stops at the load handle and an opaque `char substruct_6c_[0x88]`.
The sidecar exists in this workspace only under `TEXTURE_EXPORT/assets/*/files/*.bmbl` (for example
`a004954/files/B01M0500.bmbl`, 107 bytes) and is not in `UNPACKED`, so the layout data is there but
its encoding is still undefined.

The emulator route (TASVideos "[DQ9] Scrape Map Data (USA) v2") was not started: it needs a running
emulator with the ROM loaded and a Lua host, and this workspace has neither configured. What it would
take is an emulator with Lua support (DeSmuME or melonDS), the user's own ROM, and the script's memory
addresses, which then have to be reconciled with the file formats we read.

### R9 export safety sweep (2026-12-09)

Every exporter is listed with the guard that protects it. "Tested" means
`Test-DqixExportSafety.ps1` asks that exporter to do the wrong thing and sees it refused; it passes 22
assertions, including the audio panel's WAV and MIDI methods.

| Exporter | Destination rule | Overwrite | Escape / containment | Tested |
| --- | --- | --- | --- | --- |
| Loose file, `DqixAllFiles.ExportRaw` | path required | copy is verified after writing | source must be inside the workspace root; destination must be outside it | yes |
| Archive member / archive export | directory required, must be new or empty | empty-folder rule | member path is resolved inside the package | partly (panel path is manual) |
| Model export (`DqixModelResources` BMD0/BTX0) | directory required, must be new or empty | empty-folder rule | output name comes from the native id, not the user string | partly |
| glTF export, `DqixGltfExport` | `.gltf` path required | refuses an existing file | name is the model id with a fixed extension | partly (the button path is manual) |
| MIDI export, `DqixMidiExport` | path required | refuses an existing file | single file, no member names used | yes |
| Movie JSON, `DqixModsActions.Export` | directory required | refuses a folder that holds files | fixed names from the file stem | yes |
| MP4 export, `DqixMovieTools.ExportMp4` | path required | refuses an existing file | runs the external FFmpeg with quoted paths | yes |
| WAV / native audio, `DqixAudioBrowser` | path required | refuses an existing file | writes the bytes it decoded, no member path | yes (panel methods) |
| Text tables, record CSV/JSON | path required | refuses an existing file | names built from the table id | partly |

The sweep is honest about its reach: four exporters have a headless refusal test today, five are
guarded in code but exercised only through the panel, which this turn did not click. Closing R9 fully
needs a refusal test for the panel-driven ones, which the GUI test rig can do.

### R8 status (2026-12-09): the piece that is missing

One real map resource was opened end to end. `data/data/map/B01M05.ambl` is 17,544 bytes: a `NARC`
container (magic `NARC`, version `0x0100`, `BTAF` at 20, `GMIF` at 112) with three members, the third
of which holds a `BTX0` texture block whose header starts at 277 (`BTX0 FF FE 01 00`). Its sibling
`data/data/map/B01M05.amdj` is 17,308 bytes and a NARC too, and its members hold a `BMD0` model
(`BMD0 FF FE 02 00` at 634, 10,921 bytes of member data). Across the 1,386 files in `data/data/map`,
**699 carry `BMD0`** and **667 carry `BTX0`**, so the map folder is mostly models and textures.

What is missing is the grid. `BMBL`, the block the plan expects a map layout to live in, appears in
**0 of the 1,386 map files**. The `.ambl` and `.amdj` members that this tool can read are a model, a
texture set and small object tables; none of them is a tile or cell grid, and no published document
we hold describes the object tables' semantics. So no tilemap image and no top-down render is drawn
this turn: drawing one from guessed offsets would produce a picture that is not the map, which is the
one outcome worth avoiding. R8 stays at 3, and the next piece needed is a layout format definition
for the `.amdj` object tables or the `BMBL` block from a source that actually has one.

### Movies now run through FFmpeg 4.4 or newer (2026-12-09)

FFmpeg 4.4 added the `mods` demuxer and the `mobiclip` video decoder, which is what the 4.2.3 build on
this machine lacks. A static LGPL build (`N-129650-g2b5f17425f`) was downloaded to
`toolsfmpegfmpeg.exe` in the workspace, and it reports both pieces:

```
 V....D mobiclip   MobiClip Video
 D   mods          MobiClip MODS
```

`ffmpeg -i xenlon_OP_A.mods` reports `Video: mobiclip, yuv420p, 256x192, 12 fps`, duration
2:43.33, which matches the container reader (`1960 frames at 12 fps`), so the demuxer reads the same
fields from the same offsets.

Pixel comparison against the LibMobiclip reference frame 5: FFmpeg's YUV planes decoded through the
documented YCgCo inverse (Cg in the U plane, Co in the V plane) differ from the reference RGB by a
**mean absolute difference of 0.077 per channel** — the same picture, with a few pixels off by one
from rounding in the colour conversion. The RGB digest is therefore **not** the reference
`0db88720...b539a6`; it is `5ad144fc68261a252ea1757b4684446bef06725632a3e733fad50f6454808a45`.
The reference digest came from LibMobiclip's own conversion, so a byte-identical digest was never
the right test across two decoders. The right statement: the decodes agree to within one level.

Feature surface, measured headlessly (not clicked):

- `DqixMovieTools` locates the binary once (`toolsfmpegfmpeg.exe` under the application folder,
  then PATH) and reports "FFmpeg 4.4 or newer is required..." as the disabled reason when it is absent.
- The All Files panel has **Play movie** and **Export MP4...** beside the other export buttons, enabled
  only for a `.mods` row, each with an accessible description.
- Playback pipes raw `yuv420p` frames from FFmpeg into `DqixMoviePlayer`, converts with the YCgCo
  formula and paints at the file's own rate. It avoids FFmpeg's filter graph, which refuses to
  negotiate `ycgco` to RGB on this build.
- Export writes MP4 at the file's own size and rate: `xenlon_OP_A.mods` -> 8,453,544 bytes,
  `mpeg4 (Simple Profile)`, 256x192, 12 fps, duration 2:43.33, and a second export to the same path is
  refused with "Destination already exists.". The LGPL build carries **no libx264**, so the MP4 holds
  MPEG-4 Part 2 video; that is a licence choice, not a limitation of the decode.

Shipping rules, recorded: FFmpeg 4.4 or newer is required and ships as a separate LGPL binary with its
licence and source offer; **no FFmpeg code goes into this repository**; the binary lives in
`toolsfmpeg`, which `.gitignore` excludes; and the LibMobiclip harness in `C:	mp` stays out of the
repo, because that library has no licence file.

Stage one of an in-repo decoder was attempted and is **not reached**. `DqixMobiclip.cs` carries our own
bit reader (MSB-first over byte-swapped 16-bit words) and the frame header from `The Mobiclip
Formats` (quatric gist, sections 2.2 and 2.3), with no code copied from FFmpeg or LibMobiclip. It
reads frame 0 of `xenlon_OP_A.mods` as an intra frame, MODS variant (YCgCo, planes V then U),
dct table 2, quantizer 62, in 10 bits, and frames 1-4 as inter frames whose running quantizer stays
inside 12..161. `Test-DqixMobiclipHeader.ps1` passes 10 assertions on that.

The picture itself is unproven, and the reason is the sources, not the code: the published document
gives the header, the quantizer tables' shape and the YCgCo formula, but **not** the intra mode VLC,
the block mask to Golomb tables, or the run/level VLC table set, and it states the MODS variant uses
"its own tables again". The PlayMobic spec that would carry them is gone: `github.com/pleonex/PlayMobic`
answers 404 and the Wayback Machine holds no snapshot of `docs/articles/specs/codec-mobiclip.md`.
Frame 5's header also reads a quantizer of 1, outside 12..161, which says the header layout in the
document is incomplete for intra frames that are not the first. Neither fact is guessed at in code:
the reader stops at the header and says so.

So the digest `0db88720d92e...b539a6` is **not** reproduced, no frame is decoded by repo code, and
R6 stays where it was. What is proven is the container, the bit order and the first frame header.

FFmpeg check on this machine: `ffmpeg` is version 4.2.3 (from ImageMagick). Its decoder list has **no
`mobiclip` entry** (`ffmpeg -decoders | grep -ci mobiclip` returns 0), no `mods` demuxer is listed,
and `ffmpeg -i xenlon_OP_A.mods` stops with `Invalid data found when processing input`. So this
FFmpeg build cannot decode a movie: the Mobiclip decoder landed in later FFmpeg releases, and even
those need the container demuxed by us. The LGPL route is still open — a newer FFmpeg with
`mobiclip.c` plus a demuxer of our own is licence-clean — but it is not present yet, so nothing is
claimed for it.

## B7 audit: universal catalog filtering, pagination, identity, navigation (2026-12-10)

What the catalog does today, read from `DqixAllFilesBrowser.cs` and proved by
`Test-DqixAllFilesBrowser.ps1` (130 assertions, PASS):

- **Filtering:** a search box matches the relative path, a family filter narrows to one family, and
  the two combine. Member search matches a member path or its package, capped at 400 hits and saying
  so. Filtering and its counts are proved.
- **Identity:** every entry carries `RelativePath` as its identity, never the leaf name, and a
  duplicated leaf is counted and reported in the status line. Proved.
- **Navigation:** `SelectIndex`, the member list, `Reveal`-style jumping is missing; and a click on a
  list row does not move the hex view (below).

Gaps found, in the order they block the blocker:

1. **No pagination.** `ApplyFilter` adds every matching entry to one `ListBox`. On the retail image
   that is 154,147 rows in one control, which is slow to fill and impossible to scan. There is no page
   size, page index or next/previous control.
2. **A click on a row does not update the hex view or the status line.** `SelectedIndexChanged` calls
   `UpdateSelection()`, which reads `currentIndex`, and only `SelectIndex` sets that. A user click
   changes `ListBox.SelectedIndex` and nothing else.
3. **`LoadCatalog` bypasses the filtered list.** A catalog-only asset is appended to `entries` and to
   the list box directly, so a later filter rebuild drops it from the rows while it stays in the
   entries.
4. **No jump by identity.** Nothing selects a resource from its full relative path, so a search hit
   cannot be reached from the tests or from another panel.

Closed on 2026-12-10, in this order, in `DqixAllFilesBrowser.cs`:

1. **The click path.** The handler now finds the entry by object in the filtered list, and it ignores a
   deferred notification from a control that has no window yet, which used to overwrite the row a
   caller had chosen. A real run (`-CatalogProbe` on the prepared workspace) clicked row 3 of page 3
   and the status line and hex view showed that file; picture `catalog-click.png`.
2. **One list.** `LoadCatalog` adds to the catalog and re-runs the one filter, so a catalog-only asset
   no longer sits at a row index the filtered list does not have. `Identities` exposes that order.
3. **Paging.** 500 rows per page with first, previous, next and last, and a header that names the run
   and the page: `1001-1500 of 154168 (page 3 of 309)` on the real workspace. A filter resets the page
   and cannot leave the view past the last one.
4. **Jump by identity.** `Reveal(relativePath)` selects a row by its full path across pages, widens a
   filter that was hiding it, and refuses a path the catalog does not hold without touching the view.

`Test-DqixAllFilesBrowser.ps1` grows from 130 to 143 assertions and passes: two pages show different
rows, the header follows the page, the last page is short, a filter resets the page, and a refused
identity leaves the selection where it was.

## Blocker 8 — typed gameplay data, with CSV and JSON export

Chosen tables, and why: the script text tables the repository has already proved, `str_*.bin` under
`TEXTURE_EXPORT`. Their instruction walk is the game's own (`Script::ExecuteSingleInstruction`
0x020307D0 with `Script::GetDataString` 0x02030A84), the repository's own suite `Test-DqixTextMenuOrder`
already proves that walk, and `DqixTextTable` already reads them. No new format was reverse engineered
for this blocker.

Typed records. `DqixGameplayData` turns one string parameter of one instruction into one row with ten
named fields and a declared type each: `Table`, `Instruction`, `Opcode`, `Parameter`,
`ParameterMeaning`, `ByteOffset`, `StringIndex`, `TextEncoding`, `Text`, `Evidence`. The panel form is
`DqixGameplayGrid`: one column per field, the type in each column heading, the field note in the
tooltip, and a line above the rows that counts them and counts the unknown meanings.

Refusing to guess. A parameter whose offset falls outside the data section has `Text` empty,
`TextEncoding` `raw` and `ParameterMeaning` `unknown: no proved meaning in this repository; typed as
raw`. A table with no instruction walk lists its strings in file order with every meaning unknown and
`Instruction` `-1`. No label is invented.

Proved on 2026-12-10 on the prepared workspace: 110 tables, 6,451 typed rows, no table refused, and
0 rows with an unknown meaning (every string parameter of those tables resolves inside its block). The
export writes `gameplay.csv`, `gameplay.json` and `gameplay.schema.md`, reads the CSV back, compares
every field, and rebuilds the JSON from the CSV: `CSV reads back identical field by field; JSON rebuilt
from the CSV is byte-identical`. Pictures: `gameplay-grid.png` (the typed grid) and
`gameplay-panel.png` (the existing Text panel on the same tables).

Gap, named: the grid is not yet wired into the shell's navigation column. The shell is the GUI chat's
file, and blocker 9 owns that wiring, so this panel is reachable from a probe here, not from the app's
navigation yet.

## Blocker 10 — expensive operations on cancellable workers

Measured on the prepared workspace with `-WorkerProbe`, which runs each operation on the window
thread and counts the 25 ms timer ticks the window answered while it ran. Zero ticks means the window
could not answer at all.

| Operation | Held the window | Ticks during |
| --- | --- | --- |
| Catalog load (`DqixAllFilesBrowser.LoadFromRoot`, 154,177 rows) | 27,774 ms | 0 |
| Text tables (`DqixTextBrowser.LoadFromDirectory`, 110 tables, every `.bin` and `.mes` scanned) | 5,300 ms | 0 |
| Gameplay export (6,451 rows, three files) | 180 ms | 0 |
| Startup open (`StartupService.Open`) | 2,563 ms | 0 |

Moved to a worker this turn:

- **Catalog load.** `DqixAllFilesBrowser.LoadFromRootAsync(root)` walks on a worker and applies the
  list only when the walk finishes. `CancelLoad()` stops it; the rows already shown stay, and the
  status line reads `Catalog load cancelled; the list is unchanged.` The panel has its own
  `Cancel load` button, off while idle.
- **Gameplay read.** `DqixGameplayGrid.LoadDirectoryAsync(directory)` reads the tables on a worker;
  a cancel leaves the table as it was.
- **Gameplay export.** `DqixGameplayGrid.ExportAsync(folder, stem)` writes on a worker.
  `DqixGameplayData.Export(rows, folder, stem, cancelled)` checks between files and once more at the
  end, and deletes the folder it made when a cancel lands, so a stopped export leaves nothing.

Real run on 2026-12-10, `-CancelProbe`, which starts each operation, cancels part way and pumps the
window's messages meanwhile:

```
catalog: cancel after 1200 ms; window answered 38 tick(s); stopped 113 ms after the cancel;
         rows shown 0; status Catalog load cancelled; the list is unchanged.
gameplay load: cancel after 150 ms; window answered 1 tick(s); stopped 101 ms after the cancel;
         rows shown 0 (was 0); status Gameplay load cancelled.
gameplay export: cancel after 150 ms; window answered 4 tick(s); stopped 65 ms after the cancel;
         output folder exists False; status Gameplay export cancelled.
```

The window answered 38 times during 1.2 s of the 27-second catalog walk, and the output folder was
gone after the cancelled export. Pictures: `cancel-catalog.png` (status line on the real panel),
`cancel-gameplay.png`.

Left on the window thread, named rather than hidden:

- `DqixTextBrowser.LoadFromDirectory` (5.3 s). The panel is in `DqixTextureViewer.cs`, the GUI chat's
  file; the shell should call it through a worker the same way.
- The viewer's own export buttons. Not measured here.
- `StartupService.Open` already takes a `CancellationToken`; the shell must call it from a
  `DqixWorker` and cancel with `DqixWorker.Cancel`.
