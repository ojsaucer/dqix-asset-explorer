# NAT data tables: Wave 1 reader and preview panel (2026-12-17)

Agent 2, branch `work/agent2`, covering the commits up to the current tip. Read-only check of the 303 census `data-table` rows, grouped by
header and layout. No ROM-derived asset is committed.

## Reference repository check for NAT

The six campaign reference repositories were re-cloned shallow and checked at these exact commits
on 2026-12-17. All six contain a NAT reader or NAT-backed table reader.

| Repository | Exact commit | Files and functions found |
|---|---|---|
| `ZevyaDev/dqix-decomp` (branch `decomp-matching`) | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | `include/Resource/StringList.h`: `StringList::NATData` (`numEntries_0_0_` bits 0-11, `stringSectionSize_0_c_` bits 12-30, `initialized_0_1f_` bit 31; `GetNumEntries`, `GetTableSize`, `GetStringSectionSize`, `IsInitialized`, `MarkInitialized`, `FixStringPointer`, `ForEach`, `Prepare`, `BinarySearch`, `LoadFromMemory`, `VerifySize`, `GetString`). `src/Resource/StringList.cpp`: `StringList::NATData::Prepare` (`tableData_4_ = data + 4`, `stringData_8_ = data + GetTableSize() + 4`), `VerifySize` (`4 + entries * 8 + stringSectionSize`), `ConvertOffsetsToPointers`, `StringList::NATData::LoadFromMemory`, `StringList::LoadFromMemory`, `LoadSubsetFromMemory`, `GetStringFromNAT`, `GetNAT`. `src/Resource/GameStrings.cpp`: loads `data/prm/article.gp2::article_<LG>.nat` and `data/bin/strstd.gp2::strstd_<LG>.nat` through `StringList::LoadFromMemory`. |
| `DQIX/dqix-decomp` | `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | Same `include/Resource/StringList.h`, `src/Resource/StringList.cpp` and `src/Resource/GameStrings.cpp` NATData/Prepare/VerifySize/LoadFromMemory/GetStringFromNAT/GetNAT records as `ZevyaDev/dqix-decomp`. |
| `DQIX-3DS` | `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | `tools/dqixnat.py`: `NatError`, `Entry`, `Nat`, `parse` (control count low 12, string size bits 12-30, initialized bit 31; table at `4 + count * 8`; records `int16 index` at +0 and `u32 offset` at +4; string section; `summarize`). `tools/dqixitem.py`: `parse_names` (itemname), `parse_items` (itemdt category), `parse_bag`, `summarize_names`, `summarize_items`. `docs/re/ITEM_TABLE.md`: itemname and itemdt category layouts and counts. `tools/tests/test_tools.py`: NAT tests. |
| `DQ9Recompiled` | `51dc7350d74e75c1ff252ae351fd226a90908842` | `scripts/dq9_text_table.py`: `Nat`, `parse_nat`, `Nat.string`, `string_args` (head `u32` count low 12 and pool size << 12; records all the same size, 8 bytes in menu string tables and 16 in itemname; pool offsets relative to the pool). `scripts/ja-map.py`: `NatView`, `match_nat_to_table`, `match_restructured`. `scripts/ja-strings.toml` and `scripts/ja-files.toml` list `bstr*.nat`, `strbtl.nat`, `strstd.nat`, `article.nat`, `ttlname0/1`, `qtutomsg`, `itemexpl`, `itm_mob`, `item_tmn` and other NAT tables. |
| `Dragon-Quest-IX-Modern` | `052943b8ee519cea23e8d48d0baac214b489c8f3` | `runtime/mapmarks.c`: `load_names` (itemname), `mon_name` (mon_list), `icon_of` (combined itemdt), `load_equip`/`romdata_equip` (category itemdt equipment stats), `item_name`. `runtime/multiuse.c`: `item_name` (itemname). `runtime/trophies.c`: `read_names` (mon_list). |
| `dqix-enhanced` | `49060dd7f1f44797264d44a157acfa60bfc13ab4` | `runtime/enemy_info.c`: `nat_text` (generic NAT), `load_words` (strstd and itemname), `load` (mon_btldata and mon_data). `runtime/transmog_items.c`: `transmog_write_items` (itemname). `tools/cheats/rom_text.py`: `item_names`, `nat_table`, `monster_names_all`/`monsters` (mon_list). |

### Comparison with the proved layouts

- **Generic NAT (confirmed, and one error corrected).** `StringList::NATData` and `dqixnat.py`
  confirm a 4-byte control word (count low 12, string size bits 12-30, initialized bit 31), then
  `count` 8-byte records (`int16 index`, 2 padding, `u32 offset`), then the string section; length
  is `4 + count * 8 + string_size`. Our `ParseItemExpl` and `ParseStride` (for `strstd`) already
  matched this. Our `ParseStringBank` did **not**: it treated the first 8-byte record as part of a
  12-byte head and skipped it. It is now the generic NAT layout. The 42 string-bank files now
  produce **10,560 rows** (was 10,518; the 42 first records are restored). `ParseItemExpl` now also
  checks the string-size closure. `ParseBstr` is the generic NAT count=1 case; its 125 files match
  and its note now records the reference.
- **`itemname` (confirmed).** `DQIX-3DS/dqixitem.py` `parse_names`, `docs/re/ITEM_TABLE.md`,
  `dqix-enhanced/runtime/transmog_items.c` and `tools/cheats/rom_text.py` `item_names` confirm
  16-byte records `(singular offset, plural offset, grammar word, item id)`, text base
  `4 + 16 * count`, and offsets relative to the smallest offset. Our id walk finds 1,178 ids in
  all five languages; the smallest offset is 0 in all five. `DQIX-3DS` reads the count as a `u16`
  at +0, which matches English only; the other four languages carry string-size bits in the upper
  nibble, and the low 12 bits are 1,178 in all five. No parse error; the note now records this.
- **`itemdt` category tables (confirmed, and errors corrected).** For the `itemdt_t` tools tables,
  `DQIX-3DS/dqixitem.py` `parse_items` and `docs/re/ITEM_TABLE.md` confirm the 32-byte head,
  count in the low 16 bits, and 32-byte records (item id in the low 16 bits of word 1, selling
  price in the high 16 bits, asking code in the low 16 bits of word 2). Equipment categories do
  not use that 32-byte head: `Dragon-Quest-IX-Modern/runtime/mapmarks.c` `load_equip`/`romdata_equip`
  gives a 16-byte head with item records at `0x10`, key at `+0x14`, stats record index in bits
  12..23 of `+8`, stats records at `0x10 + 32N`, and signed stat bitfields (`OFF`
  `{32,42,96,106,116,128,138,148,64}`, `WID` `{10,10,10,10,12,10,10,10,10}`; mending is 10 bits at
  128). Our `ParseItemEquipment` was **wrong**: it read records at `32N + 32k` and joined the
  names block in entry order. It now reads the reference layout and uses the 10-bit mending width;
  the names block at `64N + 100` is still validated for closure and count, but its order is not
  joined (names come from `itemname` by item id). The 39 equipment files still produce 4,537 rows.
  `ParseItemTools` already read records at 32 and now uses the low-16-bit count; its names block
  stays unjoined.
- **Combined `itemdt` (references disagree; refusal kept).** `DQIX-3DS/dqixitem.py` `parse_items`
  reads combined `itemdt` records at `0x20`; `Dragon-Quest-IX-Modern/runtime/mapmarks.c` `icon_of`
  scans combined `itemdt` records from `0x0C` with the key at `+0x18`. The references disagree on
  the record start, so the 5 combined `itemdt` rows keep a named refusal; the reason now records
  the disagreement.
- **`mon_list` (confirmed).** `Dragon-Quest-IX-Modern/runtime/mapmarks.c` `mon_name`,
  `runtime/trophies.c` `read_names`, `dqix-enhanced/runtime/enemy_info.c` `load` and
  `tools/cheats/rom_text.py` `monster_names_all`/`monsters` confirm 32-byte records, name offset
  at +8, number at +12 (or +0x1A in trophies), and text base `4 + 32 * count`. Our `ParseMonList`
  matches; 5 files, 1,725 rows.
- **`mon_data` (confirmed).** `dqix-enhanced/runtime/enemy_info.c` `load` confirms count low 12,
  28-byte records, name offset at +0, id at +8, family bits 7-10 at +10, and bestiary number at
  +16. Our `ParseMonData` matches; 5 files, 2,190 rows.
- **`mon_btldata` (confirmed, and three errors corrected).** `dqix-enhanced/runtime/enemy_info.c`
  `load` confirms count low 12 (`rd32(b) & 0xFFF`), 132-byte records, id bits 0-11 at +0, drops at
  +4/+6, EXP at +8, gold at +12, HP/MP/attack/defence/agility at +92, and **22** resistances at
  +108. Our `ParseMonBattle` used the low 15 bits for the id, read only 21 resistance bytes and did
  not mask the count. It now masks the count to the low 12 bits, uses bits 0-11 and 22 resistance
  bytes. Bits 12-14 were zero on all 438 rows of our ROM, so the id values did not change; the
  count head is `0x000001B6` (438), so the 438 rows stay the same; the resistance column now has
  22 values. 1 file, 438 rows.
- **`bstr` (confirmed as generic NAT count=1).** `DQ9Recompiled/scripts/ja-map.py` describes
  `bstr*.nat` as a PAL `(id, string)` NAT; `dq9_text_table.py` `Nat` and `DQIX-3DS/dqixnat.py`
  `parse` confirm the generic layout. Our 125 `bstr` files are the count=1 case; no parse error.
- **No reference implementation found.** `itemplace2`, `itemdrop2`, `item_tmn`, and the stride
  families other than `strstd` have no NAT reader in the six repositories. Their ROM-only layouts
  stay as proved and are not changed. The `itemdt_b_es` names-count refusal, `itemdt_def` refusal,
  `enchab`, `mons_info2` and `verinfo` refusals also stay; no reference covers them.

## Reader and panel

- `DqixNatPreview.Read(byte[] storedBytes, string name)` reads one decoded NAT member and returns
  `Status` (`ok` or `refused`), `Family`, `Layout`, `Reason`, `Note`, `SourceSHA256`, dynamic
  `Columns`, `Rows` and `Records`.
- `DqixNatPreview.Refuse(name, reason)`, `Describe()`, `RenderTableBitmap(width, height, maxRows)`
  and `ExportTableBitmap(...)` use the same conventions as the existing preview classes in
  `DqixGameplayData.cs`.
- `DqixNatPreviewPanel` shows the dynamic table in `NatPreviewGrid` with summary/status labels,
  and exposes `ShowNat(bytes, name)`, `ShowMember(archivePath, memberName)`, `ExportDisplayed(...)`,
  `ControlReport()`, `RequiredControls` and `MissingControls(report)`.
- `ShowMember` uses `DqixArchiveView.Read` for GPC2/NARC/PAC packages (`member.Data` is already
  decoded) and also accepts a loose `.nat` path directly. `DqixNatPreview.Read` does not attempt
  wrapper decompression; `actdamage_a` starts with `0x11` as its count and is not LZ11.

## Real-data result (303 rows)

Verified against the 303 decoded members from the Wave 1 read-only workspace dump:

- **289 parsed** / **14 named refusals** / 0 crashes or empty reasons.
- **55,817 preview rows** across the parsed files.
- The test dump is temporary and is not in the repository.

### Layout groups parsed

| Layout | Files | Preview rows | Notes |
|---|---:|---:|---|
| bstr text (generic NAT count=1) | 125 | 125 | member number matches u32 at +0x04 in all 125; control word halves stay raw |
| generic NAT string bank (4-byte control, 8-byte id/offset records, text section) | 42 | 10,560 | `ttlname0/1`, `actmsg`, `actexp`, `itm_mob`, `article`, `strbtl`, `qtutomsg`, `res`, `item_fn_div`; first record restored |
| itemexpl (generic NAT, 8-byte item-id/text-offset entries) | 10 | 11,780 | 1,178 entries per language; text base `4 + 8 x count`; string-size closure checked |
| itemname (16-byte records, name/plural tail) | 5 | 5,890 | id walk 1,178; head low 12 bits = 1,178; min offset 0; grammar words raw |
| equipment stats tables (item records at 0x10, stats at 0x10+32N) | 39 | 4,537 | 8 categories x 5 languages minus `itemdt_b_es`; names block validated but not joined |
| itemdt_t tools (32-byte records, 68-byte gap, names block) | 5 | 1,170 | count low 16; names not joined because record/name order is not proved |
| mon_data (28-byte records + string block) | 5 | 2,190 | 438 x 28-byte records per language; name/code/plural offsets and bestiary number |
| mon_list (32-byte records + string block) | 5 | 1,725 | 345 x 32-byte records per language; name/code/bestiary number |
| mon_btldata (u32 count + 132-byte records) | 1 | 438 | id bits 0-11; 22 resistance bytes at +108; bit 15 set on 388 of 438 rows |
| stride families | 37 | 12,002 | actdt_a/b 60, mon_trv1/2 8, skl_art 16, strstd 8, tv 32, expadj 4, actdamage_a/b 8, actname 8, itembtlprm 44, mon_moddata 64 |
| item_tmn (16-byte records + tail names) | 5 | 350 | record-to-name order not proved, names not joined |
| itemplace2 / itemdrop2 (8-byte value/id-word records) | 10 | 5,050 | 747 + 263 records per language; low 16 bits of id word is item id; value meaning raw |

The stride result is 37 files: `actdt_a` 5, `actdt_b` 5, `mon_trv1` 5, `mon_trv2` 5, `skl_art` 5,
`strstd` 5, `tv` 1, `expadj` 1, `actdamage_a` 1, `actdamage_b` 1, `actname` 1, `itembtlprm` 1,
`mon_moddata` 1.

### Named refusals (14 rows)

| Files | Family | Reason |
|---:|---|---|
| 5 | `itemdt` | combined itemdt layout not proved: references disagree on record start (`DQIX-3DS` 0x20 vs `Dragon-Quest-IX-Modern` 0x0C) |
| 1 | `itemdt_b_es.nat` | equipment names block holds 180 names for 183 entries: `64N+100+L` closes, but names are not applied |
| 1 | `itemdt_def.nat` | itemdt_def layout raw: `64N+100` closes (N=245, 15,780 B) but the words at +4 are not item ids and no field map is proved |
| 5 | `enchab` | head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B) |
| 1 | `mons_info2.nat` | head count/text-size split does not apply; text starts at 32,301 of 32,588 B |
| 1 | `verinfo.nat` | head count 27/text size 0 does not close at stride 2..64; text starts at 164, count 20 vs 10 not proved |

## Checks run

- `CompileAll2.ps1`: `compile ok`.
- `tests/readers/nat/Test-DqixNatPreview.ps1` (Windows PowerShell `-STA`, synthetic bytes):
  31 checks passed (generic string bank with first record, string-size refusal, equipment N=2
  stats block with 10-bit mending, `mon_btldata` head `0x1001` low-12-bit count, edge refusals,
  dynamic panel, bitmap, PNG export, loose `ShowMember`, missing-archive refusal).
- `tests/readers/sounddefines/Test-DqixSoundDefinesPreview.ps1` (`-STA`, synthetic bytes):
  24 checks passed (Wave 3; see `docs/workbench/sound-defines-2026-12-17.md`).
- `Test-DqixGameplayData.ps1` (`-STA`): 38 existing gameplay-data checks passed.
- Real-data headless probe over all 303 Wave 1 members: parsed 289, refused 14, 0 failures,
  55,817 rows; sample real-panel renders and one real PNG export succeeded.
- No exe build and no GUI screen test were run.

## Handoff for Agent 1

- Route tag: **`Data tables`**.
- Route `data-table` in `DqixAllFilesRoute.Route` to `Data tables` (currently returns the named
  `No viewer for data table (NAT) yet.` no-panel result).
- Host `DqixNatPreviewPanel` in `DqixTextureViewer.OpenMember`:
  - package member: call `NatPreviewPanel.ShowMember(archivePath, memberName)`;
  - loose `.nat`: call `NatPreviewPanel.ShowNat(File.ReadAllBytes(path), displayName)` or
    `ShowMember(path, fileName)`.
- Public methods: `DqixNatPreview.Read`, `DqixNatPreview.Refuse`, `DqixNatPreview.Describe`,
  `DqixNatPreview.RenderTableBitmap`, `DqixNatPreview.ExportTableBitmap`;
  `DqixNatPreviewPanel.ShowNat`, `ShowMember`, `ExportDisplayed`, `ControlReport`,
  `RequiredControls`, `MissingControls`.
- Required controls: `NatPreviewGrid`, `NatPreviewSummary`, `NatPreviewStatus`.
- All existing no-panel wording and shared files are untouched by Agent 2.
