# NAT data tables: Wave 1 reader and preview panel (2026-12-17)

Agent 2, branch `work/agent2` at canonical `6969a2f`. Read-only check of the 303 census
`data-table` rows, grouped by header and layout. No ROM-derived asset is committed.

## Reference repository check for NAT

The NAT reader was built from ROM evidence alone. The six campaign reference repositories were not
checked for NAT; no reference implementation was used. The BEFF reference check is recorded in
`docs/workbench/beff-effect-tables-2026-12-17.md`.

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
- **55,775 preview rows** across the parsed files.
- The test dump is temporary and is not in the repository.

### Layout groups parsed

| Layout | Files | Preview rows | Notes |
|---|---:|---:|---|
| bstr text (12-byte head, one NUL text) | 125 | 125 | member number matches u32 at +0x04 in all 125; +0x00/+0x02 stay raw |
| id/offset string bank (12 + 8K + text) | 42 | 10,518 | `ttlname0/1`, `actmsg`, `actexp`, `itm_mob`, `article`, `strbtl`, `qtutomsg`, `res`, `item_fn_div`; K from the closure test |
| itemexpl | 10 | 11,780 | 1,178 entries per language; text base `4 + 8 x count` |
| itemname | 5 | 5,890 | 16-byte records; id walk 1,178; name/plural offsets proved; grammar words raw |
| equipment stats tables | 39 | 4,537 | 8 categories x 5 languages minus `itemdt_b_es`; `64N+100+L == len`; names in entry order |
| itemdt_t tools | 5 | 1,170 | 32-byte records, 68-byte gap, names block; names are not joined because record/name order is not proved |
| mon_data | 5 | 2,190 | 438 x 28-byte records per language; name/code/plural offsets and bestiary number |
| mon_list | 5 | 1,725 | 345 x 32-byte records per language; name/code/bestiary number |
| mon_btldata | 1 | 438 | 132-byte records; monster number is low 15 bits; bit 15 is set on 388 of 438 rows |
| stride families | 37 | 12,002 | actdt_a/b 60, mon_trv1/2 8, skl_art 16, strstd 8, tv 32, expadj 4, actdamage_a/b 8, actname 8, itembtlprm 44, mon_moddata 64 |
| item_tmn | 5 | 350 | 16-byte records + tail names; record-to-name order not proved, names not joined |
| itemplace2 / itemdrop2 | 10 | 5,050 | 747 + 263 records per language; low 16 bits of id word is item id; value meaning raw |

The stride result is 37 files: `actdt_a` 5, `actdt_b` 5, `mon_trv1` 5, `mon_trv2` 5, `skl_art` 5,
`strstd` 5, `tv` 1, `expadj` 1, `actdamage_a` 1, `actdamage_b` 1, `actname` 1, `itembtlprm` 1,
`mon_moddata` 1.

### Named refusals (14 rows)

| Files | Family | Reason |
|---:|---|---|
| 5 | `itemdt` | combined itemdt layout not proved: head low12=1423; 32-byte stride and id at slot+4 measured only; no record count or field map is proved |
| 1 | `itemdt_b_es.nat` | equipment names block holds 180 names for 183 entries: `64N+100+L` closes, but names are not applied |
| 1 | `itemdt_def.nat` | itemdt_def layout raw: `64N+100` closes (N=245, 15,780 B) but the words at +4 are not item ids and no field map is proved |
| 5 | `enchab` | head count/text-size split does not apply and no stride 2..64 closes (7,105-7,339 B) |
| 1 | `mons_info2.nat` | head count/text-size split does not apply; text starts at 32,301 of 32,588 B |
| 1 | `verinfo.nat` | head count 27/text size 0 does not close at stride 2..64; text starts at 164, count 20 vs 10 not proved |

## Checks run

- `CompileAll2.ps1`: `compile ok`.
- `tests/readers/nat/Test-DqixNatPreview.ps1` (Windows PowerShell `-STA`, synthetic bytes):
  28 checks passed (layout parses, edge refusals, dynamic panel, bitmap, PNG export, loose
  `ShowMember`, missing-archive refusal).
- `Test-DqixGameplayData.ps1` (`-STA`): 38 existing gameplay-data checks passed.
- Real-data headless probe over all 303 Wave 1 members: parsed 289, refused 14, 0 failures;
  sample real-panel renders and one real PNG export succeeded.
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
