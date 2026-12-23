# Export Verification Results - 2026-12-16 (head 24f2be7)

Audit branch `v1/17-viewer-export-audit`, audited head `24f2be7`. No product code changed.
All fresh outputs were written under `C:/Users/johnn/AppData/Local/Temp/` (not in the repo, not in Jay's workspace);
the real prepared workspace was read read-only:
`C:/Users/johnn/Desktop/dqix-ws-nops2/a5bbe96f69256d97/b-7cba6c682658`.

## How the fresh probes were run

Compile helpers with the repo compile script, then load them with the temp compile cache and call the real
export/preview APIs. The probe scripts live in temp (`C:/Users/johnn/AppData/Local/Temp/a2-export-verify*.ps1`,
`a2-tx-probe.ps1`) and logs under `C:/Users/johnn/AppData/Local/Temp/a2-viewer-coverage/`.
Exact commands:

```
cd C:/Users/johnn/Desktop/dqix-wt/v1-14
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/CompileAll2.ps1
DQIX_COMPILE_CACHE=C:/Users/johnn/AppData/Local/Temp/a2-compile-cache \
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:/Users/johnn/AppData/Local/Temp/a2-export-verify.ps1
DQIX_COMPILE_CACHE=C:/Users/johnn/AppData/Local/Temp/a2-compile-cache \
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:/Users/johnn/AppData/Local/Temp/a2-export-verify2.ps1
DQIX_COMPILE_CACHE=C:/Users/johnn/AppData/Local/Temp/a2-compile-cache \
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:/Users/johnn/AppData/Local/Temp/a2-export-verify3.ps1
DQIX_COMPILE_CACHE=C:/Users/johnn/AppData/Local/Temp/a2-compile-cache \
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:/Users/johnn/AppData/Local/Temp/a2-tx-probe.ps1
```

Each probe script calls the real compiled API in the workspace:
- `DqixNsbtx.Attach` + `DqixTextureCatalog` texture RGBA/PNG export (fresh sample on decoded bank).
- `Dqix.Gameplay.DqixSprites`/`ExportSpriteFrame` and sprite doc read for `.spr`.
- `DqixGltfExport.Export` for model glTF; JSON/bin bytes parsed for JSON and byte counts; `DqixModelClipActions.Export` for animation JSON; `Dqix.Working.DqixAnimationFramePreview.Render` for frame preview.
- `DqixGameplayData.Export` for `apinfo.bin` gameplay CSV/JSON with CSV readback compare.
- `DqixArchiveMemberActions.Export` and `DqixArchiveView.Read` for `.gp2` member SHA equality.
- `DqixSdat.Read`, `DqixSseq.ReadSdatSequence`, `DqixSequenceAudio.RenderWav`, `DqixMidiExport.Export` for audio.
- `DqixFontLibrary.Export` for font glyph export.
- `DqixMovieTools.ExportMp4` for movie MP4 and pinned FFmpeg decode check.

The scripts exit 0 even when a probe wrapper catches an individual case failure; per-case PASS/FAIL was read
from the logs. Early attempts failed because of probe-harness paths/arguments and were corrected; the final
successful outputs are below. A case FAIL is reported as a probe limit, not hidden.

## Fresh real-data results

| Case | Resource family | Input (real workspace) | Export/preview output | Bytes / SHA-256 (prefix or full) | Decodable/check result |
|---|---|---|---|---|---|
| texture sample | texture | `TEXTURE_EXPORT/assets/a025356/decoded.nsbtx` (34,764 B, 19 textures) | `b01m05fog02` 32x32 RGBA (4,096 B) -> PNG | PNG 344 B, SHA `53b18ac04eb6f579...` | PNG decodes `True`; 19 textures in bank |
| sprite | sprite | `UNPACKED/data/data/ani/al_qu.spr` | 24x24 PNG frame; source doc 1 frame / 2 clips | source SHA `3151196a8ae97b41...`; PNG 303 B, SHA `d02279de11ae9708...` | PNG decodes `True` |
| model | model | `UNPACKED/data/data/model/eb0000.nsbmd` | glTF 2.0: 4,959 B JSON + 3,232 B bin, 7 nodes, 3 meshes, 1 skin, 4 joints, 48 verts, 24 tris, 2 images, 3 materials, 3/3 textured | JSON SHA `98a58edbff26ea3f...`; bin SHA `b9b8e8ffc805a7a4...` | glTF version `2.0` parses; JSON/bin written |
| animation clip + preview | animation | `UNPACKED/data/data/anim/eb0000.nsbca` (shown on `eb0000.nsbmd` for posed model) | Clip JSON summary: 11 frames @ 60 Hz, 12 channels, 0 undecoded; frame preview posed-model 11 frames, 240x180 PNG | JSON 2,426 B SHA `def31e6c07f0780a...`; PNG 2,164 B SHA `c70146bb9ad323b6...` | JSON keys `kind,source,frames,frameRate,framesDerived,channels`; posed-model render; hash matches previous sample log |
| text (gameplay) | text | `UNPACKED/data/data/bin/apinfo.bin` | 5 strings/menuOrder/rows; CSV 849 B; JSON 2,748 B (5 rows) | CSV SHA `adffe82685ff6ec5...`; JSON SHA `68975225d986afdb...` | CSV readback identical field by field; JSON rebuilt from CSV byte-identical |
| package | package | `UNPACKED/data/data/bin/bstr.gp2` (125 members) | Member `bstr513_en.nat` exported whole member to temp file | member 364 B SHA `d529e1d17d92eac6...`; exported 364 B SHA `d529e1d17d92eac6...` | Equal byte-for-byte; full SHA return matches |
| audio | audio | `UNPACKED/data/data/sound/bgm.sdat`: 82 seq, 82 banks, 59 wave archives, 723 samples, 3 streams | Seq 1/bank 1 5,000 ms preview WAV; MIDI 73,399 B; sample idx 1 WAV 82,396 B | WAV 328,030 B SHA `8a260cfd41ccbf76...`; MIDI SHA `9c98d5b44140e4d3...`; sample WAV SHA `ec00d896a917b933...` | Headers `RIFF/WAVE` and `MThd`; files written |
| font | font | Prepared workspace font mask manifest, local manifest pin `401c1f5d609001236afd7f89f98b7b6b82327f53f39f6f6b5a8b7d728740c982` | `DqixFontLibrary.Export` for 3 ids (s7/me/f8): output folder 5 files, 3 PNGs; library 539 entries/537 PNGs | First `f8-000.png` 120 B SHA `c67156843db68e6c...` | Export folder completed with manifest/verification metadata; recorded 3 preview/export count |
| movie | movie | `UNPACKED/data/data/movie/to_be_conteinued_A.mods` | MP4 256x192@15 fps via `DqixMovieTools.ExportMp4`; tool `Runtime/tools/ffmpeg.exe` | MP4 289,084 B SHA `863c0b2dc9aae0b1...` | Pinned FFmpeg decode exit `0`, stderr empty |
| minimap (preview, no export) | minimap | `TEXTURE_MAPS/obg-sources.csv` real rows | 268 rows rendered via `DqixObg.RenderMap` | 268 rendered PNGs, 261 distinct hashes | 0 failed; export path absent (gap) |

## Recorded real-data verification (not re-run fresh in this audit; cited from repo docs/logs)

| Resource family | Recorded run / evidence | Result | Where recorded |
|---|---|---|---|
| texture | Full catalog preview/export 2026-12-11 | 2,226/2,226 read/previewed/exported as 46,146 PNG, 0 refused; 1,495 inventory rows join 1,492 source rows | `docs/workbench/per-resource-capability.md` |
| sprite | v1/10 acceptance + 2026-12-11 export | 1,526 inventory rows accepted (1,459 loose+extracted, 67 package members; 60 wide v4 approved, 0 refused); earlier run 1,526/4,592 PNG (phase0 dual record 1,369/12 refused conflict documented); export record 4,592 PNG | `docs/workbench/viewer-frame-previews-2026-12-16.md`, `per-resource-capability.md`, matrix |
| model | Full catalog run + Blender check | 13,108/13,114 exported, 6 named pairing-stub refusals; Blender 5.3.1 imported 5 glTF | `docs/workbench/per-resource-capability.md` |
| animation | Clip export/inventory probes | 14,349 decoded + 1,724 wrapper-only, 478 refused; 3 real clip JSON exports (16,567 clips seen in one probe / 16,551 clip finder); 5 frame previews rendered (all 4 kinds, 2 modes) | `per-resource-capability.md`, `viewer-frame-previews-2026-12-16.md`, temp `anim-preview-probe.log` |
| package | All-container open + exports | 8,193/8,193 containers opened; 89,044 members; 27 real exports; catalog 8,522/8,994 decoded | `per-resource-capability.md`, `inventory-coverage-2026-12-15.md` |
| text | Text export runs | 23,214/24,009 decoded, 795 refused; Text tab 110 tables; Gameplay probe 110 loose tables/6,451 rows; gameplay CSV readback identical | `per-resource-capability.md`, `viewer-frame-previews-2026-12-16.md`, temp `gameplay-probe.log` |
| data-table | Text CLI real ROM run | 303 occurrences walked; 177 read (167 old + 10 item framings), 126 refused; 16,888 CSV/JSON rows; 837,215 UTF-8 bytes; 6,245/6,245 ROM rows re-read matched; CSV 2,950,842 B | `docs/workbench/text-export-2026-12-11.md` |
| minimap | OBG preview probe | 268/268 rendered, 0 failed, 261 distinct hashes; no export | `per-resource-capability.md`, temp `obg-probe.log` |
| collision | `Test-DqixCollision.ps1` (PASS 48 checks) + real probe | 1,178/1,178 `.col2` validated, 109,122 triangles, 158,412 cells; hover PNG 13,103 B, view PNG 12,838 B | `per-resource-capability.md`, temp `test-collision.log` |
| map | `-FamilyProbe map` real run | 3 real maps exported: B01M05/06/07 with OBJ model, collision OBJ, JSON | `per-resource-capability.md` |
| cell / cell-animation | Real cell probe | 138/138 and 108/108 catalog decoded; 3 banks x 6 frames = 18 PNG hashes; 1 NCER-only package refused (`jr_cell_sub_obj`: 0 NANR) | `per-resource-capability.md`, temp `probe-cell.log` |
| movie | Recorded TD/3-of-6 exports | 6/6 MODS decode (7,996 frames, 656.833 s, 0 audio); TD MP4 6,904,431 B; 3/6 real export record; QA meaningful in-app preview not tested | `per-resource-capability.md`, `movies-verification-2026-12-14.md`, `docs/release/STATUS.md` |
| audio | bgm full sequence render | 88,931,982 B WAV (1,356,990 ms, 8,792 voices, 17 unresolved), 726 WAV parts 0 failed recorded; playback started on 1 SDAT | `per-resource-capability.md` |
| font | Recorded previews/exports | 3/25 rows previewed/exported | `per-resource-capability.md`, matrix |
| script | Real probe | 1,055/1,068 parsed (BMDJ 755, BMMP 283, BMED 12, BPOS 5), 13 DAT refused; 18,395 instructions; 1,055 bitmaps | temp script probe logs |
| unknown | `.bats` probe | 504/504 parsed/rendered bitmaps (6,400 instructions, 504 distinct hashes); 607 unresolved (259 `.svn-base`, 342 `.bin`, 6 ROM loose) | temp bats probe logs |
| battle-action | Branch `v1/15` (`55b4a59`) headless log | 1,011/1,011 parsed, 0 refused, 117,236 records, 1,949 sections, 0 unresolved strings, 1,011 bitmaps, 997 distinct hashes, 14 duplicate pairs | branch commit/docs (not audited head) |
| event-script | Branch `v1/16` (`7f1181c`) headless log | 736/736 parsed, 0 refused, 646,542 instructions, 17,382/17,382 strings, 736 bitmaps, 735 distinct hashes | branch commit/docs (not audited head) |

## Fresh probe failures / limitations (do not hide)

1. **Fresh map export case FAIL** in `a2-export-verify.ps1`:
   `MethodInvocationException: ... "Area helpers must be startup-bound: DqixAreaScenes.cs"`.
   The headless probe did not have startup-bound area helper hashes; the fresh map sample was therefore skipped
   and the recorded 3-map real run is cited. This is a probe setup limit; no evidence the GUI map export is broken.
2. **Fresh startup font binding on the reference workspace fails**:
   `The checkpoint binds no font package. The font stage receipt differs from its checkpoint pin.`
   Direct `DqixFontLibrary.Export` with the workspace's local manifest pin (`401c...`) succeeded and exported
   3 glyphs. The startup pin/receipt mismatch is a real defect/risk for that workspace state.
3. **Texture fresh probe** used the decoded bank `decoded.nsbtx`. A wrapped/raw `.nsbtx` call failed in a probe
   (`TEX0 at 20 declares 1409286144 bytes, past 17269`) because `DqixNsbtx.Attach` expects decoded TNSBTX bytes;
   the viewer path decodes via the catalog. The fresh sample proves the texture PNG export/decode pipeline,
   not a fresh all-row run.
4. **Texture-member** has no family-wide preview/export run; it remains Unverified (5,609 rows).
5. **No GUI visual pass**: preview evidence is headless only. In particular, movie meaningful in-app preview
   was not tested on all 6, and animation preview evidence is a 5+1 sample (not all 15,065 rows).
6. Source tree `tools/ffmpeg/` has only LICENSE/README; the pinned FFmpeg binary exists in the prepared
   workspace runtime and packaged exe. Any clean source build must supply the pinned tool.

## Missing export gaps (no converted/standard export code or no verified export)

| Resource family | Rows | Export status / gap |
|---|---:|---|
| minimap | 268 | No OBG/minimap exporter; preview-only |
| cell | 138 | No cell bank exporter; preview-only |
| cell-animation | 108 | No cell-animation exporter; preview-only |
| script | 1,068 | No script exporter; headless preview only |
| unknown | 1,111 | No exporter; 504 `.bats` preview-only, 607 raw |
| battle-action | 1,011 | No exporter (head pending branch also none) |
| event-script | 736 | No exporter (head pending branch also none) |
| collision | 1,178 | No standalone collision export; only inside map geometry export (3 maps proved) |
| map | 667 | Export exists but only 3/667 rows have real export proof |
| animation | 15,065 | Clip JSON export exists; 3 real + 1 sample verified only; no frame image/video export from AnimationsPage |
| texture-member | 5,609 | No family-wide export proof (Unverified) |
| data-table | 303 | Export-only CLI reads 177/303; 126 refused; no integrated preview/export UI |
| effect-table | 107 | No export; new decoder deferred |
| screen-layer | 38 | No export; body undecoded |
| sound-defines | 4 | No export; plain text only |
| minimap-manifest | 3 | No export |
| code | 42 | Not a game asset; raw extraction only |
| rom-region | 1 | Not a game asset; raw extraction only |
| unreferenced | 7,463 | Inventory gap; not exportable as asset |

Converted-export coverage totals are in `viewer-coverage-audit-2026-12-16.md` section 4.4: any verified converted
export evidence 12 resource families / 86,324 rows = 82.979112% of 104,031 census rows; full-resource-family proof
only 1 resource family / 1,495 rows = 1.437072% of 104,031 rows. Raw extraction is a separate measure.
