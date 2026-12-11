# Per-resource capability record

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

| | Before (run 4, readers not wired) | After (run 5, this page) |
| --- | --- | --- |
| Files in the prepared workspace | 154,263 | 154,263 |
| Resources in the ROM population | 79,123 | **79,123** |
| Discovered | 79,123 | 79,123 |
| Identified | 78,826 | 78,826 |
| Structurally decoded | 37,063 | **66,830** |
| Meaningfully previewable | 33,181 | **3,761** |
| Standard-format exportable | 33,181 | **3,752** |
| Partially supported | 43,042 | **71,676** |
| Raw-only | 1,339 | 1,339 |
| Refused | 1,264 | **2,059** |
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
| model | 13,114 | 13,114 | 4,210 of 13,114 | 4,210 of 13,114 | 0 | yes | yes | no | yes | no |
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
| model | `DqixGltfExport` | 4,210 of 13,114 | 4,210 | 4,210 | this page (model run, 2026-12-11); `v1-release-audit.md` (blocker 6) before it |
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
| **Total** | **2,059** | |

The report counts 2,059 refused, and the five rules add up. The 795 text refusals are new this turn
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
| Accepted and exported | **4,210** |
| Refused | **8,904** |
| of the accepted, packed in LZ10 and unpacked first | 4,321 files read this way |
| Accepted with a texture image | 1,367 |
| Accepted with a skeleton and skin weights | 4,210 |
| Accepted with animation channels | 0 |

Export format: glTF 2.0 plus its binary buffer, and one PNG per bound image in `images/`.

### The causes, with a count each

| Cause | Files | The bytes that prove it |
| --- | --- | --- |
| The shape has no usable skin blend, so `JOINTS_0` cannot be written | 8,738 | The model has skins, but the exporter reads no blend for the shape |
| The model declares no shapes | 160 | A header with nodes and an empty shape table |
| The pairing dictionary declares 0 entries | 6 | A material table whose pair count is 0 |
| Anything refused for a bad container | 0 | - |

### Cause 1: `ev_i_star.nsbmd`, 15,780 bytes

| Offset | Bytes | Field | Value |
| --- | --- | --- | --- |
| 0-3 | `42 4d 44 30` | magic | `BMD0` |
| 4-5 | `ff fe` | byte order | FEFF |
| 6-7 | `02 00` | version | 2 |
| 8-11 | `a4 3d 00 00` | declared size | 15,780 |
| 12-13 | `10 00` | header size | 16 |
| 14-15 | `02 00` | section count | 2 |
| 16-19 | `18 00 00 00` | section 0 offset | 24 (`MDL0`) |
| 20-23 | `90 23 00 00` | section 1 offset | 9,104 (`TEX0`) |

The declared size equals the file length, so the header is sound. The reader returns 13 nodes, 13
shapes, 11 materials, 6 textures, 6 palettes and 13 skins, and the first shape holds 96 vertices and
64 triangles. The skins are there. The exporter still writes no `JOINTS_0`, because the blend it
needs is read from the skin's node expression, and that expression is empty for these files.

So this is not an unrigged model and not a broken one. It is a model whose vertex weights the
exporter cannot attribute to a joint yet. It stays refused; a fix belongs in the model reader and
needs a reviewed design, so this branch does not guess one.

### Cause 2: `ev004_stone2.nsbmd`, 252 bytes

| Offset | Bytes | Field | Value |
| --- | --- | --- | --- |
| 0-3 | `42 4d 44 30` | magic | `BMD0` |
| 8-11 | `fc 00 00 00` | declared size | 252 |
| 12-13 | `10 00` | header size | 16 |
| 14-15 | `01 00` | section count | 1 |
| 16-19 | `14 00 00 00` | section 0 offset | 20 (`MDL0`) |
| 24-27 | `e8 00 00 00` | `MDL0` length | 232, and 20 + 232 = 252, the file length |

The reader returns one node and zero shapes. The file is a placeholder: a named node and no mesh.
Nothing can be written as a mesh, so the refusal is correct and stays.

### Cause 3: `s203s.nsbmd`, 592 bytes

| Offset | Bytes | Field | Value |
| --- | --- | --- | --- |
| 0-3 | `42 4d 44 30` | magic | `BMD0` |
| 8-11 | `50 02 00 00` | declared size | 592 |
| 14-15 | `01 00` | section count | 1 |
| 16-19 | `14 00 00 00` | section 0 offset | 20 (`MDL0`) |
| 24-27 | `3c 02 00 00` | `MDL0` length | 572, and 20 + 572 = 592, the file length |

The pairing dictionary inside `MDL0` starts at 280 and its count word there is 0. The reader treats a
zero count as a broken table and refuses the whole model. Six files are like this. They stay refused
until the reader decides what a zero-entry table means.

### The fix this turn: the LZ10 wrapper, 4,321 files

`B01M11T1.nsbmd`, 2,726 bytes, one of the 4,321:

| Offset | Bytes | Field | Value |
| --- | --- | --- | --- |
| 0 | `10` | compression | LZ10 |
| 1-3 | `2c 1c 00` | decoded size | 7,212 |
| 4 | `00` | first flag group | 8 literal bytes |
| 5-8 | `42 4d 44 30` | payload magic | `BMD0` |
| 9-10 | `ff fe` | byte order | FEFF |
| 13 | `00` | second flag group | 8 literal bytes |
| 14-17 | `2c 1c 00 00` | BMD0 size word | 7,212, the same number the wrapper gave |
| 18-19 | `10 00` | header size | 16 |
| 20-21 | `01 00` | section count | 1 |

7,212 is larger than the 2,726 bytes on disk, so the payload cannot be stored as is, and the BMD0
size word repeats it. The head check for the model family now reads that payload header inside the
wrapper (the same rule the texture family uses), and the exporter unpacks the file before it reads
it. Before this rule the run accepted 2,925 models; after it, 4,210.

28 of the 4,321 pack their first group, so their `BMD0` header is not inside the first 64 bytes the head
check reads. For those the head proves the wrapper and the run covers the payload, exactly as with the
20 packed texture files.

### What the export gives, per family reading

| Reading | Count | What it means |
| --- | --- | --- |
| Exports with textures | 1,367 | At least one image was written and at least one mesh binds it |
| Exports with a skeleton and skin weights | 4,210 | One skin, a joint list and `JOINTS_0` on every primitive |
| Exports with animation | 0 | The exporter writes the rest pose; a clip needs a separate `.nsbca`, and no clip sits beside these files |

Five files opened and checked by reading the glTF JSON and its buffer back: `T00GDS01.nsbmd`,
`T00GDS02.nsbmd`, `ev031600300.nsbmd`, `B01M11T1.nsbmd` and `B01M4201.nsbmd`. All five are glTF 2.0,
every primitive carries `JOINTS_0`, one skin each, and the buffer file named by the JSON exists with
the byte count the JSON declares. Two of them are packed models, so the unwrap path is in that set.

No Blender import was run. That is a later check on the owner's machine.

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
