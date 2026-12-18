# Feature status

> Archived historical snapshot (pre-v1.0 C# port), not current status. Its release summary below is stale: at canonical head `ae9f4a8`, Movies are decoded and exported as MP4 through the bundled FFmpeg (Mobiclip pictures are supported), not limited to MODS slices. Current records: `docs/release/STATUS.md`, `docs/release/BUILD-RECEIPT.md` and `docs/workbench/coverage-ledger-summary.md` (machine-readable `docs/workbench/coverage-ledger-summary.json`).

## Supported formats (V1.0 user summary)

This is the authoritative summary for release. It says what the explorer can open, what it shows
for it, and what it can write out. Everything below was measured against a real USA ROM image; the
full per-family verdict, including what is *not* complete, is in `v1-release-audit.md`, and the
deliberately deferred work is in `post-release-backlog.md`.

| What you have | What the explorer shows | What it can export |
| --- | --- | --- |
| **Packages** - `NARC`, `GPC1`, `GPC2`, nested, LZ10 | every member with its stored and decoded size, its format, and whether it was decompressed | one member, or the whole package, into a folder you choose |
| **3D models** - `BMD0` (including the map models inside `.amdj`) | node, shape and material counts, textures and palettes, the clips that fit it, and a skinned render of a posed frame | the original `.nsbmd`, or OBJ + MTL + PNG textures + skeleton JSON; posed frames as OBJ and JSON |
| **Textures** - `BTX0`/`NSBTX` and the ones embedded in models | size, format (PLTT4/16/256, A3I5, A5I3, DIRECT, 4x4), how many palettes, and which palette the material names | the original `.nsbtx`, or one PNG per texture |
| **Animation** - `BCA0` clips and the `BTP0`/`BMA0` family | frame count, per-channel values, and the pose it produces on a model | original bytes, clip JSON, posed mesh |
| **Audio** - `SDAT` banks (`SWAR` samples, `STRM` streams) | a row per item with codec and duration, grouped by archive | original member bytes, or WAV |
| **Text** - `str_*.bin` string tables | string count, block size, encoding, and the strings in order | original bytes, UTF-8 text, JSON |
| **Movies** - `MODS` | frame count, size, rate, codec, keyframe table | original container, frame-table JSON, one native slice per keyframe span |
| **Map archives** - `.ambl` / `.amdj` | each member described: geometry block, `.dat` text, texture set with its texture count; the `.amdj` models open like any other model | members as original bytes, plus the model and texture exports above |
| **Anything else** | its size and four signature bytes, and the fact that there is no interpreter for it | its original bytes, unchanged |

Not supported, and labelled as such in the product: Mobiclip movie pictures, script disassembly,
game logic, map block (`BMBL`) layout, ROM writing, and region support beyond the USA image.

Living record for the feature-delivery phase. Four states are kept apart on purpose,
because they are different claims:

- **Implemented** - the code path exists and is reachable from the product surface.
- **Synthetically verified** - an automated suite exercises it on constructed input, and
  that suite is green in the ROM-free gate.
- **Real-data verified** - it has been run against an accepted owner bundle and the
  measured numbers are recorded in a receipt. Nothing in this repository is in this state
  yet; that is what the bundle unlocks.
- **Manually accepted** - a person has used it on real data and said so.

A row may be implemented and synthetically verified while real-data verification is
outstanding. It is never marked verified on the strength of a synthetic fixture.

| Capability | Implemented | Synthetically verified | Real-data verified | Manually accepted |
| --- | --- | --- | --- | --- |
| All Files: resource identity by full source path, ancestry and native id | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: lazy enumeration that skips reparse points | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: bounded, streamed hexadecimal inspection and ranges | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: guarded export (workspace containment, no overwrite, streamed hash) | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: batch extraction with identity column and escape refusals | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| Model/animation: clip identity by source path, ancestry and native kind | yes | yes (`Test-DqixModelAutoLoad.ps1`) | no | no |
| Model/animation: duplicate clip file names counted and surfaced | yes | yes (`Test-DqixModelAutoLoad.ps1`) | no | no |
| Native NSBTP (BTP0) pattern clips read per material and exported as JSON | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 47/47 ROM containers | no |
| Native NSBTA (BTA0) UV translation read; scale/rotation reported undecoded | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 695/695 ROM containers | no |
| Native NSBMA (BMA0) material colour read from the runtime's info words | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 1616/1616 ROM containers | no |
| All Files panel: decoded clip summary and "Export native clip as JSON" for nsbtp/nsbta/nsbma | yes | yes (`Test-DqixAllFilesBrowser.ps1`, `Test-DqixModelAutoLoad.ps1`) | no | no |
| Packed package reader: NARC BTNF names, GPC1/GPC2 members, per-member LZ10, payload classification | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 2,311 members across 27 real packages, 0 failed | no |
| All Files panel: package summary and "Export members" into a chosen directory with name safety | yes | yes (`Test-DqixAllFilesBrowser.ps1`, `Test-DqixModelAutoLoad.ps1`) | yes: real BMD0/BTX0/BCA0 members extracted byte-identically | no |
| Native NSBMD (BMD0) reader: dictionaries, nodes, shapes, GXFIFO primitives, materials, embedded TEX0 texels | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 205/205 sampled real models, 0 failed | no |
| Native NSBCA (BCA0) skeletal clip reader: frames, tracks, translation/rotation/scale curves, pivot and basis rotation matrices | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 5,148/5,148 BCA0 clips parsed across packages, 0 failures | yes: frames between samples hold the previous sample (interpolant unpublished) |
| Skeletal pose: bind a clip's tracks to a model's bones by index, compose world transforms, measure joint motion | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 4,822 poses built, 62,620 bound tracks, 4,608 clips measurably move a joint | no: mesh vertices are not skinned (SBC weights unparsed) |
| Pose export: OBJ joints and bone lines at a chosen frame plus per-frame world joint JSON | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: exported for real model/clip pairs, oversize/overwrite refused |
| Skinning: SBC render-script bone binding and NODEMIX blends with inverse bind matrices | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 2,517/2,517 ROM models with geometry | no |
| Posed mesh: clip frame deforms the vertices, measured per vertex, exported in the pose OBJ | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 485,627 vertices, 279,033 triangles | no |
| Models tab: off-screen render of the posed mesh beside the pose line | yes | yes (`Test-DqixModelAutoLoad.ps1`) | no (panel not viewed) | no |
| Hierarchical package browsing: members of a package, nested archives expanded, stored vs decoded vs interpreted state | yes | yes (`Test-DqixModelAutoLoad.ps1`, `Test-DqixAllFilesBrowser.ps1`) | yes: 1,531 entries in `chara_pc.gp2`, 731 in `chara_mp.gp2`, 0 failures | no |
| Single-member export: one member written without extracting the package, name-checked and never overwritten | yes | yes (`Test-DqixModelAutoLoad.ps1`, `Test-DqixAllFilesBrowser.ps1`) | yes: `m.nsbmd` exported byte-identically from a package | no |
| NSBTX texel formats: PLTT4/PLTT16/PLTT256, A3I5, A5I3, DIRECT, 4x4 compressed | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 9,199 textures across 4,378 real models, every format present and decoded | no |
| Material palette binding: the pairing dictionary names the palette, textures decode in it | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 982 real models bind a non-first palette, 0 conflicts | no |
| Sibling NSBTX (BTX0): a model reads the texels stored beside it and exports them | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 1,495 real BTX0 members, 23,585 textures, 0 failures | no |
| MODS movie container: header, frame table, keyframe table, GOP slice export, frame-table JSON | container only | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 6 real files, 7,996 frames, 298 keyframes, 0 refusals | no |
| Text resources (`str_*.bin`): record/block header, strings, UTF-8 and JSON export | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 48,824 tables, 225,257 strings, 0 refused | no |
| All Files rows for a loose movie or text file: description and export through the archive entry point | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: fixtures + 6 real movies | no |
| Map archive rows: BMBL stated as uninterpreted, sibling NSBTX counted, member bytes exportable | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: `B01M05.ambl` 19 textures, `B01M06.ambl` 17 | no |
| Any file or member with no reader: size, signature, and original-form export through the same entry point | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: `menu/bg_lv5.pac` 4,464 bytes, SHA-256 equal after export | no |
| Native model export: OBJ + MTL + decoded PNG textures + skeleton sidecar, no apicula in the path | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: `p_w025.nsbmd` -> 32 triangles, 1 material, 1 texture PNG, 1 node | no |
| Model panel clip list: clips by source path, decoded channel line, export that clip as JSON | yes | yes (`Test-DqixModelAutoLoad.ps1`) | no | no |
| Native audio: SDAT header/INFO/FAT/FILE, SWAR wave archives and STRM streams listed by name | yes | yes (`Test-DqixAudioBrowser.ps1`) | yes: 3 ROM archives, 2,104 items | no |
| Native audio: IMA-ADPCM, PCM8 and PCM16 samples decoded to 16-bit PCM and wrapped as WAV | yes | yes (`Test-DqixAudioBrowser.ps1`) | yes: 2,101/2,101 samples, 0 failures | no |
| Native audio: stereo PCM8 streams decoded to interleaved PCM and wrapped as WAV | yes | yes (`Test-DqixAudioBrowser.ps1`) | yes: 3/3 streams, 3,489.6 s of audio | no |
| Audio panel: archive contents, decoded playback through the WAV slice, WAV export and native member export | yes | yes (`Test-DqixAudioBrowser.ps1`) | no (panel not viewed) | no |


## What the identity change replaced

Before this cycle the All Files surface identified an entry by its path for listing but
carried no identity beyond it: `DqixAllFileEntry` held only `RelativePath`, `FullPath`
and `Length`, the status line printed the leaf-level path with no ancestry, and nothing
counted two files that share a leaf name. A resource is now identified by its
workspace-relative full source path, with the container chain recorded separately and a
native identifier carried when a container knows one. Leaf names remain display labels.

## Animation identity (cycle 2)

The four inventory sites in `DqixModelResources.cs` that built a clip row with
`Name = Path.GetFileName(path)` now build it through `DqixAnimationIdentity.Create`,
which keeps the leaf as a display label and adds the workspace-relative source path
(`Identity`), the container chain (`Ancestry`) and the native kind (`NativeId`, `(none)`
when unknown - never a zero id). Ordering keys moved from the leaf to the identity, so
two clips that share a file name keep a stable order instead of collapsing into one
indistinguishable row. A duplicated clip file name is counted
(`DuplicateLeafCount`) and appended to `AnimationBinding` when it occurs, so the surface
says out loud that two rows share a name and are distinct by source path.

The identity primitives live beside the model index rather than beside
`DqixResourceIdentity`, because several suites compile the model helper set without the
All Files helper; the meaning of the two is the same.
## Native animation readers (cycle 3)

`DqixAnimationFormats` reads BTP0, BTA0 and BMA0 into one shape: `Kind`, `Source`,
`Frames`, `FrameRate` (60, the only cadence any source states), and a list of channels
carrying `Target` (material name), `Name`, `Unsupported`, `Note`, optional `Step` and
`LastInterp`, and `Values`. `Describe` renders one line and `ToJson` writes a
deterministic document; `WriteJson` refuses an existing destination and returns the hash
of exactly the bytes written. These are the three formats apicula deliberately does not
export (BTA and BTP) or does not read at all (BMA), so nothing here duplicates the
existing skeletal conversion.

BTP expands each keyframe's hold-until-next semantics into one value per frame, and
names the texture and palette tables so an export is resolvable. BTA decodes only U and
V translation (fixed 1.10.5); channels 0-2 are recorded as unsupported with their raw
flag instead of being written as zeros, because no published parser decodes texture
scale or rotation. BMA reads the five info words in runtime order (diffuse, ambient,
emission, specular, polygon alpha), expands BGR555 samples to RGB, keeps `Step` and
`LastInterp` for machine use, and derives the clip length from the last interpolated
frame because MAT0 carries no frame count that the runtime reads; stored samples are
exported unblended rather than inventing the runtime's per-field average.

Every offset is bounds-checked before it is followed, and the container invariants
(stamp, byte order mark, version, declared size, section range) are checked first, so a
truncated or wrapped file fails closed. Fixtures for all three are hand-built in the
suite; no ROM is involved.

## Clip surface in the panel (cycle 4)

The All Files panel now shows the decoded summary of a selected `nsbtp`, `nsbta` or
`nsbma` file in its status line and exports it as JSON through "Export native clip as
JSON". The panel holds two delegates (`ClipSummaryProvider`, `ClipExporter`) rather than
calling the readers, because several suites compile the panel on its own; the viewer
supplies `DqixAnimationClipActions.Summary` and `.Export`, which bound the read, dispatch
on the extension and reuse the readers. A selection that is not a clip, a build with no
exporter wired in, and an export that refuses all end in a status line rather than an
exception, and every path is driven by the gated suites.

## Skeletal animation: NSBCA reading and posing (cycle 8)

The clip readers covered pattern, material-SRT and material-colour animations; the clip that
actually moves a character - NSBCA (`BCA0`/`JNT0`) - was only identified, never decoded. It is now
read and applied.

`DqixNsbca` reads the container, the JNT0 dictionary, and each `J.AC` animation: frame count, track
count, the pivot/basis matrix offsets, one `u16` track offset per track, and three curve groups per
track. A curve is either a constant value stored inline or a sampled range (`start`, `end`, width,
rate) whose samples live at an offset from the animation. Rotation samples are not angles: each one
is an index into the animation's pivot matrices (6 bytes, a 1.3.12 cos/sin pair arranged by `form`)
or basis matrices (5 `u16` packing six 13-bit `1.0.12` values), and both are expanded to row-major
3x3 matrices, so a consumer never has to know which encoding the file used. The layout was checked
against a retail clip byte by byte before the reader was written; two of the assumptions the first
draft made (matrix tables before the tracks, pivot table size a multiple of six) were wrong on real
files and were corrected from the data, not from the documentation.

`DqixModelPoseBuilder` then applies a clip to a model: each track drives the bone its target index
names, using the clip's translation, rotation and scale where it has them and the model's rest
values where it does not; world transforms compose parent-first and joint positions come out of
them. `Motion` samples the clip and reports the largest joint displacement, so a caller can say
whether a clip does anything instead of only naming it.

In the Models tab the model browser now hosts the clip panel: selecting a model loads its attached
clips, selecting a skeletal clip shows its pose line for the chosen frame, the frame spinner walks
the clip, and **Export posed skeleton** writes a pose OBJ (joints plus bone lines at that frame) and
a JSON of world joint positions sampled across the clip.

### Measured on real assets

| Measure | Result |
| --- | --- |
| BCA0 clips parsed (6 packs, 80 `.chr` files) | 5,148 of 5,148, 0 failures |
| Total frames decoded | 76,384 |
| Clips posed onto a paired model | 4,822 |
| Tracks bound to model bones | 62,620 (15,763 target bones the paired model does not have) |
| Clips that measurably move a joint | 4,608 |

Honest limits: frames between samples keep the previous sample, because the Nitro interpolant is
not published and inventing a blend would write values no byte in the file contains; the second
word of every scale sample is carried but unused; shape vertices are **not** skinned, since DQIX
bone weights (SBC/NODEMIX) are read from the render script and the posed mesh deforms with the
clip; see "Skinning: SBC node mix and inverse binds" below for what that does not cover.


## Native audio: SDAT, SWAR and STRM to WAV (cycle 9)

The three sound banks in the image (`sound/bgm.sdat`, `sound/se_norm.sdat`,
`sound/se_btl.sdat`) are read directly. Nothing is extracted first: the reader walks the
archive in place and the panel decodes the selected sound on demand.

### Layout as the image has it

- Header: `SDAT`, BOM, version, file size, header size, block count, then (offset, size)
  pairs for `SYMB`, `INFO`, `FAT`, `FILE`.
- `INFO` holds eight lists at `INFO + 0x08 + 4 * index`: sequence, sequence archive, bank,
  wave archive, player, group, player2, stream. A list is a `u32` count followed by
  `u32` entry offsets; offset `0` means unused and an entry record follows its pointer.
- `FAT` is `FAT `, size, count, then 16-byte records of `(absolute offset, size)`.
- A wave archive is `SWAR` -> `DATA`; its sample count sits at `DATA + 0x28` and the
  sample offsets at `DATA + 0x2C`, both relative to the wave archive start. A sample
  header is 12 bytes: codec, loop flag, rate, time, loop offset in words, non-loop length
  in words. The stored span runs to the next sample's header, or to
  `DATA + 0x10 + DATA size` for the last one.
- A stream is `STRM` -> `HEAD` at `+0x10`: codec, loop flag, channels, rate, loop offset,
  sample count, data offset (from `HEAD`), block count, block length.

Two of those facts were corrected by real data during this cycle and are worth keeping:
the declared non-loop length is a *tail* length, not the stored span (the retail wave
archives leave 4-8 spare bytes between samples), and the last stream in `bgm.sdat` is 14
bytes shorter than `blockLength * channels`. Both are now bounded by the file: the span
to the next header, and the `FAT` size. Refusing the file outright was wrong; clamping
and decoding every sample was right.

### Decoding

IMA-ADPCM, PCM8 and PCM16 all reach 16-bit PCM. A DS `SWAV` carries one 32-bit predictor
header (initial sample, step index, pad) and then continuous nibbles - there are no
per-block headers - so the decoder reads the header once and walks every nibble pair.
Stereo streams interleave channels per block. WAV output is a plain 44-byte RIFF header
followed by the samples; loops are not repeated, the file is the stored take.

### Measured on real assets

| Archive | Sequences | Sequence archives | Banks | Wave archives | Samples | Streams |
| --- | --- | --- | --- | --- | --- | --- |
| `bgm.sdat` | 82 | 0 | 82 | 59 | 723 | 3 |
| `se_norm.sdat` | 0 | 462 | 462 | 3 | 543 | 0 |
| `se_btl.sdat` | 0 | 936 | 936 | 5 | 835 | 0 |

2,104 items in total: 2,101 samples and 3 streams, every one decoded with zero failures
and zero silent decodes, 3,489.6 seconds of audio. The panel reports 726 selectable rows
for `bgm.sdat` (3 streams plus 723 samples); the longest stream decodes to a 21,404,096
byte WAV, and an ADPCM sample of 3,704 stored bytes decodes to 7,400 samples at 32 kHz
(0.232 s).

### What is not supported or not verified

- Sequences (`SSEQ`) and sequence archives (`SSAR`) are counted and listed, but not
  parsed: the note events that would render a sequence through a bank are not read, so
  there is no sequence playback.
- Banks (`SBNK`) are counted only; instrument entries are not decoded and there is no
  synthesised preview of an instrument.
- Samples are not resampled or interpolated when rates differ from the stream rate: the
  WAV carries each sample's own rate.
- Loop points are reported, never applied: playback is one pass of the stored take.
- The audio panel's new archive list, Play, Export WAV and Export native buttons are
  implemented and covered headlessly (`Test-DqixAudioBrowser.ps1`), but the UI itself has
  not been viewed on screen.
- The `.sadl` companion files are not read.

## Every row answers: the raw fallback (cycle 15)

The freeze asks that a family with no surface get raw inspection and native export rather than
nothing. Two changes make that true for *every* row the tree can show:

- `DqixArchiveActions.Summary` no longer returns null for an uninterpreted file. It reports the size
  and the four signature bytes - as text when they are printable, as hex otherwise - and states that
  there is no interpreter for the container. A file shorter than four bytes says so instead of
  failing, and an empty file says it is empty.
- `DqixArchiveActions.Export` routes an uninterpreted file to a new raw writer: bytes unchanged, the
  original name, a validated destination, and `CreateNew` so an existing file is never overwritten.

Real data: `data/menu/bg_lv5.pac` (4,464 bytes, signature `0x828C8296`) describes as raw and exports
to a byte-identical copy, SHA-256 equal. `data/movie/movielist.bin` turns out to be a Shift-JIS text
table (10 strings, 4 records) rather than an opaque list.

The audit of what this covers, family by family, is `v1-release-audit.md`. Fonts are the one family
where the answer is raw-only *and that is the whole truth*: `pack_lv5/font_lv5.gp2` contains a single
536-byte `f8.mes`, and the only Nitro font container (`RTFN`) anywhere in the dump is
`data/dwc/utility.bin`, outside the game data tree.

## V1.0 scope freeze pass (cycle 14)

The owner froze V1.0 scope. The deferred work - Mobiclip picture decoding, exact Nitro curve
sampling, hardware audio mixing, GPU-faithful rendering, script interpretation and every editing
or gameplay item - is now written down in `docs/workbench/post-release-backlog.md` with the size
and risk estimate for each, so it cannot be mistaken for release work.

What this pass did instead, in the order the freeze asks for:

### Implemented functionality is now reachable from the panel

`DqixArchiveActions` is the single summary/export entry point the All Files panel calls for
whatever row is selected. It used to answer only for `NARC`/`GPC1`/`GPC2`; it now also answers for a
loose `MODS` movie (container description) and a loose text resource (`str_*.bin`), and its export
routes to `DqixModsActions` or `DqixTextActions` for those families. A file that is none of these
still answers null and its export is refused, so nothing is guessed. Measured on the fixtures and
on all six real `data/movie/*.mods` files: description, frame-table JSON and GOP slices come out of
the same path the archives use.

### Map archives say what their members are

A map `.ambl` holds a `BMBL` geometry block, a small `.dat`, and a sibling `NSBTX`. Each row now
describes itself: the geometry block is labelled *layout not interpreted, bytes exportable as a
member*, the texture set reports its texture and palette counts, and the `.dat` is read as the text
resource it turns out to be. Real examples: `B01M05.ambl` -> 176-byte `B01M0500.bmbl`,
48-byte `.dat` (1 string), `B01M05T1.nsbtx` with 19 textures and 19 palettes; `B01M06.ambl` -> 17
textures. The geometry block is not interpreted: that stays in the post-release backlog, and the
raw member export is the V1.0 answer for it.

### A map's own geometry is written to files

The Maps tab writes what the map decodes, not a picture of it: `Export map geometry...` runs the
same scene loader the preview runs and writes `<map>.model.obj` (the placed BMD0 models in decoded
scene coordinates), `<map>.collision.obj` (a comment-only file today, see below) and
`<map>.map.json` (map id, the `.ambl` and `.amdj` paths with full SHA256 values, counts, day phase,
bounds and the refusal-free bookkeeping). The destination must not already hold those files. The
headless form is `-MapGeometry <id> -Workspace <prepared root> -Out <folder>`, and
`Test-DqixMapGeometryExport.ps1` exports `B01M05` and re-reads the files: 16 parts, 12,114
vertices, 636 triangles, bounds `-140 -4.8516 -138.1328 / 140 60.625 138.1328` (24 checks).
Collision geometry is not decoded: the collision surface is the area's `.col2` resource, not the
`BMBL` block. `BMBL` is the area script that names the resources; the geometry is in `.col2`, as
28-byte triangle records. This loader reports the resource count and does not parse the geometry, so
the collision file states that instead of substituting model geometry.

### What was deliberately not done

- No Mobiclip decoder, no Nitro curve-exact sampling, no audio mixer: see the backlog file.
- No script disassembly or map-layout reverse engineering.
- No new readers: the added behaviour is wiring plus two descriptions on readers that already had
  tests.
- 2,666 models still name a texture they do not show: 2,641 name textures that several archives
  carry (ambiguous, so not bound), 24 name textures no archive carries. Nothing substitutes.

### Surfaces still not seen on screen

The Models tab, the audio panel, and the movie/text rows in All Files are covered by headless
tests only. No screenshot or live interaction was performed, so "wiredup" here means the code path
the panel calls, not a verified on-screen result.

## Movies and text: MODS container and string tables (cycle 13)

### MODS (Mobiclip) container

The header layout was checked against the published Mobiclip documentation ("The Mobiclip
Formats", quatric gist) and the two reference implementations that read this generation: Gericom's
`MobiclipDecoder` (C#, explicitly supports DS `.mods`) and `pleonex/PlayMobic` (.NET, MODS-only,
with format docs). The published fields match this file set exactly:

| Offset | Field | Measured |
| --- | --- | --- |
| 0x00 | `MODSN3\n` signature | all six files |
| 0x06 | u16 video codec | 10 in all six |
| 0x08 | u32 frame count | 285 - 2,310 |
| 0x0C / 0x10 | u32 width / height | 256 x 192 everywhere |
| 0x14 | u32 fps / 0x1000000 | 12 on four files, 15 on two |
| 0x18..0x1C | u16 audio codec, u16 channels, u32 rate | codec 0 (none) on all six |
| 0x20 / 0x24 | largest frame, audio-info offset | 0 for the audio offset |
| 0x28 / 0x2C | keyframe table offset / count | 1 - 131 keyframes |
| 0x30 | `HE` marker | present |
| 0x34 | frame chunks | `(payload size << 14) \| audio block count` |

Walking the chunks with that word lands on the keyframe table offset to the byte in all six files
(7,996 frames, 298 keyframe entries, 0 refusals), which is the check that the chunk word is read
right rather than approximately. `DqixModsMovie` exposes the header, the per-frame offset/size/audio
block count and the keyframe table; `DqixModsActions` writes a `.frame-table.json` (with
`"pixelDecoding": "not implemented (Mobiclip)"`) and one native slice per keyframe span.

**Picture decoding is not implemented, and this is why.** Codec 10 is the MobiClip bitstream: an
H.264-like design with its own VLC tables (residual `rl_vlc`, motion-vector `mv_vlc`), 8x8 IDCT,
halfpel-only motion compensation, and YCgCo colour with swapped chroma planes on DS (the `moflex`
bit is 0 here). Producing pictures therefore needs those tables and transforms ported from one of
the reference decoders (several thousand lines of C#), plus a validation path against known-good
frames. No partial or approximate decoder was written: a wrong-but-picture-shaped result would be
worse than the honest "container only" state. This is the largest single remaining gap in the
media story, and the reference to port is Gericom's `MobiclipDecoder` with `PlayMobic` as the
MODS-specific second opinion.

### Text resources

`menu/str_*.gp2` members named `str_<id>_<lang>.bin` are string tables. Measured across six
archives (`menu`, `pack_lv5`, `prm`, `event`, `event_lv5`, `scenario`): 63,814 members scanned,
**48,824** recognised as text tables, **225,257** strings, **0** refused, encodings 48,797 ASCII and
27 Shift-JIS. The header is four u32 - record count, string-block offset, block size, string count -
and every recognised file's block held exactly the declared number of strings, which is what makes
the recognition a check rather than a guess.

`DqixTextTable` exposes the strings and the counts; `DqixTextActions` writes UTF-8 lines and a JSON
array. A real example: `menu/str_dc.gp2 -> str_dc_en.bin` gives 34 strings, starting
"2010/04/08 22:37:45", "090610", "Wardrobe Completion:".

### What is not interpreted or not verified

- The command records before the string block are not interpreted: they bind strings to UI slots,
  and no slot/record mapping is produced, so the tool shows a language's strings as an ordered
  list, not attached to a screen.
- Shift-JIS is inferred when the block is not valid UTF-8; 27 tables take that path and their text
  has not been visually checked.
- Dialogue text and UI labels are not distinguished; both are the same table layout as far as this
  cycle measured.
- Map data (`ambl`/`amdj`) and scripts (`scenario/*.npc`, `*.gp2`) are still only browsed as
  archives and members; nothing in them is interpreted.
- The Models tab, audio panel and any new movie/text surface remain headlessly covered; none was
  viewed on screen.

## Sibling NSBTX: models whose texels live in another file (cycle 12)

A model file does not always carry its texels. `chara_pc.gp2` ships `p_h050a.nsbmd` with no TEX0
at all and `p_h050a.nsbtx` next to it, and map archives keep `B01M0500.bmbl` geometry beside
`B01M05T1.nsbtx`. Reading the model alone therefore showed a bare surface for a large part of the
set, which is what this cycle closes.

### What was measured

| Measure | Value |
| --- | --- |
| BMD0 models across `pack_lv5`, `chara`, `enemy`, `effect`, `map` | 4,011 |
| Models with no embedded TEX0 | 361 |
| Models whose materials name a texture they do not embed | 242 |
| BTX0 (NSBTX) members in those archives | 1,495 |
| Textures decoded from those members | 23,585 |
| BTX0 members the reader refused | 0 |

### How the binding works

- `DqixNsbtx.Read` reads the container: magic `BTX0`, `FEFF` byte order, version, size, header size
  at 0x0C, section count at 0x0E, section offsets at 0x10; the `TEX0` section is located from that
  table (a retail `p_h050a.nsbtx` has exactly one, at 0x14, with its dictionary at +0x3C).
- `DqixNsbtx.Attach` hands that TEX0 to the same reader a BMD0 uses, so the palette rule is the
  same one: the material's palette name selects the palette, and the texture is decoded in it.
- `DqixNsbmd.ReadWithTextures(path)` tries the sibling NSBTX in this order: the file with the
  model's own stem (`name.nsbmd` -> `name.nsbtx`), then a single `*.nsbtx` in the same folder. Two
  candidates with no stem match are left unbound and reported as unbound - never picked by guess.
- The model records which file it borrowed from, so `Describe()` says
  `(texels from sibling p_h050a.nsbtx)`, and the native export writes the decoded PNG from that
  texture (verified on `p_h050a` and `p_h190a`: OBJ + MTL + PNG + skeleton sidecar).

### What is not supported or not verified

- Map *geometry* is `BMBL` (`B01M0500.bmbl`), not BMD0, so those map models still do not parse;
  only their NSBTX texels do.
- A model is bound to one sibling only; a scene that needs several NSBTX files is not handled.
- A model that names a texture it does not carry is merged by name (`DqixNsbtx.AttachMissing`).
  The folder rules run first (stem match, then a single bank in the folder). A caller that passes
  a library root also binds by exact name from every `.nsbtx` under the build
  (`DqixNsbtxLibrary`), which is what most models need: on the USA build 4,510 models named a
  texture they did not embed, and 1,844 of them are fully resolved this way, leaving 2,666.
  A name that two banks carry is ambiguous and is never bound (2,641 models, 11,554 names); 24
  models name 58 textures no archive carries. Every gap stays visible in `MissingTextureCount`
  instead of substituting a texture.
- A merged model keeps its own decoded texels untouched; the sibling's palettes are appended after
  the model's own, and the existing textures' pixels are never re-read against the new list.
- The Models tab and audio panel remain headlessly covered; I did not view them on screen.

### Video containers: measured, not implemented

The seven `data/movie/*.mods` files were inspected for the next cycle. Verified structure: magic
`MODS`, version string `N3\n`, `u16` frame count at 0x08, `u16` width at 0x0C (256), `u16` height
at 0x10 (192), frame rate byte at 0x17 (12 on four files, 15 on three), a frame-index table offset
at 0x28 and its entry count at 0x2C, with `(u32 frame index, u32 byte offset)` entries ending the
file (first frame at 0x34, indexes ascending, offsets ascending; 1-131 key entries per file, up to
2,310 frames). The frames themselves are a proprietary Mobiclip-style bitstream, not JPEG or MPEG:
no SOI/RIFF/THP markers exist beyond four stray `FF D8 FF` triples. Picture decoding was proven outside the tool on 2026-12-09 with LibMobiclip
(`Gericom/MobiclipDecoder`) built from source. The result defines the shape of the real feature:

- The codec carries state between frames. A frame decoded alone gives nothing; one decoder instance
  fed frames 5..64 of `xenlon_OP_A.mods` in stream order produced 60 consecutive 256x192 pictures,
  each consuming its own payload. A shipped decoder must walk the stream, not jump between frames.
- This machine's `ffmpeg` (4.2.3) has no `mobiclip` decoder, no `mods` demuxer, and refuses the file
  with "Invalid data found when processing input". A newer FFmpeg carrying `libavcodec/mobiclip.c`
  (LGPL) plus our own demuxer is the licence-clean route; it is not set up yet.
- LibMobiclip has no licence file, so it cannot be vendored. It stays a local verification tool and
  is never committed, bundled or release-listed.
- No preview, native export or converted export is claimed for video in the tool yet.

## Texture palettes and the A3I5/A5I3 set (cycle 11)

### What selects a palette

`PLTT_BASE` (material +0x1C) looked like the palette selector and is not one: it is a palette-RAM
slot for the hardware, and it is **0 on all 15,362 materials** measured in the character, enemy,
effect and `pack_lv5` archives. The real binding is the material's pairing dictionary: NNS splits
one material list into "texture name -> material indices" and "palette name -> material indices",
and the palette name is what picks one colour variant of a shared texel block. The reader now
keeps palette names beside their entries, resolves the material's name to an index, and decodes
the texture in that palette. Where two materials name different palettes for one texture the first
wins and the disagreement is counted rather than guessed (0 conflicts in this data).

### The A3I5/A5I3 hunt

Measured over every archive member in `chara`, `enemy`, `effect`, `chara_sub` and `pack_lv5`
(2,110 archive files, 4,378 BMD0 models, 2 refused by the reader, 758 sibling BTX0 members):

| Format | Textures | Note |
| --- | --- | --- |
| PLTT4 (2) | 13 | |
| PLTT16 (3) | 4,363 | the common glyph/UI format |
| PLTT256 (4) | 394 | |
| A3I5 (1) | 854 | real; e.g. `z077a_e1.chr / srastar_03 32x32` |
| A5I3 (6) | 3,572 | real; the effect and monster sheet format |
| DIRECT (7) | 3 | |

So A3I5/A5I3 are not fixture-only: they are 48% of every texture the tool decodes. Four were
rendered to PNG during this cycle and inspected: an A5I3 magic circle (`ana.chr`) and an A5I3
slime sheet show real artwork with a soft alpha ramp, and an A3I5 sheet decodes to its palette
colours. A palette variant pair was rendered side by side (`ana.chr / hole_01`, palettes
`hole_01..hole_05`) and differs visibly, which is the check that the name binding lands on the
right palette.

### What is not applied or not verified

- 758 BTX0 (sibling NSBTX) members are counted but not parsed, so a model whose materials name
  textures it does not embed still shows no texels; those are reported, never substituted.
- PLTT_BASE is read and reported but does not influence decoding, for the reason above.
- Two of 4,378 models refuse to parse; the reason is the reader's own exception text, and they are
  skipped rather than approximated.
- The textures were inspected as PNG files written by a probe, not in the Models tab.
- Colour-0 transparency is the hardware rule (`index 0 -> alpha 0`) and is applied even when the
  palette entry's alpha is opaque; a texture that relies on an opaque colour 0 would look wrong.

## Skinning: SBC node mix and inverse binds (cycle 10)

A posed clip used to move only the joints. It now deforms the mesh: the model's render script is
read as the matrix algebra it is, and the pose rebuilds that algebra from the clip's node
transforms instead of the file's rest matrices.

### What the render script says

- `0x06` (and its `0x26/0x46/0x66` variants) composes a bone's matrix and can load and store a
  matrix stack slot. Two facts only real files settled: the runtime hands the script a stack
  already filled with every bone's matrix - a `NODEMIX` command can name slot 10 without the
  script ever storing it - and when both optional slots are present the *store* slot is written
  before the load slot in the parameter list (`0x66` on bone 12 stores to slot 14 and loads slot
  2). Reading them the other way round left exactly the slots that a later blend needed empty.
- `0x09` is `NODEMIX`: a store slot, a term count, then `(stack slot, inverse bind index,
  weight/256)` per term. Blends nest, so the reader keeps the whole expression tree rather than a
  flattened weight list.
- The inverse bind matrices are 12 fixed-point words each in column-major order for a 3x4 block;
  only the indices a script references are read, and an index that leaves the file refuses.
- A mesh drawn with a single bone has its vertices stored in that bone's space, so its matrix is
  the bone's world matrix and no inverse bind applies. A blended mesh applies
  `sum(weight * world(bone) * inverseBind(bone))` and normalises the weights.

### Measured on real assets

| Measure | Value |
| --- | --- |
| BMD0 models in `pack_lv5` | 2,520 |
| Models with geometry | 2,517 |
| Models with at least one skin | 2,517 (100%) |
| Models with a mixed (multi-bone) skin | 43 |
| Widest blend | 5 influences |
| Skinned vertices / triangles | 485,627 / 279,033 |
| Shapes the render script never draws | 34 |
| Render commands the reader does not know | 4 |
| Models refused | 0 |

A clip posed onto 24 of those models produces 1,470 skinned vertices and 24 shaped meshes, with
per-vertex motion reported separately from joint motion; the four rendered PNGs inspected during
this cycle show the parts moving apart with the clip (pose-0 through pose-3 in the probe).

### What is not applied or not verified

- Normals are not skinned. The rasterizer derives face normals, so lighting is geometric rather
  than the file's stored normals.
- The `0x06` multiply form is treated as the bone's own matrix: the load slot is consumed but the
  product is not recomputed, because `world(bone) = world(parent) * local(bone)` already gives the
  same matrix for the hierarchical chains these scripts build. A script that multiplied two
  arbitrary matrices would be read as the bone's matrix instead.
- A shape with no draw instruction is left at its stored positions and counted (34 shapes); it is
  not guessed into a bone space.
- Four render commands in the whole set are unknown; the walk stops there and the count is kept
  per model rather than inventing a length.
- UVs are untouched by skinning and are carried through unmodified.
- The panel's new posed-mesh image is covered headlessly and its bitmap was inspected as a file,
  but the live Models tab has not been viewed on screen.

## Hierarchical browsing and single-member export (cycle 7)

A package is now browsable as a tree instead of a single summary line. `DqixArchiveTree`
expands a package's members and, when a member is itself a NARC or GPC1/GPC2 archive,
expands that one level under its own name, so a `chara_mp.gp2` member `mp0200be.chr` shows its
`attack1a.nsbca` inside it. Each entry keeps three states apart, as the directive asks:

- **Stored**: the byte count the member occupies in the package.
- **Decoded**: the byte count after LZ10, when the member was compressed (the entry says so).
- **Interpreted**: what a format reader made of the decoded bytes - a model's node/shape/
  triangle/material/texture counts, a clip's frames and channels, or "nested archive", or the
  reader's own refusal message.

The All Files panel shows the member list for the selected package, previews the selected
member's bytes in the hex view, reports its interpretation in the status line and exports
**that one member** without extracting the package. Export checks the member name before it
becomes a path (separator, drive, `..`, trailing space or dot, reserved device name), never
overwrites an existing file, and hashes what it wrote.

### Measured on real packages

| Package | Entries | Nested (depth 1) | Models | Example |
| --- | --- | --- | --- | --- |
| `pack_lv5/chara_pc.gp2` | 1,531 | 158 | 796 | `p_w025.nsbmd` -> 1,748 bytes stored; 1 node, 32 triangles, 1 material, 1 texture |
| `pack_lv5/chara_mp.gp2` | 731 | 594 | 3 | `mp0200be.chr/attack1a.nsbca` reached inside the member package |
| `chara/ms10_daijya_e.chr` | 3 | 0 | 1 | `ms10_daijya.nsbmd` -> 18,664 bytes; 16 nodes, 6 shapes, 288 triangles, 4 materials, 2 textures |
| `enemy/z077a_e3.chr` | 4 | 0 | 1 | `z077a_e3.nsbmd` -> 32,020 bytes; 20 nodes, 6 shapes, 403 triangles, 6 materials, 5 textures |

Across 60 sampled `chara_pc.gp2` models every embedded texture was format 3 (PLTT16); the
A3I5 and A5I3 decoders added in this cycle are exercised by fixture, not by this sample.


## Native geometry: MDL0 and TEX0 (cycle 6)

The tool now reads a model itself instead of converting it. `DqixNsbmd` parses the BMD0
container, its MDL0 dictionary chain, the model record, the node dictionary, the shape
dictionary and the GXFIFO command stream each shape points at, decodes the material list with
its texture/palette pairing dictionaries, and decodes the embedded TEX0 texels.
`DqixNsbmdExport` writes OBJ + MTL + PNG + a skeleton sidecar. apicula is not in this path.

The layout was taken from GBATEK, scurest/apicula and the DSHack wiki, then corrected against
the image. Four things the literature leaves ambiguous or wrong, and what the retail files
required:

- **Material entries are relative to the MaterialList, not its dictionary.** Material 0 sits
  at `list + 0x80` while the dictionary header starts at `list + 4`; using the dictionary as
  the base reads a zero size field at the record (seen at `p_w025.nsbmd`).
- **The pairing dictionaries hold their records inline.** Each entry is `u16 indexOffset`,
  `u8 count`, `u8 pad`; the index list is found at `MaterialList + indexOffset`. Adding the
  dictionary base again (the obvious reading) lands outside the file on most models.
- **TEX0 dictionaries are not offset dictionaries.** Texture entries are the 8-byte
  `TEXIMAGE_PARAM` + dimension record itself and palette entries the 4-byte offset/flags
  record; only the MDL0-side dictionaries store `u32` pointers. Treating them as pointers made
  the reader chase `0x0D200060` past a 1,748-byte file.
- **The GXFIFO stream is packed four opcodes per word**, with each opcode's parameters in
  order and no per-command padding; shape records carry only the stream offset and length.

### Measured on real models

205 real models sampled from `chara_pc.gp2` (the first 200 `BMD0` members) and the `BMD0`
members of 12 `enemy/*.chr` packages: **205 parsed, 0 failed**. Examples: `p_w025.nsbmd`
(1 node, 1 shape, 32 triangles, 1 material, 1 texture), `p_p235.nsbmd` (14 nodes, 2 shapes, 82
triangles, 2 materials, 2 textures), `z000d_c.chr`'s `z000d_c.nsbmd` (12 nodes).

Export of `p_w025.nsbmd` writes `model.obj` (3,776 bytes, 32 triangles), `model.mtl`, the
1-node skeleton sidecar and a 519-byte `p_w025_00.png` decoded from the embedded TEX0, so a
real DQIX model opens in any OBJ viewer with its texture bound.

Honest limits, recorded rather than implied:

- Bone weights are applied through the SBC render script, not a per-vertex table: a mesh is
  drawn under one bone's matrix or under a `NODEMIX` blend of several, and the pose rebuilds that
  matrix from the clip. Positions are skinned; stored normals are not (the renderer derives face
  normals), and a shape the script never draws keeps its stored space and is reported unposed.
- Texture formats 1 (A3I5) and 6 (A5I3) decode with their alpha bits; PLTT4/PLTT16/PLTT256,
  DIRECT and the 4x4 compressed format decode, on real assets (854 A3I5 and 3,572 A5I3 textures
  across the character/enemy/effect archives). A texture is decoded with the palette the material
  pairing dictionary names; see "Texture palettes and the A3I5/A5I3 set" below.
- Nothing here emulates the DS GPU: polygon modes, fog and hardware culling are recorded as
  material fields, not applied. The preview is the exported mesh, not a shaded screenshot.


## Packed archives: the containers the image actually uses (cycle 5)

Models and textures are not loose files in this image, which is why the bare scan found zero
`BMD0`/`BTX0` containers. They sit inside two package layers:

- **NARC** (`data/data/chara/*.chr`, `data/data/enemy/*.chr`, `data/data/effect/*.chr`): a
  16-byte header, a `BTAF` allocation table, a `BTNF` name block and a `GMIF` payload. The
  BTNF block is a directory table of length-prefixed Shift-JIS names, so the packages carry
  their own member names (`b022a_c.nsbmd`, `b022a_c.nsbca`, `b022a_c.bcfg`).
- **GPC1/GPC2** (`data/data/pack_lv5/*.gp2`): the Level-5 pack read by `DqixGpcVerifier`,
  with a CRC-ordered member table and per-member compression. `chara_pc.gp2` alone holds
  1,373 members: 796 models and 551 textures.
- A member can be **LZ10**-compressed again inside either container; the reader decodes it and
  reports the decoded container. A member that fails to decode is counted as undecoded and
  kept raw rather than silently accepted.

`DqixArchiveView` (in `DqixModelResources.cs`) opens one package in memory, names its members,
decodes LZ10, classifies what is inside, describes it in one line and extracts it.
`DqixArchiveActions` is the application adapter; the All Files panel holds
`ArchiveSummaryProvider` and `ArchiveExporter` delegates, so the panel still compiles alone.

Names are checked before they become paths: a separator, a drive letter, a `..` segment, a
trailing space or dot, or a reserved device name refuses the whole package instead of renaming
the user's asset.

### Measured on real packages

27 real packages sampled from the prepared tree (12 `chara/*.chr`, 12 `enemy/*.chr`, and
three GPC2 packs): **2,311 members, 2,311 named, 801 models, 551 textures, 244 animations,
0 failures**. Highlights:

| Package | Container | Members | Models | Textures | First model |
| --- | --- | --- | --- | --- | --- |
| `pack_lv5/chara_pc.gp2` | GPC2 | 1,373 | 796 | 551 | `p_w025.nsbmd` @0x17F6DC, 1,748 B |
| `pack_lv5/chara_mp.gp2` | GPC2 | 137 | 0 | 0 | none (animation `.chr` members) |
| `enemy/z077a_e0.chr` | NARC | 3 | 1 | 0 | `z077a_e0.nsbmd` @0x1304, 9,692 B |
| `enemy/b022a_c.chr` | NARC | 3 | 1 | 0 | `b022a_c.nsbmd` @0x454, 404 B |

A real model with its texture is reachable in one package: `chara_pc.gp2`'s `p_w025.nsbmd`
sits at 0x17F6DC (1,748 bytes) and the same package carries `p_h175a.nsbtx` at 0x1055DC
(1,220 bytes); both export byte-identically through the panel.

Honest limit: what is verified here is the **container** level - container stamps, member
offsets and lengths, names, decoded classification and byte-identical export. Vertex and
texture decoding still happens through apicula in the preparation pipeline; this tool does not
walk `MDL0` vertex data itself, and nothing here claims it does.


## Real-data verification (2026-12-08)

Target: `Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`,
268,435,456 bytes at the repository root, opened read-only and never copied, moved or
staged (`.gitignore` ignores `*.nds`; `git status` stays clean).

Method: a read-only scan of the whole image for each container stamp, keeping only
candidates that satisfy every container invariant (byte order mark `0xFEFF`, version 1,
declared size inside the file, header size `0x10`, section offset in range, the expected
section stamp at that offset with a section range inside the file). Each candidate is then
handed to the reader as an exact `size`-byte slice, so a reader that follows an offset past
its slice fails instead of reading the neighbour.

| Format | Header-valid containers | Parsed | Failed |
| --- | --- | --- | --- |
| BTP0 (PAT0) | 47 | 47 | 0 |
| BTA0 (SRT0) | 695 | 695 | 0 |
| BMA0 (MAT0) | 1616 | 1616 | 0 |
| BCA0 (JNT0) | 5378 | not read here (converted by apicula) | - |

Sample identities from the image: `nsbtp` at 0x4A0BF1C (220 bytes, 9 frames, 2 channels,
0 undecoded), `nsbta` at 0x7C5DCC0 (340 bytes, 89 frames, 10 channels, 10 undecoded) and
at 0x8228670 (212 bytes, 21 frames, 5 channels, 4 undecoded), `nsbma` at 0x49FD278
(248 bytes, 11 frames, 15 channels) and 0x49FE688 (472 bytes, 14 frames, 35 channels).

### Defects the real data found, and what changed

The synthetic fixtures had encoded a reading that the image contradicted. Each failure was
kept as the case that drove the fix, and the fixtures were rebuilt to the corrected layout:

- BTP0 at 0x4A0BF1C: refused with "track entries are not offsets". The PAT0 track
  dictionary entry is the 8-byte record itself (key count, unknown, keyframe offset
  relative to the animation), not a 4-byte offset to a record elsewhere.
- BTA0 at 0x7C5DCC0: refused with "track range". The SRT0 track dictionary entry is the
  0x28-byte record itself, the same inline shape as BTP0's tracks and BMA0's material
  records.
- BMA0 at 0x49FD278: refused with "dictionary entries are not material records". The MAT0
  section dictionary points at an `M.0.AM` animation; the five-word material records live
  in that animation's own dictionary, and the animation header carries the frame count the
  runtime never reads.
- BMA0 at 0x4A05944 (352 bytes): refused with "sampled channel range (offset 272, count 13,
  section 332)". Sampled data offsets are relative to the resource (the MAT0 section), not
  to the animation.
- 46 further BMA0 containers and 11 BTA0 containers refused with "no material records" /
  "no material tracks": those animations carry an empty dictionary. That is degenerate but
  legal, so the refusal was removed and the clip reports zero channels.

### What real data has not verified yet

NSBMD (`BMD0`) and NSBTX (`BTX0`) containers: zero header-valid candidates in the image
because models and textures are packed (see "Packed archives" above). They are now reached
through the package reader with real numbers - 801 BMD0 and 551 BTX0 members over 27
sampled packages, every one named, decoded and exportable - so the *packaging* gap is
closed. What remains outstanding is decoding geometry and texels in-process: today that is
apicula's job in the preparation pipeline, and the model panel still consumes prepared
output rather than reading a `BMD0` directly.

## Outstanding real-data work per item

Every row above needs an accepted owner bundle for real-data verification. Nothing else
is missing for the synthetic state; the bundle is required only for certification, and a
single missing artifact blocks that one item's certification rather than the workstream.
