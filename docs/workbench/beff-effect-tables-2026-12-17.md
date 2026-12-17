# BEFF effect tables: Wave 2 reader and preview panel (2026-12-17)

Agent 2, branch `work/agent2`, covering the commits up to the current tip. Read-only check of the 107 census
`effect-table` rows. No ROM-derived asset is committed.

## Reference repository check

Checked before writing the reader, per the campaign rule. Exact commits and what each tree
contains:

| Repository | Commit | BEFF implementation found | Used |
|---|---|---|---|
| `ZevyaDev/dqix-decomp` (`decomp-matching`) | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | Yes, `src/Combat/Main/` | Yes |
| `recompsmith/Dragon-Quest-IX-Modern` | `052943b8ee519cea23e8d48d0baac214b489c8f3` | No BEFF reader/function; only relocation address strings containing `beff` | No |
| `birabittoh/DQ9Recompiled` | `51dc7350d74e75c1ff252ae351fd226a90908842` | No BEFF reader/function; only SHA-1 strings containing `beff` | No |
| `DQIX/dqix-decomp` | `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | No BEFF implementation in `src/Combat`; `src/Graphics/AtmosphericEffect.cpp` handles map `.mse` `.cmed`/`.bmed`, not BEFF | No |
| `ojsaucer/DQIX-3DS` | `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | No BEFF implementation; `docs/re/ASSET_FORMATS.md` has no BEFF section; only a SHA-256 constant containing `beff` | No |
| `sackchief/dqix-enhanced` | `49060dd7f1f44797264d44a157acfa60bfc13ab4` | No BEFF reader/function; only relocation address strings containing `beff` | No |

### ZevyaDev files and functions used

All paths are under `src/Combat/Main/` at commit
`a106274e8358f70e2f37ddad5edafc97205ac1cf`:

- `func_02055180.cpp` (`func_02055180`): relocates the nine header pointers and the section
  pointers. Covers variant A (`header[8]=0xa8`) only.
- `func_020546c8.cpp` (`func_020546c8`): builds track lists from the section counts; defines the
  H0 spawn record (`Struct_020546c8_2`, 0x1c bytes), H1 three groups of three tracks
  (`Struct_020546c8_3`), H2 one track (`Struct_020546c8_4`), H3 three tracks plus one 16-byte
  track (`Struct_020546c8_5`), H6 two tracks (`Struct_020546c8_6`), H8 base/pointer/count
  (`Struct_020546c8_7`) and H7 two tracks (`Struct_020546c8_8`).
- `func_02055080.cpp` (`GetBeffFile_02055080`): returns the BEFF file base.
- `func_02055090.cpp` (`func_02055090`), `func_020550a8.cpp` (`func_020550a8`),
  `func_020550c0.cpp` (`func_020550c0`), `func_020550d8.cpp` (`func_020550d8`),
  `func_020550f0.cpp` (`func_020550f0`): return the H0, H1, H2, H3 and H4 targets.
- `func_02055108.cpp` (`GetBeffParticleSettings_02055108`): returns the H5 target.
- `func_02055120.cpp` (`GetBeffParticleColorKeys_02055120`): returns the H6 target.
- `func_02055138.cpp` (`GetBeffParticleScaleKeys_02055138`): returns the H7 target.
- `func_02055150.cpp` (`GetBeffParticleAngleKeys_02055150`): returns the H8 target.
- `func_020553ec.cpp` (`LoadEffectResourceArchive_020553ec`): loads the `.beff` member from the
  `.chr` NARC and calls `func_02055180`.
- `func_02058750.cpp` (`AdvanceBeffParticleColorKeys_02058750`): H6 color/alpha key records
  (u32 frame, u32 value; color is 5-5-5 RGB).
- `func_020589b8.cpp` (`AdvanceBeffParticleScaleKeys_020589b8`): H7 scale key records
  (u32 frame, f32 x, f32 y, f32 randomPercent).
- `func_02058b3c.cpp` (`AdvanceBeffParticleAngleKeys_02058b3c`): H8 angle key records
  (u32 frame, f32 angle, f32 randomPercent).
- `func_02058d40.cpp` (`func_02058d40`): uses H5 particle settings (`unknown_0_` base lifetime,
  `unknown_1_` random percent, `unknown_3_` ended-by-animation) and H6 color/alpha keys.
- `func_0205765c.cpp` (`DrawBeffParticles_0205765c`): uses H5 `unknown_5_` as drawn-plain.
- `func_02056d80.cpp` (`func_02056d80`): uses H4 bytes (`unknown_0_+unknown_1_`, `unknown_2_`,
  `unknown_3_`).
- Other BEFF consumers checked but not needed for the record layout: `func_020557a4.cpp`,
  `func_020559cc.cpp`, `func_02055c30.cpp`, `func_02055ccc.cpp`, `func_02055f5c.cpp`,
  `func_02059720.cpp`, `func_02059a2c.cpp`, `func_02059a54.cpp`.

### What was used, verified, and left unknown

- **Used:** the ZevyaDev pointer-relocation and track-count code for variant A; the H6/H7/H8
  record shapes from the advance functions; the H4/H5 byte names from `func_02056d80`,
  `func_02058d40` and `func_0205765c`. Field names that the decomp calls `unknown_*` stay raw.
- **Verified on our ROM:** all 107 census rows have bytes and match the inventory SHA-256; all
  107 parse with 0 bounds/alignment errors; 104 are variant A (`header[8]=0xa8`) and 3 are
  variant B (`header[8]=0xa4`: `effcnv_data.chr!effcnv_data.beff`,
  `ev_feather.chr!ev_feather.beff`, `ev_feather.pac!ev_feather.beff`); all floats are finite;
  H6 color values stay within 0x7fff; H8 base angle is 0 in all 104 variant A files; H8 random
  byte is 0 or 100; H0 spawn count is 0 in 103 files and 6 in `em0200`, `em0210`, `em0220` and
  `z023120`.
- **Variant B:** `func_02055180` covers only `header[8]=0xa8` and would relocate the H8 word at
  `+4` incorrectly for `header[8]=0xa4`. Variant B is parsed from the ROM bytes: H7 and H8 use a
  pointer at `+0` and a count at `+4`, and H0 word 0 points to the 4-track table at `0xac`. This
  is recorded as a ROM-proved variant, not as a decomp-proved one.
- **Unknown:** the semantic names of the H0/H1/H2/H3 tracks, the H4 bytes, the H0 spawn
  `unknown_0_` word, and the H7 variant B bytes at `+5`/`+6`; no effect is rendered and no
  runtime playback is claimed.
- **Old audit:** `DqixTextTable.Read` fails on all 107 rows (it declares 108 strings while the
  block holds 52 to 58). The BEFF reader does not use `DqixTextTable`. The earlier 2026-12-11
  pass covered 102 members; this Wave 2 census has 107 rows, including 4 `.svn/text-base`
  duplicate rows.

## Reader and panel

- `DqixBeffPreview.Read(byte[] storedBytes, string name)` reads one decoded BEFF member and
  returns `Status` (`ok` or `refused`), `Variant`, `Layout`, `Reason`, `Note`, `SourceSHA256`,
  dynamic `Columns`, `Rows` and `Records`.
- `DqixBeffPreview.Refuse(name, reason)`, `Describe()`, `RenderTableBitmap(width, height, maxRows)`
  and `ExportTableBitmap(...)` use the same conventions as the existing preview classes in
  `DqixGameplayData.cs`.
- `DqixBeffPreviewPanel` shows the dynamic table in `BeffPreviewGrid` with summary/status labels,
  and exposes `ShowBeff(bytes, name)`, `ShowMember(archivePath, memberName)`, `ExportDisplayed(...)`,
  `ControlReport()`, `RequiredControls` and `MissingControls(report)`.
- `ShowMember` accepts a loose `.beff` path, or an archive path plus a member path. It uses
  `DqixArchiveTree.Read` so nested members work with either `!` or `/` separators, for example
  `ShowMember(".../btarc.nsarc", "eb0400.chr!eb0400.beff")`. The member bytes are already
  decoded by the archive reader; no wrapper decompression is attempted.

### Proved layout

Header: nine u32 offsets at `0x00..0x20`. Variant A has `header[8]=0xa8`; variant B has
`header[8]=0xa4`. Header words 0..7 are `0x24, 0x34, 0x64, 0x6c, 0x84, 0x88, 0x90, 0x9c` in all
107 rows.

| Section | Target | Layout |
|---|---|---|
| H0 | `header[0]` | `+0` pointer to 4-track table (4 pointers, 4 count bytes at `+0x10..+0x13`, 8-byte key/value records); `+4` pointer to 0x1c spawn records; `+8` flag (1 in all rows); `+0x0c` u16 spawn count. Spawn record: u32 + 3 f32 position + 3 f32 scale. |
| H1 | `header[1]` | 9 pointers at `+0..+0x20`, 9 count bytes at `+0x24..+0x2c`; 3 groups of 3 tracks of 8-byte key/value records. |
| H2 | `header[2]` | pointer at `+0`, count byte at `+4`; 8-byte key/value records. |
| H3 | `header[3]` | 4 pointers at `+0..+0xc`, 4 count bytes at `+0x10..+0x13`; first 3 tracks are 8-byte key/value records, 4th track is 16-byte records (u32 frame + 3 f32). |
| H4 | `header[4]` | 4 raw bytes (`unknown_0_..unknown_3_`). |
| H5 | `header[5]` | 7 raw bytes (`unknown_0_..unknown_6_`); byte 0 base lifetime, byte 1 random percent, byte 3 ended-by-animation, byte 5 drawn-plain. |
| H6 | `header[6]` | 2 pointers at `+0..+4`, 2 count bytes at `+8..+9`; track 0 color (u32 frame, u32 5-5-5 RGB), track 1 alpha (u32 frame, u32 alpha). |
| H7 | `header[7]` | Variant A: 2 pointers at `+0..+4`, 2 count bytes at `+8..+9`; 16-byte scale records (u32 frame, f32 x, f32 y, f32 randomPercent). Variant B: pointer at `+0`, count at `+4`; one 16-byte scale track. |
| H8 | `header[8]` | Variant A: i16 base angle at `+0`, byte random at `+2`, pointer at `+4`, count at `+8`; 12-byte angle records (u32 frame, f32 angle, f32 randomPercent). Variant B: pointer at `+0`, count at `+4`; one 12-byte angle track. |

### Named refusals

The reader refuses with a named reason instead of guessing when:

- bytes are missing or shorter than the 36-byte header;
- header words 0..7 are not the proved offsets;
- `header[8]` is not `0xa4` or `0xa8`;
- a section block or record range is outside the member or points inside the header;
- a count/stride range runs past the member.

## Real-data result (107 rows)

Verified against the 107 decoded members extracted read-only from the workspace; the extraction
is temporary and is not in the repository.

- **107 parsed** / **0 named refusals** / 0 failures; 0 SHA-256 mismatches.
- **3,552 preview rows** = 2,910 keyframe/spawn records + 642 header/settings rows.
- **Max 39 rows** in two rows: `data/data/bin/btarc.nsarc!eb0430.chr!eb0430.beff` and its `.svn/text-base` duplicate `data/data/bin/btarc.nsarc!.svn/text-base/eb0430.chr.svn-base!eb0430.beff`.
- **104 variant A** / **3 variant B**.
- Sizes 416 to 580 bytes; 78 unique member SHA-256 values; 4 `.svn/text-base` duplicate rows.

Section row counts across the 107 files:

| Section | Rows |
|---|---:|
| Header | 107 |
| H0 root | 107 |
| H0 track | 428 |
| H0 spawn | 24 |
| H1 A / B / C | 321 / 340 / 321 |
| H2 track | 107 |
| H3 track | 321 |
| H3 position | 107 |
| H4 settings | 107 |
| H5 settings | 107 |
| H6 color | 110 |
| H6 alpha | 323 |
| H7 settings | 107 |
| H7 scale | 306 |
| H8 settings | 107 |
| H8 angle | 202 |

## Checks run

- `CompileAll2.ps1`: `compile ok`.
- `tests/readers/beff/Test-DqixBeffPreview.ps1` (Windows PowerShell `-STA`, synthetic bytes):
  34 checks passed (variant A, variant B, field decoding, named refusals, dynamic panel, bitmap,
  PNG export, loose `ShowMember`, missing-archive refusal).
- `Test-DqixGameplayData.ps1` (`-STA`): 38 existing gameplay-data checks passed.
- Real-data headless probe over all 107 extracted members: parsed 107, refused 0, failed 0,
  SHA mismatch 0, rows 3,552, max 39, variants 104/3.
- Real panel probe: `ShowMember` opened `b105040.chr!b105040.beff` (33 rows),
  `btarc.nsarc!eb0400.chr!eb0400.beff` (31 rows) and `z026120.chr!z026120.beff` (33 rows);
  each rendered a 900x600 bitmap; `ExportDisplayed` wrote a 43,071-byte PNG with SHA-256
  `257435dd85cbbfbbe3072b85a552e504aeba4ab4b05e6df40f312c44a2998ad1`. A separate loose `.beff`
  probe and slash/prefix nested member paths also opened; missing member refused by name.
- No exe build and no GUI screen test were run.

## Handoff for Agent 1

- Route tag: **`Effect tables`**.
- Route `effect-table` in `DqixAllFilesRoute.Route` to `Effect tables` (currently returns the
  named `No viewer for effect-table entries yet.` no-panel result).
- Host `DqixBeffPreviewPanel` in `DqixTextureViewer.OpenMember`:
  - package member: call `BeffPreviewPanel.ShowMember(archivePath, memberName)`. `archivePath`
    may be the top-level archive and `memberName` the nested path (`eb0400.chr!eb0400.beff`), or
    the staged loose `.beff` file and its member name;
  - loose `.beff`: call `BeffPreviewPanel.ShowBeff(File.ReadAllBytes(path), displayName)` or
    `ShowMember(path, fileName)`.
- Public methods: `DqixBeffPreview.Read`, `DqixBeffPreview.Refuse`, `DqixBeffPreview.Describe`,
  `DqixBeffPreview.RenderTableBitmap`, `DqixBeffPreview.ExportTableBitmap`;
  `DqixBeffPreviewPanel.ShowBeff`, `ShowMember`, `ExportDisplayed`, `ControlReport`,
  `RequiredControls`, `MissingControls`.
- Required controls: `BeffPreviewGrid`, `BeffPreviewSummary`, `BeffPreviewStatus`.
- All existing no-panel wording and shared files are untouched by Agent 2.
