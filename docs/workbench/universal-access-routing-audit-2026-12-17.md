# Universal access routing audit, 2026-12-17

Agent 1 (Universal Accessibility and Raw Export), branch `work/agent1` (above audit commit `d1eb31a`,
canonical `release/v1.0-integration`). Updated after the explicit generic-inspector fallback
implementation; audit run against the canonical 104,031-row inventory:

- Inventory: `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
  (71,842,366 bytes, SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`, 104,031 rows, 27 families).
- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` (SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`).
- Workspace (read only): `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`.
- Probe: `tests/agent1/Measure-DqixUniversalRouting.ps1` compiles the current `DqixAllFilesRoute`
  from source and routes all 104,031 rows; it does not open a window or read asset bytes.

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent1/Measure-DqixUniversalRouting.ps1 `
  -Inventory C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json `
  -OutCsv docs\workbench\universal-access-routing-audit-2026-12-17.csv
```

Machine-readable table: `docs/workbench/universal-access-routing-audit-2026-12-17.csv`
(57 lines: header + 56 outcome groups; SHA-256 `a408524e9f17307fc2a86c8607f169de07f6c90fbc1cce35118abb68d60161f5`).
Measured on this run: inventory load 5,606 ms; routing 104,031 rows 17,068 ms (Windows PowerShell 5.1, compiled sources; inventory SHA-256 and byte count match the header above).

## Top line

Denominators: all rows = **104,031**; non-gap rows = **96,568** (104,031 minus 7,463
`unreferenced` gap rows). The 7,463 gap rows are excluded from the non-gap denominator.

| Outcome | Rows | % of all 104,031 | % of non-gap 96,568 |
| --- | ---: | ---: | ---: |
| Routed to a specialized viewer | 95,922 | 92.21% | 99.33% |
| Routed to the generic inspector | 646 | 0.62% | 0.67% |
| Named no-panel reason | 7,463 | 7.17% | 0.00% |
| Empty or unexplained outcome | 0 | 0.00% | 0.00% |
| **Total** | **104,031** | **100.00%** | **100.00%** |

- **Specialized viewer targets: 21** (up from 14 in the 2026-12-16 audit), plus 1 generic-inspector
  target (`Generic inspector`) = 22 destination targets.
- **Generic inspector rows: 646**, all non-gap (`HasViewer=true`, `IsGenericInspector=true`,
  named reason non-empty). They open `DqixGenericInspectorPanel` with metadata, bounded hex and
  raw extract.
- **Named no-panel rows: 7,463**, all `unreferenced` gap rows (`HasViewer=false`, named reason
  `Unknown entry: no viewer can be chosen for it.`). Non-gap no-panel rows: **0** (down from
  646).
- **Empty outcomes: 0** (`null` routes 0; viewer or generic-inspector with empty name/reason 0;
  no-panel with empty reason 0).

## Baseline comparison

The baseline given at cycle start (merged tree 2026-12-16) was 88,932 viewer rows, 15,099 named
no-panel rows, 14 viewer targets, 0 empty. On `189324c` the counts are **95,922 viewer rows,
8,109 named no-panel rows, 21 viewer targets, 0 empty**. The +6,990 viewer rows and -6,990
no-panel rows are exactly these routed groups:

| Change on latest tree | Rows | New route |
| --- | ---: | --- |
| `package` NARC 6,049 + PAC 466 + CountOffset 5 + GPC1 2 | 6,522 | Packages |
| `data-table` NAT | 303 | Data tables |
| `effect-table` BEFF | 107 | Effect tables |
| `screen-layer` LI5 | 38 | Screen layers |
| `script` DAT | 13 | Script DAT |
| `sound-defines` #def 3 + SADL 1 | 4 | Sound defines |
| `unknown` loose `.bin` (mapname, mons_dmy, shipMPos) | 3 | Loose BIN |
| **Total moved from no-panel to viewer** | **6,990** | |

Check: 88,932 + 6,990 = 95,922; 15,099 - 6,990 = 8,109; 14 + 7 = 21 specialized viewer targets.
On top of the 6,990 viewer routes, the generic-inspector fallback moved 646 non-gap rows from
named no-panel to the generic inspector: 95,922 viewer + 646 generic + 7,463 named no-panel
= 104,031; 15,099 - 6,990 - 646 = 7,463 named no-panel rows.

## Viewer targets (21)

| Viewer target | Rows | % of all 104,031 | % of non-gap 96,568 | Families / formats |
| --- | ---: | ---: | ---: | --- |
| Text | 49,041 | 47.14% | 50.78% | text/DQIX-TEXT-TABLE 48,751; text/NAT 290 |
| Animations | 15,065 | 14.48% | 15.60% | animation/BCA0 10,484; BMA0 2,322; BTA0 1,685; BTP0 574 |
| Models | 8,822 | 8.48% | 9.14% | model/BMD0 8,822 |
| Packages | 8,193 | 7.88% | 8.48% | package/NARC 6,049; GPC2 1,671; PAC 466; CountOffset 5; GPC1 2 |
| Textures | 7,104 | 6.83% | 7.36% | texture/BTX0 1,495; texture-member/BCFG 3,778; BNSC 690; BNCG 408; BNCL 370; NCGR 224; NCLR 139 |
| Maps | 2,113 | 2.03% | 2.19% | collision/COL2 1,178; map/BMBL 667; minimap/OBG 268 |
| Scripts | 1,559 | 1.50% | 1.61% | script/BMDJ 755; BMMP 283; BMED 12; BPOS 5; unknown/LZ10 `.bats` 504 |
| Sprites | 1,526 | 1.47% | 1.58% | sprite/SPR 1,526 |
| Battle actions | 1,011 | 0.97% | 1.05% | battle-action/BACT 1,011 |
| Event scripts | 736 | 0.71% | 0.76% | event-script/SB2 736 |
| Data tables | 303 | 0.29% | 0.31% | data-table/NAT 303 |
| Cell | 246 | 0.24% | 0.25% | cell/RECN 138; cell-animation/RNAN 108 |
| Effect tables | 107 | 0.10% | 0.11% | effect-table/BEFF 107 |
| Screen layers | 38 | 0.04% | 0.04% | screen-layer/LI5 38 |
| Fonts | 25 | 0.02% | 0.03% | font/MES 25 |
| Script DAT | 13 | 0.01% | 0.01% | script/DAT 13 |
| Movies | 6 | 0.01% | 0.01% | movie/MODS 6 |
| Game fonts | 4 | 0.00% | 0.00% | unknown/UNKNOWN prepared fi/fd banks under pack_lv5 |
| Sound defines | 4 | 0.00% | 0.00% | sound-defines/#DEF 3; SADL 1 |
| Audio | 3 | 0.00% | 0.00% | audio/SDAT 3 |
| Loose BIN | 3 | 0.00% | 0.00% | unknown/UNKNOWN mapname.bin, mons_dmy.bin, shipMPos.bin |
| **Total** | **95,922** | **92.21%** | **99.33%** | |

## Named no-panel outcomes (7,463 rows)

| Reason | Rows | Non-gap rows | Where |
| --- | ---: | ---: | --- |
| `Unknown entry: no viewer can be chosen for it.` | 7,463 | 0 | `unreferenced` gap rows only; every gap row stays visible with this named reason |
| **Total** | **7,463** | **0** | |

## Generic inspector outcomes (646 rows)

All 646 rows are inside non-gap families (not `unreferenced`), so all 646 count against the
96,568 non-gap denominator. Each route has `Viewer="Generic inspector"` (`HasViewer=true`,
`IsGenericInspector=true`) and a non-empty named reason. `AllFilesPage.OpenRow` calls the viewer
handler, which dispatches `OpenMember` to `OpenGenericInspectorRow` and opens the hosted
"Generic inspector" tab (`GenericInspectorTab`). The panel shows the inventory metadata fields,
bounded hex through `DqixResourceSession.ReadHexRange` (default 256 bytes, per-call cap
`MaxRangeBytes = 1,048,576`), and raw original-byte extraction through
`DqixAllFilesStore.ExtractSingle` with SHA-256 verification.

| Family / format | Rows | Named reason | Breakdown |
| --- | ---: | --- | --- |
| unknown / unknown | 515 | `Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.` | 250 event-localization placeholder `.bin` rows (165 under `data/data/event`, 80 under `data/data/evspt_lv5`, 5 under `data/data/event_lv5`; all 16 bytes) + 265 `.svn` version-control leftovers (259 `.svn-base` + 6 `.svn` metadata: entries 3, format 2, all-wcprops 1) |
| unknown / unknown | 85 | `No viewer for treasure-map tdata CountOffset section (.bin member of tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer format.` | 5 `tdata_*.pac` CountOffset containers × 17 mixed `.bin` sections (`fat:7514!0..4` children) |
| code / 7 formats | 42 | `No viewer for code entries yet.` | overlay 35; overlay-table 2; NDS-header 1; FNT-table 1; FAT-table 1; ARM9-image 1; ARM7-image 1 |
| minimap-manifest / MBK, MAP | 3 | `No viewer for minimap-manifest entries yet.` | `C01M0000.MBK` 51,158 B; `C01M0001.MBK` 14,444 B; `C01M0000.MAP` 81,643 B |
| rom-region / banner | 1 | `No viewer for rom-region entries yet.` | `banner.bin` 2,112 B |
| **Total** | **646** | | |

No group needs a special-case no-panel reason instead of the generic panel: all five groups open
the generic inspector. The earlier raw/access audit measured all 646 rows through the compiled
All Files code: metadata details 646/646, bounded hex 646/646, raw extraction to disk 646/646
with saved-file SHA-256 equal to the inventory SHA-256, 0 failures (2,558,762 bytes).

## Family summary (27 families)

| Family | Rows | Viewer rows | Named no-panel rows | Generic rows | % of all | % of non-gap | Formats | Outcome |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- | --- |
| animation | 15,065 | 15,065 | 0 | 0 | 14.48% | 15.60% | BCA0, BMA0, BTA0, BTP0 | viewer: Animations |
| audio | 3 | 3 | 0 | 0 | 0.00% | 0.00% | SDAT | viewer: Audio |
| battle-action | 1,011 | 1,011 | 0 | 0 | 0.97% | 1.05% | BACT | viewer: Battle actions |
| cell | 138 | 138 | 0 | 0 | 0.13% | 0.14% | RECN | viewer: Cell |
| cell-animation | 108 | 108 | 0 | 0 | 0.10% | 0.11% | RNAN | viewer: Cell |
| code | 42 | 0 | 0 | 42 | 0.04% | 0.04% | ARM7-image, ARM9-image, FAT-table, FNT-table, NDS-header, overlay, overlay-table | generic inspector: code reason |
| collision | 1,178 | 1,178 | 0 | 0 | 1.13% | 1.22% | COL2 | viewer: Maps |
| data-table | 303 | 303 | 0 | 0 | 0.29% | 0.31% | NAT | viewer: Data tables |
| effect-table | 107 | 107 | 0 | 0 | 0.10% | 0.11% | BEFF | viewer: Effect tables |
| event-script | 736 | 736 | 0 | 0 | 0.71% | 0.76% | SB2 | viewer: Event scripts |
| font | 25 | 25 | 0 | 0 | 0.02% | 0.03% | MES | viewer: Fonts |
| map | 667 | 667 | 0 | 0 | 0.64% | 0.69% | BMBL | viewer: Maps |
| minimap | 268 | 268 | 0 | 0 | 0.26% | 0.28% | OBG | viewer: Maps |
| minimap-manifest | 3 | 0 | 0 | 3 | 0.00% | 0.00% | MAP, MBK | generic inspector: minimap-manifest reason |
| model | 8,822 | 8,822 | 0 | 0 | 8.48% | 9.14% | BMD0 | viewer: Models |
| movie | 6 | 6 | 0 | 0 | 0.01% | 0.01% | MODS | viewer: Movies |
| package | 8,193 | 8,193 | 0 | 0 | 7.88% | 8.48% | CountOffset, GPC1, GPC2, NARC, PAC | viewer: Packages |
| rom-region | 1 | 0 | 0 | 1 | 0.00% | 0.00% | banner | generic inspector: rom-region reason |
| screen-layer | 38 | 38 | 0 | 0 | 0.04% | 0.04% | LI5 | viewer: Screen layers |
| script | 1,068 | 1,068 | 0 | 0 | 1.03% | 1.11% | BMDJ, BMED, BMMP, BPOS, DAT | viewer: Scripts 1,055 + Script DAT 13 |
| sound-defines | 4 | 4 | 0 | 0 | 0.00% | 0.00% | #def, SADL | viewer: Sound defines |
| sprite | 1,526 | 1,526 | 0 | 0 | 1.47% | 1.58% | SPR | viewer: Sprites |
| text | 49,041 | 49,041 | 0 | 0 | 47.14% | 50.78% | DQIX-text-table, NAT | viewer: Text |
| texture | 1,495 | 1,495 | 0 | 0 | 1.44% | 1.55% | BTX0 | viewer: Textures |
| texture-member | 5,609 | 5,609 | 0 | 0 | 5.39% | 5.81% | BCFG, BNCG, BNCL, BNSC, NCGR, NCLR | viewer: Textures |
| unknown | 1,111 | 511 | 0 | 600 | 1.07% | 1.15% | LZ10, unknown | viewer: Scripts 504, Game fonts 4, Loose BIN 3; generic inspector: 515 Unknown entry + 85 tdata sections |
| unreferenced | 7,463 | 0 | 7,463 | 0 | 7.17% | 0.00% | unknown | no-panel: Unknown entry (gap rows excluded from non-gap denominator) |

## Generic inspection fallback (implemented)

**Now an explicit route outcome and hosted panel, in addition to the in-page All Files controls.**

- In `src/DqixDesktop/Shell/AllFilesPage.cs`, every row selected in the All Files list still calls
  `RenderDetails(row)` (all 25 inventory fields, markers, extension, open-panel message) and
  `ShowBytes(row, 0, 256)` (bounded hex through `DqixResourceSession.ReadHexRange`, per-call cap
  `MaxRangeBytes = 1,048,576` bytes). `ExtractSelectedFiles` calls `DqixAllFilesStore.ExtractSingle`
  / `ExtractBatch` for raw original-byte export. `DrillInto(row)` shows a container's child rows.
- **Generic inspector route:** `DqixAllFilesRoute.Route` returns
  `Viewer="Generic inspector"` (`HasViewer=true`, `IsGenericInspector=true`) for the 646 non-gap
  rows with no specialized viewer: 515 `unknown/unknown` (250 event-localization placeholders +
  265 `.svn` leftovers), 85 tdata CountOffset `.bin` sections, 42 code, 3 minimap-manifest,
  1 rom-region. Each keeps a named reason (see the table above).
- **Generic inspector panel:** `DqixGenericInspectorPanel` shows the 24 inventory metadata fields
  plus a "Named reason" line (25 labelled lines after the title), bounded hex (default 256 bytes; selectable offset/length; per-call cap
  1,048,576 bytes), and `Extract original bytes...` which calls `DqixAllFilesStore.ExtractSingle`
  and verifies SHA-256. In the desktop app it is hosted as the `GenericInspectorTab`
  ("Generic inspector") and `DqixTextureViewer.OpenMember` dispatches generic rows to
  `OpenGenericInspectorRow`.
- **Named no-panel fallback:** the 7,463 `unreferenced` gap rows stay visible in All Files with
  their unique SHA-256 and named reason, `HasViewer=false`, and
  `No panel for this format yet (<family>): <filename> - <reason>` on open. Gap rows still have
  in-page details, bounded hex and raw extraction (verified in the raw-export audit; no row was
  removed or reclassified).

## Limits and observations

- Routing only. A viewer target does not prove that the viewer loads or previews the row.
  Routing, preview and export coverage stay separate.
- No browser window was opened, clicked or screenshotted. This is a compiled-source routing probe.
- The directive file path `C:\Users\johnn\Desktop\dqix-wt\master\directives\next-development-cycle-2026-12-17.md`
  was not present in the workspace; the audit used the full directive text in the assignment.
- The 2026-12-16 counts in `all-files-routing-audit-2026-12-16.md` are superseded for the
  current tree by the counts above. Old audit documents are kept unchanged as history.
- The 7,463 gap rows are unreferenced ROM gap regions (`gap:` slices of ROM padding). They stay
  visible with their unique SHA-256 and named reason, remain readable and raw-extractable, and
  are excluded from the non-gap denominator; they are not counted as non-gap resources.
