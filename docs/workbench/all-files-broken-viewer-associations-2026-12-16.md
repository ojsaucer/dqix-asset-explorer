# All Files broken and missing viewer associations, 2026-12-16

Branch `v1/20-host-battle-and-event-viewers` (base `f4d2c3f`). Inputs: real inventory 104,031 rows (SHA-256 `7087e312...`), reference workspace `C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658` (read-only), and the compiled `DqixAllFilesRoute` + `DqixTextureViewer.OpenMember` code paths on this branch.
On v1/19, textures, sprites, maps and cell rows were re-measured against all routed rows; those association outcomes below are the v1/19 measured values. On v1/20, battle-action (1,011) and event-script (736) panels are hosted in the main window and routed from All Files; their headless hosting evidence is recorded below.
Current totals (v1/21): **88,932 viewer targets** (85.49% of all 104,031 rows; 92.09% of non-gap 96,568 rows) and **15,099 named no-panel outcomes** (14.51% of all 104,031 rows; 7.91% of non-gap 96,568 rows), across 14 viewer targets with 0 empty outcomes. The four `unknown/unknown` `pack_lv5` fi/fd font-bank rows route to `Game fonts`. Export totals match the coverage docs (updated by v1/22): 18 families / 89,653 rows = 86.179120% any verified converted export; 9 families / 14,378 rows = 13.820880% no converted export evidence; font full asset 539 entries; data-table text 224/303 pass, 79 named refusals, 0 fail; model 8,821/8,822 pass, 1 named refusal.
Companion routing audit: `docs/workbench/all-files-routing-audit-2026-12-16.md` and `.csv`.
Machine-readable list: `docs/workbench/all-files-broken-viewer-associations-2026-12-16.csv`.

## Terms

- **Broken association**: the row routes to a viewer target, but the viewer's lookup/load path cannot load that row (or resolves a different asset). The failure is named in the status line; it is not a silent failure.
- **Built, not hosted**: a preview panel class exists and has headless proof, but the main window does not host it yet; All Files either returns a named no-panel reason or uses a smaller header preview.
- **No viewer**: the row has a named no-panel reason and no viewer target.
- **Unverified association**: the route and lookup path exist, but no per-row load/preview run covers the family; not counted as broken.

## Summary by routed family

| Family | Routed rows | Association status on reference workspace | Affected rows | Evidence |
| --- | ---: | --- | ---: | --- |
| texture + texture-member | 7,104 | **35 opened; 7,069 named refusals** (1,939 canonical review + 5,130 member/format); 0 silent | 7,069 named refusals | `OpenTextureRow` source index + `TEXTURE_LIBRARY/review.csv` / `TEXTURE_METADATA/review.csv` join |
| sprite | 1,526 | **1,410 opened; 116 named refusals** (115 review + 1 ambiguous SHA-256); 0 silent | 116 named refusals | `OpenSpriteRow` source candidates + unique SHA-256 fallback + review join |
| map + collision + minimap | 2,113 | **2,113 matched** (OBG 268 + COL2 1,178 + BMBL 667) | 0 | `O00.ambl!O00.bmbl` -> `O00a`; `O01.ambl!O01.bmbl` -> `O01a` |
| cell + cell-animation | 246 | **246 would-load by static FILE join and validated pairing; 0 refused; not runtime-verified** | 0 proven broken | `TEXTURE_2D/files.csv` join + stem/set-block pairing; 221 single-set + 20 two-set + 5 loose |
| animation | 15,065 | **Broken by code path**: routes Models; `DispatchMemberFile` calls `ModelBrowser.OpenLooseModel`; `AnimationsPage` not invoked | 15,065 (code-path proof, not per-row runtime) | `DqixTextureViewer.DispatchMemberFile`; `OpenMember` |
| event-script | 736 | **Hosted in main window** (`DqixEventScriptPreviewPanel`); All Files routes to `Event scripts`; headless sample rows open; full reader probe 736/736 parsed, 0 refused | 0 proven broken | `OpenEventScriptRow`; `EventScriptTab`; GUI view not checked |
| battle-action | 1,011 | **Hosted in main window** (`DqixBattleActionPreviewPanel`); All Files routes to `Battle actions`; headless sample rows open; full reader probe 1,011/1,011 parsed, 0 refused | 0 proven broken | `OpenBattleActionRow`; `BattleActionTab`; GUI view not checked |
| script + unknown `.bats` | 1,559 | Valid by v1/14 headless probe (1,055 script + 504 `.bats` parsed); GUI not checked | 0 proven broken | `docs/workbench/script-viewer-2026-12-16.md` |
| font | 25 | **25/25 OpenMes previews recorded (24 glyph rows + 1 valid empty font12eventP); full 539-entry font export; 0 proven broken; headless only** | 0 proven broken | `OpenFontRow` -> `FontBrowser.OpenMes`; `export-font-full-manifest-2026-12-16.tsv`; per-row GUI load unverified |
| text | 49,041 | Unverified; 48,751 DQIX-text-table + 290 NAT; matrix 23,214 decoded of 24,009, 795 refused; no family-wide run | 49,041 unverified | `DispatchMemberFile` -> `TextBrowser.OpenFile`; matrix |
| model | 8,822 | Unverified per row; association path valid | 8,822 unverified | `OpenMember` -> `DispatchMemberFile` -> `OpenLooseModel`; matrix gap |
| package GPC2 | 1,671 | Association validated by name + header; per-row panel open not runtime-tested | 1,671 unverified | 1,671/1,671 recursive `.gp2` names unique; all headers `GPC2`; `OpenPackageRow` -> `PackageView.SelectPackage` |
| movie | 6 | Association validated by name; in-app playback untested | 6 unverified | 6/6 MODS match `TEXTURE_EXPORT/files.csv` and workspace `.mods` |
| audio | 3 | Association valid; 3/3 SDAT in workspace; only 1/3 rendered/played | 0 broken | Matrix audio 3/3 read/listed; 1/3 rendered |

## Broken associations in detail

### 1. Textures: 35 opened, 7,069 named refusals

`OpenTextureRow` now builds candidates from the row path (`data\...`, `container > member`, `container::member`, extracted leaf beside the container, filename) and joins `TEXTURE_LIBRARY/occurrences.csv` Sources through an indexed lookup. Rows with no canonical image are named from the canonical review join (`TEXTURE_LIBRARY/review.csv` and `TEXTURE_METADATA/review.csv`, loaded lazily on the first miss) or from a format/member reason. On the reference workspace `occurrences.csv` has 20,578 rows and 5,477 distinct Sources.

- Opened: **35 / 7,104** (0.49% of 7,104 routed texture rows): 34 BTX0 + 1 BNCG.
- Named refusals: **7,069 / 7,104** (99.51% of 7,104 routed texture rows): 1,461 BTX0 + 5,608 texture-member. Every one has a non-empty named reason; 0 silent failures.
- Review reasons: **1,939** rows (BTX0 1,458, BNCG 352, NCGR 129) matched the canonical review documents.
- Member/format reasons: **5,130** rows: BCFG 3,778, BNSC 690, BNCL 370, BNCG 55, NCGR 95, NCLR 139, BTX0 3. The BTX0 3 are duplicate/withheld sources with no admitted canonical image.
- Failure message: `Textures: <display> is not in the canonical image library: <review reason>` or the format/member reason (for example `BCFG texture-configuration member`); no row has an empty reason.
- Root cause fixed: the canonical review join is now loaded and the source lookup covers the `::` and extracted-path spellings. The 7,069 rows are real named refusals (no canonical image admitted), not silent failures.
- Member/format refusal spot check (v1/20, 2026-12-16): three concrete rows were checked against the prepared workspace to confirm the 5,130 member/format refusals are not a wrong join or lookup path:
  - `fat:1475!34!0` (`data/data/bin/btarc.nsarc!eb0000.chr!eb0000.bcfg`): 0 matches in `TEXTURE_LIBRARY/occurrences.csv`, `assets.csv` and both review CSVs; the 80-byte member exists at `TEXTURE_EXPORT/assets/a007990/files/eb0000.bcfg` (not an image magic); `TEXTURE_EXPORT/files.csv` records it unresolved; `TEXTURE_2D/files.csv` has only a `.svn` duplicate row, also unresolved. No openable canonical image.
  - `fat:41!2` (`data/data/ani/bg_btl3.pac!bg_bt.bnsc`): actual member exists at `TEXTURE_2D/pac/d0000007/entry_00002/bg_bt.bnsc` (1,552 B, magic `SCRN`); `TEXTURE_2D/files.csv` marks it `Kind=SCRN` (individual screen layer) with a now-missing `.2d.staging` path; 0 matches in occurrences/assets/reviews and `TEXTURE_EXPORT/files.csv`. It is a screen layer, not a canonical image-library entry.
  - `fat:41!1` (`data/data/ani/bg_btl3.pac!bg_bt.bncl`): actual member exists at `TEXTURE_2D/pac/d0000007/entry_00001/bg_bt.bncl` (524 B, magic `PALT`); `TEXTURE_2D/files.csv` marks it `Kind=PALT` (palette used by exported images); 0 matches in occurrences/assets/reviews. It is a palette member, not a standalone image.
  These spot checks confirm the member/format refusals are genuine limits; no new texture viewer epic is opened.

### 2. Sprites: 1,410 opened, 116 named refusals

`OpenSpriteRow` matches candidates against `library.Sprites` (`occurrences.csv` `Kind=sprite-part` Sources; 1,381 distinct sprite-part sources), then tries a unique SHA-256 match to a canonical sprite source, then names the canonical review reason.

- Opened: **1,410 / 1,526** (92.40% of 1,526 routed sprite rows): the original 1,377 source hits + 20 extracted-leaf source hits (`data\ani\<leaf>`) + 13 unique SHA-256 fallback hits. Example fixed: `def_icon.pac!bagonmap.spr`.
- Named refusals: **116 / 1,526** (7.60% of 1,526 routed sprite rows): 115 rows with a canonical review reason and 1 ambiguous SHA-256 row (`def_icon.pac!bt_cursor_me.spr` matches 2 assembled sprite sources, so no single association is bound). Every row has a non-empty reason; 0 silent failures.
- The prior 149 misses across 20 containers are reduced by 33 clear-cause fixes; the remaining 116 are recorded with named reasons rather than guessed.
- Failure message: `Sprites: <display> is not in the assembled sprite library: <review reason>` or `Sprites: <display> matches <n> assembled sprite sources by SHA-256, so no single association is bound.`

### 3. Maps: 2,113 of 2,113 rows match

- Matched: **2,113 / 2,113** (100% of 2,113 routed map/collision/minimap rows): 268 OBG minimap sources match `obg-sources.csv`; 1,178 COL2 collision rows match one of 669 workspace `.amdj` map IDs; 667 BMBL map rows match a candidate `.amdj` ID.
- Fixed from the prior 2 misses: `fat:6045!0` `data/data/map/O00.ambl!O00.bmbl` -> `O00a`, and `fat:6048!0` `data/data/map/O01.ambl!O01.bmbl` -> `O01a`.
- Fix: three-character map stems now try the exact ID followed by the `a`/`b` letter-suffixed variants (`O00a/O00b`, `O01a/O01b`). The status names the selected map ID.
- Named refusals: **0**; a missing map still returns `Maps: no 3D map matches <display>.`

### 4. Cell and cell-animation: 246 would-load by static pairing; 0 refused; not runtime-verified

`OpenCellRow` now resolves the row's own file through `TEXTURE_2D/files.csv` (Source -> package `Parent` + `Member`, or the recorded loose `Path`), then `ResolveCellPairing` binds the set.

Reference workspace has 138 NCER and 108 NANR files (135 + 106 under `TEXTURE_2D\pac`, 3 + 2 under `UNPACKED\data\data\ani`), plus 224 NCGR and 139 NCLR. All 246 cell rows resolve to their mapped file; the association outcome is:

- **Single-set packages: 221 rows** (1 NCGR, 1 NCLR, 1 NCER and 0 or 1 NANR per package). They bind directly as before.
- **Two-set packages: 20 rows** in five `cell_cm_*` packages (`d0007572`..`d0007576`, 4 rows each: `mainscr` / `subscr_<lang>` NCER and NANR). The package stores each set as four consecutive members (NCGR, NCLR, NCER, NANR), so `ResolveCellPairing` pairs only a validated four-member block whose names share the set prefix. This removes the 20 wrong-package/wrong-set cases; it is a static pairing, not a runtime frame check.
- **Loose files: 5 rows** in `UNPACKED\data\data\ani` (`obj_minimap.NCER`, `tmap_field_obj.NCER/NANR`, `tmap_ufix_obj.NCER/NANR`). They pair by exact stem companions; `obj_minimap` has no NANR and binds as a static cell.
- **Wrong-named duplicates: 0** (previously 66): package identity now comes from `TEXTURE_2D/files.csv`, so a SHA-256 shared by another package no longer selects the first sorted file.
- **Pairing refusals: 0** (previously 12): all 25 multi-file rows have safe data-supported pairings (5 stem pairs + 20 validated set blocks). Any future package shape that fails validation still returns the named reason `The package holds X NCGR, Y NCLR, Z NCER and W NANR, so no single pairing is bound.`
- **Would-load: 246 rows** (138 `cell` + 108 `cell-animation`). **These 246 rows are not runtime-verified in the GUI**; the evidence is the static file join, validated pairing and the existing 3-bank frame probe. The prior 168 would-load rows were also not runtime-verified; that count is now 246.

### 5. Animation: 15,065 rows route to Models but cannot load as models

`DqixAllFilesRoute` routes `animation` rows (BCA0 10,484, BMA0 2,322, BTA0 1,685, BTP0 574) to `Models`. `OpenMember` falls through to `DispatchMemberFile(file, display, family, directory)`; for `family == "animation"` it calls `ModelBrowser.OpenLooseModel(file)`. The model loader expects a model (BMD0) and writes attached clips into `source.nsbmd` for the apicula geometry converter; an animation file alone is not a model. `AnimationsPage` is not invoked by this path. This is a broken association proven by code path; no per-row runtime sweep was run.

## Hosted main-window panels (v1/20)

| Family | Rows | Panel / tab | All Files behavior | Headless proof / limits |
| --- | ---: | --- | --- | --- |
| battle-action | 1,011 | `DqixBattleActionPreviewPanel` in `DqixGameplayData.cs`; `BattleActionTab` | Routes to `Battle actions`; `OpenBattleActionRow` reads workspace archive or loose bytes (or materializes the row), calls `ShowBact`, and selects the tab | v1/20 route audit: 1,011/1,011 viewer, 0 no-panel, 0 empty; sample real rows opened with record count equal to list rows; v1/15 reader probe 1,011/1,011 parsed, 0 refused; export preview makes a 512x320 PNG through the shared preview-export path; GUI view not checked |
| event-script | 736 | `DqixEventScriptPreviewPanel` in `DqixGameplayData.cs`; `EventScriptTab` | Routes to `Event scripts`; `OpenEventScriptRow` calls the full panel `ShowScript` and shows the instruction list | v1/20 route audit: 736/736 viewer, 0 no-panel; sample real rows opened with instruction count equal to list rows; v1/16 reader probe 736/736 parsed, 0 refused; export preview makes a 512x320 PNG through the shared preview-export path; GUI view not checked |

Note: on base `f4d2c3f`, `title_gyalel.stb` already parses (21 instructions, 1 section) after the v1/16 reader fix; there are no refused event-script rows. The panel keeps the reader's refusal text path for malformed input. The 13 script/DAT rows keep their exact `Refused entry` route reason.

## No viewer / named no-panel families

| Category / format | Rows | Named reason | Classification |
| --- | ---: | --- | --- |
| unreferenced / unknown | 7,463 | `Unknown entry: no viewer can be chosen for it.` | non-asset gap rows |
| package / NARC | 6,049 | `No viewer for package format NARC yet.` | package rows; Packages panel lists top-level `.gp2` only |
| unknown / unknown | 603 | `Unknown entry: no viewer can be chosen for it.` | 338 unresolved `.bin`, 259 `.svn-base`, 6 `.svn` metadata leftovers; 4 `pack_lv5` fi/fd font banks route to `Game fonts` (excluded above) |
| package / PAC | 466 | `No viewer for package format PAC yet.` | package rows; no All Files route |
| data-table / NAT | 303 | `No viewer for data table (NAT) yet.` | no dedicated viewer; text export CLI 224/303 pass, 79 named refusals, 0 fail |
| effect-table / BEFF | 107 | `No viewer for effect-table entries yet.` | no reader/viewer |
| code (7 formats) | 42 | `No viewer for code entries yet.` | non-asset platform metadata |
| screen-layer / LI5 | 38 | `No viewer for screen-layer entries yet.` | no reader/viewer |
| script / DAT | 13 | `Refused entry: <inventory ParseMessage>` | refused `p_50x.dat` |
| package / CountOffset | 5 | `No viewer for package format CountOffset yet.` | package rows; no All Files route |
| sound-defines / #def | 3 | `No viewer for sound-defines entries yet.` | no viewer |
| minimap-manifest / MBK, MAP | 3 | `No viewer for minimap-manifest entries yet.` | no reader/viewer |
| package / GPC1 | 2 | `No viewer for package format GPC1 yet.` | package rows; no All Files route |
| sound-defines / SADL | 1 | `Refused entry: <inventory ParseMessage>` | refused row |
| rom-region / banner | 1 | `No viewer for rom-region entries yet.` | non-asset ROM banner |
| **Total** | **15,099** | | |

Four `unknown/unknown` rows under `data/data/pack_lv5/` (`fi_s7.bin`, `fd_s7.bin`, `fi_me.bin`, `fd_me.bin`) route to `Game fonts` and are excluded from this no-panel table; they are viewer targets in the v1/21 routing audit.

Accounting check: 455 no-reader/viewer (`data-table` 303 + `effect-table` 107 + `screen-layer` 38 + `sound-defines` 4 + `minimap-manifest` 3) + 6,522 package + 13 script DAT + 603 unknown + 7,506 non-asset (`code` 42 + `rom-region` 1 + `unreferenced` 7,463) = **15,099** no-panel rows. The 616-row difference is 13 script DAT + 603 unknown. The 7,506 non-asset rows are not preview targets; the 7,463 `unreferenced` gap rows are excluded from the 96,568 non-gap denominator.

## Unverified associations (not counted as broken)

- **Text (49,041 rows)**: 48,751 DQIX-text-table + 290 NAT route to Text. `DispatchMemberFile` materializes the row and calls `TextBrowser.OpenFile`; matrix evidence is 23,214 decoded of 24,009 with 795 refused and no family-wide preview run. The 290 NAT text rows are not reconciled to decoded tables; treat as unverified/possible named refusal, not proven broken.
- **Font (25 rows)**: all 25 are MES members of `pack/font.gp2`; `OpenFontRow` materializes then calls `FontBrowser.OpenMes`. 25/25 OpenMes previews recorded (24 glyph rows + 1 valid empty `font12eventP`); full 539-entry glyph export verified; per-row GUI load unverified.
- **Model (8,822 rows)**: BMD0 rows route to Models; `OpenMember` -> `DispatchMemberFile` -> `ModelBrowser.OpenLooseModel` path is valid; per-row load unproven (matrix gap).
- **Package GPC2 (1,671 rows)**: all 1,671 match recursive workspace `.gp2` names uniquely and all headers are `GPC2`; `OpenPackageRow` calls `PackageView.SelectPackage(row.OriginalFilename)`. Per-row panel open not runtime-tested.
- **Movie (6 rows)**: all 6 MODS match `TEXTURE_EXPORT/files.csv` and workspace `.mods`; in-app playback untested.
- **Audio (3 rows)**: 3/3 SDAT exist in workspace; matrix says 3/3 read/listed; only 1/3 rendered/played.
- **Scripts (1,559 rows)**: 1,055 script rows + 504 `.bats` rows; v1/14 headless probe parsed all 1,559 (0 refused among routed rows); GUI not checked. 13 script DAT rows are no-panel refusals.
- **Maps (2,113 matched rows)**: 268 OBG, 1,178 COL2, 667 BMBL candidates match; matrix notes Maps tab previews OBG and collision layer is hosted inside the 3D area view; BMBL-level preview is not proved.

## Machine-readable list

`docs/workbench/all-files-broken-viewer-associations-2026-12-16.csv` has one row per family/format with routed rows, association status, affected rows, evidence and next action.
