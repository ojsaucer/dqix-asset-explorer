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

The result is blunt: **no family in this workspace has a preview or a standard export proved on every
one of its files**, so no file carries a standard-export claim. The families that do export are named
below with their counts, and the gap is the work item, not a hidden assumption.

## Top line

| | Before (run 4, readers not wired) | After (run 5, this page) |
| --- | --- | --- |
| Files in the prepared workspace | 154,263 | 154,263 |
| Resources in the ROM population | 79,123 | **79,123** |
| Discovered | 79,123 | 79,123 |
| Identified | 78,826 | 78,826 |
| Structurally decoded | 37,063 | **60,277** |
| Meaningfully previewable | 33,181 | **9** |
| Standard-format exportable | 33,181 | **0** |
| Partially supported | 43,042 | **75,428** |
| Raw-only | 1,339 | 1,339 |
| Refused | 1,264 | **2,059** |
| Unidentified | 297 | 297 |
| Sum of the five resolutions | 79,123 | **79,123** (reconciles) |

The two movements have one cause each.

- **Decoded 37,063 → 60,277.** The cell, cell-animation and text families now go through
  `DqixNitroResource.Read` and `DqixTextTable.Read` instead of a header check that this branch wrote.
  23,214 of the 24,009 text files pass the dialogue reader, and 138 of 138 cells and 108 of 108 cell
  animations pass the Nitro reader.
- **Preview 33,181 → 9 and export 33,181 → 0.** The strict coverage rule. The old numbers spread a
  partial run across a whole family, which is the same fault the owner rejected at the start.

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
| model | 13,114 | 13,114 | 2,517 of 13,114 | 205 of 13,114 | 0 | yes | yes | no | yes | no |
| movie | 6 | 6 | 6 of 6 | 3 of 6 | 0 | yes | yes | **yes** | yes | no |
| package | 8,996 | 8,996 | 4,480 of 8,996 | 27 of 8,996 | 0 | yes | yes | no | yes | no |
| screen-layer | 38 | 0 | none | none | 0 | yes | no | no | yes | no |
| script | 1,724 | 0 | none | none | 0 | yes | no | no | yes | no |
| sound-defines | 4 | 0 | none | none | 0 | yes | no | no | yes | no |
| sprite | 1,526 | 1,526 | 1,466 of 1,526 | 1,466 of 1,526 | 0 | yes | yes | no | yes | no |
| text | 24,009 | 24,009 | not recorded | not recorded | 0 | yes | yes | no | yes | no |
| texture | 2,226 | 2,226 | 1,495 of 2,226 | 1,495 of 2,226 | 0 | yes | yes | no | yes | no |
| texture-member | 6,157 | 6,157 | not recorded | not recorded | 0 | yes | yes | no | yes | no |
| unknown | 297 | 0 | none | none | 0 | yes | no | no | yes | no |

No family answers **yes** to all five questions. Two answer yes to four of them, and both stop at
"standard format": audio proves a render on 1 of its 3 files and movie proves MP4 on 3 of its 6.

`Original data` is yes for every family because the extract action writes the file's own bytes, and
that path is the same for every discovered file. It is a copy, not a conversion, so nothing can be
silently wrong.

## What backs each claim

| Family | Reader | Structure proof | Preview proof | Export proof | Where |
| --- | --- | --- | --- | --- | --- |
| texture | `DqixNsbtx` | 1,495 of 2,226 | 1,495 | 1,495 | `feature-status.md` (sibling NSBTX run) |
| texture-member | `DqixTextureCatalog` | not recorded | not recorded | not recorded | `catalog-notes.md` |
| sprite | `DqixSpritePreview` | 1,466 of 1,526 | 1,466 | 1,466 | this page (sprite run, 2026-12-11); `fresh-user-acceptance-2026-10-20.md` before it |
| model | `DqixModelResources` | 2,517 of 13,114 | 2,517 | 205 | `v1-release-audit.md` (blocker 6) |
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

The sprite family is closed first because it had the smallest gap. The standard-format exporter
(`DqixSpritePreview.Load` and `DqixSpritePreviewDocument.RenderFrame`) was run over **every** `.spr`
file in the prepared workspace, on this branch, with the workspace read-only.

| | Count |
| --- | --- |
| `.spr` files in the workspace | 1,526 |
| Accepted by the reader and exported | **1,466** |
| Refused | **60** |
| Files that hold no sprite at all | **0** |
| PNG files written, one per frame | 4,532 |

Export format: **PNG, one file per frame**. No GIF is written. The reader parses named clips, but it
states that frame timing is not verified, so a timed GIF would invent the timing. The frames are the
honest part of the animation, and they export for all 1,466 accepted files.

The 60 refusals are all version-4 sprites from the quiz assets (`dqa_01` to `dqa_12`, five languages
each). Every one holds a real sprite: one frame, two parts, and a part 256x128. The reader refuses any
version-4 part wider than 128 unless the caller approves the layout for that exact source, and this
branch holds no such approval. **Nothing is missing and nothing was invented:** the file holds a
sprite, the exporter declines to place it, and the reason is the same for all 60.

One line per file, with the reason:

| Path (from the build root) | Bytes | What the file holds, and why it did not export |
| --- | --- | --- |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006350/export/dqa_01_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006351/export/dqa_02_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006352/export/dqa_03_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006353/export/dqa_04_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006354/export/dqa_05_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006355/export/dqa_06_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006356/export/dqa_07_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006357/export/dqa_08_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006358/export/dqa_09_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006359/export/dqa_10_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006360/export/dqa_11_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_de.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_en.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_es.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_fr.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |
| `TEXTURE_EXPORT/assets/a006361/export/dqa_12_it.spr` | 49822 | version 4 sprite, 1 frame(s), 2 part(s), largest part 256x128; refused: the reader will not place a part wider than 128 without an approval for this exact source. |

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

- It does not claim a family is complete. No family has a preview and a standard export proved on every
  file, and the table says so per family.
- It does not claim `partially supported` is a failure. It means the reader exists and the proof is
  smaller than the family; the count is in the reason.
- It does not claim the 474 refused packages are broken. They are packed with a container this tool does
  not open.
- It does not claim a reader exists for collision or for `SSAR`. Neither is in this tree, and no family
  line names a class for them.
