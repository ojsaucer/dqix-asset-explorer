# Script DAT (param.pac p_50x.dat): Wave 4 reader and preview panel (2026-12-17)

Agent 2, branch `work/agent2`, covering the commits up to the current tip. Read-only check of the 13 census `script` DAT rows.
No ROM-derived asset is committed.

## Reference repository check

The six campaign reference repositories were checked at these exact commits on 2026-12-17.

| Repository | Exact commit | Files and functions found | Used |
|---|---|---|---|
| `ZevyaDev/dqix-decomp` (branch `decomp-matching`) | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | `src/Grotto/Main/TreasureMapFileData.cpp` `DetailedTreasureMapData::LoadLegacyBossStats`; `include/Grotto/Main/DetailedTreasureMapData.h` `LegacyBossStats` (`maxHP`, `maxMP`, `agility`, `attack`, `defense`, `alternateVersion`, `rewardExp`, `rewardGold`, `dropListIndex`, `numLevelUpMoves`, `LevelUpMove levelUpMoves[10]`). It loads `data/tmap/param.pac`, gets `p_<base>.dat` with `GetFileInNarc`, uses stride `0x18`, reads level rows at `stride * (level - 1)`, and reads the move count at `stride * 99` followed by 4-byte moves. | Yes |
| `DQIX/dqix-decomp` | `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | Same `src/Grotto/Main/TreasureMapFileData.cpp` `DetailedTreasureMapData::LoadLegacyBossStats` and `include/Grotto/Main/DetailedTreasureMapData.h` `LegacyBossStats`; the two files are byte-identical. | Yes |
| `dqix-enhanced` | `49060dd7f1f44797264d44a157acfa60bfc13ab4` | `tools/cheats/catalog.py` `legacy_bosses` parses the NARC (`BTAF`/`BTNF`/`GMIF`), `p_<base>.dat`, and 24-byte rows in its own order (`HP u32, MP u32, attack u16 at +0x08, defense u16 at +0x0A, agility u16 at +0x0C, band u8, EXP u32, gold u32, u8`). `runtime/forcebtl.c` documents the 24-byte row and byte `0x0E` band; `runtime/mod_cheats.c` documents the legacy-level stats switch. | Yes |
| `DQIX-3DS` | `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | No `param.pac` or `p_50x.dat` reader. `docs/re/ROM_INVENTORY.md` lists `data/tmap` as 2 files only; no param layout. | No |
| `DQ9Recompiled` | `51dc7350d74e75c1ff252ae351fd226a90908842` | No `param.pac` or `p_50x.dat` reader; no `tmap` table in `scripts/`. | No |
| `Dragon-Quest-IX-Modern` | `052943b8ee519cea23e8d48d0baac214b489c8f3` | No `param.pac` reader. `runtime/mapmarks.c` `TMAP` is a treasure-map RAM address, not this file. | No |

### What was used, verified, and left unknown

- **Used:** the two decomp `LoadLegacyBossStats` readers for the 24-byte row fields, the 99-row
  stride, the move count at `2376` and the 4-byte move slots; `dqix-enhanced` `legacy_bosses`
  for the NARC member naming and the remaining row fields. The sources **disagree** on the
  three u16 values at `+0x08`, `+0x0A` and `+0x0C`: `ZevyaDev`/`DQIX` `LegacyBossStats` names them
  `agility`, `attack`, `defense`; `dqix-enhanced` `legacy_bosses` names them `attack`, `defense`,
  `agility`. The reader keeps the `ZevyaDev`/`DQIX` decode and does not claim those three labels
  are proved.
- **Verified on our ROM:** all 13 `param.pac` members (`p_500..p_508`, `p_511..p_514`) are
  2,417 bytes, stored and decoded (not LZ10/LZ11). The first four bytes are the level-1 `max_hp`
  of that member, **not** an LZ10 type byte: 4 of 13 members (`p_500`, `p_501`, `p_504`, `p_506`)
  start `4C 1D 00 00` (`max_hp = 7500`), while `p_502` starts `64 19 00 00` (`max_hp = 6500`);
  the other members start with their own `max_hp` values from 6,000 to 8,500. All 13 have 99 level
  rows, a move count of 4 to 9, 10 fixed 4-byte move slots (unused slots are zero), and total
  length 2,417 bytes. `alternate_version` is 1, 2 or 3 in all 1,287 rows. The reader Note shows the
  current member's head and `max_hp`.
- **Unknown:** the order of the three stat labels at `+0x08`, `+0x0A` and `+0x0C` (the bytes
  prove three u16 values and their offsets, but the two references disagree on the names); the
  meaning of `drop_list_index` beyond its name; the runtime effect of the records; and the
  `p_<base>` mapping to a named monster (the reader shows the raw ids only). The existing spec
  `docs/specs/param-blocks.md` is not edited here; it records the earlier ROM-only framing.

## Proved layout

`data/data/tmap/param.pac` is a NARC with 13 members, each 2,417 bytes. The row size, offsets
and widths are proved; the labels of the three u16 words at `+0x08`, `+0x0A` and `+0x0C` are
not proved because the references disagree. The table shows the reader's names from
`ZevyaDev`/`DQIX`; `dqix-enhanced` names the same offsets `attack`, `defense`, `agility`.

| Range | Size | Field |
|---|---:|---|
| `0x0000..0x0947` | 99 × 24 B | Level rows, level 1..99 |
| `+0x00` | u32 | `max_hp` (level-1 value is also the member's first four bytes) |
| `+0x04` | u32 | `max_mp` |
| `+0x08` | u16 | reader `agility` (`ZevyaDev`/`DQIX`; `dqix-enhanced` calls this `attack`; label order not proved) |
| `+0x0A` | u16 | reader `attack` (`ZevyaDev`/`DQIX`; `dqix-enhanced` calls this `defense`; label order not proved) |
| `+0x0C` | u16 | reader `defense` (`ZevyaDev`/`DQIX`; `dqix-enhanced` calls this `agility`; label order not proved) |
| `+0x0E` | u8 | `alternate_version` (1..3) |
| `+0x0F` | u32 | `reward_exp` |
| `+0x13` | u32 | `reward_gold` |
| `+0x17` | u8 | `drop_list_index` |
| `0x0948` | u8 | `num_level_up_moves` (0..10) |
| `0x0949..0x0970` | 10 × 4 B | Move slots: u16 `move_id`, u8 `learn_level`, u8 `announce_learn`; only the first count slots are valid |

## Reader and panel

- `DqixScriptDatPreview.Read(byte[] storedBytes, string name)` returns `Status` (`ok` or
  `refused`), `Family` (`script-dat`), `Layout`, `Reason`, `Note`, `SourceSHA256`, `StoredLength`,
  `DecodedLength`, `Records`, `LevelRows`, `MoveRows`, `MoveCount`, dynamic `Columns`,
  `ColumnWidths` and `Rows`.
- Columns: `kind`, `level`, `max_hp`, `max_mp`, `agility`, `attack`, `defense`,
  `alternate_version`, `reward_exp`, `reward_gold`, `drop_list_index`, `move_id`, `learn_level`,
  `announce_learn`.
- `DqixScriptDatPreview.Refuse(name, reason)`, `Describe()`, `RenderTableBitmap(width, height, maxRows)`
  and `ExportTableBitmap(...)` follow the existing preview conventions in `DqixGameplayData.cs`.
- `DqixScriptDatPreviewPanel` shows the rows in `ScriptDatPreviewGrid` with summary/status labels
  and exposes `ShowDat(bytes, name)`, `ShowMember(archivePath, memberName)`, `ExportDisplayed(...)`,
  `ControlReport()`, `RequiredControls` and `MissingControls(report)`.
- `ShowMember` accepts a loose `.dat` path directly and package members through
  `DqixArchiveTree.Read`.
- Named refusals: null bytes (`refused: no bytes.`), a length other than 2,417,
  a move count above 10, and a missing archive/member.

## Real-data result (13 rows)

Verified against the 13 decoded members read from `data/data/tmap/param.pac`:

| Member | Bytes | Level rows | Move rows | Rows |
|---|---:|---:|---:|---:|
| `p_500.dat` | 2,417 | 99 | 4 | 103 |
| `p_501.dat` | 2,417 | 99 | 6 | 105 |
| `p_502.dat` | 2,417 | 99 | 4 | 103 |
| `p_503.dat` | 2,417 | 99 | 5 | 104 |
| `p_504.dat` | 2,417 | 99 | 8 | 107 |
| `p_505.dat` | 2,417 | 99 | 5 | 104 |
| `p_506.dat` | 2,417 | 99 | 7 | 106 |
| `p_507.dat` | 2,417 | 99 | 5 | 104 |
| `p_508.dat` | 2,417 | 99 | 6 | 105 |
| `p_511.dat` | 2,417 | 99 | 6 | 105 |
| `p_512.dat` | 2,417 | 99 | 6 | 105 |
| `p_513.dat` | 2,417 | 99 | 9 | 108 |
| `p_514.dat` | 2,417 | 99 | 6 | 105 |

- **13 parsed** / **0 refused** / **1,364 preview rows** = **1,287 level rows** + **77 move rows**.
- `p_500.dat` starts `4C 1D 00 00` (`max_hp = 7500`); it ends at `max_hp = 15066` at level 99.
- Real headless panel probe: `ShowMember(param.pac, "p_500.dat")` parsed 103 rows; rendered a
  960x540 bitmap; `ExportDisplayed` wrote a PNG (SHA-256
  `2cea43a398964d64c4b49d33ed134d8344a7696314b5502eda841f9d3b1637ec`); loose `ShowMember`
  parsed the same 103 rows; `MissingControls` was empty.
- The test dump and exported PNG are temporary and are not in the repository.

## Checks run

- `CompileAll2.ps1`: `compile ok`.
- `tests/readers/scriptdat/Test-DqixScriptDatPreview.ps1` (Windows PowerShell `-STA`, synthetic
  bytes): 20 checks passed (99 level rows, 2 move rows, field decoding, move rows, note reference
  and current-member head, named refusals, panel grid, controls, bitmap, PNG export, refusal
  clearing, loose `ShowMember`, missing archive).
- `Test-DqixGameplayData.ps1` (`-STA`): 38 existing gameplay-data checks passed.
- Existing `tests/readers/nat/Test-DqixNatPreview.ps1` and
  `tests/readers/sounddefines/Test-DqixSoundDefinesPreview.ps1` still pass (31 and 24 checks).
- Real-data headless probe over all 13 `param.pac` members: 13 parsed, 0 refused, 1,364 rows.
- No exe build and no GUI screen test were run.

## Handoff for Agent 1

- Route tag: **`Script DAT`**.
- In `DqixAllFilesRoute.Route`, handle these rows **before** the generic `row.IsRefused` check:
  when `category == "script"` and (`format == "DAT"` or `extension == ".dat"`), return
  `Viewer("Script DAT")`. The inventory still marks the 13 rows refused with
  `refused: type byte is not LZ10.`; that is the old LZ10 probe, not this layout. The current
  route returns `Refused entry: refused: type byte is not LZ10.` for them.
- Host `DqixScriptDatPreviewPanel` in `DqixTextureViewer.OpenMember`:
  - package member: call `ScriptDatPreviewPanel.ShowMember(archivePath, memberName)`;
  - loose `.dat`: call `ScriptDatPreviewPanel.ShowDat(File.ReadAllBytes(path), displayName)` or
    `ShowMember(path, fileName)`.
- Public methods: `DqixScriptDatPreview.Read`, `DqixScriptDatPreview.Refuse`,
  `DqixScriptDatPreview.Describe`, `DqixScriptDatPreview.RenderTableBitmap`,
  `DqixScriptDatPreview.ExportTableBitmap`; `DqixScriptDatPreviewPanel.ShowDat`, `ShowMember`,
  `ExportDisplayed`, `ControlReport`, `RequiredControls`, `MissingControls`.
- Required controls: `ScriptDatPreviewGrid`, `ScriptDatPreviewSummary`, `ScriptDatPreviewStatus`.
- All existing no-panel wording and shared files are untouched by Agent 2.
