# Screen layers (LI5): Wave 5 reader and preview panel (2026-12-17)

Agent 2, branch `work/agent2`, covering the commits up to the current tip. Read-only check of the 38 census
`screen-layer` rows. No ROM-derived asset is committed.

## Reference repository check

The six campaign reference repositories were checked at these exact commits on 2026-12-17.
Searches covered `LI5`, `.lia`, `lay_iie`, `lay_dama`, `lay_rrb`, `lay_glist`, `LAY_ITEMEQ`,
`#define LAY_`, `NDS\0`, `SetSubScreenLayers` and `ReadMainScreenLayers`.

| Repository | Exact commit | Files and functions checked | Used / verified / unknown |
|---|---|---|---|
| `ZevyaDev/dqix-decomp` (branch `decomp-matching`) | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | `config/usa/arm9/symbols.txt` lines 5839/5842; `src/Combat/Main/func_020daf20.cpp` `SetSubScreenLayers_020daf20`; `src/Combat/Main/func_020daf6c.cpp` `ReadMainScreenLayers_020daf6c`. Both functions read/write DS main/sub-screen layer masks, not an LI5 file. No `LI5`, `.lia`, `lay_iie` or `LAY_ITEMEQ` parser found. | **Used:** no decoding. **Verified:** no LI5 reader; screen-layer hits are DS DISPCNT/UI layer-mask code. **Unknown:** no field or palette join. |
| `DQIX/dqix-decomp` | `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | `git grep` for `LI5`, `.lia`, `lay_iie`, `LAY_ITEMEQ`, `#define LAY_` found no LI5/LIA reader. | **Used:** no. **Verified:** no LI5/LIA parser. **Unknown:** no field or palette join. |
| `DQIX-3DS` | `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | `git grep` for `LI5`, `.lia`, `lay_iie`, `LAY_ITEMEQ`, `#define LAY_` found no LI5/LIA reader. `docs/re/ASSET_FORMATS.md` lists DS 2D/text/archive formats but no LI5/LIA layout. | **Used:** no. **Verified:** no LI5/LIA parser. **Unknown:** no field or palette join. |
| `DQ9Recompiled` | `51dc7350d74e75c1ff252ae351fd226a90908842` | `scripts/ja-convert.py` line 619 `JP_IMAGES = {".pac", ".spr", ".ncgr", ".lia"}` names `.lia` only as an image file extension for language conversion. No LI5/LIA reader. | **Used:** no. **Verified:** `.lia` is treated as an image-copy extension only; no parser. **Unknown:** no field or palette join. |
| `Dragon-Quest-IX-Modern` | `052943b8ee519cea23e8d48d0baac214b489c8f3` | `git grep` found no `LI5`/`lay_iie`/`LAY_ITEMEQ`/`#define LAY_` reader; only a binary PNG name match (`tools/ui/equip-shop.png`), not code. | **Used:** no. **Verified:** no LI5/LIA parser. **Unknown:** no field or palette join. |
| `dqix-enhanced` | `49060dd7f1f44797264d44a157acfa60bfc13ab4` | No `LI5`, `.lia`, `lay_iie`, `LAY_ITEMEQ` or `#define LAY_` hits in the tracked files checked; no LI5/LIA reader. | **Used:** no. **Verified:** no LI5/LIA parser. **Unknown:** no field or palette join. |

No repository, file or function implements an LI5/LIA decoder. The layout record below is
therefore from our ROM samples and the existing repository notes, not from a reference decoder.

## What was used and verified on our ROM

- **Existing repo proof used:** `docs/specs/lia-screen-layer.md` and
  `tests/readers/screen/DqixScreenLayers.cs` already show the `LI5\0` header, 28-byte layer
  records, 32-byte name slots and even u16 tail on 38 of 38 census occurrences.
- **New ROM-only measurement:** the bytes between the layer table end (`0x0C`) and the name
  block start (`0x10`) are a whole number of **40-byte records** in all 38 occurrences. The
  existing validator did not name this block. Its fields stay raw; its printable bytes are only
  shown as an ASCII preview. In `lay_iie.lia` the 42 middle records contain text fragments such
  as `#define LAY_...`, but no join from those records to the layer records is proved.
- **Verified layout:** 38 of 38 parse with `DqixScreenLayerPreview.Read`; 0 refused.
- **Unknown:** the meaning of the 28-byte layer fields, the 40-byte middle fields and the tail
  u16 values; whether a layer references a BNCG/BNCL/BNSC screen or a texture bank. No layer is
  drawn and no palette/graphics join is claimed.

## Proved file layout

All offsets are little endian. The reader accepts the measured layout and refuses a mismatch by
name.

| Offset / range | Size | Meaning |
|---|---:|---|
| `0x00` | 4 | `LI5\0` |
| `0x04` | 4 | Header size, 28 |
| `0x08` | 4 | `NDS\0` tag |
| `0x0C` | 4 | Layer table end (`28 + 28 × count`) |
| `0x10` | 4 | Name block start (`0x0C + 40 × middleCount`) |
| `0x14` | 4 | Tail start (`0x10 + 32 × nameSlots`) |
| `0x18` | 4 | Layer count (13..57 in the 38 rows) |
| `0x1C` | 28 × count | Layer records: 14 raw u16 fields; no field names proved |
| layer table end | 40 × middleCount | Middle records: 20 raw u16 fields; no field names proved |
| name block start | 32 × nameSlots | NUL-terminated names, ASCII or Shift-JIS (2 slots; 4 in the five `lay_rrb` members) |
| tail start | even bytes | u16 values; 9..42 values in the 38 rows |

`lay_iie.lia` (3,452 B, SHA-256
`2958504d5610b00158a88814ba1ea35b32a706c7a2d74bcc3acda8e381fcef23`) has 57 layer
records, 42 middle records, 2 name slots (`仮そうび`, `tmp`) and 42 tail u16 values.

## Render limits (named)

No layer is drawn. The 28-byte layer fields and 40-byte middle fields have no proved names, and
no graphics or palette source is proved for LI5: there is no proved join to `.bncg` (CHAR),
`.bncl` (PALT), `.bnsc` (SCRN) or a texture bank. The preview is a raw record grid with an
ASCII preview and PNG export; it is not a rendered screen.

## Reader and panel

- `DqixScreenLayerPreview.Read(byte[] storedBytes, string name)` returns `Status` (`ok` or
  `refused`), `Reason`, `Family` (`screen-layer`), `Layout`, `Note`, `RenderLimits`,
  `SourceSHA256`, `StoredLength`, `DecodedLength`, `LayerCount`, `MiddleCount`, `NameSlots`,
  `TailCount`, `Records`, `LayerTableEnd`, `NameBlockStart`, `TailStart`, `Names`,
  `NameEncodings`, `TailValues`, `LayerRecordValues`, `MiddleRecordValues`, dynamic `Columns`,
  `ColumnWidths` and `Rows`.
- Grid rows are the layer records followed by the middle records. Columns are `kind`, `index`,
  `offset`, `u00`..`u19`, `text` (24 columns). A layer row fills `u00`..`u13`; a middle row
  fills `u00`..`u19`; both show a printable ASCII preview in `text`.
- `DqixScreenLayerPreview.Refuse(name, reason)`, `Describe()`,
  `RenderTableBitmap(width, height, maxRows)` and `ExportTableBitmap(...)` follow the existing
  preview conventions in `DqixGameplayData.cs`.
- `DqixScreenLayerPreviewPanel` shows the rows in `ScreenLayerPreviewGrid` with
  `ScreenLayerPreviewSummary` and `ScreenLayerPreviewStatus`, and exposes
  `ShowLayers(bytes, name)`, `ShowMember(archivePath, memberName)`, `ExportDisplayed(...)`,
  `ControlReport()`, `RequiredControls` and `MissingControls(report)`.
- `ShowMember` reads a loose `.lia` file directly. For a package, it walks `DqixArchiveTree`
  and nested `!`/`/` member paths, so `lay_rrb.gp2` with `lay_rrb_it.lia` and `bgii21.gp2`
  with `bgii21_it.pac!lay_iie.lia` both open.
- Named refusals include: `refused: no bytes.`, a length shorter than 28, bad `LI5\0` or
  `NDS\0` tags, header size not 28, layer count outside 1..4096, wrong layer table end,
  descending/outside block offsets, a middle block not a multiple of 40, a name block not a
  positive multiple of 32, and an odd tail byte count.

## Real-data result (38 rows)

Verified against all 38 census `screen-layer` occurrences resolved from the USA ROM with the
existing `DqixPerFilePass.Resolve` and read with the new reader:

- **38 resolved / 38 parsed / 0 refused**.
- **1,290 layer records**, **974 middle records**, **86 name slots**, **974 tail u16 values**.
- **2,264 preview grid rows**; maximum **99 rows** at `data/data/ani/lay_iie.lia` (57 layer +
  42 middle records).
- **5 four-slot members** (`lay_rrb.gp2!lay_rrb_<lang>.lia`); all other occurrences have 2 slots.
- Real headless panel probe:
  - `lay_iie.lia` via `ShowLayers`: 99 rows, bitmap 960×540, PNG export 40,920 bytes
    SHA-256 `ffd4f0fd364afae6996ebb80da28b966642c0c6abec00003202a4ca5ccae17d1`;
  - loose `ShowMember` on `lay_iie.lia`: 99 rows;
  - `ShowMember` on `lay_rrb.gp2` with `lay_rrb_it.lia`: 62 rows, 4 name slots;
  - nested `ShowMember` on `bgii21.gp2` with `bgii21_it.pac!lay_iie.lia`: 99 rows;
  - `MissingControls` was empty.
- The test dump and exported PNG are temporary and are not in the repository.

## Checks run

- `CompileAll2.ps1`: `compile ok`.
- `tests/readers/screenlayer/Test-DqixScreenLayerPreview.ps1` (Windows PowerShell `-STA`,
  synthetic bytes): 33 checks passed (header, 3 layer records, 2 middle records, 2- and 4-slot
  names, tail, 24-column grid, named refusals, bitmap, PNG export, refusal clearing, loose
  `ShowMember`, missing archive).
- `Test-DqixGameplayData.ps1` (`-STA`): 38 existing gameplay-data checks passed.
- Real-data probe over all 38 census occurrences: 38 parsed, 0 refused, 2,264 rows.
- No exe build and no GUI screen test were run.

## Handoff for Agent 1

- Route tag: **`Screen layers`**.
- Route `screen-layer` in `DqixAllFilesRoute.Route` to `Screen layers` (currently returns the
  named `No viewer for screen-layer entries yet.` no-panel result).
- Host `DqixScreenLayerPreviewPanel` in `DqixTextureViewer.OpenMember`:
  - package member: call `ScreenLayerPreviewPanel.ShowMember(archivePath, memberName)`.
    `archivePath` may be the loose/staged package and `memberName` the nested path
    (`bgii21_it.pac!lay_iie.lia` or slash form);
  - loose `.lia`: call `ScreenLayerPreviewPanel.ShowLayers(File.ReadAllBytes(path), displayName)`
    or `ShowMember(path, fileName)`.
- Public methods: `DqixScreenLayerPreview.Read`, `DqixScreenLayerPreview.Refuse`,
  `DqixScreenLayerPreview.Describe`, `DqixScreenLayerPreview.RenderTableBitmap`,
  `DqixScreenLayerPreview.ExportTableBitmap`; `DqixScreenLayerPreviewPanel.ShowLayers`,
  `ShowMember`, `ExportDisplayed`, `ControlReport`, `RequiredControls`, `MissingControls`.
- Required controls: `ScreenLayerPreviewGrid`, `ScreenLayerPreviewSummary`,
  `ScreenLayerPreviewStatus`.
- All existing no-panel wording and shared files are untouched by Agent 2.
