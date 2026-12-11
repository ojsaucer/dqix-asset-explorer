# V1.0 plan

Ordered by dependency. Each item names the requirement it closes (`R1`..`R10` from
`v1-release-audit.md`) and the capability level it takes a family to. Nothing here starts until the
item above it is done, except where noted as "started".

## 1. Universal resource catalog with search and filtering (R1) - started

One collection, built from the identities the tool already has (`DqixAllFiles.Enumerate` and the
archive/reader classification), with a family, a capability level and a stable identity per row.
Search is a substring match over the relative path; filtering is by family and by "has an
interpreter". Rows open the panel that understands them.
Level: family discovery 1 -> 5 as a browsing surface; no family's own level changes.

**Measured on the real image** (`catalog-notes.md`): 7,521 files, 1,140 ms to index, six families.
The measurement also shows that models and textures are **members** of packages, not files, so a
file-level catalog cannot find `p_h050a` (0 hits). The next step for this item is a cached member
index that merges member rows into the same search; it is written up in `catalog-notes.md` and is
not done yet. R1 stays open until member rows are searchable.

## 2. GUI integration audit and wiring (R2) - started

Every decoder and every exporter must be reachable by clicking. Audit table lives in
`v1-release-audit.md`; what cannot be reached gets a control, not a new subsystem. First gap fixed:
"Export archive..." (whole-package, movie, text). Next: clip JSON export.
Level: brings the reachable surfaces of every family to their capability level, and no family claims
a level it cannot show.

## 3. Text browser and dialogue reading (R3)

A panel that lists text tables, shows their strings in order with the table and record index, and
lets the user export them. Reuses `DqixTextTable`; adds the table-to-record binding so a string can
be named by table and slot.
Level: text 3 -> 4 (readable), 5 for the export that already works (UTF-8 + JSON).

## 4. Structured gameplay-data inspection and export (R4)

Built on the text tables and the record tables the readers already parse: item, skill, monster and
place name tables become typed records with a header, a name column and a CSV/JSON export. No new
file formats are invented; every column is a field the reader actually decoded.
Level: gameplay data 3 -> 5.

## 5. Rigged, animated model export (R7)

Measured 2026-12-09 in Blender 5.0 (`bpy` 5.0.1): the export imports with 14 skinned meshes,
15 bones, 14 textured materials and an 84 F-curve action. A render at frame 1 shows the card; a
render at frame 12 with the camera fixed on the rest bounds is empty, not because the export is
wrong: the evaluated bounds move from z -5..5 to z -54..0 and x -19..40 by frame 8, and the sampled
scale curves read 0.1001 at frame 1 and 0.21..0.30 at frame 12, so nothing collapses to zero. With
the camera refitted per frame, frame 12 renders the textured cards.


glTF 2.0 written directly (JSON + binary buffer): mesh, skin with the inverse binds already computed,
skeleton, and animation sampled from the matched clips. Opens in Blender with weights and an action.
No FBX writer and no new dependency.
Level: models 4 -> 5; animation 4 -> 5.

## 6. Sequenced music playback and export (R5) - done for PCM banks

Walk `SSEQ` sequence events with the existing SDAT reader, render a short preview for playback in the
audio tab, and export Standard MIDI File (SMF). Bank and sample mapping come from the `SWAR` data the
tool already reads.

What was built: `DqixSdatIndex` follows the INFO record tables (each row is an offset to an entry
record whose first word is the FAT file id; a zero row is unused, which retail files keep at index 0).
That also fixed sequence export: reading the row itself as a file id was right for entry 0 only.
`DqixSbnk` reads the bank instrument table (count at 0x38, records at 0x3C, absolute note-definition
offsets) for single, range and regional records, and maps a key to its SWAR slot, sample and
envelope. `DqixSequenceAudio.RenderWav` renders one pass of every track at the Nitro output rate with
the sequence's tempo map, the bank notes in force on each track, sample-loop following inside a
sample, and one normalised mix; the audio tab plays it (`Play sequence`) and writes it (`Export
sequence WAV...`), both disclosed with the voice and unresolved counts.

Measured on `bgm.sdat` from the unpacked ROM (`data/data/sound`, build b-50987fd22d0f): 82 sequences,
82 banks, 59 wave archives, 723 samples; every one of the 2050 note definitions resolves to a PCM
sample. Sequence 1 with bank 1 renders 121 voices and reports 17 unresolved notes in the first 6 s;
sequence 17 reports 1 unresolved of 36. Unresolved notes are counted in the status line, never
hidden.

Not implemented and not claimed: PSG (square/noise) instruments, following jumps and calls in
playback (the reader steps over them, so a preview is one pass and does not repeat a loop), and
sample-rate conversion beyond linear interpolation.
Level: sequences 3 -> 4.

## 7. Movie playback and standard video export (R6)

Decode with an existing implementation, per the library policy: PlayMobic (.NET, MIT) for the
Mobiclip bitstream and MODS demux, FFmpeg as an external executable for MP4 muxing. Nothing is
rewritten. Frames are decoded on demand, cached to the workspace, and played in the movie row; export
writes MP4.
Level: movies 3 -> 5.

## 8. Basic map visualization and export (R8)

Draw the map's floor grid from the `BMBL` records that are already parsed far enough to count, place
the map models from `.amdj` at their transforms, and export the visible geometry (OBJ per model set)
plus a PNG thumbnail.
Level: maps 3 -> 5 for the basic view; layout fidelity stays deferred.

### Documented limitation: the collision mesh is not decoded yet

Map geometry export is **model geometry only**. The collision surface is in the map archives: one
`.col2` per area. The exporter does not decode it yet, so the collision file is empty and says so;
model geometry is never substituted for it.

Evidence, measured on the prepared USA build on 2026-12-10 with the LZ10-decoded members printed:

- `B01M05.ambl` (17,544 bytes) has three members: a **176-byte `BMBL` script** (LZ10 from 107
  bytes), a 48-byte record (the `.dat` text resource), and a 34,764-byte `BTX0` texture bank.
- The `BMBL` script header is `09 00 00 00 / 90 00 00 00 / 12 00 00 00 / 02 00 00 00`. Its records
  use the opcodes `0x64`, `0x65`, `0x6c`, `0x6e` and `0x70` - the same script family as the `.amdj`
  scene script. It holds no vertex data and no `BMD0`, `MDL0` or `BTX0` block.
- The same 176 + 48 layout holds for `B01M06`, `B02M01`, `B03M01`, `B10M01` and `F01M01`, each with
  one texture bank; `E01M01` has 176 + 48 and two texture banks. No map sampled has a larger `BMBL`.
- `B01M05.amdj` (17,308 bytes) has twelve members: a 944-byte scene script, nine `BMD0` models and
  one `BTA0`. No resource is a collision model.
- The scene loader counts `CollisionResources` from the map script and found 0 on all seven maps run.

What that means: there is nothing to decode as collision in `.ambl` or `.amdj`, and the count of
collision resources is 0 for every map sampled. The Maps tab and the exported `.map.json` say so on
every export: `GeometryScope` is `model-only`, `CollisionDecoded` is `false`, and the collision OBJ
says the same in a comment.

## 9. Export safety and responsiveness sweep (R9)

One export contract for every family: validated names, new-or-empty destination, `CreateNew`,
no work on the UI thread, progress and cancel. Audit every exporter against it and fix the outliers.
Level: no family changes level; this is the consistency requirement.

## 10. Real-ROM acceptance and verified packaging (R10)

Run the whole flow on the owner's ROM: prepare, open every tab, export one item per family, verify
the files open outside the tool. Then build the release bundle with `Build-DqixRelease.ps1` and check
the allowlist against `dqix-release-files.json`.
Level: R10 2 -> 5. This is the last item, because it certifies the others.

## Policy decisions taken (library route)

| Need | Choice | Reason |
| --- | --- | --- |
| Mobiclip video decode | PlayMobic (.NET, **MIT**) | Shippable, C#-native, MODS + Mobiclip + audio codecs, and it already demuxes the container. |
| MP4 export | FFmpeg, external executable | Do not write a muxer. Distributing an FFmpeg build has licence duties: LGPL builds ship as a separate binary with the licence text; GPL builds also require the source offer. Decide at packaging (R10). |
| Rigged model format | glTF 2.0, written directly | Blender opens it with skins and actions; no dependency and no FBX writer. |
| Music sequencing | SMF (MIDI) from parsed `SSEQ` | Standard, tiny, and plays in any DAW. No synth dependency for export. |
| Gameplay data | CSV + JSON over parsed tables | Same standard formats the text export already uses. |
| Gericom/MobiclipDecoder | reference only | No stated licence ("mixed" per its distribution page), so it is not shipped. |

## Out of V1.0, still committed later

Character customization and equipment assembly (post-V1.0, not discarded). Script interpretation,
game logic, runtime fidelity, ROM editing, interactive environment reconstruction: deferred.
