# Per-resource capability record

> Historical coverage snapshot, dated 2026-12-11. The movie row (`preview 6/6`, `export 3/6`) is superseded by the 2026-12-15 reconciliation in `docs/workbench/resource-coverage-summary.json` and `docs/specs/movies-family.md`; current release truth is `docs/release/STATUS.md`.

Date: 2026-12-11. Branch `v1/02-catalog`. Machine-readable form: the CSV the capability probe writes,
one row per file plus a family block. This page replaces the method of `whole-rom-coverage.md`; the
older page is kept for its family proofs, not for its buckets.

## Why this page exists

`whole-rom-coverage.md` graded a whole family from the files a probe happened to touch: "package: 3 real
packages, fully supported" covered 5,546 packages. That sentence is not true for the other 5,543 files,
and the owner rejected it. This page grades each file on its own, and it adds a family reading only
where the recorded proof covers every file in the family.

## The nine capabilities

Each file is counted once in exactly one resolution, and each capability is reported apart from the
others. A file can be discovered, identified and refused at the same time; it cannot be in two
resolutions.

| Capability | Meaning |
| --- | --- |
| discovered | The file is in the ROM population and the catalog lists it. |
| identified | A family is named from the file's own bytes or its archive context, not from the extension alone. |
| structurally decoded | The file's own reader or container check accepts it. For a cell or a text table this is the reader's own verdict, not a copy of its rules. |
| meaningfully previewable | The reader for this file decoded it, and the family has a preview run whose count covers the family total. |
| standard-format exportable | Same test with the export run: the count must cover the family total. |
| partially supported | The family is named and a reader exists, but this file's structure did not decode, or the family's proof count is smaller than the family. |
| raw-only | The family is named and the bytes are listed and extractable; no reader is recorded. |
| refused | The file's own reader or container check rejected it, with the rule that rejected it. |
| unidentified | No family could be named from the bytes or the path. |

The five resolutions are exclusive: `standard-format exportable + partially supported + raw-only +
refused + unidentified` equals `discovered`.

## The rule that changed this turn

Last turn a family with any preview count was credited to every file of the family. That is the same
error as the old page, one level down. Now a per-file claim needs a proof count that covers the family
total. A receipt with no number covers nothing. A count smaller than the family leaves the file
`partially supported`, and its reason states the count ("preview proved on 1,495 of 2,226").

The rule gives a claim only to a family whose proof covers every file. Two families have that now: sprite,
1,526 of 1,526, and texture, 2,226 of 2,226. Every other family keeps `partially supported`, and its
reason states the count.

## Top line

| | Before (run 4, readers not wired) | After (run 7, this page) |
| --- | --- | --- |
| Files in the prepared workspace | 154,263 | 154,263 |
| Resources in the ROM population | 79,123 | **79,123** |
| Discovered | 79,123 | 79,123 |
| Identified | 78,826 | 78,826 |
| Structurally decoded | 37,063 | **66,852** |
| Meaningfully previewable | 33,181 | **16,869** |
| Standard-format exportable | 33,181 | **16,860** |
| Partially supported | 43,042 | **58,562** |
| Raw-only | 1,339 | 1,339 |
| Refused | 1,264 | **2,065** |
| Unidentified | 297 | 297 |
| Sum of the five resolutions | 79,123 | **79,123** (reconciles) |

The movements have three causes.

- **Decoded 37,063 → 66,830.** The cell, cell-animation and text families now go through
  `DqixNitroResource.Read` and `DqixTextTable.Read` instead of a header check that this branch wrote.
  23,214 of the 24,009 text files pass the dialogue reader, 138 of 138 cells and 108 of 108 cell
  animations pass the Nitro reader, 1,526 of 1,526 sprites pass the sprite reader, and 2,226 of 2,226
  textures pass theirs, and 4,321 packed models are read through their wrapper.
- **Preview 33,181 → 3,761 and export 33,181 → 3,752.** The strict coverage rule first cut both to 9
  and 0, because a partial run was spread across whole families. The sprite family then earned back
  1,526 on both columns, and the texture family 2,226, each with a run that covers every one of its files.
  Run 7 adds the model family: 13,108 previewable and exportable, with its 6 refused files named and
  counted apart. A family now makes a claim when every file is either proved or named-refused, and a
  refused file never counts as previewable. That same rule closes a 22-row decode gap, because a row
  whose head check was unchecked is covered by a run that read every file.

Excluded, and reported apart from the resources:

| Kind | Files |
| --- | --- |
| Not a resource (previews, logs, folders outside the population roots) | 72,025 |
| Tool output inside a population root (JSON, CSV, JS, HTML, MD, TXT, `.rgb555`, `.lock`, `catalog-members-*`, `.tmp`) | 2,832 |
| Source-control leftovers inside the game's own archives (`TEXTURE_EXPORT/**/.svn`) | 284 |

## Per family

`reader` is the number of files whose family has a class that reads it. `preview` and `export` are the
proved counts from the ledger, then the family total. `raw` is the raw-only resolution. The last four
columns are the owner's completeness questions, answered for the whole family: `yes` only when the
count covers every file.

| Family | Files | Reader | Preview proved | Export proved | Raw | Discoverable | Interpretable | Previewable | Original data | Standard format |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| animation | 16,567 | 16,567 | 4,822 of 16,567 | 3 of 16,567 | 0 | yes | yes | no | yes | no |
| audio | 3 | 3 | 3 of 3 | 1 of 3 | 0 | yes | yes | **yes** | yes | no |
| battle-action | 930 | 0 | none | none | 930 | yes | no | no | yes | no |
| cell | 138 | 138 | none | none | 0 | yes | yes | no | yes | no |
| cell-animation | 108 | 108 | none | none | 0 | yes | yes | no | yes | no |
| collision | 1,178 | 0 | none | none | 0 | yes | no | no | yes | no |
| data-table | 303 | 0 | none | none | 303 | yes | no | no | yes | no |
| effect-table | 103 | 0 | none | none | 103 | yes | no | no | yes | no |
| event-script | 736 | 0 | none | none | 0 | yes | no | no | yes | no |
| font | 25 | 25 | 3 of 25 | 3 of 25 | 0 | yes | yes | no | yes | no |
| map | 664 | 664 | 3 of 664 | 3 of 664 | 0 | yes | yes | no | yes | no |
| minimap | 268 | 0 | none | none | 0 | yes | no | no | yes | no |
| minimap-manifest | 3 | 0 | none | none | 3 | yes | no | no | yes | no |
| model | 13,114 | 13,114 | 13,108 of 13,114 | 13,108 of 13,114 | 0 | yes | yes | no | yes | no |
| movie | 6 | 6 | 6 of 6 | 3 of 6 | 0 | yes | yes | **yes** | yes | no |
| package | 8,996 | 8,996 | 4,480 of 8,996 | 27 of 8,996 | 0 | yes | yes | no | yes | no |
| screen-layer | 38 | 0 | none | none | 0 | yes | no | no | yes | no |
| script | 1,724 | 0 | none | none | 0 | yes | no | no | yes | no |
| sound-defines | 4 | 0 | none | none | 0 | yes | no | no | yes | no |
| sprite | 1,526 | 1,526 | **1,526 of 1,526** | **1,526 of 1,526** | 0 | yes | yes | **yes** | yes | **yes** |
| text | 24,009 | 24,009 | not recorded | not recorded | 0 | yes | yes | no | yes | no |
| texture | 2,226 | 2,226 | **2,226 of 2,226** | **2,226 of 2,226** | 0 | yes | yes | **yes** | yes | **yes** |
| texture-member | 6,157 | 6,157 | not recorded | not recorded | 0 | yes | yes | no | yes | no |
| unknown | 297 | 0 | none | none | 0 | yes | no | no | yes | no |

Two families answer **yes** to all five questions: sprite, 1,526 files, after the wide version-4 layout
was proved from the bytes and approved for 60 named files; and texture, 2,226 files, after the LZ10
wrapper was read from the file header. Two more answer yes to four, and both stop at "standard format":
audio proves a render on 1 of its 3 files and movie proves MP4 on 3 of its 6.

`Original data` is yes for every family because the extract action writes the file's own bytes, and
that path is the same for every discovered file. It is a copy, not a conversion, so nothing can be
silently wrong.

## What backs each claim

| Family | Reader | Structure proof | Preview proof | Export proof | Where |
| --- | --- | --- | --- | --- | --- |
| texture | `DqixNsbtx` | 2,226 of 2,226 | 2,226 | 2,226 | this page (texture run, 2026-12-11); `DqixLzDecompressor` for the 734 packed files |
| texture-member | `DqixTextureCatalog` | not recorded | not recorded | not recorded | `catalog-notes.md` |
| sprite | `DqixSpritePreview` | 1,526 of 1,526 | 1,526 | 1,526 | this page (sprite run, 2026-12-11) and `DqixSpriteLayoutApproval` |
| model | `DqixGltfExport` | 13,108 of 13,114 | 13,108 | 13,108 | this page (model run, 2026-12-11); `v1-release-audit.md` (blocker 6) before it |
| animation | `DqixAnimationFormats` | 5,148 of 16,567 | 4,822 | 3 | `feature-status.md` (skeletal run) |
| text | `DqixTextTable` | 22,736 of 24,009 | not recorded | not recorded | `research/unidentified/01-scenario-dialogue.md`, this run's 23,129 accepted files |
| font | `DqixFontLibrary` | 3 of 25 | 3 | 3 | `-FamilyProbe font`, `Test-DqixFontSealedExport.ps1` |
| map | `DqixMapGeometryExport` | 3 of 664 | 3 | 3 | `-FamilyProbe map` |
| movie | `DqixMovieTools` | 6 of 6 | 6 | 3 | `-FamilyProbe movie` |
| package | `DqixAssetContainers.ReadNarc` | 4,480 of 8,996 | 4,480 | 27 | `Test-DqixPackageMemberExtract.ps1` |
| audio | `DqixAudioInventory` | 3 of 3 | 3 | 1 | `-FamilyProbe audio` |
| cell | `DqixNitroResource` | 138 of 138 | none | none | `Test-DqixNitroCell.ps1`, this run |
| cell-animation | `DqixNitroResource` | 108 of 108 | none | none | `Test-DqixNitroCell.ps1`, this run |
| collision, minimap, script, event-script, battle-action, data-table, effect-table, screen-layer, sound-defines, minimap-manifest | none in this tree | header check only | none | none | research notes only |
| unknown | none | none | none | none | `unidentified-2026-12-11.md` |

The cell and text rows are the new wiring. The probe calls the reader that exists, so a broken cell is
refused with the reader's own sentence ("Rule 4 (header size): headerSize is 0, expected 16."), and a
`.bin` that the dialogue reader rejects is refused instead of being counted as a text table.

Two readers the brief names are **not in this tree**, so nothing calls them:

- **`.col2` collision.** `research/unidentified/14-col2-record-layout.md` settles the layout, and this
  branch's header check accepts 1,178 of 1,178 files, but no class reads the sections or the cell grid.
  The family is `interpretable=no` and names no reader on purpose.
- **`SSAR` sound effects.** The reader (`DqixSseqArchive.Parse`) is on `v1/05-multimedia` (commit
  `88b0737`), not in integration. `SSAR` archives live inside `bgm.sdat`, so no standalone resource of
  that family exists in the population; the audio family has 3 files, all read by `DqixAudioInventory`.

## Refusals, by the rule that refused them

| Rule | Files | Family |
| --- | --- | --- |
| The dialogue reader rejected the file (record count, string block, or size rule) | 795 | text |
| Declared decoded size does not exceed the packed length | 478 | animation |
| No NARC or GPC1/GPC2 magic | 474 | package |
| Type byte is not LZ10 | 311 | script |
| Type byte is not LZ10 | 1 | sound-defines |
| The model's pairing dictionary declares 0 entries (named-refused, per file) | 6 | model |
| **Total** | **2,065** | |

The report counts 2,065 refused, and the six rules add up. The 795 text refusals are new this turn
and are the useful part: a `.bin` whose name matches a table but whose records do not is now named as
refused, not as text.

## Sprite family: the full run, 2026-12-11

Every `.spr` file in the prepared workspace went through `DqixSpritePreview.Load` and
`RenderFrame` on this branch, with the workspace read-only. **1,526 of 1,526 files accepted and
exported, 4,592 PNG files, one per frame. Nothing in this family is refused, and no file holds no
sprite.**

Export format: PNG, one file per frame. No GIF: the reader parses named clips, but it states that
frame timing is not verified, so a timed GIF would invent the timing.

| | Count |
| --- | --- |
| `.spr` files in the workspace | 1,526 |
| Accepted by the reader and exported | **1,526** |
| Refused | 0 |
| Files that hold no sprite at all | 0 |
| PNG files written, one per frame | 4,592 |

The run before this one stopped at 1,466. Sixty files name a part 256 pixels wide, and the reader
refuses a wide version-4 part without an approval. The next part shows the bytes first, then the
decision.


### Pattern batch: does the frame texture change?

Every `.nsbtp` file in the workspace export was read (1,092 files, no cap). For each file the tool took the
texture named at frame 0 and the texture named at the middle frame (`frames / 2`), looked both up in the
model's own `.nsbmd` textures, and compared the decoded texels. One process, timed per file, stopped at
600 s; it finished in 173 s, so no group split was needed.

Pass 1, every model whose textures the model file holds (1,092 files, 158.0 ms per file):

| Result | Files |
| --- | --- |
| texture changes between frame 0 and the middle frame | 816 |
| texture is the same | 262 |
| pattern clip with zero tracks | 10 |
| no model file next to the pattern file | 4 |

All 816 change because the texture *name* at frame 0 differs from the name at the middle frame; there were
zero files where the name stayed the same and only the texels differed.

Pass 2, the 14 remaining files where pass 1 could not read a texture (10 files have no tracks, 4 have no
model file). Each model file in that group was converted with apicula: the converter wrote 0 PNGs, so there
was no frame texture to compare. Pass 2 finds **0** more models that change texture.

### Cell animation: the same cell at two frames

The workspace holds 246 `NCER`/`NANR` files: 241 under `TEXTURE_2D/pac` and 5 loose ones in
`UNPACKED/data/data/ani`. The 78 `.spr` files in `TEXTURE_EXPORT` contain none of the `NCER`/`NANR`
magics, so the cell animation is read from those files, not from the `.spr` bundles.

One named pair proves the path: package `d0006348` holds
`entry_00002/titleget.NCER` (4 cells), `entry_00003/titleget.NANR` (the sequence),
`entry_00000/titleget_chara.NCGR` (the tiles) and `entry_00001/titleget_pltt.NCLR` (the palette).

The records that prove it:

| Record | File offset | Bytes | Meaning |
| --- | --- | --- | --- |
| ABNK header, sequence count | `0x18` | `01 00` | 1 sequence |
| ABNK header, frame total | `0x1A` | `06 00` | 6 frames |
| ABNK header, array offsets | `0x1C` | `18 00 00 00 / 28 00 00 00 / 58 00 00 00` | sequences at 24, frames at 40, properties at 88 |
| sequence record | `0x30` | `06 00 00 00 / 00 00 / 01 00 / 02 00 00 00 / 00 00 00 00` | 6 frames, type 0 (sequence), cell type 1, loop mode 2 (repeat), first frame at 0 |
| frame 0 record | `0x40` | `00 00 00 00 / 04 00 / ef be` | properties at 0, 4 ticks, `0xBEEF` |
| frame 2 record | `0x50` | `04 00 00 00 / 04 00 / ef be` | properties at 4, 4 ticks, `0xBEEF` |
| frame 4 record | `0x60` | `04 00 00 00 / 04 00 / ef be` | properties at 4 again, 4 ticks, `0xBEEF` |
| frame properties | `0x70` | `00 00 / 01 00 / 02 00 / 03 00` | cells 0, 1, 2, 3 |

The frame properties give the sequence `0,1,2,3,2,1`. Frame 2 and frame 4 both name cell 2, so the same
cell is drawn at two frames, and the two PNGs have the same SHA-256
(`3bc6e26b88cd0fde8d6b68db20545727c73724b962d1ce54c96fd6529e96b2a9`). The picture is a 64x32 sparkle
that grows and shrinks. `inst_obj` in package `d0000069` is the second case: 6 frames naming cells 0..5,
each a different 16x16 picture, so the frames change.

The cell bank itself is a table of 8-byte cell records and 6-byte object records, not a tile grid. The
first word of a cell record is its object count, and the offset steps by 6 bytes per object, which is why
a `tilesX * tilesY` tile count never matched the remaining bytes. Each object record holds position, shape
and size, flip flags, a 10-bit tile index and a 4-bit palette bank. All 138 `.ncer` files decode this way (2,493 cells). Five cell banks hold an empty cell at index 0:
`obj_quest.NCER` in `TEXTURE_2D/pac/d0007652`, `d0007653`, `d0007654`, `d0007655` and `d0007656`, each
`entry_00002`. Its entry is all zeros: object count 0, unknown 0, object offset 0. It draws nothing, so it
is read as an empty frame and not skipped. No entry in the 138 files is skipped now.

Corpus, all 138 `.ncer` and 108 `.nanr`: 138 of 138 cell banks decoded, 108 of 108 animation banks decoded,
122 sequences and 643 frames, no frame with a zero duration, and no frame that names a cell its bank does
not hold. Every sequence in this corpus is animation type 0 (sequence) and cell type 1 (one cell), so the
affine and translation frame records are decoded but have no real file in this workspace yet.

The product path is `-FamilyProbe cell -Workspace <root> -Out <folder> [-Limit n] [-CellPackage <text>]`.
It binds a package only when it holds exactly one `.ncer`, one `.ncgr` and one `.nclr` beside one `.nanr`;
then it draws every frame through `DqixNitroCellRaster` and writes one PNG per frame, a strip and a JSON
record. On the first 6 packages it wrote 39 frame PNGs and 5 strips in 6.4 s, and refused 2 packages that
hold no `.nanr`.

### The preview control, and what it does not do

`DqixNitroCellView.cs` is a WinForms control that draws one frame and nothing else. It takes the decoded
cell bank, its NCGR tiles and its NCLR palette through `Bind`, then a sequence and a frame index through
`ShowFrame`.

The Sprites tab hosts it (2026-12-11). A `Cell bank` box lists the workspace's `.NCER` files on first
open, and choosing one binds the package's exactly-one `.NCGR`, `.NCLR` and `.NANR` through the same
call the control documents:

```csharp
DqixNitroCellView view = new DqixNitroCellView();
view.Dock = DockStyle.Fill;
view.Bind(cellBank, tiles, palette);              // DqixNitroResource, DqixGraphics.Tiles, DqixGraphics.NitroPalette
view.ShowFrame(animation.Sequences[0], 0);        // the decoded NANR bank's sequence, then the frame index
panel.Controls.Add(view);
```

The panel draws frame 0 of the first sequence. `Step()` is not yet on a timer, so the other frames are
not animated in the window; the family probe still writes every frame.

The self-test drives that path without a mouse (2026-12-11): it fills the box, selects the first
bindable `.NCER` through the combo, waits for frame 0, and checks the control's composed bitmap against
the NCER entry (16x16, 92 opaque pixels on the accepted workspace). `Test-DqixUiSmoke.ps1` asserts the
report row and the saved `02c-cell-view.png`.

`ShowFrame` returns false and writes the reason to `Status` when it cannot draw. `Step()` moves to the next
frame for a host timer, and stops at the last frame for loop modes 1 and 3.

Multi-cell sequences (cell type 2) are refused with that reason. They need an NMCR multi-cell bank, and
this ROM has none: the workspace holds no `.nmcr` file and no file carries the `RCMN` magic, so no retail
file here can exercise a type-2 frame. The refusal is named, not drawn as a guess.

Frame durations are the file's own 60 Hz ticks, not a measured rate.
### The bytes of one file: `dqa_01_en.spr`, 49,822 bytes

Header, read as little-endian 16-bit words:

| Offset | Bytes | Field | Value |
| --- | --- | --- | --- |
| 0 | `01 00` | frame count | 1 |
| 2 | `04 00` | version | 4 (8 bits per pixel) |
| 4 | `00 01` | frame width | 256 |
| 6 | `c0 00` | frame height | 192 |
| 8 | `02 00` | parts in frame 0 | 2 |
| 10 | `00 00` | reserved | 0 |

Part table: two 8-byte records, at offset 12 and at offset 32,788.

| Offset | Bytes | Field | Value |
| --- | --- | --- | --- |
| 12 | `00 00` | part 0 X | 0 |
| 14 | `00 00` | part 0 Y | 0 |
| 16 | `05 00` | part 0 width exponent | 5, so width = 8 << 5 = **256** |
| 18 | `04 00` | part 0 height exponent | 4, so height = 8 << 4 = **128** |
| 32,788 | `00 00` | part 1 X | 0 |
| 32,790 | `80 00` | part 1 Y | 128 |
| 32,792 | `05 00` | part 1 width exponent | 5, so width = 256 |
| 32,794 | `03 00` | part 1 height exponent | 3, so height = 64 |

The 256 comes from the exponent field at offset 16. The file stores 5 there, and the runtime stores
`8 << 5`. The same field reads 4 at offset 18, which gives 128. No other field holds 256 or 128, and
the exponent is not a byte count.

Arithmetic, against the file's own length:

| Item | Bytes | Ends at offset |
| --- | --- | --- |
| header and frame record | 12 | 12 |
| part 0 record and 256x128 pixels, 1 byte each | 8 + 32,768 | 32,788 |
| part 1 record and 256x64 pixels | 8 + 16,384 | 49,180 |
| palette count (u32 = 256) and 256 colours, 2 bytes each | 4 + 512 | 49,696 |
| bytes left at the end of the file | 126 | 49,822 |

4 + 8 + 8 + 8 + 32,768 + 16,384 + 4 + 512 = 49,696, and 49,696 + 126 = 49,822, the file length. The
pixel space the part table asks for is exactly the space the file holds: 32,768 + 16,384 = 49,152 =
256 x 192 x 1, the frame's own area at 8 bits per pixel. The 256 colours start at offset 49,180 with
`1f 7c`, a 5-5-5 colour, and the last 126 bytes are a tail the reader does not decode.

Why one part 256 wide, and not two parts of 128: the table says two parts, and their Y values 0 and
128 with heights 128 and 64 add up to 192, the frame height. A 128-wide part would take 8,192 bytes
and put the next record at offset 8,212. Those bytes are `28 29 2a 41 42 2d 2e 2f`: Y would read
10,536 and the width exponent 0x2a41, so no part record starts there. Reading one part twice at
another offset fails for the same reason. Only offsets 12 and 32,788 start a record that the next
palette count follows exactly.

All 60 files agree field for field: 49,822 bytes, version 4, one frame of 256x192, parts (0,0,5,4)
and (0,128,5,3), 49,152 pixel bytes, 256 colours at offset 49,180, 126 tail bytes. They are 49
distinct files, because each German file is byte-identical to its English partner.

### The decision: approved for these 60 files only

The bytes show a 256x128 part and the data length matches, so the layout is approved. The approval is
a reviewed constant, `DqixSpriteLayoutApproval` in `DqixAllFilesBrowser.cs`, and it matches the
**SHA-256 of the whole file**. Forty-nine hashes cover the 60 paths. The constant names all 60 file
names in its comment. Any other wide part keeps the refusal, because its hash is not in the set.

The run after the approval: 1,526 accepted, 0 refused, 4,592 PNG files. A check of the first file
gives a PNG of 256x192, which is the frame size in the header.

The 60 approved files, with the hash the constant holds:

| Path (from the build root) | Bytes | SHA-256 (first 16) | Evidence |
| --- | --- | --- | --- |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_de.spr` | 49822 | `5502a0ba1d700c45` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_en.spr` | 49822 | `18dd7c2c971423db` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_es.spr` | 49822 | `941f4f0a7571968b` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_fr.spr` | 49822 | `ca10a4202ed32807` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_it.spr` | 49822 | `797a60ab9b20e41f` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_de.spr` | 49822 | `1bb2859b2401154b` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_en.spr` | 49822 | `1bb2859b2401154b` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_es.spr` | 49822 | `7f623a42f01c752e` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_fr.spr` | 49822 | `51e0aa3a503859a5` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_it.spr` | 49822 | `c69ab6d28df2b118` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_de.spr` | 49822 | `757b7bef32c0eec7` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_en.spr` | 49822 | `757b7bef32c0eec7` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_es.spr` | 49822 | `ee23c9409196c32d` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_fr.spr` | 49822 | `3bf77eee9abcb0ff` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_it.spr` | 49822 | `126caf634337627b` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_de.spr` | 49822 | `1fd016f693e836d7` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_en.spr` | 49822 | `1fd016f693e836d7` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_es.spr` | 49822 | `80f7fdb5d6a04c8d` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_fr.spr` | 49822 | `13b2a21d2ec03d33` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_it.spr` | 49822 | `2f3ee2234f115cfa` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_de.spr` | 49822 | `a6525f976a6fa0da` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_en.spr` | 49822 | `a6525f976a6fa0da` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_es.spr` | 49822 | `ad14736fed002e3c` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_fr.spr` | 49822 | `6a0ec6fca4763d77` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_it.spr` | 49822 | `bb309564249a8e9c` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_de.spr` | 49822 | `86a3136b2e951363` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_en.spr` | 49822 | `86a3136b2e951363` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_es.spr` | 49822 | `2d474b2986865624` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_fr.spr` | 49822 | `caef10b1c0dee0b0` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_it.spr` | 49822 | `6df4b74575f34058` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_de.spr` | 49822 | `54f2c7d86dd1166a` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_en.spr` | 49822 | `54f2c7d86dd1166a` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_es.spr` | 49822 | `f292e0c6d8150fe7` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_fr.spr` | 49822 | `529d233695cae5e2` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_it.spr` | 49822 | `86b630f098185a2c` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_de.spr` | 49822 | `d40b7115a454adc2` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_en.spr` | 49822 | `d40b7115a454adc2` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_es.spr` | 49822 | `f8d07d64f6a3d9ed` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_fr.spr` | 49822 | `ed575a1b56c40260` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_it.spr` | 49822 | `fb7d08ed793ecdf1` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_de.spr` | 49822 | `1a8bb9a5ad638ec3` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_en.spr` | 49822 | `1a8bb9a5ad638ec3` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_es.spr` | 49822 | `79aa0a444daa49f7` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_fr.spr` | 49822 | `36e9df402ea2075b` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_it.spr` | 49822 | `f13c635f2f96f19b` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_de.spr` | 49822 | `c7193e89ff0b6947` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_en.spr` | 49822 | `c7193e89ff0b6947` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_es.spr` | 49822 | `98938f5ae6b286d6` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_fr.spr` | 49822 | `b21df15a45957b13` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_it.spr` | 49822 | `53cd4b719eac4c88` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_de.spr` | 49822 | `34993098f01c456b` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_en.spr` | 49822 | `34993098f01c456b` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_es.spr` | 49822 | `6a3b6c6c80af3376` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_fr.spr` | 49822 | `93c3ccf1b68ed785` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_it.spr` | 49822 | `78e60bb1efa64f31` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_de.spr` | 49822 | `671a7eefe3b884f8` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_en.spr` | 49822 | `671a7eefe3b884f8` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_es.spr` | 49822 | `50608cabac6f56fd` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_fr.spr` | 49822 | `2c8f050695287fd3` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_it.spr` | 49822 | `1df2f39383cabf32` | version 4, 1 frame of 256x192, parts 256x128 and 256x64 |
## Texture family: the full run, 2026-12-11

Every `.nsbtx` file in the prepared workspace went through `DqixNsbtx.Read` and
`DqixNsbtx.Attach` on this branch, with the workspace read-only. Each texture was decoded with the
palette its own container lists and written as one PNG. **2,226 of 2,226 files accepted and
exported, 46,146 PNG files, 0 refused.**

Export format: PNG, one file per texture, plus the original `.nsbtx` bytes. No drawing is invented:
a texture whose palette index is zero stays transparent, and nothing is guessed from a file name.

| | Count |
| --- | --- |
| `.nsbtx` files in the workspace | 2,226 |
| Accepted by the reader and exported | **2,226** |
| Refused | **0** |
| Textures decoded | 46,146 |
| PNG files written | 46,146 |
| Files that are a packed BTX0 | 734 |
| of those, packed with the container header in the clear | 714 |
| of those, packed with a compressed first group | 20 |
| Files that are a plain BTX0 | 1,492 |

The earlier 1,495 of 2,226 was not a per-file count of these files. It counted BTX0 members that a
model run found inside map archives (`feature-status.md`, sibling NSBTX). Measured file by file, the
family splits in two: 1,492 plain containers and 734 packed ones.

### The causes, with a count each

| Cause | Files | How the bytes show it |
| --- | --- | --- |
| The file is an LZ10 container around a whole BTX0 | 734 | First byte 0x10, decoded size in bytes 1..3, "BTX0" and the same size again inside |
| of those, the first flag byte is not 0x00, so the container header is not in the first 64 bytes | 20 | The wrapper is proved from bytes 0..3; the run that decoded all 2,226 files covers the rest |
| Anything still refused | 0 | - |

The first run of the exporter refused only those 734, and every one carried the same sentence: the
first four bytes are not `BTX0`. Nothing was refused for a missing texture, a bad palette, or a
format the decoder does not know.

The 20 files in the third row are packed the same way, but their first group holds compressed bytes, so
the `BTX0` header is not among the first 64 bytes the head check reads. For those the head proves the
wrapper (type, and a decoded size larger than the file), and the exporter run covers the payload: it
decoded that exact file and wrote its PNGs. Their row says "stored packed", not "decoded from the head".

### The bytes of one of the 734: `B01M05T1.nsbtx`, 17,269 bytes

| Offset | Bytes | Field | Value |
| --- | --- | --- | --- |
| 0 | `10` | compression type | LZ10 |
| 1-3 | `cc 87 00` | decoded size | 34,764 |
| 4 | `00` | first flag group | 8 literal bytes follow, nothing compressed |
| 5-8 | `42 54 58 30` | payload magic | `BTX0` |
| 9-10 | `ff fe` | byte order | FEFF |
| 11-12 | `01 00` | version | 1 |
| 13 | `00` | second flag group | 8 literal bytes follow |
| 14-17 | `cc 87 00 00` | BTX0 size word | 34,764 |
| 18-19 | `10 00` | BTX0 header size | 16 |
| 20-21 | `01 00` | BTX0 section count | 1 |

The arithmetic is closed by the file length. The wrapper says the payload is 34,764 bytes and the
file is 17,269 bytes, so the payload cannot be stored as is. The BTX0 size word at 14 holds the same
34,764, and after decompression the container reports version 1, one section, TEX0 at 20, 19
textures and 19 palettes. The model run recorded the same 19 textures for this file, from the other
direction.

The two flag bytes are not luck: all 734 packed files begin with `10 xx xx 00 00 42 54 58 30`, so the
container header sits in the file's first 22 bytes, in the clear.

### What changed, and why it is not a guess

- The texture head check (`DqixStructureCheck.Check` for the texture family) now reads the payload
  header inside the wrapper: the magic at 5, the size word at 14 that must equal the wrapper size, the
  header size at 18 and the section count at 20. A file whose first group is compressed keeps the
  plain wrapper verdict, because its header is not visible in the head.
- The exporter decompresses with `DqixLzDecompressor`, then reads the same `BTX0` the plain files
  carry. Decompression is exact, so no pixel is approximated.
- No hash constant and no file name is involved. The rule is the file's own header.

The window's texture panel is not part of this branch and does not decompress yet; it still shows a
packed file as packed.

## Model family: the full run, 2026-12-11

Every `.nsbmd` file in the population (13,114) went through `DqixGltfExport.Export` with the model
options pointed at the prepared workspace, so a material's texels resolve through the same bank
library the window uses. The run is read-only on the workspace and writes one folder per model.

| | Count |
| --- | --- |
| Models in the population | 13,114 |
| Accepted and exported | **13,108** |
| of those, with a mesh | **12,948** |
| of those, node-only (the file declares no shape) | **160** |
| Refused | **6** |
| Packed in LZ10 and unpacked first | 4,321 files |
| With a texture image | **9,679** |
| PNG images written | **41,684** |
| With a skeleton and skin weights | **12,948** |
| With animation | **0** |

Export format: glTF 2.0 plus its binary buffer, and one PNG per bound image in `images/`.

### Defect 1, fixed: the scaled bone skin, 8,738 files

The first run of this family accepted 4,210 of 13,114. 8,738 files were refused with `Shape 0 has no
usable skin blend, so JOINTS_0 cannot be written.` The files were not broken. The exporter was.

**The byte proof, on three of the 8,738 files.** `ev_i_star.nsbmd` (15,780 bytes) has a sound header:
`42 4d 44 30`, size `a4 3d 00 00` = 15,780 = the file length, header size 16, two sections, `MDL0` at
24 and `TEX0` at 9,104. Inside `MDL0`, the model 0 record starts at 72:

| Field | Offset | Value |
| --- | --- | --- |
| model size | 72 | 9,032, and 72 + 9,032 = 9,104, the `TEX0` start |
| render command (SBC) offset | 76 | 560, so the script starts at 632 |
| inverse bind offset | 88 | 9,032 (none: this model has no inverse bind matrix) |
| up scale | 100 | 16,384, and 16,384 / 4096 = **4.0** |
| down scale | 104 | 1,024, and 1,024 / 4096 = **0.25** |
| declared vertices | 108 | 522 |
| nodes / materials / shapes | 95 / 96 / 97 | 13 / 11 / 13 |

The render script at 632, walked byte by byte with the reader's own rules:

| Offset | Bytes | Command | Result |
| --- | --- | --- | --- |
| 632 | `26 00 00 00 00` | 0x26: bone 0, parent 0, store slot 0 | current = bone 0 |
| 637 | `06 01 00 00` | 0x06: bone 1, parent 0 | current = bone 1 |
| 646 | `0b` | 0x0b: scale by up | current = **bone 1 x 4.0** |
| 647 | `04` `05` | 0x04: material 4, 0x05: draw shape 0 | skin record: mesh 0, expression bone 1 x 4 |
| 651 | `2b` | 0x2b: scale by down | current = bone 1 x 4 x 0.25 |
| 652 | `66 02 00 00 01` | bone 2, parent 0, store slot 1 | current = bone 2 |
| 663 | `0b` | scale by up | bone 2 x 4.0 |
| 666 | `05 02` | draw shape 2 | skin record: mesh 2, bone 2 x 4 |
| 670 | `05 01` | draw shape 1 | skin record: mesh 1, bone 2 x 4 |

So the 13 skins are real, and the binding is a **single bone with a scale**, not a blend. The format
has no per-vertex weight table for this case: one bone holds every vertex of the shape, so its weight
is 1.0. The arithmetic closes: the model declares 522 vertices and the export writes 522 vertices
over 13 primitives, each with one `JOINTS_0` element per vertex - 522 weight entries in total.

The same shape on the other two files checked:

| File | Bytes | Nodes / shapes | up / down | First skin, as the reader resolves it |
| --- | --- | --- | --- | --- |
| `ev_i_star.nsbmd` | 15,780 | 13 / 13 | 16,384 / 1,024 | bone 1 x 4.0 |
| `ev001_kenhikari.nsbmd` | 8,688 | 14 / 13 | 8,192 / 2,048 | bone 1 x 2.0 |
| `ev004_claw.nsbmd` | 14,212 | 19 / 18 | 32,768 / 512 | bone 2 x 8.0 |

**The defect.** The exporter's `Collect` turned a skin expression into joint/weight pairs. It knew a
bone and it knew a blend, and it let a **scaled** bone fall through as "no weights". The reader had
resolved the expression correctly all along (`DqixSkinScaled` around `DqixSkinBone`).

**The fix, from the bytes only.** A scaled bone is still that bone: the scale shapes its matrix, not
its identity, so the joint and its whole weight pass through. `Collect` now unwraps
`DqixSkinScaled` and recurses. No name, no hash, no guess.

This raised the accepted count from 4,210 to 12,948 mesh-bearing models.

### Defect 2, fixed: the empty model exports its node tree, 160 files

160 models declare nodes and no shape. `ev004_stone2.nsbmd`, 252 bytes: `BMD0`, size `fc 00 00 00`
= 252 = the file length, header 16, one section `MDL0` at 20 with length 232, and 20 + 232 = 252. The
reader returns 1 node and 0 shapes.

The exporter refused them. It now writes the node tree and no mesh, and says so in both places:

- in the glTF, at `asset.extras`: `{"meshless":true,"note":"This model holds no mesh; the file exports its node tree only."}`, with `"meshes":[]` and `"skins":[]`;
- in the CSV, a `meshless` column set to 1, and the summary line splits `with a mesh` from `meshless`.

No mesh is invented, and these 160 files are counted apart from the 12,948 that hold one.

### Named refusal, kept: the pairing dictionary with 0 entries, 6 files

`s203s.nsbmd`, 592 bytes: `BMD0`, size `50 02 00 00` = 592 = the file length, one section `MDL0` at 20
with length 572, and 20 + 572 = 592. The pairing dictionary inside `MDL0` starts at 280 and its count
word there is 0. The reader treats a zero count as a broken table and refuses the model.

The owner kept this as a named refusal and rejected a limit in its place: the six files stay refused,
by path with their cause, until someone proves a reading that binds them. No reader change was made.
The six files, with the evidence read from each one:

| File | Bytes | Dictionary offset | The 16 bytes at that offset | Count byte |
| --- | --- | --- | --- | --- |
| `a002149/files/s203s.nsbmd` | 592 | 280 | `00 00 10 00 08 00 0c 00 7f 00 00 00 04 00 04 00` | 0 |
| `a002151/files/s204s.nsbmd` | 532 | 280 | `00 00 10 00 08 00 0c 00 7f 00 00 00 04 00 04 00` | 0 |
| `a005656/files/F26M9900.nsbmd` | 323, packed | 244 in the LZ10 unpack (468 bytes) | `00 00 10 00 08 00 0c 00 7f 00 00 00 04 00 04 00` | 0 |
| `a030328/decoded.nsbmd` | 468 | 244 | `00 00 10 00 08 00 0c 00 7f 00 00 00 04 00 04 00` | 0 |
| `a005708/files/F54M9999.nsbmd` | 371, packed | 300 in the LZ10 unpack (524 bytes) | `00 00 10 00 08 00 0c 00 7f 00 00 00 04 00 04 00` | 0 |
| `a030773/decoded.nsbmd` | 524 | 300 | `00 00 10 00 08 00 0c 00 7f 00 00 00 04 00 04 00` | 0 |

All six carry the same stub there. The reader reads the count as the byte after the first
(`U8(b, at + 1)`), and it is 0 in all six. Just before the stub sits a material name table
(`Scene_Material`, `..._2`), so this is the inverted texture/palette-to-material dictionary of a file
that names its material list and then declares no pairs. All six are small placeholder battle and
scene models; the two packed files and the two decoded ones are the same content at two locations.

A model that declares no material pair still cannot say which texture belongs to which material, so
an export would carry a mesh with no material and no image. The refusal stands and is named here file
by file, so the refused column can never be empty and no file is called a limit.

### Texture binding, from the game's own rule: 4,082 to 9,679 models

The export read a model without its texture set, so only a model that carries its own `TEX0` had
images. It now reads the model through the same entry point the viewer uses. The rule is written down
in `docs/specs/model-texture-binding.md`: the model's own `TEX0` first, then a bank in the same archive
folder, then the one bank in the workspace that carries the exact 16-byte name. A name that two banks
carry is ambiguous and stays unbound, unless the carriers hold the same decoded texels: that is one
image under several paths and binds. Only the named textures are attached.

| Reading | Before | Now |
| --- | --- | --- |
| Models with a texture image | 4,082 | **9,679** of 12,948 |
| PNG images written | 9,162 | **41,684** |
| Models that lost an image | - | **0** |
| Texture names refused as ambiguous | not counted | 5,181 of 11,019 |
| Models with a texture image, after the copy rule | 9,679 | **10,988** of 12,948 |

2,456 models carry fewer images than a whole-bank attach gave them. Those extra images came from a
bank that was chosen for other names, so no rule picked them. No model lost a texture it had, and no
model gained one from an ambiguous name.

### Area load records: 7,936 to 9,679 models

A placed model has a record in its area's model dictionary, and that record is the game's own word on
which bank the model may use. `DqixZoneBankIndex` reads every `.ambl` / `.amdj` pair of the prepared
build and binds a model only when the record leaves exactly one candidate bank: the mask names one
stored bank, or the record names none and the area stores exactly one bank. Two or more candidates stay
refused with the count. The chains, with offsets and the printed run, are in
`docs/specs/model-texture-binding.md`.

| Reading | Before | After |
| --- | --- | --- |
| Areas read (of 681 `.ambl`, 16 without an `.amdj`) | - | **665** pairs, 4,037 model records |
| Records that leave one candidate bank | - | 3,336 (826 by mask, 2,510 by the area's single bank) |
| Models with a texture image | 7,936 | **9,679** |
| PNG images written | 24,514 | **41,684** |
| Models that gained an image | - | **2,823**, all of them with an area record |
| Models that lost an image | - | **0** |

The gain is real because the names in play are ambiguous across the workspace: `B01M05N1` names
`f03sky01` and `f03sta01`, both carried by two or more banks, so the name rule refused them; the area
stores one bank, `B01M05T1`, and both texels decode from it.

Of the 3,429 models that still had no image before the copy rule, 160 declare no material record at all
(node trees with no mesh), and 3,269 declare materials whose texture names are only ambiguous: 14,552
distinct names sit in two or more workspace banks, 24 in none, and 0 in exactly one. Their area record
does not settle a bank, so they stay refused until the two-bank loader is decompiled.

### The 3,269 by reason, one reason per model

A read-only pass over the prepared build with the product entry point (`DqixNsbmd.ReadWithTextures`),
so every count is the shipped rule: 13,162 `.nsbmd` files, 6 refused (the pairing-dictionary stubs),
160 node trees, 12,996 mesh-bearing, 9,727 with an image before the fix below.

| Reason | Models |
| --- | --- |
| No texture name in the material record | **0** of the 3,269; the 160 files with no material record are node trees with no mesh |
| A name that resolves to no texture in the ROM | **24** |
| A texture that exists but no UV set in the mesh | **0**; every shape of every mesh-bearing model carries a UV set |
| A name carried by two banks and no rule picks one | **3,245** |
| Sum | **3,269** |

Inside the last row, 204 models name only textures whose copies in the workspace are identical, and 3,041
name at least one texture whose carriers hold different pixels.

### The copy rule: 1,309 models gained an image

`DqixNsbtxLibrary` compared paths, so a bank stored twice (a packed copy beside its decoded copy) made
the name ambiguous even though both paths hold the same picture. It now compares the format, size and
decoded RGBA of the texture and binds when every carrier agrees; carriers that disagree still bind
nothing, and the first path in ordinal order is read so a run repeats.

| Reading | Before | After |
| --- | --- | --- |
| Models with a texture image | 9,727 | **11,036** of 12,996 mesh-bearing |
| Models that gained an image | - | **1,309** (204 of them now fully textured) |
| Models that lost an image | - | **0** |
| Mesh-bearing models still untextured | 3,269 | **1,960** (24 with no bank, 1,936 in two banks), then **1,633** after the load order below |

### The bank load order: another 327 models

The game's choice between two stored banks was found in the byte-matched decompilation
(`ZevyaDev/dqix-decomp`, `decomp-matching`): `FinishZoneAMBLLoad_02014108` loads every `.nsbtx` member of
the area archive in NARC index order through `LoadZoneTextureSet_0201445c`, that function puts each bank
at the **front** of the zone chain (`firstModel_418_`), and `func_02014d80` links textures from the chain
head first, where `Nitro3D_AttachTextureImage` never replaces a name an earlier bank supplied. So the
later-loaded bank wins, and the BMDJ mask only picks the model used to retarget animations.

The rule is in `DqixZoneBankIndex`: each area keeps its `.nsbtx` members in archive index order, and a
model binds from those banks last-loaded first. VIS-01 later made that the only selector for every
model; the section after container membership records it.

| Reading | Before | After |
| --- | --- | --- |
| Models with a texture image | 11,036 | **11,363** of 12,996 mesh-bearing |
| Models that gained an image | - | **327** |
| Models that lost an image | - | **0** |
| Mesh-bearing models still untextured | 1,960 | **1,633** (24 with no bank, 1,608 with no placement record, 1 other) |

The 1,608 that remain are not a rule that is missing: no `.ambl`/`.amdj` pair in the build declares them,
so the zone chain never receives them and the load order has nothing to order.

### Container membership: another 1,464 models

Those 1,608 are **members of an area's `.amdj`**; the dictionary holds no record for them, but the
archive stores the file, so the container names the area with no ranking. `DqixZoneBankIndex` now
records the area of every `.nsbmd` member (by file stem, or by the name inside the BMD0 for prepared
`decoded.nsbmd` copies) and binds from that area's banks in the same proved order. A label held by two
area archives is refused, not ranked.

A second pass also reads the `*.amdj` variants that have no same-stem `.ambl` (`O00a`, `O00b`, `O01a`,
`O01b`), taking the shared companion that `ResolveAmblPath` accepts only when its BMBL `0x65` group
names the variant.

| Reading | Before | After |
| --- | --- | --- |
| Models with a texture image | 11,363 | **12,827** of 12,996 mesh-bearing |
| Models that gained an image | - | **1,464** |
| Models that lost an image | - | **0** |
| Mesh-bearing models still untextured | 1,633 | **169** (145 name in two banks, 24 name in no bank) |

What would settle the 169: a bank that carries the name (for the 24), a record that names a bank, or a
zone archive that stores them (for the 49 hair files, which are closed as **no zone in this build**). The
build holds none of the three, so they stay open with the reason counted.

### VIS-01: the chain selects for every model, the mask only retargets

`Attach` still consulted the BMDJ `0x6c` mask first. The loader does not: `func_02014d80` matches the mask
against a chain node to retarget animations, and textures come from the loop over every chain node.
`Attach` now resolves the area (placement record or archive membership), walks that area's banks
last-loaded first, stops for a name at the first bank that carries it, and keeps the model's own `TEX0`
first. `RetargetFor` exposes the record's bank for animation only.

| Reading | Before | After |
| --- | --- | --- |
| Models with a texture image | 12,827 | **12,915** of 12,996 mesh-bearing |
| Models that gained an image | - | **88** |
| Models that gained more images and already had one | - | 98 files |
| Models that lost an image or lost a texture | - | **0** |
| Mesh-bearing models still untextured | 169 | **81** (57 name in two banks, 24 name in no bank) |

Row by row against the membership census: 88 gained, 0 lost, 0 decreased. The extra images come from banks
later in the chain that the record's bank did not carry. The four scene variants read the shared
`O00.ambl`/`O01.ambl` through the AMBL path the scan recorded, not `area + ".ambl"`.

The 24 names did not change: `b03m05win02`, `d08m03gds06`, `f01sta01`, `m12m01gds31`, `r01m07lgt07`,
`s04m00dor01`, `t60stn07`, `x04m09eye01` and `x04m09eye02`. No `.nsbtx` in the build carries one, the raw
USA ROM holds none of the strings, and the only other container that holds one is another model
(`R02M0300`, its own `TEX0`). A model may not borrow another model's embedded texture, so these stay open
with the reason counted.
### Animation clips: first inventory, 2026-12-11

Step one of the animation directive (inspect, then play back, then export, then material, texture and
cell animation) is a read-only pass over every `.nsbca` file in the prepared build, with the parser that
already poses them. Each row records the clip name, its frame count, its track count and how many tracks
carry sampled keys.

| Reading | Count |
| --- | --- |
| `.nsbca` files in the workspace | 10,631 |
| Read without error | **10,631**, 0 refused |
| Clips (one per file) | **10,631** |
| Distinct clips by name, frames and tracks | **6,001** (the workspace holds packed and decoded copies) |
| Total frames | 356,466 (1 to 1,801; median 13) |
| Tracks | 155,333, of which 135,360 carry sampled keys |
| Clips with no track | 0 |

The posed export measured the wrong thing: it read the clip-wide maximum, then copied only the joint
fields, so a moving model printed "max vertex motion 0 unit(s)" and a frame-0 export printed motion it
does not have. It now measures the exported frame against frame 0. For `ev004_claw` on its model: frame 0
gives 0 joint and 0 vertex motion, frame 20 the same (the frame-0 and frame-20 OBJ vertices are identical),
frame 44 gives 10.048 units of joint motion and 261.077 of vertex motion, and frame 87 gives 13.747 and
340.288. The frame rate is still an assumption.

A three-frame capture through the panel's own sampler and rasterizer, in one run, labelled
**preview-only** (no window was opened; the window proof is the master's headless SelfCheck):

| Frame | Joints | Vertices | Triangles | Joint motion | Vertex motion | Most moved shape |
| --- | --- | --- | --- | --- | --- | --- |
| 0 | 19 | 576 | 432 | 0 | 0 | - |
| 44 | 19 | 576 | 432 | 10.048 | 261.077 | `polygon2` |
| 87 | 19 | 576 | 432 | 13.747 | 340.288 | `polygon2` |

The frame-87 capture shows the claws fanned out with two curved ribbons on the right, not the frame-0
line-up, so the drawn pose follows the sampled numbers.

The BTP0 reader on the two retail samples Agent 01 measured:

| File | Bytes | Patterns | Name | Frames | Tracks | Keys | Textures |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `stand.nsbtp` | 292 | 1 | `stand` | 18 | 1 | 18 | 3: `r01m01fir01`, `r01m01fir02`, `r01m01fir03` |
| `eb0420.nsbtp` | 220 | 1 | `eb0420` | 9 | 1 | 8 | 2: `eb0420_21`, `eb0420_22` |

Two independent reads, side by side. `eb0420.nsbtp` is a **proof**: the two readings were measured by
different code on the same retail file and agree.

| File | Reading | Bytes | Frames | Channels / tracks | Keys | Textures |
| --- | --- | --- | --- | --- | --- | --- |
| `eb0420.nsbtp` | Agent 01 (nsbtp spec) | 220 | **9** | 2 channels, target `para_obj2` | - | `eb0420_21`, `eb0420_22` |
| `eb0420.nsbtp` | this branch (BTP0 reader) | 220 | **9** | 1 track | 8 | `eb0420_21`, `eb0420_22` |
| `stand.nsbtp` | Agent 01 (nsbtp spec) | 292 | not recorded | `BTP0` / `PAT0` stamps recorded | - | - |
| `stand.nsbtp` | this branch (BTP0 reader) | 292 | **18** | 1 track | 18 | `r01m01fir01` to `r01m01fir03` |

`stand.nsbtp` is a **single read** today: its frames and textures are ours alone until someone confirms them.

Material and texture animation, read on the two families:

| File | Family | Bytes | Tracks | Frames | Channels | Changing channels | First value |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `stand.nsbma` | BMA0 (colour) | 152 | 1 (`Material24`) | 18 | 5 | 1 | 32767 (alpha full) |
| `ev004_claw.nsbta` | BTA0 (UV) | 4,628 | 18 (`Material388` onward) | 88 | 5 | 1 | 4096 (scale 1.0) |
| `ev004_claw.nsbma` | BMA0 (colour) | 2,396 | 18 | 88 | 5 | 1 | 32767 (alpha full) |

The tracks parse. `DqixModelMaterialAnimation` samples them per frame under the owner's rule: a pattern
track selects a texture name (a sampling choice, no texel change), and a UV track reports its values but
applies nothing while the wrap mode is unknown.

| Sample | Frames 0 to 8 | Result |
| --- | --- | --- |
| `eb0420.nsbtp`, material `para_obj2` | `eb0420_21`, `eb0420_21`, `eb0420_22`, `eb0420_21`, `eb0420_22`, `eb0420_21`, `eb0420_22`, `eb0420_21`, `eb0420_22` | a texture name is selected every frame |
| `ev004_claw.nsbta`, `Material388` | uScale 4096, vScale 2048, uOffset 268435456, vOffset 0 at frames 0, 44 and 87 | values do not change in this track, and nothing is applied: the wrap mode is not decoded, so the line says the transform needs a wrap rule |

The UV channel read, corrected. The 268,435,456 was channel 2, which is the rotation word and not an
offset: my map put it in the offset slot. The channels are now 0 scale S, 1 scale T, 2 rotation, 3
translate S, 4 translate T. A value is only called a flag when it is positive and at or above 0x10000000,
because a negative fixed-point value also has its top bits set — that mistake hid the real translation.

`ev004_claw.nsbta` `Material388`, 88 frames: scale S 4096 (1.0) throughout, scale T 2048 (0.5)
throughout, translate S 0 throughout, translate T changes in 69 of 88 frames (frame 0 = 0, frame 44 =
-1365, frame 87 = -4096, that is -1.0), and the rotation word stays a flag, so rotation is reported
unknown. The track moves; nothing is applied, and the line still says the transform needs a wrap rule.

The whole NSBTA set, read with the corrected map:

| Files | Tracks | Constant tracks | Varying tracks | Channels carrying a flag word |
| --- | --- | --- | --- | --- |
| 2,555 | 6,599 | **0** | **6,599** | 6,089 |

Every track in the corpus moves, so the constant reading of the first sample was the reader's channel map,
not the file. Owner's note: the earlier figure of 695 tracks does not match this count of 6,599 tracks over
2,555 files; the two counts cover different things and should be reconciled.

A textured capture of the model, preview-only. `eb0420.gltf` carries 4 vertices and 2 triangles, so the
figure is a narrow band: the projected quad. Each picture uses the texture the pattern names, sampled by
nearest texel at the rest UVs; no UV transform is applied.

| Frame | Pattern texture | Shaded pixels | Picture |
| --- | --- | --- | --- |
| 0 | `eb0420_21` | 1,778 | `frame0_eb0420_21.png` |
| 2 | `eb0420_22` | 2,260 | `frame2_eb0420_22.png` |
| 3 (extra) | `eb0420_21` | 1,778 | `frame3_eb0420_21.png` |
| 4 | `eb0420_22` | 2,260 | `frame4_eb0420_22.png` |

One attach path. `DqixModelPatternAttach.Attach` builds the pattern clip, its tracks and its keys from the
BTP0 read, and both the panel loader and the headless capture call it. The panel's loader does more than
attach, and that stays in the panel: it decodes each frame texture from the native archive into the pending
cache, hashes that PNG, and computes the per-key UV from the resolved native transform. The headless run
passes a resolver that maps a texture name to an extracted PNG and leaves `Path` null when the PNG is absent.

Headless run through that single path, `eb0420`, 9 frames: frame 0 selects `eb0420_21` and draws 2,141
pixels, frame 2 selects `eb0420_22` and draws 2,920, frame 3 returns to `eb0420_21` with 2,141, and frame 4
selects `eb0420_22` with 2,920. The alternation matches the harness run exactly; the pixel counts differ
because the product camera is the panel's perspective orbit camera and the harness drew orthographically
with a flat background.

The product path already carries this: `DqixModelPreview` calls `DqixModelSkin.ApplyMaterialAnimation` and then
`DqixModelRasterizer.Render` for every frame it draws, so the panel swaps the texture at the frame the
pattern names. `DqixModelMaterialCapture.Render` adds one headless entry point with those same two calls, so
a capture no longer needs a second rasterizer of its own.

Frames 0 and 2 look different in the pictures: frame 0 is a pale cream band, frame 2 a mottled gold band.
The names in the table, the colours in the pictures and the frame table agree. Frames 2 and 4 share a
texture by the pattern's own data, so the extra frame 3 is included to show the switch back to `eb0420_21`.

Track counts, with roots, so the two figures stop disagreeing:

The wide walk is 2,555 NSBTA files and 6,599 tracks, over every `.nsbta` in the workspace. The earlier
file-level count of 695 is superseded: it covered only the files outside archives, and it is not carried as
a row here.

The rotation word is decoded, not unknown. SRT0 packs sin in the low 16 bits and cos in the high 16 bits
at 4096 = 1.0, the same decode the product rasterizer already uses. The 0x10000000 word is sin 0 and cos
1.0, that is no rotation, so it is a value and not a flag. Over the corpus, 0 of 6,599 tracks rotate at
their first frame and 0 change their rotation over their frames: every retail NSBTA sample here is
unrotated. No rotated material is claimed, because no rotated sample exists in these files.

One limit is recorded here rather than hidden: the off-screen renderer used for captures
(`DqixModelPoseActions.RenderBitmap`) draws every shape as a flat colour, so a texture or UV change cannot
show in a picture from it. The picture proof needs the textured panel path, which is the next step.

One rendered pose was checked by looking at it: `ev004_claw` (19 shapes, 88 frames) drawn at frames 0,
20, 44 and 87. The shapes are separate claw ribbons, not one body, and they move between the frames. The
frame rate is still an assumption and no claim here depends on it.

### What the export gives, per family reading

| Reading | Count | What it means |
| --- | --- | --- |
| Exports with textures | **9,679** | At least one image was written and at least one mesh binds it; the rule is `docs/specs/model-texture-binding.md` |
| Exports with a skeleton and skin weights | **12,948** | One skin, a joint list and `JOINTS_0` on every primitive |
| Exports with animation | **0** | The exporter writes the rest pose; a clip needs a separate `.nsbca`, and no clip sits beside these files |

Five files opened and checked by reading the glTF JSON and its buffer back:

| File | glTF | Nodes | Meshes | Skin | Joints | Primitives with `JOINTS_0` | Images | Meshless |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `ev_i_star.nsbmd` | 2.0 | 26 | 13 | 1 | 13 | 13 of 13 | 6 | no |
| `ev004_claw.nsbmd` | 2.0 | 37 | 18 | 1 | 19 | 18 of 18 | 1 | no |
| `T00GDS01.nsbmd` | 2.0 | 3 | 2 | 1 | 1 | 2 of 2 | 2 | no |
| `B01M11T1.nsbmd` | 2.0 | 36 | 32 | 1 | 4 | 32 of 32 | 1 | no |
| `ev004_stone2.nsbmd` | 2.0 | 1 | 0 | 0 | 0 | 0 of 0 | 1 | **yes** |

All five parse as glTF 2.0, and each buffer file exists with the byte count the JSON declares. Two of
them (`B01M11T1`, `ev004_stone2`) are packed models or meshless, so both new paths are in this set.

No Blender import was run. That is a later check on the owner's machine.

### Files changed for this family

| File | Owner | Change |
| --- | --- | --- |
| `DqixAllFilesBrowser.cs` | shared; the master owns the merge | the model family proof line and the packed-header rule |
| `DqixModelResources.cs` | shared | `Collect` unwraps `DqixSkinScaled`; a shape-less model exports node-only; `Result.Meshless`; the `asset.extras` note |
| `src/DqixDesktop/DqixModelResources.cs` | shared | the same change, kept in step with the copy the tests compile |
| `docs/specs/model-texture-binding.md` | this branch | the texture rule, the area-record rule, its game evidence, the reproducible cases and the refusal limits |
| `DqixModelResources.cs`, `src/DqixDesktop/DqixModelResources.cs` | shared | `DqixZoneBankIndex`: the area-record bank rule, cached per workspace root |
| `CompileAll2.ps1` | this branch | compiles `DqixAreaModelManifest.cs`, which the zone index needs |


## Unidentified remainders

297 files have no family, and every one is a `.bin`. They are listed one row each, with signature and
exact length, in `unidentified-2026-12-11.md`. 251 of them carry four zero bytes and are 16 bytes long
(overlay stubs and empty export placeholders); 4 are 20 bytes with signature `0x05500990`; the rest are
overlay modules and a few tables. The research chat owns that list; this branch does not research it.

## Method

1. The population is `UNPACKED/`, `TEXTURE_EXPORT/`, `TEXTURE_2D/`, `TEXTURE_LIBRARY/`,
   `SYMBOL_LIBRARY_ROM/`, `TEXTURE_METADATA/`, `TEXTURE_CONTEXT/`, `FONT_MASK_LIBRARY/`, minus this
   tool's own output and minus source-control leftovers. `DqixCatalogPopulation` holds the rule in one
   place, version 4.
2. The family comes from `DqixResourceCatalog.FamilyOf(path, head, length)`. Content beats the name.
3. Each file's own reader or container check runs. Cell and cell-animation go to `DqixNitroResource`,
   text goes to `DqixTextTable`, everything else keeps the head-level check.
4. The settlement pass reads the family totals first, then grades each file. A per-file preview or
   export claim needs a proof count that covers the family total.
5. Every figure is counted once. `Unreconciled()` fails the run when a column does not add up.

## Exact commands

```powershell
# Build the app
"C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe" build src/DqixDesktop/DqixDesktop.csproj -c Release -p:OutDir="%TEMP%\v1-02\bin\"

# One read-only pass over the prepared workspace (nothing is written into it)
%TEMP%\v1-02\probeout\dqixcover.exe "C:/Users/johnn/Desktop/dqix-ws-nops2" "%TEMP%\v1-02\capability5.csv"
```

The harness registers the code pages before it reads anything. Without that line a Shift-JIS table
throws `NotSupportedException`, because the app registers the provider in `Program.cs` at startup and a
plain console host does not.

## What this page does not claim

- It does not claim a family is complete, with two exceptions: sprite holds 1,526 of 1,526 and texture
  holds 2,226 of 2,226 on preview and on export. Every other family has a proof smaller than its total,
  and the table says so per family.
- It does not claim `partially supported` is a failure. It means the reader exists and the proof is
  smaller than the family; the count is in the reason.
- It does not claim the 474 refused packages are broken. They are packed with a container this tool does
  not open.
- It does not claim a reader exists for collision or for `SSAR`. Neither is in this tree, and no family
  line names a class for them.

## Model family: VIS-02, VIS-03 and VIS-07, 2026-12-11

Fresh export of the 13,114-model population with the owner's fallback rule in place. The CSV and its
per-material table are written into the worktree's ignored `untexprobe/` folder:
`model-run-2026-12-11.csv` and `model-run-2026-12-11.csv.materials.csv`.

| Reading | Before | After |
| --- | --- | --- |
| Models with an image (12,996 mesh-bearing) | 12,915 | **12,900** |
| Open models, one counted reason each | 81 | **97** |
| Exported models with an image (13,108 accepted) | 9,679 | **12,851** |
| Material rows textured | - | **83,169 of 83,749** |
| Models fully textured | - | **12,597** |
| Models partly textured | - | **254** |
| Models with no textured material | - | **97** |
| Census wall time, cache off vs on | - | **238 s vs 178 s** |

- **`unique-name fallback`.** The build-wide name search now runs only when no proved zone chain exists,
  only for a name that exactly one texture carries, and every texture it binds is stamped with that
  label. It never overrides an attached texture. 159 materials come from it.
- **The 97.** 24 name 9 textures that no bank carries (ROM scan 0 hits; only 13 model files hold them, in
  their own `TEX0`), 24 are in an area whose banks carry none of their names, 49 have no zone in this
  build, and 10 of those name a picture that two banks hold identically and are refused as not unique.
- **13,114 against 13,162.** 48 files are preview-cache copies under `VIEWER_USER_DATA/model-cache`; 6
  models are the pairing-dictionary stubs and 160 are node trees with no mesh.
- **Blender 5.3.1** imported five exports with counts that match the glTF exactly, including the one
  animated clip.

## Named reader limits (Phase 0, 2026-12-12)

A family claim is only as good as the rows the reader accepts. Where the reader refuses a real
resource, the refusal is written here in plain words, and those rows stay in `failed`.

### Wide version-4 sprites without the layout approval record

- Reader sentence: `Wide version-4 sprite selectors >=5 require exact-source caller layout approval.`
- What it means: a wide version-4 sprite uses a selector layout that the reader accepts only when
  the caller also holds the approval record for that exact source file. In the window the record
  arrives with the sprite. In the headless export path 12 of the 1,381 catalog rows arrived
  without it, so the export refused them instead of guessing.
- Count on the export path: 1,369 sprites exported (4,411 PNG files), 12 refused, sum 1,381 of
  1,381. Exit code compared, rule 13.
- Status: not a pass. The sprite family cannot be called export-complete until the approval record
  travels with every catalog row.
- Evidence: `docs/workbench/phase0-a2-2026-12-12.md`, section 3.

## Reconciliation with evidence, 2026-12-13

Start commit `b43e093b72b8510599ab320550e076ad2f6489fa`, branch `phase0/a2-reconcile`. ROM
`a5bbe96f…599b32` (YDQE, USA, En/Fr/Es, 268,435,456 bytes). Two populations are used and never mixed:
the **catalog** (`TEXTURE_EXPORT/files.csv`, 77,359 rows, 77,075 after the 284 `.svn` rows) and the
**census** (`tests/census` v4, 70,211 occurrences = 7,516 FAT files + 62,695 members, 54,463 unique
contents). Every figure below names which one it counts.

Machine-readable: `resource-coverage-by-family.csv` (24 rows), `resource-coverage.csv` (24 status
rows), `resource-coverage-summary.json`, `resource-failures.csv` (1,755 named rows at that reconciliation; 1,769 rows in the current file after later additions),
`resource-regressions.csv` (10 rows).

### 1. Textures: 9,440 and 15,961 are both generated PNG counts

| Number | What it counts | Source |
| --- | --- | --- |
| 15,961 | generated PNGs, one per asset row, each with its own pixel hash | `TEXTURE_LIBRARY/assets.csv` of `b-1d73e6bb6acf` |
| 9,440 | the part of those PNGs that is **not** a bank texture: 9,264 `sprite-part` + 176 `native-tile-sheet` | the `Kind` column of the same file |
| 6,521 | the rest: `nitro-texture`, one image per `.nsbtx` bank entry | the same |
| 20,954 | occurrences: one row per place an image is used | `occurrences.csv` |
| 4,749 | distinct source paths that provide them, one per container or member | distinct `SourcePath` in `assets.csv` |
| 5,626 | unique source contents | distinct `SourceSHA256` in `occurrences.csv` |

The join is `assets.csv.ImagePath → SourceTexture → Source → SourceSHA256`; `occurrences.csv` carries
the same `Source` key, so every PNG maps to one container and one member. 9,440 + 6,521 = 15,961
exactly, so the two numbers are a split of one population, not two populations. Neither is a count of
ROM files: the ROM holds 2,226 `.nsbtx` banks plus the containers that carry the sprite parts.

### 2. BCFG: the 1,009 does not exist at head

`.bcfg` at head: **3,718 occurrences, 2,038 unique contents**, every one a container member (3,585 in
`.chr`/`.gp2`/`.cchr`, 133 in `.pac`). Both readable builds write **3,718 rows and 3,718 files**.
So no `.bcfg` is absent at head, and the three causes the owner named resolve as:

- never written: **0** at head; the 1,009 was the reused stage of `b-251d452f2153` (12,893 rows against
  13,902 the current code writes);
- written under another name: **0**; every row's `Source` names its container and member, and the file on disk carries that member's name;
- the reader never asked: **0**; the texture export asks for every `.bcfg` member.

The 1,009 cannot be named: that build is no longer on disk. Recorded as `R-006` in
`resource-regressions.csv` with state BLOCKED, not explained away.

### 3. Models: three counts, three rules

| Count | Value | Rule |
| --- | --- | --- |
| Physical files | **8,784** | distinct model files whose bytes are a model container, after the 5 `.svn-base` rows are withdrawn |
| Occurrences | **8,787** | census rows whose family is `model`, i.e. every path and member where model bytes appear |
| Asset contexts | **13,105** | catalog rows whose family is `model`, i.e. every place the inventory names a model, including `.pac` member names and compressed copies |

8,787 − 8,784 = 3: three model contents appear at two paths each. 13,105 − 8,787 = 4,318: catalog
rows that name a model inside a container whose member the census reaches by a different path, plus
the 4,321 packed copies the model exporter names as their own outcome. The export line is
8,629 exported + 155 read with no shapes + 4,321 packed copies = 13,105, 0 failed.

### 4. Sprites: 78 were never offered, 12 were refused, and they do not overlap

| Set | Count | Status | Reason |
| --- | --- | --- | --- |
| `.spr` occurrences inside a `.gp2` container | **78** | UNTESTED | the sprite row list does not include a `.spr` held in a `.gp2`; the run never saw them |
| wide version-4 rows refused by the reader | **12** | FAIL | `Wide version-4 sprite selectors >=5 require exact-source caller layout approval.` |
| exported | 1,369 | PASS | 4,411 PNG files |

1,369 + 12 + 78 = 1,459 catalog rows. The 78 are **not** decoder refusals; calling them that was
wrong. They are the `.spr` occurrences inside `.gp2` containers, and the head offers 18 of them.

**The 60 were proved from their own bytes, 2026-12-13.** Each of the 78 was read at its first 16
bytes: 12 start `01 00 03 00` (sprite version 3) and 48 start `01 00 04 00` (sprite version 4). None
starts `BTX0`, so none is a texture bank. The split is 18 offered (6 version 3, 12 version 4) and 60
not offered (12 version 3, 48 version 4). All 60 carry a `de`, `es`, `fr` or `it` tag in the member
name.

**The cause is a language rule, not a kind rule.** The 2D stage does read them: `sg13_fr.spr` is row
`d0007675` in `TEXTURE_2D/images.csv` with kind `sprite-frame`. The sprite candidate loop then drops
them at `src/DqixDesktop/Preparation/CandidateStage.cs`, the line
`if (!TextLanguageOk(record.Source)) { review.Add(ReviewOf(record, "Non-English or uncertain text
language.")); continue; }`, and `TextLanguageOk` (line 534) accepts only `English` or `Neutral`. So
the kind is right, the sprite page's `Kind == "sprite-part"` filter is right, and no classification
rule is wrong. Admitting the 60 would change the library's English-primary policy, which is a scope
decision, not a defect fix. No code was changed.

Status of the 60 on 2026-12-13: **NOT_APPLICABLE**, excluded by that rule, not a coverage gap. They stay
named in `resource-failures.csv`; the 18 offered are class `SPRITE-GP2-OFFERED`, status PASS, inside the
1,369 exported.

**Ruled 2026-12-14: the English-primary rule no longer drops them.** A non-English sprite part is admitted
unless its bytes are identical to its English member's. The class `SPRITE-GP2-NON-ENGLISH` is gone; the 60
are now `SPRITE-LANGUAGE-DUPLICATE` (11), `SPRITE-LANGUAGE-ADMITTED-WIDE-V4` (37) and
`SPRITE-LANGUAGE-ADMITTED` (12 of the 26, with 14 more outside `.gp2`). Counts and the run are in "The
language ruling, 2026-12-14" at the end of this page. Update 2026-12-16 (v1/24): the 37
`SPRITE-LANGUAGE-ADMITTED-WIDE-V4` rows are now status PASS historical admitted entries with the approval
reference; all 37 hashes are in `DqixSpriteLayoutApproval.ApprovedHashes` and 0 FAIL rows remain in that
class. The figure does not move on the ruling alone. The 12 wide version-4 refusals sit
inside the 1,381 rows the run did read, so they are disjoint from the 78. The 12 cannot be named: the
volume writes no per-row failure file; the contract is `docs/workbench/resource-evidence-contracts.md`.

### 5. `.mes`: 529 occurrences, not 296, all inside two font containers

| Reading | Value |
| --- | --- |
| Occurrences | **529** (528 in `font.gp2`, 1 in `font_lv5.gp2`) |
| Unique contents | **232** |
| Family | 504 `text`, 25 `font` |
| Structure | `unchecked` on all 529 |
| What it fails at | the text reader: `DqixTextTableHead.IsTable` (`DqixAllFilesBrowser.cs:3461`) does not accept the head, so the row is refused as not text |

296 was counted before the container member layer read `font.gp2`; the members were always there.
All 529 are named in `resource-failures.csv` (class `MES`). No layout is claimed for them.

### 6. The derived 71,821 of 75,342 does not hold

No run, CSV or rule in this tree produces either number, and they do not add to any recorded
population (70,211 census occurrences, 77,075 catalog rows). The rule that does hold at head:

- **catalog rule**: a row is structurally covered when a check read its first bytes and the size or
  offset arithmetic closed on its own byte count. 66,609 of 77,075 rows were checked, 64,553 passed,
  2,056 were refused, 10,466 were never checked.
- **census rule** (fresh census measured 2026-12-15, ROM SHA-256
  `a5bbe96f...59b32`, output `C:/Users/johnn/Desktop/v1-acceptance/a2-universal/audit-census/`;
  accepted workspace `.../ws-a2/a5bbe96f69256d97/b-0cf8eb52468f` checked by inventory, 7,521 files
  matched): 37,227 of 70,211 occurrences were checked (29,309 verified, 661 refused, 7,257
  wrapper-only), 32,984 unchecked.

The claim is withdrawn and replaced by those two lines. `resource-coverage-summary.json` records the
withdrawal under `StructureRule.DerivedClaimNotReproduced`.

### Reader defects found, to route

1. **Sprite row list skips `.gp2` members.** 78 `.spr` occurrences are never offered. The list is not
   at head (it lives on `v1/04-shell`), so the fix belongs to whoever owns that branch's sprite scan.
2. **The sprite volume writes no per-row failure file.** The 12 refusals exist only as a count in a
   log line, so they cannot be named. Owner: `Program.cs` (A1).
3. **`.mes` is refused without a named reason.** `DqixAllFilesBrowser.cs:3461`
   (`DqixTextTableHead.IsTable`) returns false and the row falls through to "not text"; the family is
   known (`font.gp2` glyph metrics), so the refusal should say so.
4. **The model page still lists 5 `.svn-base` rows** as model rows (`DqixTextureViewer.cs`, A3).
   The export is not affected.

### The figure to quote, 2026-12-13

**29,307 of 70,211 ROM occurrences (41.7%)** is the current compatibility figure. The rule: one
occurrence counts when the census read its first bytes and its structure check closed on its own byte
count (`ok` or `ok (PAC)`). The family-level reader and preview claim is 64,312 of 70,211 (91.6%) and
is reported apart; it is never added to the per-occurrence figure. What the figure does not cover: a
per-file preview or export proof (the flags come from the family ledger), the members of the 10
refused containers, the 78 `.gp2` sprite occurrences no run has read, the 12 wide version-4 refusals
with no per-row record, the 1,009 `.bcfg` rows that stay BLOCKED, and the 32,984 occurrences whose
structure was never checked. The evidence contracts that would close the last three are in
`docs/workbench/resource-evidence-contracts.md`.

The 26 sprite occurrences that the 2026-12-14 language ruling admits are inside the 32,984 unchecked, so
they cannot enter this numerator before a census run reads them. The rise to expect on that run is **+26,
to 29,333 of 70,211 (41.8%)**, if all 26 check clean. It is not written as a result here, because no census
run has been made for them. The 37 refusals and the 11 duplicates never enter it.

## The language ruling, 2026-12-14

Start commit `70eba04`, branch `phase0/a2-reconcile`, worktree `C:/Users/johnn/Desktop/dqix-wt/a2-reconcile`.
ROM `a5bbe96f…599b32` (YDQE, USA, En/Fr/Es, 268,435,456 bytes). Prepared build
`dqix-proof\ws\a5bbe96f69256d97\b-251d452f2153`. Run: `-Candidates2d` (the 2D half of the candidates stage)
twice on that build, before and after the change. 11,815 rows before, 11,879 after.

The rule the owner set: **admit a non-English sprite part unless its bytes are identical to its English
member's bytes.** It replaces the English-primary test at the four places that carried it, and nowhere
else: the sprite loop in `src/DqixDesktop/Preparation/CandidateStage.cs`, its parity twin
`Get-DqixTextureCandidates.ps1`, the library gate in `src/DqixDesktop/Preparation/LibraryStage.cs` and
`Build-DqixTextureLibrary.ps1`, and the catalog invariant in
`src/DqixDesktop/Preparation/CheckpointStage.cs`. Textures, tile sheets and every other kind keep the
English-or-neutral rule.

### 1. The 60 `.gp2` rows, compared with the English member

One hash comparison per row: the row's SHA-256 against the SHA-256 of `<same stem>_en.spr` in the same
container (census v4).

| Split | Count | Version | Names |
| --- | --- | --- | --- |
| byte-identical to the English member | **11** | 4 | `dqa_02_de`…`dqa_12_de` |
| distinct | **49** | 12 version 3, 37 version 4 | `sg12`–`sg14` × `de/es/fr/it`; `dqa_01`–`dqa_12` other tags |
| no English member to compare with | **0** | — | every one has its `_en` peer |

### 2. The same rule outside `.gp2`

`.spr` files that carry a `de/es/fr/it` tag and sit in another container: **14** rows, all distinct, none
byte-identical. Two are `eq_e_mark_de` and `eq_e_mark_fr` in `spr_eq.pac`; twelve are `bt_combo1`, `bt_combo2`
and `bt_combo_dama` × `de/es/fr/it` in `btarc.nsarc`. The four `bt_combo_dama` names have no English member
at all, so they are their own content by definition. Before this turn they were dropped by the same language
test; the ruling covers them because it is a rule about sprite parts, not about `.gp2`.

### 3. What the run did

| Outcome | Sources | Rows |
| --- | --- | --- |
| admitted and previewed | **26** (12 `sg.gp2`, 2 `spr_eq.pac`, 12 `btarc.nsarc`) | 68 sprite-part rows, 68 PNG files |
| admitted, then refused by the wide version-4 rule | **37** (`dqa_01`–`dqa_12`, other tags) | 74 review rows, two wide parts each |
| byte-identical, kept out and named | **11** | 0 |
| not offered for another reason | **0** | 0 |

Offered, exported, refused, skipped, in sprite sources:

- offered **1,478** (1,454 before the ruling)
- exported and previewed **1,441**
- refused **37**
- skipped **0**
- 1,441 + 37 + 0 = **1,478**

Named before offering, so not in that sum: 11 duplicates by content identity and 79 development copies
(`79 = 77` that the language rule used to drop plus 2 `_en` copies it used to admit).

**One correction the ruling forced.** 12 `.svn` development copies inside `btarc.nsarc` entered the list as
soon as the language rule stopped dropping them, because the `.svn` pattern matched `\.svn\` and the member
separator is ` > `. The pattern now matches both forms, so those 12 stay out and the 2 `_en` copies that the
old rule admitted go out with them. That is why offered is 1,478 and not 1,490: 26 added, 2 removed
(`bt_combo1_en`, `bt_combo2_en`).

**The library gate admits them too, measured.** `Build-DqixTextureLibrary.ps1` on the 11,879-row candidate
set wrote 9,547 assets and 11,863 occurrences, counted `NonEnglishSpriteParts = 68` (the 26 sources hold 68
part rows), and left `LanguageExcluded = 16` for the non-sprite rows that keep the old rule. So the ruling
reaches the browsable library, not only the candidate list.

The owner's target of 1,388 → 1,448 does not match this run and is not used. 1,388 and 1,448 are arithmetic
on a different build; the measured pair for the build named above is 1,454 → 1,478. The 1,381/1,459 pair
belongs to the `v1/04-shell` page run and is unchanged by this turn.

### 4. What the ruling does to the figure

All 74 rows are `unchecked` in census v4, so none of them is inside 29,307. The 26 that now preview are
the only ones that can lift it: **+26, to 29,333 of 70,211 (41.8%)**, once a census run reads them. The 37
refusals are named rows that stay out; the 11 duplicates add no content, so they stay out; the 79
development copies are family `unknown` in the census and were never in the figure.

### 5. What is still open

**Update 2026-12-16 (v1/24): the 37 wide version-4 rows are not refused today.** All 37 hashes are in
`DqixSpriteLayoutApproval.ApprovedHashes` (49 approved hashes cover 60 wide-v4 paths); current sprite
result is 1,526/1,526 pass, 0 refused. In `resource-failures.csv` the 37 rows keep class
`SPRITE-LANGUAGE-ADMITTED-WIDE-V4`, paths and hashes, but are now status PASS historical admitted
entries with that approval reference; 0 FAIL rows remain in the class. The 2026-12-14 queue is closed.

- The 26 admitted rows were previewed on `b-251d452f2153` only. A fresh census run and a full
preparation run on the build of record are still needed before the figure is rewritten.
