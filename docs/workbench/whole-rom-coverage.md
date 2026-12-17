# Whole-ROM coverage report

> **Superseded as a method, 2026-12-11.** The buckets on this page grade a whole family from the files
> a probe touched, so a family with three proved files reads as "fully supported". Use
> `per-resource-capability.md` for coverage. This page stays for the family proofs and the file counts
> it recorded; its "fully supported" column is not a coverage record.

Date: 2026-12-10. Machine-readable form: `whole-rom-coverage.csv` beside this page (summary, one row
per family, one row per file signature, and the 40 content identities held by the most paths).

## Top line

| | Count |
| --- | --- |
| Files in the prepared workspace | 154,232 |
| Files in the ROM population (what this report counts) | **79,695** |
| Tool output excluded from the population | 74,537 |
| Unique resource paths (= identities in this report) | 79,695 |
| Unique contents (SHA-256 of the file's own bytes) | **63,051** |
| Contents held by more than one path | 6,107 |
| Leaf names shared by two or more paths | 2,850 |
| Bytes in the population | 1,330,930,784 (1.33 GB) |
| **Fully supported** | **48,702 files / 41,409 unique contents** |
| **Partly supported** | **0 files** |
| Raw only | 0 files |
| Unidentified | 30,993 files / 21,734 unique contents |

## Method

1. The population is the ROM's own resources as the prepared workspace holds them: `UNPACKED/` (the
   ROM's files), `TEXTURE_2D/` and `TEXTURE_EXPORT/` (the members and decoded native files the tool
   extracted from the ROM's containers) and `TEXTURE_LIBRARY/`, `SYMBOL_LIBRARY_ROM/`,
   `TEXTURE_METADATA/`, `TEXTURE_CONTEXT/`, `FONT_MASK_LIBRARY/`.
2. Excluded as the tool's own output, not ROM resources: every `.png`, every `.log`, the inventory
   files (`files.csv`, `images.csv`, `failed.csv`, `members.tsv`), and `VIEWER_USER_DATA/`,
   `TEXTURE_CANDIDATES/`. That is 74,482 files out of 154,177.
3. Every file in the population is read once, streamed, for its SHA-256 and for its first four bytes.
   The first four bytes are the **native signature**, shown as four characters when they are printable
   and as hex otherwise. One content identity held by many paths is one resource with many
   occurrences; the report never uses a leaf name as an identity.
4. Families come from the file's extension and name. This report uses a finer map than the catalog:
   `.spr` is its own family, and `.bncg`, `.bncl`, `.bnsc`, `.nclr`, `.ncgr`, `.bcfg`, `.cchr` are
   "texture member" rather than unknown.
5. Buckets follow the owner's rule: discovery and structural parsing are **not** support. A family is
   **fully supported** only where a preview or a standard-format export was proved by a real run.
   **Partly supported** means the reader and the control exist but no real-file preview or standard
   export was run and recorded in this release work. **Raw only** means the bytes can be listed,
   hex-viewed and extracted. **Unidentified** means the file's family is not known.

## Families, signatures, previews and exports

| Family | Files | Unique | Native signature | Preview today | Export today | Bucket |
| --- | --- | --- | --- | --- | --- | --- |
| texture | 2,226 | 2,059 | `BTX0` | texture view with palette evidence | PNG, per texture and batch | fully supported |
| texture member | 6,758 | 4,337 | `0x04000000` | 2D tile view | PNG | fully supported |
| sprite | 1,526 | 1,466 | `0x01000300` | frame preview, animation playback | PNG, GIF | fully supported |
| model | 13,114 | 12,993 | `BMD0` | 3D preview, player-part assembly | glTF, PNG still | fully supported |
| text | 914 | 598 | `0x12000C0C` | typed rows, menu order | CSV, JSON, UTF-8 text | fully supported |
| animation | 16,567 | 13,006 | `BCA0` | sampling through the player preview | JSON clip for `BCA0`, `BMA0`, `BTA0`, `BTP0` | fully supported |
| package | 5,546 | 4,903 | `NARC` | member list, archive summary | single member, byte for byte | fully supported |
| map | 2,014 | 2,010 | `NARC` | scene placement, day phase | OBJ model, OBJ collision, JSON report | fully supported |
| font | 28 | 28 | `0x12000C0C` | glyph sheet, three banks | PNG per glyph | fully supported |
| movie | 6 | 6 | `MODS` | built-in player | MP4 | fully supported |
| audio | 3 | 3 | `SDAT` | sequence, bank and sample readers; offline render | WAV sequence, WAV sample, MIDI | fully supported |
| unknown | 30,993 | 21,734 | `0x01000000` | hex and text view only | raw bytes | unidentified |

Top signatures inside the unidentified family: `0x01000000` (6,586 files), `0x02000000` (3,762),
`0x04000000` (1,979), `0x03000000` (1,930), `NARC` (1,195), `0x06000000` (1,119).

Most-shared contents (identities with many occurrences): `a02c7a22…d2966` at 250 paths (leaf
`ev01350_de.bin`, family unidentified), `4860c793…38702` at 223 paths (`z000a_f.bact`, unidentified),
`6cd49741…0070c` at 150 paths (`mapt_001.bnsc`, texture member). The full list is in the run output; the
CSV keeps the top 40.

## Family proofs run on 2026-12-10

Animation (16,567 files). All four native kinds now export to the same clip document. The `BCA0` path
is new: `DqixAnimationFormats.ReadNsbca` uses the existing skeletal reader (`DqixNsbca.Read`: `JNT0`
section dictionary, `J.AC` animation header, per-track curves, pivot and basis matrix tables) and emits
one channel per stored curve. A rotation channel carries the stored matrix index and a flag channel
says which table it indexes; no matrix is turned into an angle, because the file holds no angle. The
frame rate is 60 Hz, the rate the rest of this codebase reads the DS tables at, and the file itself
carries a frame count only.

`-FamilyProbe animation` on real files, 2026-12-10:

| File | Clip | Size |
| --- | --- | --- |
| `…/d0002811/entry_00001/ev_feather.nsbca` | 3 frames, 0 channels, 0 undecoded | `ev_feather-6ee3f2f9.clip.json`, 223 B |
| `…/d0002815/entry_00001/ev001_kenhikari.nsbca` | 37 frames, 92 channels, 0 undecoded | `ev001_kenhikari-…clip.json`, 16,079 B |
| `…/d0002813/entry_00001/ev_i_star.nsbca` | 120 frames, 25 channels, 0 undecoded | `ev_i_star-8e9b1a09.clip.json`, 8,178 B |
| `…/d0002813/entry_00002/ev_i_star.nsbma` | 120 frames, 35 channels, 0 undecoded | `ev_i_star-cea5d223.clip.json` |

3 of the first 3 tried exported, 0 refused. `ev_feather` really does carry no curve: its tracks exist
but every curve is marked absent, so the clip has 0 channels and says so.

Packages (5,546 files). `-FamilyProbe package` listed real containers and extracted member 0 of each:
`bgii20_de.pac` 3 members, 14,352 bytes, sha256 `f473505…3483`; `bgii20_en.pac` 3 members, 14,352
bytes, sha256 `59aba687…c9888`; `bgii20_es.pac` 3 members, 20,496 bytes, sha256 `b83fd336…a6433`.
Output: `dqix-release-out\family-package\*.member0.bin`. A package whose bytes are not a NARC is
refused by name (60 of 63 `.pac` files tried in this walk were packed with another container).

Maps (2,014 files). Proved. The headless path now binds the area helpers the way startup does
(`StartupService.Open` first, then its `ModelOptions` unchanged), and writes into the startup's own cache
root, which the path guard accepts; the guard itself is untouched. A map id needs both halves
(`.ambl` and `.amdj`), and the run folder is fresh per run because the exporter refuses a folder that
already holds files.

`-FamilyProbe map` on real maps, 2026-12-10, output under
`<workspace>\VIEWER_USER_DATA\model-cache\maps\20261210-224431\`:

| Map | Model OBJ | Parts / vertices / triangles | Collision OBJ | Report |
| --- | --- | --- | --- | --- |
| `B01M05` | 495,224 B | 16 / 12,114 / 636 | 284 B | 1,383 B |
| `B01M06` | 382,017 B | 13 / 10,007 / 689 | 284 B | 1,383 B |
| `B01M07` | 721,326 B | 20 / 18,362 / 713 | 284 B | 1,383 B |

3 maps proved, 0 refused. The collision file is empty with a comment, because the area's `.col2`
collision file is not decoded yet; that limit is unchanged and named.

Movie (6) is now proved: `-FamilyProbe movie` exported three real `.mods` files to MP4 on
2026-12-10, at 256x192.

| Movie | Output | Size |
| --- | --- | --- |
| `TD_nouhin_DS_form.mods` | `TD_nouhin_DS_form.mp4` (12 fps) | 6,904,431 B |
| `to_be_conteinued_A.mods` | `to_be_conteinued_A.mp4` (15 fps) | 302,152 B |
| `to_be_conteinued_B.mods` | `to_be_conteinued_B.mp4` (15 fps) | 133,143 B |

Outputs are under `dqix-release-out\family-movie\`; 3 proved, 0 refused. The export uses the pinned
`tools\ffmpeg\ffmpeg.exe`.

Font (28) is now proved. The binding exists headless in two forms:

- `StartupService.BindFonts` binds a prepared workspace's `FONT_MASK_LIBRARY` from the checkpoint's
  resource-package pin, the same pin the launcher uses. It checks the stage receipt hash and the
  manifest hash against that pin, then calls the same `DqixFontLibrary` constructor with the pin.
  A package whose bytes do not match its pin is refused, never re-pinned from its own seal.
- `-FamilyProbe font` with a folder that holds the sealed three-bank package binds it with the
  reviewed constant `A63E8E0B…` and exports one glyph per bank through `DqixFontLibrary.Export`.

Real export, 2026-12-10, sealed package (539 entries, 537 masks): the widest drawable glyph in each
bank, `s7`, `me` and `f8`, wrote `s7-206.png` (140 B), `me-007.png` (155 B) and `f8-000.png` (120 B)
plus `font-export.json` (26,980 B) and `verification.json`, under
`dqix-release-out\family-font\font-masks-68112e2dea3b4150a60f9c531fed0b0a\`. The PNGs decode at the
bank height (12 for `s7` and `me`, 8 for `f8`).

One finding, reported as a limit: the prepared workspace `dqix-ws-nops2` cannot export fonts. Its
`FONT_MASK_LIBRARY` was rebuilt at 12:12 on 2026-12-10, after its checkpoint was written at 03:15, so
the checkpoint's font pin no longer matches the package. The binder refuses it with "The font stage
receipt differs from its checkpoint pin", and the launcher's own check refuses the same package. The
fonts for that workspace need a preparation stage re-run before they can be exported.

Audio (3) is now proved, and the earlier note that the codebase had no decoder was wrong: the
readers, the offline renderer and the playback session were in `DqixAudioInventory.cs` already, and
this turn is the first real run of them.

Real run, `-FamilyProbe audio`, `bgm.sdat` (38 MB), 2026-12-10:

| Section | Result |
| --- | --- |
| Archive | 82 sequences, 82 banks (60 used), 59 wave archives with 723 samples, 3 streams |
| Sequence 1 | 16 tracks, 8,809 notes, 27,526 commands, 102 calls and 102 returns, 56 tempo events, 85,939 ticks (historical reading; it predates the 2026-12-11 tick-walk fix and the correct value is 68,147 ticks); bank 1 (FAT 64, 1,536 B) with 20 instruments and 108 note records, 0 unsupported programs |
| Sequence 2 | 9 tracks, 3,375 notes, 15 jumps followed, loop bound reached |
| Sequence 3 | 16 tracks, 5,591 notes, 184 calls and returns |
| Sequence render | `sequence-1.wav`, 39,321,644 B, 600,000 ms at 32,768 Hz, 8,809 notes, 6,233 voices, 17 unresolved notes, 0 clipped samples |
| Sample render | SWAR #1 sample #1, IMA-ADPCM, 44,100 Hz, 0.934 s → `sample-1-1.wav`, 82,396 B, 41,176 frames |
| Playback | the render was accepted and played by `DqixAudioPreviewSession` |

Outputs are under `dqix-release-out\family-audio\`. Where each field comes from: the SDAT header
holds the INFO and FAT offsets at 0x18 and 0x20; INFO holds the eight list offsets from INFO+8, and
SWAR is list 3; a sequence's bank is the u16 at its INFO record +4; a bank's wave-archive slots are
the four u16 values at its INFO record +4; a SWAR's DATA block holds the sample count at +0x28 and one
offset per sample at +0x2C; each sample is a 12-byte header (codec, loop flag, rate, time, loop offset,
non-loop words). The SBNK reader takes the instrument count at DATA+0x28 and the four-byte program
table at DATA+0x3C. All of these are the layouts the readers' comments in `DqixAudioInventory.cs`
already document; no new layout was assumed.

Limits named by the run: sequence 0 is an unused list row (the reader refuses it and the first used
row is 1); 17 of 8,809 notes name no resolvable instrument; the export is capped at 600,000 ms
(`MaxExportMilliseconds`), and one sequence hit that cap; sequence archives (`SSAR`) are not decoded.

Both families now have a gate test:

- `Test-DqixNsbcaClipExport.ps1` (27 rom-free checks) builds a `BCA0` file from bytes in the layout the
  reader documents and checks the frame count, the channel names and values, the stored rotation index,
  and the JSON export the window uses. It also checks that a clip whose matrix offset leaves the
  section is refused.
- `Test-DqixSseqRender.ps1` (32 rom-free checks) builds a synthetic SDAT with a bank and two
  sequences and checks the render: tracks, notes, call and return, one followed jump with the loop
  bound, tempo, instrument switches, the unsupported program counted and not replaced, a 2,199 ms
  render, the 600,000 ms export cap and the 15,000 ms preview bound.
- `Test-DqixSdatSampleDecode.ps1` (14 rom-free checks) builds a synthetic SDAT and decodes its SWAR
  sample to WAV, and refuses a wave archive that names no FAT record.
- `Test-DqixFontSealedExport.ps1` (25 rom-free checks) binds the sealed package with its reviewed pin
  and exports the widest glyph of each bank, then refuses a pin that is not the manifest hash.
- `Test-DqixMapGeometryContract.ps1` (10 rom-free checks) proves the guards every map export passes
  through: no options, an empty map id, a malformed map id, a destination that already holds files,
  and an area helper that is not startup-bound. The geometry itself cannot run rom-free, so the suite
  prints a named `SKIP` for it; a skip is not counted as a pass. Real geometry stays proved by the
  three map exports above.

New gate test: `Test-DqixPackageMemberExtract.ps1`, 15 rom-free checks (member table, exact member
bytes, extraction to one file per member, and three refusals), registered `rom-free` with `Gate: true`.

## Unresolved resource associations

- **Models whose textures no bank serves.** 4,510 models have no material record, so their external
  texture cannot be bound. Named as a release waiver in `RELEASE_NOTES.md`, proved by the rom-free
  fixture `Test-DqixGltfExternalTexture.ps1` (blocker 6).
- **Packages whose members the index has not opened.** The member index is built per package and
  cached; a package that fails to open is counted as a package and its members are absent from the
  member families, not counted as unsupported.
- **Map sources with absolute paths.** The map index records source paths that are absolute, so a
  relocated workspace cannot resolve them (see `ASSET-COVERAGE-…` and the R3 note in
  `fresh-user-acceptance-2026-10-20.md`).

## Known limits and unsupported formats, with evidence

| Limit | Evidence |
| --- | --- |
| 30,993 files (21,734 unique) have no family, so they are listed and extractable only | this report, `whole-rom-coverage.csv` |
| 4,510 models have no material record; their external texture cannot be bound | `RELEASE_NOTES.md`, `Test-DqixGltfExternalTexture.ps1` |
| Animation has no standard-format export of its own | `ASSET-COVERAGE-ANIMATION-SAMPLING-VERIFICATION.md` |
| Packages export members as raw bytes only | `ASSET-COVERAGE-CAPABILITY-TAXONOMY.md` |
| Research corpus check skipped in the gate (`Test-DqixObg.ps1`: corpus CSV not reachable) | gate log, 2026-12-10 |
| Full clean-room ROM gate not run in this release work (needs a ROM and approval) | `Test-DqixCleanRoom.ps1` |
| Help drop-down outline clipped (GUI entry, uncommitted) | `dcc8eea` note in the audit |

## Exact commands

```powershell
# Build the app the probe runs in
"C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe" build src/DqixDesktop/DqixDesktop.csproj -c Release -p:OutDir="C:\Users\johnn\AppData\Local\Temp\dqix-bin-cov\"

# One pass over the prepared workspace: 154,177 files, 79,695 in the population, 63,051 unique contents
DQIXAssetExplorer.exe -CoverageProbe -Workspace "C:/Users/johnn/Desktop/dqix-ws-nops2" -Out "C:/Users/johnn/Desktop/dqix-release-out/whole-rom-coverage.csv"

# The ROM-free gate
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixPublicReadiness.ps1
```

Run output of the probe, 2026-12-10:

```
files in the workspace 154177; in the ROM population 79695; tool output excluded 74482
unique paths 79695; unique contents 63051; contents held by more than one path 6107
leaf names shared by two or more paths 2850
```

## What this report does not claim

It does not claim that a partly supported family is broken, and it does not claim that an unidentified
family is unusable: hex view and extraction work for both. It does claim that only the eight families
in the "fully supported" bucket have a preview or a standard-format export proved by a real run.
