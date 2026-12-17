# Next Development Cycle audit: viewer and conversion capability matrix (2026-12-17)

Agent 2, branch `work/agent2`, audited head `189324c7a4c1bcedc7f415656c5f7b047f806153`.
This is an audit only. No product code, test, routing, ledger or export file was changed.
The directive path named in the request (`C:\Users\johnn\Desktop\dqix-wt\master\directives\next-development-cycle-2026-12-17.md`)
does not exist in this worktree; this audit follows the directive text in the request.

Later updates on this branch: section 6 records the priority 1 container follow-up, and
the current routing totals are canonical `339310a` after Agent 1's generic-inspector
fallback (source: `docs/workbench/universal-access-routing-audit-2026-12-17.md`).
Section 2.2 keeps the earlier `189324c` probe as history and gives the current canonical
totals. Canonical `1ea3543` (merged into `993fc4d`) also validated the 13 `param.pac` DAT rows
in the inventory: canonical inventory SHA-256 is now
`8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee` (71,842,366 bytes, 104,031
rows), `RefusedEntries` is 296 (was 309), and routing counts are unchanged.

## 1. Evidence rules

Every family is answered in three separate parts. A pass in one part is never used as
proof for another part.

1. **Decode**: a reusable reader or decoder parses the real resource bytes. The cell names
   the reader and the real-run evidence source.
2. **GUI preview**: an All Files route target exists, the viewer dispatch resolves the
   row, the panel is hosted in the main window, and real preview evidence exists. "Wired"
   does not mean "seen on screen": **no GUI window was opened, clicked or viewed in this
   audit**. GUI preview statements below are code-path and real-data headless evidence.
3. **Verified converted export**: a product export path produced real output that was
   decoded, reloaded, re-read or SHA-256 checked. The row scope is stated (full family,
   partial, sample or none). The cell also says whether a GUI export control is wired.

Status words used in the matrix: **full** (all family rows pass for that step),
**partial** (some rows refused or proof covers a subset), **sample** (selected real rows
only), **none** (no evidence or no reader), **no-panel** (route returns a named refusal).

Reference workspace and inventory:

- Inventory: `C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`,
  71,842,366 bytes, SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`,
  104,031 rows, 27 families, non-gap denominator 96,568 (104,031 minus 7,463
  `unreferenced` gap rows).
- Fresh routing probe at `189324c`: load 7,879 ms, route 23,044 ms. Only the inventory
  was read; no workspace joins were re-run.
- All Files association outcomes for textures, sprites, maps and cell rows were measured
  in the v1/19/v1/20 audits on the read-only reference workspace
  `C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658`. The current
  `OpenTextureRow`, `ResolveTextureAssociation`, `NameTextureRefusal`, `OpenSpriteRow`
  and `ResolveSpriteAssociation` code in `src/DqixDesktop/DqixTextureViewer.cs` is
  unchanged since that measurement (`git log -S` shows no later edit), so those counts
  are quoted as measured and not re-run. Other association families are marked
  unverified where no per-row run exists.
- Export ledger baseline is the last Agent 3 record: `release-gate-export-evidence-2026-12-16.md`,
  `export-full-row-verification-2026-12-16.md`, `viewer-export-closeout-2026-12-16.md`
  and `v1-consolidation-ledger-2026-12-16.md`. This audit did not edit Agent 3 files.
  The seven new wave records (`beff-effect-tables-2026-12-17.md`,
  `loose-bin-2026-12-17.md`, `minimap-manifest-2026-12-17.md`,
  `nat-data-tables-2026-12-17.md`, `screen-layers-2026-12-17.md`,
  `script-dat-2026-12-17.md`, `sound-defines-2026-12-17.md`) add headless panel sample
  PNG evidence; `script-dat-2026-12-17.md` also records a 13/13 full-DAT panel export pass
  (0 refused; 13 PNGs, 492,982 B, 13 distinct SHA-256). They have no whole-family export
  manifests, so the ledger totals are unchanged and no family is promoted from sample
  evidence.

## 2. Baseline verification and fresh routing measurement

### 2.1 Inventory and export baseline

- Inventory: **104,031 rows / 27 families / non-gap 96,568** confirmed from the inventory
  file and the prior routing/coverage docs.
- Export ledger (unchanged by this audit):
  - any verified converted export: **18 families / 89,653 rows** (86.179120% of 104,031);
  - no converted export evidence: **9 families / 14,378 rows** (13.820880%);
  - full-resource-family converted export: **8 families / 6,328 rows** (texture 1,495;
    sprite 1,526; minimap 268; collision 1,178; battle-action 1,011; event-script 736;
    cell-animation 108; movie 6);
  - **122 unique export refusals**: data-table text 79, model 1, animation 19, cell 10,
    script 13 (plus typed numeric proof kept separate at 61 attempted: 19 pass / 42 named
    refusals);
  - 9 no-evidence families / 14,378 rows: texture-member 5,609; unknown 1,111;
    effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3; code 42;
    rom-region 1; unreferenced 7,463.

### 2.2 Routing: historical `189324c` probe and current canonical totals

Historical baseline: Jay's given baseline was **88,932 viewer / 15,099 named no-panel**
(14 viewer targets). That was the v1/21 audit state before round-3 merged Agent 1's
container wave (`bedc4cc`, which also added the six report-panel routes). The fresh
full-inventory probe at `189324c`, before the generic-inspector fallback, measured:

| Measure | Historical baseline (v1/21) | Historical probe at `189324c` | Change |
| --- | ---: | ---: | ---: |
| Inventory rows | 104,031 | 104,031 | 0 |
| Viewer targets | 88,932 | **95,922** | +6,990 |
| Named no-panel outcomes | 15,099 | **8,109** | -6,990 |
| Distinct viewer targets | 14 | **21** | +7 |
| Non-gap no-panel (excludes 7,463 gap rows) | 7,636 | **646** | -6,990 |

Current canonical routing (`339310a`, measured by Agent 1's compiled-source probe in
`docs/workbench/universal-access-routing-audit-2026-12-17.md`, same inventory SHA-256
`8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`) is:

| Measure | Current canonical (`339310a`) |
| --- | ---: |
| Inventory rows | 104,031 |
| Specialized viewer rows | **95,922** |
| Generic inspector rows (non-gap) | **646** |
| Named no-panel rows | **7,463** (all `unreferenced` gap rows) |
| Non-gap named no-panel rows | **0** |
| Empty or unexplained rows | **0** |
| Destination targets | **22** (21 specialized viewer + `Generic inspector`) |

The 646 Generic inspector rows are 515 `unknown/unknown` (250 event-localization
placeholder `.bin` + 265 `.svn` metadata), 85 tdata CountOffset `.bin` sections,
42 `code`, 3 `minimap-manifest` and 1 `rom-region`. Each keeps a named reason.

The historical +6,990 viewer rows at `189324c` reconcile exactly to the round-3 waves:

| Change | Rows | Source |
| --- | ---: | --- |
| Package routes NARC 6,049 + PAC 466 + CountOffset 5 + GPC1 2 to Packages | 6,522 | `all-files` routing probe; `agent1-container-wave-handoff.md` |
| New Data tables (NAT) route | 303 | `nat-data-tables-2026-12-17.md` |
| New Effect tables (BEFF) route | 107 | `beff-effect-tables-2026-12-17.md` |
| New Screen layers (LI5) route | 38 | `screen-layers-2026-12-17.md` |
| New Sound defines route | 4 | `sound-defines-2026-12-17.md` |
| New Script DAT route | 13 | `script-dat-2026-12-17.md` |
| New Loose BIN route (exact three claimed paths) | 3 | `loose-bin-2026-12-17.md` |
| **Total** | **6,990** | 465 report-panel rows + 3 Loose BIN + 6,522 packages |

The animation route changed from Models to Animations for 15,065 rows (`6ffda31`); this
changes the target, not the view/no-panel totals. The seven new viewer targets are
`Animations` (was routed as Models), `Data tables`, `Effect tables`, `Screen layers`,
`Sound defines`, `Script DAT` and `Loose BIN`; 14 + 7 = 21.

Current specialized viewer targets (unchanged from `189324c`; `src/DqixDesktop/Shell/AllFilesPage.cs`, `DqixAllFilesRoute.Route`):

| Viewer target | Rows | Viewer target | Rows |
| --- | ---: | --- | ---: |
| Text | 49,041 | Data tables | 303 |
| Animations | 15,065 | Cell | 246 |
| Models | 8,822 | Effect tables | 107 |
| Packages | 8,193 | Screen layers | 38 |
| Textures | 7,104 | Fonts | 25 |
| Maps | 2,113 | Script DAT | 13 |
| Scripts | 1,559 | Movies | 6 |
| Sprites | 1,526 | Game fonts | 4 |
| Battle actions | 1,011 | Sound defines | 4 |
| Event scripts | 736 | Audio | 3 |
| | | Loose BIN | 3 |
| **Total** | | | **95,922** |

Current named no-panel outcomes (exact string from `DqixAllFilesRoute.Route`, canonical
`339310a`):

| Rows | Exact reason | Composition |
| ---: | --- | --- |
| 7,463 | `Unknown entry: no viewer can be chosen for it.` | 7,463 `unreferenced` gap rows only |
| **7,463** | | non-gap named no-panel rows: **0** |

No row has an empty reason. The 646 non-gap rows that previously returned named no-panel
reasons now route to `Generic inspector` with these exact named reasons:

| Rows | Exact named reason | Composition |
| ---: | --- | --- |
| 515 | `Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.` | 250 event-localization placeholder `.bin` + 265 `.svn` metadata (259 `.svn-base` + 6 `.svn`) |
| 85 | `No viewer for treasure-map tdata CountOffset section (.bin member of tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer format.` | 5 `tdata_*.pac` CountOffset containers x 17 `.bin` sections |
| 42 | `No viewer for code entries yet.` | code family |
| 3 | `No viewer for minimap-manifest entries yet.` | 2 MBK + 1 MAP |
| 1 | `No viewer for rom-region entries yet.` | 1 ROM banner |
| **646** | | 515 + 85 + 42 + 3 + 1 |

Historical `189324c` named no-panel outcomes (before the generic-inspector fallback, kept
as history): 7,978 `Unknown entry: no viewer can be chosen for it.` (7,463 gap + 515
unknown) + 85 tdata + 42 code + 3 minimap-manifest + 1 rom-region = 8,109. The 646
non-gap rows in that historical table are the current Generic inspector rows above.
Every destination target is listed in the route-to-panel map in section 2.3.

### 2.3 Route-to-panel map (code path)

`DqixTextureViewer.OpenMember(DqixInventoryRow)` dispatches the route result; hosted
panels for the six new report families are created in `EnsureReportPanels()` (called
from the main-window construction path). `Text`, `Models` and `Audio` go through
`DispatchMemberFile` to the existing tabs. The `Generic inspector` target opens
`OpenGenericInspectorRow` and the hosted `GenericInspectorTab` /
`DqixGenericInspectorPanel`. No GUI screen was viewed.

| Viewer target | Dispatch in `src/DqixDesktop/DqixTextureViewer.cs` | Panel / tab |
| --- | --- | --- |
| Text | `OpenMember` -> `DispatchMemberFile` (`family == "text"`) | `TextBrowser.OpenFile` (Text tab) |
| Animations | `OpenAnimationRow` | `AnimationsPage` |
| Models | `OpenMember` -> `DispatchMemberFile` -> `ModelBrowser.OpenLooseModel` | Models tab |
| Packages | `OpenPackageRow` / `OpenPackageMember` | `DqixPackagePanel` (Packages tab) |
| Textures | `OpenTextureRow` / `ResolveTextureAssociation` | Textures tab |
| Maps | `OpenMapRow` | Maps 2D / 3D area view |
| Scripts | `OpenScriptRow` | Script preview panel (Scripts tab) |
| Sprites | `OpenSpriteRow` / `ResolveSpriteAssociation` | Sprites tab |
| Battle actions | `OpenBattleActionRow` | `BattleActionTab` / `DqixBattleActionPreviewPanel` |
| Event scripts | `OpenEventScriptRow` | `EventScriptTab` / `DqixEventScriptPreviewPanel` |
| Data tables | `OpenDataTableRow` | `Data tables` tab / `DqixNatPreviewPanel` |
| Cell | `OpenCellRow` | Cell tab |
| Effect tables | `OpenEffectTableRow` | `Effect tables` tab / `DqixBeffPreviewPanel` |
| Screen layers | `OpenScreenLayerRow` | `Screen layers` tab / `DqixScreenLayerPreviewPanel` |
| Fonts | `OpenFontRow` | Fonts tab (`FontBrowser.OpenMes`) |
| Script DAT | `OpenScriptDatRow` | `Script DAT` tab / `DqixScriptDatPreviewPanel` |
| Movies | `OpenMovieRow` | Movies tab |
| Game fonts | `OpenGameFontRow` | `DqixGameFontPanel` |
| Sound defines | `OpenSoundDefinesRow` | `Sound defines` tab / `DqixSoundDefinesPreviewPanel` |
| Audio | `OpenMember` -> `DispatchMemberFile` (`family == "audio"`) | `AudioBrowser.OpenFile` (Audio tab) |
| Loose BIN | `OpenLooseBinRow` | `Loose BIN` tab / `DqixLooseBinPreviewPanel` |
| Generic inspector | `OpenGenericInspectorRow` | `Generic inspector` tab / `DqixGenericInspectorPanel` |

## 3. Family capability matrix (27 families)

Each cell names its evidence source. The matrix is per family, not a claim that every row
of a family is proved; row scope is stated in each cell. Family counts/formats are from
the fresh routing probe and `viewer-coverage-matrix-2026-12-16.csv`.

| Family (rows; formats) | Reusable decode (reader; what it decodes; evidence/source) | GUI preview (route; host; real preview evidence; limits; source) | Verified converted export (product path; real output scope; GUI control; source) | Named refusals and limits (source) |
| --- | --- | --- | --- | --- |
| **animation** (15,065; BCA0 10,484, BMA0 2,322, BTA0 1,685, BTP0 574) | `DqixAnimationFormats` + `DqixAnimationFramePreview`; poses sibling model or draws channel graph; catalog 14,349 decoded + 1,724 wrapper-only, 478 refused (old catalog rule); full-row render 15,046 pass + 19 refused (`export-full-row-verification-2026-12-16.md` §1.1; `viewer-coverage-matrix-2026-12-16.csv`) | All Files -> `Animations`; `OpenAnimationRow`; `AnimationsPage` hosted; route fixed in `6ffda31`; 5+1 representative real clips previewed; no full-family preview run; GUI visual not checked (fresh route probe; `src/DqixDesktop/DqixTextureViewer.cs:2633,2935`; `src/DqixDesktop/Shell/AnimationsPage.cs`) | `DqixAnimationFramePreview.Render` + `DqixAnimationFrameExport.ExportBitmap` / `AnimationsPage.ExportDisplayedFrame` (PNG/JPEG 160x120); **full-row 15,046/15,065 pass, 19 refused**; 8,497 distinct PNG SHA-256; 31,803,897 B; clip JSON button exists (`ExportSelected`); frame-export API exists but no wired main-window frame-export button found (`export-full-row-verification-2026-12-16.md` §1.1; `export-gap-closure-manifest-2026-12-16.tsv`) | 19 render refusals: 14 BTA0 `BTA0: frame count.`, 5 BTP0 `BTP0: no pattern tracks.`; old catalog 478 refused; see refusal register (`export-full-row-verification-2026-12-16.md`; `export-no-evidence-family-verdicts-2026-12-16.md`) |
| **audio** (3; SDAT) | `DqixAudioInventory` (`DqixSdat`, `DqixSdatIndex`, `DqixSseq`, `DqixSsbr`, `DqixSseqArchive`, `DqixAudioDecode`, `DqixSequenceAudio`, `DqixMidiExport`); 3/3 SDAT read and listed; 3 archives hold 82 + 1,081 + 819 = 1,982 sequences; STRM size fix `9688b86` (556,480 / 10,702,132 / 12,619,476 B); SSEQ tick expectation fixed to 68,147 in `11c6737` (`per-family-implementation-status-2026-12-16.md`; `viewer-coverage-matrix-2026-12-16.csv`; `v1-consolidation-ledger-2026-12-16.md`) | All Files -> `Audio`; `DqixAudioBrowser` hosted; 3/3 associations valid; playback proved only on `bgm.sdat`; GUI visual/audio not checked (`all-files-broken-viewer-associations-2026-12-16.md`; fresh route probe) | WAV/MIDI/native paths; **3/3 archives with one complete sequence each**: `bgm.sdat` seq 1 70,509,440 B SHA `f20624313994da82...`, `se_btl.sdat` seq 0 53,098 B SHA `d627ea06...`, `se_norm.sdat` seq 0 53,780 B SHA `a5beb6b1...`; **not all 1,982 sequences**; native export guard for STRM in `73f7e34` (`export-full-row-verification-2026-12-16.md` §1.4; `v1-consolidation-ledger-2026-12-16.md`) | 1,979 of 1,982 sequences not rendered/exported; playback only `bgm.sdat`; 0 SDAT rows refused (`export-full-row-verification-2026-12-16.md` §1.4) |
| **battle-action** (1,011; BACT) | `DqixBattleActionPreview` 1,011/1,011 parsed, 117,236 records; 0 refused (`viewer-coverage-audit-2026-12-16.md`; `viewer-coverage-matrix-2026-12-16.csv`) | All Files -> `Battle actions`; `OpenBattleActionRow`; `BattleActionTab` hosted; headless sample rows opened with record counts matching; GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md`; `src/DqixDesktop/DqixTextureViewer.cs:3407`) | Table-bitmap PNG export via `DqixBattleActionPreview.RenderTableBitmap` / panel `ExportDisplayed`; **full-row 1,011/1,011 pass**, 22,768,776 B, 997 distinct SHA; no refusal (`export-full-row-verification-2026-12-16.md` §1; `export-full-row-manifest-2026-12-16.tsv`) | 0 refusals; GUI visual check not done (`viewer-export-closeout-2026-12-16.md`) |
| **cell** (138; NCER/RECN 135 package + 3 loose) | `DqixNitroCell` / `DqixNitroCellView` / `DqixNitroCellRaster` / `DqixNitroResource`; 138/138 structurally decoded (`viewer-coverage-matrix-2026-12-16.csv`; `export-full-row-verification-2026-12-16.md` §1.2) | All Files -> `Cell`; `OpenCellRow`; Cell tab; 246 cell+cell-animation rows static would-load by `TEXTURE_2D/files.csv` join and validated pairing; **not runtime-verified**; GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md` §4) | `DqixViewerExports.ExportCellFrame`; **128/138 pass, 10 refused**; 48,904 B, 32 distinct SHA; PNG/JPEG export path is API only, **no wired cell PNG export button** in main window (`export-full-row-verification-2026-12-16.md` §1.2; `release-gate-navigation-evidence-2026-12-16.md`; `DqixGameplayData.cs:1227`) | 5 affine objects (`ShowCell failed: Object N is a affine object, which is not drawn.`, `d0007647`-`d0007651`); 5 empty static cells (`No cell frame is displayed: Static cell 0 has no objects...`, `d0007652`-`d0007656`); exact rows in refusal register (`export-full-row-manifest-2026-12-16.tsv`) |
| **cell-animation** (108; NANR/RNAN 106 package + 2 loose) | `DqixNitroCell` / NANR reader; 108/108 structurally decoded; 122 sequences total (`viewer-coverage-matrix-2026-12-16.csv`; `export-full-row-verification-2026-12-16.md` §1.2) | All Files -> `Cell`; Cell tab; 108 static would-load, not runtime-verified; GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md` §4) | `DqixViewerExports.ExportCellFrame`; **108/108 pass, 0 refused**; 531 frame PNGs, 48 distinct SHA, 136,524 B; first valid single-cell sequence per row only; **14 extra sequences in 14 rows not exported**; no wired cell export button (`export-full-row-verification-2026-12-16.md` §1.2; `export-gap-closure-manifest-2026-12-16.tsv`) | 0 refused; scope limit: 14 extra sequences not exported; GUI export control absent (`viewer-export-closeout-2026-12-16.md`) |
| **code** (42; overlay 35, overlay-table 2, ARM7/ARM9/FAT/FNT/NDS-header 5) | No reader; platform code/tables not game assets (`export-no-evidence-family-verdicts-2026-12-16.md`) | All Files -> `Generic inspector`; `OpenGenericInspectorRow`; `GenericInspectorTab` / `DqixGenericInspectorPanel` (metadata, bounded hex, raw extraction); named reason `No viewer for code entries yet.` (`src/DqixDesktop/Shell/AllFilesPage.cs` `DqixAllFilesRoute.Route`; `universal-access-routing-audit-2026-12-17.md`) | None; no converted export evidence; raw bytes remain available through the generic inspector and raw path (`export-no-evidence-family-verdicts-2026-12-16.md`) | Generic inspector 42 with named reason; proven non-asset/platform limit (`export-no-evidence-family-verdicts-2026-12-16.md`) |
| **collision** (1,178; COL2) | `DqixCollision`; validate **1,178/1,178**, 109,122 triangles, 158,412 cells; export `DqixViewerExports.ExportCollision` full-row 1,178/1,178 PNG pass (`viewer-coverage-matrix-2026-12-16.csv`; `export-full-row-verification-2026-12-16.md` §1) | All Files -> `Maps`; `OpenMapRow`; **no direct per-file collision preview**; collision is shown only as a layer inside the Maps 3D area view (2 overlay PNGs recorded); GUI visual not checked (`per-family-implementation-status-2026-12-16.md`; `viewer-coverage-matrix-2026-12-16.csv`) | `DqixViewerExports.ExportCollision`; **full-row 1,178/1,178 PNG pass**, 12,412,841 B, 953 distinct SHA; API-only (no standalone collision export control); collision OBJ included in map export for 3 maps (`export-full-row-verification-2026-12-16.md` §1; `export-full-row-manifest-2026-12-16.tsv`) | 0 refused; GUI direct preview/export gap; collision rows match one of 669 workspace `.amdj` map IDs (`all-files-broken-viewer-associations-2026-12-16.md` §3) |
| **data-table** (303; NAT) | `DqixNatPreview.Read`; **289 parsed / 14 named refusals / 55,817 preview rows** on all 303 members; layouts: bstr 125, generic string bank 42, itemexpl 10, itemname 5, equipment stats 39, itemdt_t 5, mon_data 5, mon_list 5, mon_btldata 1, stride 37, item_tmn 5, itemplace2/itemdrop2 10 (`nat-data-tables-2026-12-17.md`) | All Files -> `Data tables`; `OpenDataTableRow`; `DqixNatPreviewPanel` hosted in `EnsureReportPanels`; real headless panel sample PNG recorded; 303 rows route; GUI visual not checked (fresh route probe; `src/DqixDesktop/DqixTextureViewer.cs:3206`; `nat-data-tables-2026-12-17.md`) | Legacy text CLI: 303 attempted / **224 pass, 79 refused**; CSV/JSON 39,201 strings, 18,215,087 B; hashes in manifest; typed numeric proof separate: 61 rows / **19 pass, 42 refused**; new panel `ExportDisplayed` sample PNG only (no full-row manifest) (`export-full-row-verification-2026-12-16.md` §1.8; `release-gate-export-evidence-2026-12-16.md`; `export-typed-numeric-full-manifest-2026-12-16.tsv`) | 14 NAT reader refusals (5 combined itemdt, 1 `itemdt_b_es`, 1 `itemdt_def`, 5 `enchab`, 1 `mons_info2`, 1 `verinfo`); 79 text-export refusals (51 numeric itemdt*, 10 itemplace2/drop2, 18 text-layout) + 42 typed numeric refusals; exact reasons in refusal register (`nat-data-tables-2026-12-17.md`; `export-data-table-manifest-2026-12-16.tsv`) |
| **effect-table** (107; BEFF) | `DqixBeffPreview.Read`; **107/107 parsed, 3,552 rows, 104 variant A + 3 variant B, 0 refused** (`beff-effect-tables-2026-12-17.md`) | All Files -> `Effect tables`; `OpenEffectTableRow`; `DqixBeffPreviewPanel` hosted; real headless sample opened/rendered; GUI visual not checked (`src/DqixDesktop/Shell/AllFilesPage.cs`; `src/DqixDesktop/DqixTextureViewer.cs:3215`; `beff-effect-tables-2026-12-17.md`) | `DqixBeffPreviewPanel.ExportDisplayed` sample PNG 43,071 B SHA `257435dd85cbbfbbe3072b85a552e504aeba4ab4b05e6df40f312c44a2998ad1`; no full-row manifest; ledger still counts effect-table in no-evidence families (`beff-effect-tables-2026-12-17.md`; `release-gate-export-evidence-2026-12-16.md`) | 0 real refusals; no full-row export evidence yet (`beff-effect-tables-2026-12-17.md`) |
| **event-script** (736; SB2) | `DqixEventScriptPreview.Read`; **736/736 parsed, 0 refused, 0 resolve failures**, 646,542 instructions, 2,489 sections, 1,939,626 code words, 24 opcodes (23 named + `0x12` raw), 17,382/17,382 string constants resolved (`viewer-coverage-audit-2026-12-16.md`; `viewer-coverage-matrix-2026-12-16.csv`) | All Files -> `Event scripts`; `OpenEventScriptRow`; full `EventScriptTab` / `DqixEventScriptPreviewPanel` hosted; headless sample instruction list opened; GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md`; `src/DqixDesktop/DqixTextureViewer.cs:3349`) | Table-bitmap PNG export via `DqixEventScriptPreview.RenderTableBitmap` / panel `ExportDisplayed`; **full-row 736/736 pass**, 35,687,618 B, 735 distinct SHA; panel `ExportDisplayed` uses the same `DqixPreviewExport` path (`export-full-row-verification-2026-12-16.md` §1; `export-full-row-manifest-2026-12-16.tsv`) | 0 refused; one duplicate PNG is the same member in `.gp2` and `.pac` (`viewer-coverage-audit-2026-12-16.md`) |
| **font** (25; MES) | `DqixFonts` / `DqixMesFont` / `DqixFontLibrary` / `DqixFontBrowser`; **25/25 OpenMes previews recorded** (24 glyph rows + 1 valid empty `font12eventP`) (`all-files-broken-viewer-associations-2026-12-16.md`; `viewer-coverage-matrix-2026-12-16.csv`) | All Files -> `Fonts`; `OpenFontRow` -> `FontBrowser.OpenMes`; Fonts tab + Game fonts (4 fi/fd banks: `me` 242, `s7` 245 glyphs); per-row GUI load unverified; GUI visual not checked (`src/DqixDesktop/DqixTextureViewer.cs:3460,3486`; `all-files-broken-viewer-associations-2026-12-16.md`) | `DqixFontLibrary.Export(allIds)` full asset: **539 entries = 537 PNG masks + 2 metadata-only**, 0 manifest hash mismatches, 74,458 B, 498 distinct PNG SHA (`export-full-row-verification-2026-12-16.md` §1.7; `export-font-full-manifest-2026-12-16.tsv`) | 0 row refusals; 25 rows map to 539 glyph entries (not a per-row full-family proof); stale workspace checkpoint open (`viewer-export-closeout-2026-12-16.md`) |
| **map** (667; BMBL) | `DqixAreaScenes` / `DqixMapViewPanel` / `DqixMapGeometryExport`; area scene/3D map path; All Files matches 667/667 `.amdj` candidates; BMBL payload-level preview not proved (`all-files-broken-viewer-associations-2026-12-16.md` §3; `per-family-implementation-status-2026-12-16.md`) | All Files -> `Maps`; `OpenMapRow`; Maps 3D area view; 3 real maps probed (B01M05/06/07); BMBL-level preview not proved; GUI visual not checked (`src/DqixDesktop/DqixTextureViewer.cs:2840`; fresh route probe) | `DqixMapGeometryExport` OBJ/collision/JSON for **3/667 maps** (B01M05/06/07); 219 of 669 3D maps unlinked in Agent 4 clean-room probe (450 linked / 219 unlinked: 214 supported, 5 blocked), recorded baseline not re-measured here (`per-family-implementation-status-2026-12-16.md`; `v1-acceptance-ledger-2026-12-16-agent4.md`) | 0 All Files association refusals; limits: 664/667 rows not export-proven, BMBL preview not proved, 219 3D-map links unlinked (`all-files-broken-viewer-associations-2026-12-16.md`; `v1-acceptance-ledger-2026-12-16-agent4.md`) |
| **minimap** (268; OBG) | `DqixObg` / `DqixMapBrowser`; **268/268 rendered, 0 failed** (`viewer-coverage-matrix-2026-12-16.csv`; `per-family-implementation-status-2026-12-16.md`) | All Files -> `Maps`; 268/268 matched; Maps tab previews OBG; GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md` §3) | `DqixViewerExports.ExportMinimap`; **full-row 268/268 PNG pass**, 3,592,432 B, 261 distinct SHA (`export-full-row-verification-2026-12-16.md` §1; `export-full-row-manifest-2026-12-16.tsv`) | 0 refused (`export-full-row-verification-2026-12-16.md` §1) |
| **minimap-manifest** (3; MBK 2, MAP 1) | **No reader.** Six-reference check found no `.MBK`/`.MAP` layout; raw bytes after GPC2 member decode: `C01M0000.MBK` 51,158 B head `A5 00 C7 D2`, `C01M0001.MBK` 14,444 B, `C01M0000.MAP` 81,643 B head `A3 01 3E E7`; whole and split names (`minimap-manifest-2026-12-17.md`) | All Files -> `Generic inspector`; named reason `No viewer for minimap-manifest entries yet.` (3 rows); metadata, bounded hex, raw extraction (`universal-access-routing-audit-2026-12-17.md`; `src/DqixDesktop/Shell/AllFilesPage.cs`) | None; no converted export evidence; ledger no-evidence family (`release-gate-export-evidence-2026-12-16.md`; `minimap-manifest-2026-12-17.md`) | 3 Generic inspector rows with named reason; layout research required (`minimap-manifest-2026-12-17.md`) |
| **model** (8,822; BMD0) | `DqixModelGeometry` / `DqixGltfExport` / `DqixModelPreview`; catalog 13,108/13,114 read/previewed; 8,822 inventory rows; preview uses own renderer + pinned helper pipeline (`per-family-implementation-status-2026-12-16.md`; `viewer-coverage-matrix-2026-12-16.csv`) | All Files -> `Models`; `OpenMember` -> `DispatchMemberFile` -> `ModelBrowser.OpenLooseModel`; Models tab; preview first frame per row unmeasured; GUI visual not checked (`src/DqixDesktop/DqixTextureViewer.cs`; `viewer-coverage-audit-2026-12-16.md`) | `DqixGltfExport.Export` glTF 2.0 + bin; **full-row 8,821/8,822 pass, 1 refused**; 8,715 distinct glTF SHA; 238,179,103 B; fresh `eb0000.nsbmd` 7 nodes, 3 meshes, 3/3 textured; Blender 5.3.1 import recorded (`export-full-row-verification-2026-12-16.md` §1.9; `export-model-full-manifest-2026-12-16.tsv`) | 1 export refusal: `member s043??01.nsbmd not found in data\data\chara_sub\s043f01.chr`; 6 pairing-stub refusals in old catalog; preview first frame unmeasured (`export-model-full-manifest-2026-12-16.tsv`; `per-family-implementation-status-2026-12-16.md`) |
| **movie** (6; MODS) | `DqixMovieResource` / `DqixMovieTools` / `DqixMobiclip` / `DqixModsMovie`; 6/6 decode 7,996 frames (`viewer-coverage-matrix-2026-12-16.csv`; `per-family-implementation-status-2026-12-16.md`) | All Files -> `Movies`; `OpenMovieRow`; `DqixMoviePlayer.Play` / Movies tab; 6/6 association valid; in-app preview 6/6 with 24 frames each (256x192 PNG); GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md`; `export-full-row-verification-2026-12-16.md` §1.5) | `DqixMovieTools.ExportMp4`; **full-row 6/6 MP4 pass**, 31,084,016 B; all 6 decode with ffmpeg exit 0; six MP4 SHA-256 in `export-full-row-verification-2026-12-16.md` §1.3 (`export-gap-closure-manifest-2026-12-16.tsv`) | 0 refused; no GUI visual check (`viewer-export-closeout-2026-12-16.md`) |
| **package** (8,193; NARC 6,049, GPC2 1,671, PAC 466, CountOffset 5, GPC1 2) | `DqixGpcVerifier` / `DqixPackage` (GPC2), `DqixNarc` / `DqixAssetContainers` (NARC), `DqixGraphics.ReadPac` (PAC), `DqixContainerReader` / `DqixContainerView` / `DqixArchiveView` (all); inventory probe opened **8,193/8,193 containers, 0 refused**, 89,044 member occurrences; Agent 1 Wave 1/2 real checks: NARC `s224a.chr`, PAC `bg_btl3.pac` 13 members, CountOffset 5 containers/85 members match inventory offsets+sizes+SHA-256, GPC1 2 rows/4 NARC children; 5,928 containers scan; Verify scripts 37+69 assertions (`inventory-coverage-2026-12-15.md`; `agent1-container-wave-handoff.md`; `per-family-implementation-status-2026-12-16.md`) | All Files -> `Packages` (all five formats route); `OpenPackageRow` / `OpenPackageMember`; `DqixPackagePanel` hosted; real sample containers opened, extracted, original bytes exported; per-family status records all 8,193 opened/89,044 members (not a fresh full-row panel manifest); per-row GUI open not runtime-tested; GUI visual not checked (fresh route probe; `src/DqixDesktop/DqixTextureViewer.cs:2945`; `agent1-container-wave-handoff.md`) | `DqixArchiveMemberActions` / `DqixContainerView.ExportOriginalTo`; original member/whole-package bytes byte-identical for real samples (27 real exports recorded + fresh `bstr.gp2` 125 members; `bstr513_en.nat` 364 B SHA `d529e1d17d92eac6` equal; nested NARC/PAC/CountOffset original names preserved; CountOffset `tdata_fr.pac` 17 files); no full-family manifest, ledger counts sample/partial (`per-family-implementation-status-2026-12-16.md`; `agent1-container-wave-handoff.md`; `viewer-export-closeout-2026-12-16.md`) | No container refused in inventory probe; 85 tdata `.bin` descendants route to `Generic inspector` with the named tdata reason; old catalog numbers (472/351 refused; 474 `No NARC or GPC1/GPC2 magic`) are historical pre-Wave counts and are not reconciled here (`inventory-coverage-2026-12-15.md`; `per-resource-capability.md`; `viewer-coverage-audit-2026-12-16.md`) |
| **rom-region** (1; banner) | No reader; platform region not a game asset (`export-no-evidence-family-verdicts-2026-12-16.md`) | All Files -> `Generic inspector`; named reason `No viewer for rom-region entries yet.`; metadata, bounded hex, raw extraction (`universal-access-routing-audit-2026-12-17.md`; `src/DqixDesktop/Shell/AllFilesPage.cs`) | None; no converted export evidence (`export-no-evidence-family-verdicts-2026-12-16.md`) | 1 Generic inspector row with named reason; proven non-asset/platform limit (`export-no-evidence-family-verdicts-2026-12-16.md`) |
| **screen-layer** (38; LI5) | `DqixScreenLayerPreview.Read`; **38/38 parsed, 0 refused**, 1,290 layer + 974 middle records, 2,264 grid rows; raw record grid only, no layer drawn (`screen-layers-2026-12-17.md`) | All Files -> `Screen layers`; `OpenScreenLayerRow`; `DqixScreenLayerPreviewPanel` hosted; real headless panel sample rendered; GUI visual not checked (`src/DqixDesktop/DqixTextureViewer.cs:3242`; `screen-layers-2026-12-17.md`) | `DqixScreenLayerPreviewPanel.ExportDisplayed` sample PNG 40,920 B SHA `ffd4f0fd364afae6996ebb80da28b966642c0c6abec00003202a4ca5ccae17d1`; no full-row manifest; ledger still counts screen-layer in no-evidence families (`screen-layers-2026-12-17.md`; `release-gate-export-evidence-2026-12-16.md`) | 0 real refusals; no layer drawing; no full-row export evidence yet (`screen-layers-2026-12-17.md`) |
| **script** (1,068; BMDJ 755, BMMP 283, BMED 12, BPOS 5, DAT 13) | `DqixScriptPreview` tagged tables: **1,055/1,055 parsed**; `DqixScriptDatPreview`: **13/13 DAT parsed, 0 refused**, 1,287 level + 77 move rows = 1,364 rows; source references disagree on `+0x08/+0x0A/+0x0C` labels; 504 `.bats` unknown rows use the same script reader (6,400 instructions, 504 bitmaps) (`script-viewer-2026-12-16.md`; `script-dat-2026-12-17.md`) | All Files -> `Scripts` for 1,055 tagged rows (and 504 `.bats`), `Script DAT` for 13 DAT rows; `OpenScriptRow` / `OpenScriptDatRow`; Scripts tab + `DqixScriptDatPreviewPanel` hosted; GUI visual not checked (`src/DqixDesktop/Shell/AllFilesPage.cs`; `src/DqixDesktop/DqixTextureViewer.cs:3233,3305`; fresh route probe) | New Script DAT panel: **13/13 DAT parsed, 0 refused**; `ExportDisplayed` wrote **13/13 PNGs**, 0 refused, 492,982 B, 13 distinct SHA-256 (`p_500.dat` SHA `2cea43a398964d64c4b49d33ed134d8344a7696314b5502eda841f9d3b1637ec`; `script-dat-2026-12-17.md`). Old script table-bitmap PNG export (v1/19 legacy raw reader): **full-row 1,055/1,068 pass, 13 refused** (19,148,271 B; 1,053 distinct SHA) — historical; ledger baseline unchanged (`export-full-row-verification-2026-12-16.md` §1) | Historical v1/19 legacy raw export refusals for 13 DAT rows (`raw: Declared scene count <N> does not fit in 2417 bytes (largest fitting count 600).`) stay in `export-full-row-manifest-2026-12-16.tsv`; current reader/export has 0 real refusals; canonical inventory `1ea3543` marks the 13 rows `validated` with empty `ParseMessage` (`script-dat-2026-12-17.md`) |
| **sound-defines** (4; #def 3, SADL 1) | `DqixSoundDefinesPreview.Read`; **3 parsed / 1 refused**: `bgm.sadl` 258 rows, `se_btl.sadl` 2,534 rows (2,435 unique, 9 duplicate names/99 rows), `se_norm.sadl` 1,665 rows = 4,457 rows / 4,358 unique; `sound_data.sadl` refused `refused: no #def header.` (`sound-defines-2026-12-17.md`) | All Files -> `Sound defines` (all 4 rows, including the refused one); `OpenSoundDefinesRow`; `DqixSoundDefinesPreviewPanel` hosted; real headless panel sample; GUI visual not checked (`src/DqixDesktop/Shell/AllFilesPage.cs`; `src/DqixDesktop/DqixTextureViewer.cs:3224`; `sound-defines-2026-12-17.md`) | `DqixSoundDefinesPreviewPanel.ExportDisplayed` sample PNG SHA `90c2302cc68b4b3ca628d0a38499765f7b4186cb87eaa046f9592736a676a64e`; no full-row manifest; ledger still counts sound-defines in no-evidence families (`sound-defines-2026-12-17.md`; `release-gate-export-evidence-2026-12-16.md`) | 1 reader refusal: `sound_data.sadl` -> `refused: no #def header.`; other rows 0 refused (`sound-defines-2026-12-17.md`) |
| **sprite** (1,526; SPR) | `DqixSpritePreview`; **1,526/1,526 pass, 0 refused**, 4,592 frame PNGs, 60 wide-v4 rows approved (`viewer-coverage-matrix-2026-12-16.csv`; `per-resource-capability.md`; `export-full-row-verification-2026-12-16.md` §1.6) | All Files -> `Sprites`; `OpenSpriteRow`; Sprites tab; association measured v1/19 (code unchanged): **1,410 opened / 116 named refusals** (115 review + 1 ambiguous SHA); GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md` §2; `src/DqixDesktop/DqixTextureViewer.cs:2779`) | PNG frame export (and GIF path); **full-row 1,526/1,526 pass**, 4,592 frame PNGs, 4,364 distinct SHA; fresh `al_qu.spr` 24x24 PNG 303 B SHA `d02279de11ae9708...` (`export-full-row-verification-2026-12-16.md` §1.6; `export-full-row-manifest-2026-12-16.tsv`) | 116 All Files association refusals (115 review + 1 ambiguous SHA `bt_cursor_me.spr`); 0 export refusals; old 37 wide-v4 rows are admitted historical records (`all-files-broken-viewer-associations-2026-12-16.md` §2; `viewer-coverage-audit-2026-12-16.md`) |
| **text** (49,041; DQIX-text-table 48,751, NAT 290) | `DqixTextTable` / `DqixGameplayData`; catalogue **23,214 decoded of 24,009, 795 refused** (`The dialogue reader rejected the file (record count, string block, or size rule)`); packaged reader `LoadWorkspaceAsync` headless: 1,681 containers / 63,285 members / 47,286 tables / 282,917 rows (~112 s); now called by `GameplayGrid` at `src/DqixDesktop/DqixTextureViewer.cs:7810,7836`; 290 NAT text rows not reconciled (`viewer-coverage-audit-2026-12-16.md`; `per-family-implementation-status-2026-12-16.md`; source lines) | All Files -> `Text`; `OpenMember` -> `DispatchMemberFile` (`family == "text"`) -> `TextBrowser.OpenFile`; Text tab + Gameplay grid now wired to packaged reader in code; loose Gameplay sample 6,451 rows recorded; **no family-wide preview run**; GUI visual not checked (`src/DqixDesktop/Shell/AllFilesPage.cs`; `src/DqixDesktop/DqixTextureViewer.cs:3947`; fresh route probe) | Sample verified export only: `DqixGameplayData.Export` fresh `apinfo.bin` gameplay CSV 849 B SHA `adffe82685ff6ec5...` and JSON 2,748 B SHA `68975225d986afdb...` (5 rows, readback identical); no full-row text manifest; ledger counts text family under sample/partial converted export (`export-verification-2026-12-16.md`; `viewer-coverage-audit-2026-12-16.md`) | 795 text decode refusals; 290 NAT text rows not reconciled (unverified); 0 route no-panel (`viewer-coverage-audit-2026-12-16.md`; `per-resource-capability.md`) |
| **texture** (1,495; BTX0) | `DqixNsbtx` / `DqixTextureCatalog`; catalogue 2,226/2,226 (1,492 source + 734 derived); v1/23 join **1,495/1,495 inventory rows pass**, 0 unmatched (`release-gate-export-evidence-2026-12-16.md` §6; `export-texture-full-manifest-2026-12-16.tsv`; `viewer-coverage-matrix-2026-12-16.csv`) | All Files -> `Textures`; `OpenTextureRow` / `ResolveTextureAssociation`; Textures tab; association measured v1/19 (code unchanged): **34 BTX0 opened / 1,461 named refusals** (1,458 review + 3 member/format); 7,104 texture+texture-member routed rows -> 35 opened / 7,069 refusals; GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md` §1; `src/DqixDesktop/DqixTextureViewer.cs:2715,2739`) | PNG export via `DqixNsbtx.Read`/`AttachMissing` and `DqixNsbmdExport.WritePng`; **full family 1,495/1,495 pass, 0 refused**; 23,585 PNG rows, 29,155,522 B; catalogue 2,226/2,226 pass = 46,146 PNG, 57,590,288 B; manifest SHA `0297b216...` (`release-gate-export-evidence-2026-12-16.md` §6; `export-texture-full-manifest-2026-12-16.tsv`) | 1,461 All Files association refusals for BTX0 rows (review 1,458 + member/format 3); export 0 refused; catalogue 2,226 pass (`all-files-broken-viewer-associations-2026-12-16.md` §1) |
| **texture-member** (5,609; BCFG 3,778, BNSC 690, BNCG 408, BNCL 370, NCGR 224, NCLR 139) | No complete product decoder: helper `DqixGraphics.ReadNcgr` / `ReadNclr` decode NCGR/NCLR; test-only `BnCompose` (`tests/v1-01/Invoke-DqixBnscCompose.ps1`) composes/exports 149 `.bnsc` screens (not in app); BCFG 3,778 has no texture signature/decoder; 1,831 non-BCFG rows have no product per-row export path or full-row run (`export-no-evidence-family-verdicts-2026-12-16.md`; `viewer-coverage-audit-2026-12-16.md`) | All Files -> `Textures`; association measured v1/19 (code unchanged): **1 opened (BNCG) / 5,608 named refusals** (481 review + 5,127 member/format); 0 preview run recorded; GUI visual not checked (`all-files-broken-viewer-associations-2026-12-16.md` §1; `viewer-coverage-audit-2026-12-16.md` line 46) | None in product; test helper 149 BNSC screens is not product export; ledger no-evidence family (5,609 rows) (`export-no-evidence-family-verdicts-2026-12-16.md`; `release-gate-export-evidence-2026-12-16.md`) | 5,608 All Files association refusals (481 review + 5,127 member/format); BCFG 3,778 needs format research; non-BCFG 1,831 needs wiring/verification (`viewer-coverage-audit-2026-12-16.md`; `export-no-evidence-family-verdicts-2026-12-16.md`) |
| **unknown** (1,111; LZ10 504, unknown 607) | 504 `.bats` parsed by `DqixScriptPreview` (6,400 instructions, 504 bitmaps); 3 loose `.bin` parsed by `DqixLooseBinPreview` (mapname.bin 463 rows, mons_dmy.bin 438 rows, shipMPos.bin 204 rows = 1,105 rows); 4 fi/fd font banks read by Game fonts (`me` 242, `s7` 245 glyphs); 250 event placeholders refused by exact text; 85 tdata sections carry the named tdata reason; 265 `.svn` metadata (259 `.svn-base` + 6 metadata) non-asset (`loose-bin-2026-12-17.md`; `script-viewer-2026-12-16.md`; `per-family-implementation-status-2026-12-16.md`; fresh route probe) | 511 specialized viewer rows: Scripts 504, Loose BIN 3, Game fonts 4; **600 Generic inspector rows**: 515 `unknown/unknown` with `Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.` (250 placeholder `.bin` + 265 `.svn` metadata) + 85 tdata `.bin` with the named tdata reason; GUI visual not checked (`universal-access-routing-audit-2026-12-17.md`; `src/DqixDesktop/Shell/AllFilesPage.cs`) | No full converted export manifest; sample panel PNG paths exist for `.bats`/loose tables; ledger counts no converted export evidence for unknown family (`export-no-evidence-family-verdicts-2026-12-16.md`; `loose-bin-2026-12-17.md`) | 250 event-localization placeholder `.bin` have the exact reader refusal (Generic inspector with named reason, not routed to Loose BIN); 85 tdata `.bin` Generic inspector with named reason; 265 `.svn` metadata non-asset (Generic inspector with named reason); 0 other loose BIN rows claimed (`loose-bin-2026-12-17.md`; `universal-access-routing-audit-2026-12-17.md`) |
| **unreferenced** (7,463; gap rows) | No reader; 7,462 all-`0xFF` fill + 1 mixed gap `gap:0x00000200` 15,872 B (15,686 zero, 185 non-fill, no known container magic); not game assets (`export-no-evidence-family-verdicts-2026-12-16.md`; `inventory-coverage-2026-12-15.md`) | All Files no-panel: `Unknown entry: no viewer can be chosen for it.` 7,463 rows; raw/hex only; excluded from non-gap denominator (fresh route probe; `all-files-no-panel-audit-2026-12-16.md`) | None; no converted export evidence; raw bytes only (`export-no-evidence-family-verdicts-2026-12-16.md`) | 7,463 named no-panel; proven gap/non-asset limit (`export-no-evidence-family-verdicts-2026-12-16.md`) |

## 4. Cross-family findings

1. **Routing, decode, GUI preview and export are four different levels.**
   - Routing now covers 95,922 rows / 21 specialized viewer targets (92.21% of all rows;
     99.33% of non-gap 96,568), plus 646 non-gap rows / 1 `Generic inspector` target
     (0.62% of all; 0.67% of non-gap), 22 destination targets in total. The remaining
     7,463 rows are `unreferenced` gap rows with the named no-panel reason; non-gap
     named no-panel rows are 0 and empty outcomes are 0
     (`universal-access-routing-audit-2026-12-17.md`).
   - Full-family converted export is still **8 families / 6,328 rows**. New panel readers
     (NAT, BEFF, screen-layer, sound-defines, script DAT, loose BIN) have real decode
     evidence and sample PNG evidence; Script DAT also has a 13/13 full-DAT panel export
     pass (0 refused), but none has a whole-family export manifest.
   - No full-family GUI preview run exists for 15 or more families; the strongest GUI
     evidence is headless sample panel opens and the v1/19/v1/20 association audits.
2. **Texture and sprite All Files associations remain broken for most rows.**
   - Textures: 35 opened / 7,069 named refusals of 7,104 routed rows (BTX0 34 opened /
     1,461 refused; texture-member 1 opened / 5,608 refused). The Textures tab catalogue
     itself decodes/exports 2,226/2,226 and the v1/23 manifest proves 1,495/1,495
     inventory rows pass on export. The gap is the All Files row-to-canonical-image
     association (`OpenTextureRow`), not the NSBTX decoder (`all-files-broken-viewer-associations-2026-12-16.md` §1;
     source code unchanged since v1/19).
   - Sprites: 1,410 opened / 116 named refusals of 1,526; export is 1,526/1,526 pass.
     The gap is the All Files association (`OpenSpriteRow`) (`all-files-broken-viewer-associations-2026-12-16.md` §2).
   These are the two largest viewer-first priorities after package/text verification.
3. **New wave readers reach the GUI in code, with sample-only proof.**
   - `DqixNatPreviewPanel`, `DqixBeffPreviewPanel`, `DqixSoundDefinesPreviewPanel`,
     `DqixScriptDatPreviewPanel`, `DqixScreenLayerPreviewPanel` and
     `DqixLooseBinPreviewPanel` are hosted through `EnsureReportPanels()` and dispatched
     by `OpenDataTableRow`, `OpenEffectTableRow`, `OpenSoundDefinesRow`,
     `OpenScriptDatRow`, `OpenScreenLayerRow` and `OpenLooseBinRow` (`DqixTextureViewer.cs:3089-3251`;
     `bedc4cc`). Real headless panel PNGs exist per wave; no GUI window was viewed and
     no full-row panel/export manifest exists.
4. **Text packaged reader is now wired in code.**
   - `GameplayGrid.LoadWorkspaceAsync` is called at `src/DqixDesktop/DqixTextureViewer.cs:7810`
     and `:7836` with `AllFilesCatalog.MemberIndexSnapshot()` and
     `DqixArchiveMemberActions.Members`; the earlier handoff statement that the packaged
     reader was unwired is superseded for `189324c`. Headless proof remains 47,286
     tables / 282,917 rows (~112 s); no GUI runtime verification or family-wide preview
     run was done. 795 catalogue text refusals and 290 unreconciled NAT text rows stay.
5. **Animation now routes to Animations and has full-row frame export.**
   - `DqixAllFilesRoute` returns `Animations` for 15,065 rows; `OpenAnimationRow` exists;
     `AnimationsPage.ExportDisplayedFrame` / `DqixAnimationFrameExport` exists and the
     full-row pass is 15,046/15,065 with 19 named refusals. The main window has the clip
     JSON export button (`ExportSelected`); `ExportDisplayedFrame` is present as an API
     with the comment that v1/06 can call it from a button or export path, but no wired
     frame-image export button was found. The full-family preview is still not run.
6. **Package containers are decoded and routed for all five formats.**
   - Fresh routing sends NARC 6,049, GPC2 1,671, PAC 466, CountOffset 5 and GPC1 2 to
     `Packages` (8,193 rows). Real checks: inventory probe opened 8,193/8,193 containers,
     0 refused, 89,044 member occurrences; Agent 1 Verify scripts pass 37 + 69 real
     assertions; nested NARC/PAC/CountOffset original-name exports preserved; 5,928
     containers scanned. What is missing is a full-row package panel-open/extract
     manifest and a full-family converted export manifest; the ledger keeps package in
     sample/partial.
7. **Cell, cell-animation, collision and script export need GUI control or full-row
   proof.**
   - Cell: full-row API PNG 128/138 pass, 10 refused; no wired cell export button found
     (`ExportCellFrame` only at `DqixGameplayData.cs:1227`).
   - Cell-animation: 108/108 pass first sequence; 14 extra sequences in 14 rows are not
     exported.
   - Collision: full-row API PNG 1,178/1,178 pass; no direct per-file preview or
     standalone export control; collision shows only inside the Maps 3D area view.
   - Script DAT: canonical inventory `1ea3543` marks the 13 DAT rows `validated`; the current
     `DqixScriptDatPreview` parses and exports 13/13 with 0 refused (13 PNGs, 492,982 B). The
     old v1/19 manifest keeps 13 legacy refusals as history; a whole-script-family manifest
     with the new reader is still not recorded.
8. **Audio coverage is one sequence per archive.**
   - 3/3 SDAT archives read and 3/3 export one complete sequence each, but only 3 of
     1,982 archive sequences are rendered/exported, and playback is proved only on
     `bgm.sdat`. STRM sizes are fixed in `9688b86`; no all-sequence render evidence.
9. **Nine no-evidence families in the ledger; four now have new sample-only evidence.**
   - texture-member 5,609; unknown 1,111; effect-table 107; screen-layer 38;
     sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463.
   - effect-table, screen-layer and sound-defines now have readers/panels plus sample
     PNGs; unknown `.bats`/loose BIN rows have panel paths; minimap-manifest has a
     six-reference refusal; code/rom-region/unreferenced are proven non-asset/gap.
     No ledger box changes until full-row or agreed evidence is recorded by Agent 3.
10. **Stale or superseded statements found during this audit.**
    - `per-family-implementation-status-2026-12-16.md` (dated head `24f2be7`) and
      `viewer-coverage-audit-2026-12-16.md` predate the round-3 routes and containers:
      their routing totals (88,932 / 15,099) and "no viewer" statements for NARC/PAC/
      CountOffset/GPC1, NAT, BEFF, LI5, sound-defines, script DAT and Loose BIN are
      superseded by this matrix.
    - `export-no-evidence-family-verdicts-2026-12-16.md` predates the BEFF, screen-layer
      and sound-defines readers; its "no reader" statements for those three are stale,
      but its ledger status (no converted export evidence) remains true.
    - `release-gate-navigation-evidence-2026-12-16.md` line 46 ("Cell has no cell PNG
      export; Scripts has no export action; audio native export wrote 0 bytes") is stale
      against v1/20 full-row cell/cell-animation/audio exports and `73f7e34` STRM guard;
      the GUI-control gaps remain for cell frame export.
    - `viewer-coverage-matrix-2026-12-16.csv` and
      `viewer-export-closeout-2026-12-16.md` describe the pre-round-3 state (e.g.
      animation route to Models, package catalog 472 refused). Use this matrix with the
      current canonical routing totals and `universal-access-routing-audit-2026-12-17.md`;
      keep the ledger docs as Agent 3's record.
11. **Reported baseline items not re-measured in this audit.**
    - 219 of 669 3D maps unlinked to 2D: recorded in
      `v1-acceptance-ledger-2026-12-16-agent4.md` (450 linked / 219 unlinked: 214
      supported, 5 blocked) and the Agent 4 acceptance plan; not re-run here.
    - Audio 1,982 sequences not all rendered: confirmed from the v1/20 evidence (3
      rendered, one per archive).
    - 122 unique export refusals, 42 typed numeric refusals and 9 no-evidence families:
      baseline values verified against the committed manifests and docs; not re-run.

## 5. What was not done in this audit turn

- No new decoder or reader, no product code change, no test change, no routing change,
  no ledger/CI reporting change, no Windows acceptance test change.
- No exe build and no GUI screen capture/view.
- No fresh full-row export or association run; all export/association counts are quoted
  from committed records with their source named, except the fresh routing measurement.

## 6. Priority 1 package and container follow-up (2026-12-17, later commit)

This section supersedes the package/container cells of the audit-only matrix above with
per-row real-ROM measurements and the small container-navigation fix. Full details,
exact refusal strings, six-repository wrapper records and remaining defects are in
`docs/workbench/containers-evidence-2026-12-17.md`.

- Inventoried package rows: **8,193** (NARC 6,049, PAC 466, CountOffset 5, GPC1 2,
  GPC2 1,671), 2,265 nested package rows (NARC 1,920, PAC 340, CountOffset 5), and
  89,044 package descendants. All rows were measured individually, not sampled.
- GUI decode path after fix: **8,191 / 8,193** open; the only **2** failures are the
  zero-member GPC2 rows `fat:6638` (`data/data/scenario/D06G0.gp2`) and `fat:7487`
  (`data/data/scenario/X04P0.gp2`) with exact reason
  `A package with no members is not a package.` (both raw-exportable). Before fix,
  915 failed (those 2 plus 913 nested LZ10-wrapped NARCs with
  `Expected a NARC, PAC, CountOffset or GPC1 container; the bytes do not match a known container header.`).
- Member enumeration: all **8,193 / 8,193** rows count-match inventory; 89,044
  actual members equal 89,044 inventory child rows; 0 missing child, offset, size or
  hash mismatches after wrapper handling; 1,951 NARC rows have LZ10-decoded members.
- Identity/export limits: 2 leaf-name differences (`fat:1623`, `fat:1965`, inventory
  `??` vs fullwidth `ｔ`/`ｆ`); 15 path-name rows (3 `.svn` top-level NARCs + 12
  nested full `G:/...` NARCs); 12 nested full-path member exports refuse with
  `The container member name is not a plain file name: "G:".` They stay visible and
  raw-exportable through Agent 1's path.
- Descendants: **88,441** specialized viewer / **603** non-viewer (515 unknown entry,
  3 minimap-manifest, 85 tdata CountOffset sections; measured before the generic-inspector
  fallback). On current canonical routing those 603 route to `Generic inspector` with
  their named reasons; 0 descendant rows are named no-panel. Before fix, opening a package
  without an inventory source id left 13,409 viewer descendants on the small fallback
  (5,783 under GPC2); source-id resolution now builds its map from all 5,928 top-level
  package inventory rows, binds GPC2 row ids, passes nested child ids and resolves every
  descendant chain (0 missing child rows).
- Fix in the later commit: bounded LZ10/LZ11 container unwrapping in
  `DqixContainerReader` (original compressed bytes preserved for export),
  `DqixPackagePanel.SourceIdResolver` / `AssignSourceId`, src viewer
  `ResolvePackageSourceId` / `OpenPackageRow` / `OpenPackageMember` wiring, root
  panel stale-selection clear, refreshed helper-drift baseline, and
  `Test-DqixContainerNavigation.ps1` registered once in `tests/registry.json`.
  Six reference repositories were checked for the wrapper change and recorded in
  the container evidence file; no decoder algorithm was copied.
- Stale pre-round-3 documents remain historical records, not current evidence:
  `per-family-implementation-status-2026-12-16.md`,
  `viewer-coverage-audit-2026-12-16.md`, `viewer-coverage-matrix-2026-12-16.csv`,
  `viewer-export-closeout-2026-12-16.md` and
  `export-no-evidence-family-verdicts-2026-12-16.md`.
- **Resolved in `1ea3543` (inventory schema unchanged):** the canonical inventory now marks
  the 13 `param.pac` DAT rows `ParsingStatus: validated` with an empty `ParseMessage`
  (`RefusedEntries` 296, was 309; inventory SHA-256 `8710c8d0...`, 71,842,366 bytes). The old
  `refused: type byte is not LZ10.` message and the 13 v1/19 legacy export refusals are
  historical; the current `DqixScriptDatPreview` parses 13/13 with 0 refusals and exports
  13/13 PNGs (`script-dat-2026-12-17.md`). No inventory schema or inventory file was changed
  in this turn.
