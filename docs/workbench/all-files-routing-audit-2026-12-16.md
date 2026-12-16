# All Files routing audit, 2026-12-16

Branch `v1/17-allfiles-routing-audit` (base `2e1ce88` + merged `v1/16-viewer-wiring` `eb4d652` as `a46bcb1`).
Audit run against the real inventory:
`C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
(SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 rows).
Reference workspace (read-only): `C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658`.
Machine-readable per-format table: `docs/workbench/all-files-routing-audit-2026-12-16.csv` (54 outcome rows across 53 category-format groups; sum 104,031; `unknown/unknown` is split into 4 viewer and 603 no-panel).

## Branch `v1/21-no-panel-evidence-audit` routing update (2026-12-16)

Base `f35dca9`. Re-ran `DqixAllFilesRoute.Route(row)` over all 104,031 inventory rows after routing the four prepared fi/fd font bank files under `pack_lv5` to the existing `Game fonts` viewer:

- `unknown/unknown`: 607 rows split into **4 routed to `Game fonts`** (`fi_s7.bin`, `fd_s7.bin`, `fi_me.bin`, `fd_me.bin` under `data/data/pack_lv5/`) and **603 named no-panel outcomes**.
- **New totals:** **88,932 viewer targets** (85.49% of all 104,031 rows; 92.09% of non-gap 96,568 rows) and **15,099 named no-panel outcomes** (14.51% of all 104,031 rows; 7.91% of non-gap 96,568 rows). No empty outcomes. Non-gap no-panel rows are 7,636 (15,099 minus 7,463 gap rows).
- **Changes vs v1/20:** +4 viewer rows (the four `pack_lv5` fi/fd font-bank rows moved to `Game fonts`) and -4 no-panel rows; viewer targets are now 14; all-row shares are 85.49% viewer / 14.51% no-panel of all 104,031 rows; non-gap shares are 92.09% viewer / 7.91% no-panel of non-gap 96,568 rows. `unknown` viewer rows are 508 and no-panel rows are 603. All other families are unchanged.
- Headless proof on the compiled desktop DLL: all 4 real rows opened `GameFontTab` in `DqixTextureViewer` with the expected bank (`me` 242 glyphs for fi_me/fd_me; `s7` 245 glyphs for fi_s7/fd_s7). Evidence: `docs/workbench/all-files-no-panel-audit-2026-12-16.md`.

## Branch `v1/20-host-battle-and-event-viewers` routing update (2026-12-16)

Base `f4d2c3f` (`v1/19-allfiles-association-fixes`). Re-ran `DqixAllFilesRoute.Route(row)` over all 104,031 inventory rows after hosting `DqixBattleActionPreviewPanel` and `DqixEventScriptPreviewPanel` in the main window and routing `battle-action` rows to `Battle actions`:

- battle-action / BACT: **1,011 routed to `Battle actions`**, 0 no-panel, 0 empty outcomes.
- event-script / SB2: **736 routed to `Event scripts`**, 0 no-panel, 0 empty outcomes.
- Earlier v1/20 routing totals are superseded by the v1/21 totals at the top of this audit (88,932 viewer targets; 15,099 named no-panel outcomes).
- The 13 script/DAT refusals and 1 sound-defines/SADL refusal keep their exact reasons.
- Headless hosting check on the compiled desktop DLL: real battle-action and event-script rows opened in `BattleActionTab` / `EventScriptTab`; list row counts matched decoded records/instructions; both export-preview actions wrote 512x320 PNG files. Full family reader probes remain v1/15 (1,011/1,011 parsed) and v1/16 (736/736 parsed).

## Association re-run on `v1/19-allfiles-association-fixes` (2026-12-16)

At v1/19, routing counts were unchanged from the v1/17 table below (87,917 viewer targets, 16,114 named no-panel outcomes). The real-data association audit was re-run after the texture, sprite, map and cell fixes, using the same 104,031-row inventory and read-only reference workspace:

| Viewer target | Routed rows | Opened / matched | Named refusals | Evidence |
| --- | ---: | ---: | ---: | --- |
| Textures | 7,104 | 35 | 7,069 | 1,939 canonical review reasons + 5,130 member/format reasons (BCFG 3,778, BNSC 690, BNCL 370, BNCG 55, NCGR 95, NCLR 139, BTX0 3); 0 empty reasons |
| Sprites | 1,526 | 1,410 | 116 | 1,377 original source matches + 20 extracted-leaf source matches + 13 unique SHA-256 fallbacks; 115 review reasons + 1 ambiguous SHA-256 (`bt_cursor_me.spr`); 0 empty reasons |
| Maps | 2,113 | 2,113 | 0 | 268 OBG + 1,178 COL2 + 667 BMBL; `O00.ambl!O00.bmbl` -> `O00a`, `O01.ambl!O01.bmbl` -> `O01a` |
| Cell | 246 | 246 would-load (static) | 0 | 221 single-set + 20 rows in five two-set `cell_cm_*` packages + 5 loose; `TEXTURE_2D/files.csv` join; **not runtime-verified** |

Textures opened counts are canonical image matches; the 7,069 rows without a canonical image now carry a named review or format reason. Cell rows are static associations only and were not launched in the GUI. Full details: `docs/workbench/all-files-broken-viewer-associations-2026-12-16.md` and `.csv`.

## Method and accounting rules

- Every row was passed through the compiled `Dqix.Working.DqixAllFilesRoute.Route(row)` from this branch.
- A row outcome is either a **viewer target** (`HasViewer=true`, `Viewer` non-empty) or a **named no-panel reason** (`HasViewer=false`, `Reason` non-empty). The All Files UI wraps a no-panel result as
  `No panel for this format yet (<family>): <filename> - <reason>`, so the category is always shown with the reason. No row has an empty outcome or a silent failure.
- Percentages use two denominators: **all rows = 104,031** and **non-gap rows = 96,568** (104,031 minus 7,463 `unreferenced` gap rows). Every percentage below states its denominator; rounding can make a column sum to 99.99% or 100.01%.
- **Routing coverage is not preview coverage.** A viewer target means the row is routed to a viewer host; it does not prove that the viewer loads or previews the row. Viewer loadability is audited separately in `docs/workbench/all-files-broken-viewer-associations-2026-12-16.md`. Inventory, extraction, preview, export and verification coverage stay separate; 104,031 is the inventory census, not 104,031 fully supported assets.

## Top line

| Outcome | Rows | % of all 104,031 | % of non-gap 96,568 |
| --- | ---: | ---: | ---: |
| Routed to a viewer | 88,932 | 85.49% | 92.09% |
| Named no-panel reason | 15,099 | 14.51% | 7.91% |
| **Total** | **104,031** | **100.00%** | **100.00%** |

Measured on this branch: inventory load 6,807 ms; routing all 104,031 rows 8,231 ms (cold process, Windows PowerShell 5.1, compiled assembly). The earlier v1/16 run measured 2,251 ms load / 3,689 ms route; the difference is machine/process variance, not a code change to routing.

## Viewer targets (14 viewers)

| Viewer target | Rows | % of all 104,031 | % of non-gap 96,568 | Families / formats |
| --- | ---: | ---: | ---: | --- |
| Text | 49,041 | 47.14% | 50.78% | text: DQIX-text-table 48,751, NAT 290 |
| Models | 23,887 | 22.96% | 24.74% | model: BMD0 8,822; animation: BCA0 10,484, BMA0 2,322, BTA0 1,685, BTP0 574 |
| Textures | 7,104 | 6.83% | 7.36% | texture: BTX0 1,495; texture-member: BCFG 3,778, BNSC 690, BNCG 408, BNCL 370, NCGR 224, NCLR 139 |
| Maps | 2,113 | 2.03% | 2.19% | collision: COL2 1,178; map: BMBL 667; minimap: OBG 268 |
| Packages | 1,671 | 1.61% | 1.73% | package: GPC2 1,671 |
| Scripts | 1,559 | 1.50% | 1.61% | script: BMDJ 755, BMMP 283, BMED 12, BPOS 5; unknown: LZ10 `.bats` 504 |
| Sprites | 1,526 | 1.47% | 1.58% | sprite: SPR 1,526 |
| Event scripts | 736 | 0.71% | 0.76% | event-script: SB2 736 |
| Battle actions | 1,011 | 0.97% | 1.05% | battle-action: BACT 1,011 |
| Cell | 246 | 0.24% | 0.25% | cell: RECN 138; cell-animation: RNAN 108 |
| Fonts | 25 | 0.02% | 0.03% | font: MES 25 |
| Game fonts | 4 | 0.00% | 0.00% | unknown: fi_s7.bin, fd_s7.bin, fi_me.bin, fd_me.bin under pack_lv5 |
| Movies | 6 | 0.01% | 0.01% | movie: MODS 6 |
| Audio | 3 | 0.00% | 0.00% | audio: SDAT 3 |
| **Total** | **88,932** | **85.49%** | **92.09%** | |

## Named no-panel outcomes (15,099 rows)

| Category / format | Rows | % of all 104,031 | % of non-gap 96,568 | Named reason (route) | Classification |
| --- | ---: | ---: | ---: | --- | --- |
| unreferenced / unknown | 7,463 | 7.17% | 0.00% | `Unknown entry: no viewer can be chosen for it.` | non-asset gap row (excluded from non-gap denominator) |
| package / NARC | 6,049 | 5.81% | 6.26% | `No viewer for package format NARC yet.` | package row; Packages panel lists top-level `.gp2` only |
| unknown / unknown | 603 | 0.58% | 0.62% | `Unknown entry: no viewer can be chosen for it.` | unresolved unknown (259 `.svn-base`, 338 `.bin`, 6 `.svn` metadata); 4 font-bank rows moved to `Game fonts` |
| package / PAC | 466 | 0.45% | 0.48% | `No viewer for package format PAC yet.` | package row; no All Files route |
| data-table / NAT | 303 | 0.29% | 0.31% | `No viewer for data table (NAT) yet.` | no reader/viewer |
| effect-table / BEFF | 107 | 0.10% | 0.11% | `No viewer for effect-table entries yet.` | no reader/viewer |
| code (7 formats) | 42 | 0.04% | 0.04% | `No viewer for code entries yet.` | non-asset platform metadata |
| screen-layer / LI5 | 38 | 0.04% | 0.04% | `No viewer for screen-layer entries yet.` | no reader/viewer |
| script / DAT | 13 | 0.01% | 0.01% | `Refused entry: <inventory ParseMessage>` | refused `p_50x.dat`; exact refusal kept |
| package / CountOffset | 5 | 0.00% | 0.01% | `No viewer for package format CountOffset yet.` | package row; no All Files route |
| sound-defines / #def | 3 | 0.00% | 0.00% | `No viewer for sound-defines entries yet.` | no viewer |
| minimap-manifest / MBK, MAP | 3 | 0.00% | 0.00% | `No viewer for minimap-manifest entries yet.` | no reader/viewer |
| package / GPC1 | 2 | 0.00% | 0.00% | `No viewer for package format GPC1 yet.` | package row; no All Files route |
| sound-defines / SADL | 1 | 0.00% | 0.00% | `Refused entry: <inventory ParseMessage>` | refused row; exact refusal kept |
| rom-region / banner | 1 | 0.00% | 0.00% | `No viewer for rom-region entries yet.` | non-asset ROM banner |
| **Total** | **15,099** | **14.51%** | **7.91%** | | |

## Accounting for the 616-row difference and non-asset rows

- The 616-row difference between family-level and row-level coverage accounting is **13 refused `script`/DAT rows** plus **603 unresolved `unknown` rows**. Both groups are inside families that are `partial` at family level, but each row has a named no-panel outcome in this audit. Check: 13 + 603 = 616.
- Non-asset rows total **7,506** outside the version-control leftovers: `code` 42 + `rom-region` 1 + `unreferenced` 7,463, plus 265 `.svn` version-control leftovers inside `unknown`. Only the 7,463 `unreferenced` gap rows are excluded from the non-gap denominator; `code`, `rom-region` and the `.svn` rows remain in the 96,568 non-gap rows.
- `unknown` has 1,111 rows: 504 `.bats` rows route to Scripts; 4 fi/fd font-bank rows route to Game fonts; 603 unresolved rows have the named `Unknown entry` reason. The 603 break down as 259 `.svn-base` version-control metadata, 6 `.svn` metadata files (`entries`, `format`, `all-wcprops`), and 338 `.bin` (245 event-localization, 85 tdata, 5 inevent, 3 loose/config).
- `script` has 1,068 rows: 1,055 route to Scripts (BMDJ 755, BMMP 283, BMED 12, BPOS 5); 13 DAT rows keep the exact inventory refusal. Inventory `ParsingStatus=refused` has 309 rows total: 283 BMMP + 12 BMED (routed to Scripts; v1/14 headless probe parsed 295/295), 13 DAT + 1 SADL (named no-panel refusal).
- `package` has 8,193 rows: 1,671 GPC2 route to Packages; 6,522 rows (NARC 6,049, PAC 466, CountOffset 5, GPC1 2) have named no-panel reasons. The Packages panel exists for top-level `.gp2`/`.gpc`; All Files does not route nested/non-GPC2 package rows to it.

## Family summary (27 families)

| Family | Rows | Viewer rows | No-panel rows | % of all 104,031 | % of non-gap 96,568 | Formats | Outcome |
| --- | ---: | ---: | ---: | ---: | ---: | --- | --- |
| text | 49,041 | 49,041 | 0 | 47.14% | 50.78% | DQIX-text-table, NAT | viewer: Text |
| animation | 15,065 | 15,065 | 0 | 14.48% | 15.60% | BCA0, BMA0, BTA0, BTP0 | viewer: Models |
| model | 8,822 | 8,822 | 0 | 8.48% | 9.14% | BMD0 | viewer: Models |
| package | 8,193 | 1,671 | 6,522 | 7.88% | 8.48% | CountOffset, GPC1, GPC2, NARC, PAC | viewer 1671 / no-panel 6522 |
| unreferenced | 7,463 | 0 | 7,463 | 7.17% | 7.73% | unknown | no-panel: Unknown entry: no viewer can be chosen for it. |
| texture-member | 5,609 | 5,609 | 0 | 5.39% | 5.81% | BCFG, BNCG, BNCL, BNSC, NCGR, NCLR | viewer: Textures |
| sprite | 1,526 | 1,526 | 0 | 1.47% | 1.58% | SPR | viewer: Sprites |
| texture | 1,495 | 1,495 | 0 | 1.44% | 1.55% | BTX0 | viewer: Textures |
| collision | 1,178 | 1,178 | 0 | 1.13% | 1.22% | COL2 | viewer: Maps |
| unknown | 1,111 | 508 | 603 | 1.07% | 1.15% | LZ10, unknown | viewer 508 / no-panel 603 |
| script | 1,068 | 1,055 | 13 | 1.03% | 1.11% | BMDJ, BMED, BMMP, BPOS, DAT | viewer 1055 / no-panel 13 |
| battle-action | 1,011 | 1,011 | 0 | 0.97% | 1.05% | BACT | viewer: Battle actions |
| event-script | 736 | 736 | 0 | 0.71% | 0.76% | SB2 | viewer: Event scripts |
| map | 667 | 667 | 0 | 0.64% | 0.69% | BMBL | viewer: Maps |
| data-table | 303 | 0 | 303 | 0.29% | 0.31% | NAT | no-panel: No viewer for data table (NAT) yet. |
| minimap | 268 | 268 | 0 | 0.26% | 0.28% | OBG | viewer: Maps |
| cell | 138 | 138 | 0 | 0.13% | 0.14% | RECN | viewer: Cell |
| cell-animation | 108 | 108 | 0 | 0.10% | 0.11% | RNAN | viewer: Cell |
| effect-table | 107 | 0 | 107 | 0.10% | 0.11% | BEFF | no-panel: No viewer for effect-table entries yet. |
| code | 42 | 0 | 42 | 0.04% | 0.04% | ARM7-image, ARM9-image, FAT-table, FNT-table, NDS-header, overlay, overlay-table | no-panel: No viewer for code entries yet. |
| screen-layer | 38 | 0 | 38 | 0.04% | 0.04% | LI5 | no-panel: No viewer for screen-layer entries yet. |
| font | 25 | 25 | 0 | 0.02% | 0.03% | MES | viewer: Fonts |
| movie | 6 | 6 | 0 | 0.01% | 0.01% | MODS | viewer: Movies |
| sound-defines | 4 | 0 | 4 | 0.00% | 0.00% | #def, SADL | no-panel: No viewer for sound-defines entries yet.; Refused entry: <inventory ParseMessage> (1 row; exact refusal text kept) |
| audio | 3 | 3 | 0 | 0.00% | 0.00% | SDAT | viewer: Audio |
| minimap-manifest | 3 | 0 | 3 | 0.00% | 0.00% | MAP, MBK | no-panel: No viewer for minimap-manifest entries yet. |
| rom-region | 1 | 0 | 1 | 0.00% | 0.00% | banner | no-panel: No viewer for rom-region entries yet. |

## Category-format detail (53 inventory groups; 54 outcome rows; sums to 104,031)

| Family | Format | Rows | Outcome | Viewer / named no-panel reason | % of all 104,031 | % of non-gap 96,568 |
| --- | --- | ---: | --- | --- | ---: | ---: |
| animation | BCA0 | 10,484 | viewer | Models | 10.08% | 10.86% |
| animation | BMA0 | 2,322 | viewer | Models | 2.23% | 2.40% |
| animation | BTA0 | 1,685 | viewer | Models | 1.62% | 1.74% |
| animation | BTP0 | 574 | viewer | Models | 0.55% | 0.59% |
| audio | SDAT | 3 | viewer | Audio | 0.00% | 0.00% |
| battle-action | BACT | 1,011 | viewer | Battle actions | 0.97% | 1.05% |
| cell | RECN | 138 | viewer | Cell | 0.13% | 0.14% |
| cell-animation | RNAN | 108 | viewer | Cell | 0.10% | 0.11% |
| code | ARM7-image | 1 | no-panel | No viewer for code entries yet. | 0.00% | 0.00% |
| code | ARM9-image | 1 | no-panel | No viewer for code entries yet. | 0.00% | 0.00% |
| code | FAT-table | 1 | no-panel | No viewer for code entries yet. | 0.00% | 0.00% |
| code | FNT-table | 1 | no-panel | No viewer for code entries yet. | 0.00% | 0.00% |
| code | NDS-header | 1 | no-panel | No viewer for code entries yet. | 0.00% | 0.00% |
| code | overlay | 35 | no-panel | No viewer for code entries yet. | 0.03% | 0.04% |
| code | overlay-table | 2 | no-panel | No viewer for code entries yet. | 0.00% | 0.00% |
| collision | COL2 | 1,178 | viewer | Maps | 1.13% | 1.22% |
| data-table | NAT | 303 | no-panel | No viewer for data table (NAT) yet. | 0.29% | 0.31% |
| effect-table | BEFF | 107 | no-panel | No viewer for effect-table entries yet. | 0.10% | 0.11% |
| event-script | SB2 | 736 | viewer | Event scripts | 0.71% | 0.76% |
| font | MES | 25 | viewer | Fonts | 0.02% | 0.03% |
| map | BMBL | 667 | viewer | Maps | 0.64% | 0.69% |
| minimap | OBG | 268 | viewer | Maps | 0.26% | 0.28% |
| minimap-manifest | MAP | 1 | no-panel | No viewer for minimap-manifest entries yet. | 0.00% | 0.00% |
| minimap-manifest | MBK | 2 | no-panel | No viewer for minimap-manifest entries yet. | 0.00% | 0.00% |
| model | BMD0 | 8,822 | viewer | Models | 8.48% | 9.14% |
| movie | MODS | 6 | viewer | Movies | 0.01% | 0.01% |
| package | CountOffset | 5 | no-panel | No viewer for package format CountOffset yet. | 0.00% | 0.01% |
| package | GPC1 | 2 | no-panel | No viewer for package format GPC1 yet. | 0.00% | 0.00% |
| package | GPC2 | 1,671 | viewer | Packages | 1.61% | 1.73% |
| package | NARC | 6,049 | no-panel | No viewer for package format NARC yet. | 5.81% | 6.26% |
| package | PAC | 466 | no-panel | No viewer for package format PAC yet. | 0.45% | 0.48% |
| rom-region | banner | 1 | no-panel | No viewer for rom-region entries yet. | 0.00% | 0.00% |
| screen-layer | LI5 | 38 | no-panel | No viewer for screen-layer entries yet. | 0.04% | 0.04% |
| script | BMDJ | 755 | viewer | Scripts | 0.73% | 0.78% |
| script | BMED | 12 | viewer | Scripts | 0.01% | 0.01% |
| script | BMMP | 283 | viewer | Scripts | 0.27% | 0.29% |
| script | BPOS | 5 | viewer | Scripts | 0.00% | 0.01% |
| script | DAT | 13 | no-panel | Refused entry: <inventory ParseMessage> (13 rows; exact refusal text kept) | 0.01% | 0.01% |
| sound-defines | #def | 3 | no-panel | No viewer for sound-defines entries yet. | 0.00% | 0.00% |
| sound-defines | SADL | 1 | no-panel | Refused entry: <inventory ParseMessage> (1 row; exact refusal text kept) | 0.00% | 0.00% |
| sprite | SPR | 1,526 | viewer | Sprites | 1.47% | 1.58% |
| text | DQIX-text-table | 48,751 | viewer | Text | 46.86% | 50.48% |
| text | NAT | 290 | viewer | Text | 0.28% | 0.30% |
| texture | BTX0 | 1,495 | viewer | Textures | 1.44% | 1.55% |
| texture-member | BCFG | 3,778 | viewer | Textures | 3.63% | 3.91% |
| texture-member | BNCG | 408 | viewer | Textures | 0.39% | 0.42% |
| texture-member | BNCL | 370 | viewer | Textures | 0.36% | 0.38% |
| texture-member | BNSC | 690 | viewer | Textures | 0.66% | 0.71% |
| texture-member | NCGR | 224 | viewer | Textures | 0.22% | 0.23% |
| texture-member | NCLR | 139 | viewer | Textures | 0.13% | 0.14% |
| unknown | LZ10 | 504 | viewer | Scripts | 0.48% | 0.52% |
| unknown | unknown (fi/fd font banks) | 4 | viewer | Game fonts | 0.00% | 0.00% |
| unknown | unknown (other) | 603 | no-panel | Unknown entry: no viewer can be chosen for it. | 0.58% | 0.62% |
| unreferenced | unknown | 7,463 | no-panel | Unknown entry: no viewer can be chosen for it. | 7.17% | 7.73% |

## Routing coverage gate

- `Test-DqixAllFilesPage.ps1` runs `Test-CoverageRoute` over every row of `docs/workbench/viewer-coverage-matrix-2026-12-16.csv` and over every inventory family emitted by `DqixCensusRules`/`DqixUniversalInventory.cs`.
- The matrix was de-duplicated in this branch (the merge with `v1/16-viewer-wiring` had left 4 duplicate rows: `unknown/LZ10`, `script/BMDJ`, `script/BMMP`, `script/DAT`). It now has **53 category-format rows across 27 families**, matching the real inventory. The routing audit CSV has 54 outcome rows because `unknown/unknown` is split into 4 viewer and 603 no-panel rows.
- Gate result after de-duplication: green; see `docs/workbench/all-files-regression-tests-2026-12-16.md` for the exact check count. The gate proves routing only, not viewer loading.

## Defects recorded and fixes in this branch

1. **Duplicate `MemberIndexReady` event** in `DqixAllFilesBrowser.cs`: the fresh-build completion path called `MemberIndexReady` twice. Proven real by code inspection and by a new fresh-build test that counts event deliveries; fixed by removing the duplicate call. Test: `Test-DqixAllFilesBrowser.ps1` (fresh workspace, no cache, expects exactly one event).
2. **Stale "routing pending" text** in `docs/workbench/viewer-coverage-audit-2026-12-16.md` for `unknown`, `script`, `battle-action` and `event-script`, plus stale `.mes` misroute text for `font`: updated with the current routes and the built-but-not-hosted status of the battle-action and full event-script panels.
3. **No sort control in All Files**: audit found search/filter/sort/keyboard/selection checks existed except sorting. Added `AllFilesSortOrder` (`Inventory order` default, `Name A-Z`, `Path A-Z`, `Size small to large`, `Size large to small`) and tests; default remains Inventory order so existing paging tests stay valid.
4. **Matrix duplicate rows** from the merge conflict resolution: removed; 53 rows remain.

## Limits of this audit

- Routing is proven for all 104,031 rows by the compiled classifier. Viewer loadability is not proven for every routed row; see the broken/missing viewer associations report. On `v1/19-allfiles-association-fixes`, the four re-run families have 0 empty reasons; 246 cell rows are static would-load only, not runtime-verified.
- The reference workspace is read-only and was not modified. No GUI clicks or screenshots were taken; headless tests and code-path evidence are used.
