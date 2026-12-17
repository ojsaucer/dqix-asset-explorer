# Script DAT (param.pac p_50x.dat): Wave 4 reader and preview panel (2026-12-17)

Agent 2, branch `work/agent2`, covering the commits up to the current tip. Read-only check of the 13 census `script` DAT rows.
No ROM-derived asset is committed.

## Canonical inventory update (2026-12-17, later commit)

Canonical `1ea3543` (merged into `993fc4d`) applied the Script DAT rule to the inventory probe.
The canonical inventory now has 71,842,366 bytes, SHA-256
`8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`, 104,031 rows. The 13
`fat:7513!0` through `fat:7513!12` rows are `ParsingStatus: validated` with an empty
`ParseMessage`, and the inventory summary `RefusedEntries` is 296 (was 309). Routing counts are
unchanged. The earlier inventory SHA-256
`7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` with the old
`refused: type byte is not LZ10.` message is history.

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
- Full-row Script DAT export evidence (canonical inventory `8710c8d0...`, 104,031 rows, all 13
  DAT rows `validated`): all 13 `ShowMember(param.pac, <member>)` calls parsed (13/13, 0 refused,
  1,364 rows = 1,287 level + 77 move); `ExportDisplayed` wrote 13 PNGs at 960x540 (492,982 B
  total, 13 distinct SHA-256), 0 refused. Per-member PNG SHA-256:
  - `p_500.dat` (37,803 B) `2cea43a398964d64c4b49d33ed134d8344a7696314b5502eda841f9d3b1637ec`
  - `p_501.dat` (37,791 B) `f35286573b7b8b612b58a2fffbb358bf5626228010d48cddb3d103d1681f4639`
  - `p_502.dat` (37,653 B) `c94121909eaf4581f73ccb5136d3508d4a957b1ae75aa85b0ea6dbc7b2974cf6`
  - `p_503.dat` (38,305 B) `714439da9005c20259a0b79227de37078fbb1a30eed970016fb586d8b0627fb9`
  - `p_504.dat` (37,792 B) `67f240010cb422c16fc4a3df219d1a06f64b206fb3c1a925ca04cc27b9ab4dfa`
  - `p_505.dat` (38,186 B) `b919e7ee0f492ecb7c0fbe9ffa567d7baec6049c50ab42859f7094bfa185a0ec`
  - `p_506.dat` (37,625 B) `ef2f8d97f1c2199dbe94716c74c1fa8ad9156405590bd1a225ae3a967050b2af`
  - `p_507.dat` (37,770 B) `bf5eb2e08f73e55a7161a6da3d0813ccc1f29d52fb37aeb71430c4cffb9fb6cb`
  - `p_508.dat` (37,775 B) `367e0c427b0959738ee15c3a693f2cc8d143f116f03f5c58de9f69a20f80876d`
  - `p_511.dat` (37,855 B) `b68d84bba75fc0d3aaa2763aca739a084c9d9b5e260b1c9d0378f21cbcddc8de`
  - `p_512.dat` (37,851 B) `7a62eb685729cd1071ec9174cf71de0eb6d646e11d22d26f08e241c0b7202ba1`
  - `p_513.dat` (38,197 B) `7728374f571d186e5451bbd8ca7ed08bc780e88a5d793972fd1d4a06b8a85ba2`
  - `p_514.dat` (38,379 B) `c3fac2d83594382232cbba2f481d954ae530a7d07605e566e5a1a4d73d07d599`
- `Test-DqixScriptDatIndependent.ps1` (Agent 4 independent review test, canonical inventory
  SHA-256 `8710c8d0...`): **171 checks passed**; 13 parsed / 0 refused / 1,364 rows / 19,096
  cells compared; panel PNG SHA-256 `2cea43a3...37ec`.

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
- Full-row Script DAT panel export probe over all 13 `param.pac` members: 13/13 parsed,
  13/13 PNG exports, 0 refused, 492,982 B total.
- `tests/readers/scriptdat/Test-DqixScriptDatIndependent.ps1` (Windows PowerShell `-STA`, real
  canonical inventory `8710c8d0...` and workspace): 171 checks passed; 13 parsed, 0 refused,
  1,364 rows, 19,096 cells; panel PNG SHA `2cea43a3...37ec`.
- No exe build and no GUI screen test were run.

## Handoff for Agent 1

- Route tag: **`Script DAT`**.
- In `DqixAllFilesRoute.Route`, handle these rows **before** the generic `row.IsRefused` check:
  when `category == "script"` and (`format == "DAT"` or `extension == ".dat"`), return
  `Viewer("Script DAT")`. Canonical inventory `1ea3543` now marks the 13 rows `validated`
  with an empty `ParseMessage`; the old `refused: type byte is not LZ10.` message
  (inventory SHA-256 `7087e312...d4802`) is history. The route still handles `script/DAT`
  before the generic refused-row check.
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
