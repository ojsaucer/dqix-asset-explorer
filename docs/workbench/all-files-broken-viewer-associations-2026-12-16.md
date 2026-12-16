# All Files broken and missing viewer associations, 2026-12-16

Branch `v1/17-allfiles-routing-audit`. Inputs: real inventory 104,031 rows (SHA-256 `7087e312...`), reference workspace `C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658` (read-only), and the compiled `DqixAllFilesRoute` + `DqixTextureViewer.OpenMember` code paths on this branch.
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
| texture + texture-member | 7,104 | **Broken** for most rows: `OpenTextureRow` matches only 35/7,104 | 7,069 | `occurrences.csv` Sources join; 34 BTX0 + 1 BNCG hit |
| sprite | 1,526 | **Broken** for 149 rows; 1,377 match | 149 | `occurrences.csv` sprite-part Sources; 20 containers |
| map + collision + minimap | 2,113 | **Broken** for 2 rows; 2,111 match | 2 | `O00.ambl!O00.bmbl`, `O01.ambl!O01.bmbl`; workspace has `O00a/O00b/O01a/O01b.amdj` |
| cell + cell-animation | 246 | **Broken** for 78 rows (12 pairing-refused + 66 wrong-named duplicate); 168 would-load, not runtime-verified | 78 proven | Workspace scan + `FindCellBankForRow`/`ShowCellBank` code path |
| animation | 15,065 | **Broken by code path**: routes Models; `DispatchMemberFile` calls `ModelBrowser.OpenLooseModel`; `AnimationsPage` not invoked | 15,065 (code-path proof, not per-row runtime) | `DqixTextureViewer.DispatchMemberFile`; `OpenMember` |
| event-script | 736 | Routed to Event scripts header preview; full panel built, not hosted | 736 incomplete | `OpenEventScriptRow`; `DqixEventScriptPreviewPanel` in `DqixGameplayData.cs` |
| script + unknown `.bats` | 1,559 | Valid by v1/14 headless probe (1,055 script + 504 `.bats` parsed); GUI not checked | 0 proven broken | `docs/workbench/script-viewer-2026-12-16.md` |
| font | 25 | Unverified per row; 3/25 previews recorded; MES reader headless-proved | 22 unverified | `OpenFontRow` -> `FontBrowser.OpenMes`; matrix 3/25 |
| text | 49,041 | Unverified; 48,751 DQIX-text-table + 290 NAT; matrix 23,214 decoded of 24,009, 795 refused; no family-wide run | 49,041 unverified | `DispatchMemberFile` -> `TextBrowser.OpenFile`; matrix |
| model | 8,822 | Unverified per row; association path valid | 8,822 unverified | `OpenMember` -> `DispatchMemberFile` -> `OpenLooseModel`; matrix gap |
| package GPC2 | 1,671 | Association validated by name + header; per-row panel open not runtime-tested | 1,671 unverified | 1,671/1,671 recursive `.gp2` names unique; all headers `GPC2`; `OpenPackageRow` -> `PackageView.SelectPackage` |
| movie | 6 | Association validated by name; in-app playback untested | 6 unverified | 6/6 MODS match `TEXTURE_EXPORT/files.csv` and workspace `.mods` |
| audio | 3 | Association valid; 3/3 SDAT in workspace; only 1/3 rendered/played | 0 broken | Matrix audio 3/3 read/listed; 1/3 rendered |

## Broken associations in detail

### 1. Textures: 7,069 of 7,104 rows fail `OpenTextureRow`

`OpenTextureRow` builds candidates from the row path (`data\...`, `container > member`, filename) and compares them with `asset.Sources` in `library.Items`. `library.Items` is built from `TEXTURE_LIBRARY/occurrences.csv` (`DqixViewerLibrary` constructor line 136). On the reference workspace `occurrences.csv` has 20,578 rows and 5,477 distinct Sources.

- Hits: **35 / 7,104** (0.49% of routed texture rows): 34 BTX0 + 1 BNCG.
- Misses: **7,069 / 7,104** (99.51%): 1,461 BTX0 + 5,608 texture-member.
- Texture-member miss breakdown: BCFG 3,778, BNSC 690, BNCG 407, BNCL 370, NCGR 224, NCLR 139 (sum 5,608).
- Failure message: `Textures: no canonical image matches <display>.`
- Root cause: the canonical join document `TEXTURE_METADATA/review.csv` maps 1,495 BTX0 rows, but `library.Items` does not load it; texture-member rows are not in `occurrences.csv` Sources. This is an association/join gap, not a missing viewer panel.

### 2. Sprites: 149 of 1,526 rows fail `OpenSpriteRow`

`OpenSpriteRow` matches candidates against `library.Sprites` (`occurrences.csv` `Kind=sprite-part` Sources; 1,381 distinct sprite-part sources).

- Hits: **1,377 / 1,526** (90.24%).
- Misses: **149 / 1,526** (9.76%) across 20 containers: `spr_eq.pac` 38, `def_icon.pac` 23, `btarc.nsarc` 14, `sg.gp2` 12, `spr_jr.pac` 6, `icon.nsarc` 6, `dqa_01.gp2`..`dqa_12.gp2` 4 each (48), `t17title.spr` 1, `t27title.spr` 1.
- Failure message: `Sprites: no assembled sprite source matches <display>.`
- Example miss: `def_icon.pac!bagonmap.spr`.

### 3. Maps: 2 of 2,113 rows fail `OpenMapRow`

- Hits: **2,111 / 2,113** (99.91%): 268 OBG minimap sources match `obg-sources.csv`; 1,178 COL2 collision rows match one of 669 workspace `.amdj` map IDs; 665 BMBL map rows match a candidate `.amdj` ID.
- Misses: **2 / 2,113** (0.09%): `fat:6045!0` `data/data/map/O00.ambl!O00.bmbl` and `fat:6048!0` `data/data/map/O01.ambl!O01.bmbl`.
- Root cause: `OpenMapRow` tries the container stem (`O00`, `O01`), the row stem, and 6/3-character prefixes. The workspace has `O00a.amdj`, `O00b.amdj`, `O01a.amdj`, `O01b.amdj`; the candidate list does not try the letter-suffixed variants.
- Failure message: `Maps: no 3D map matches <display>.`

### 4. Cell and cell-animation: 78 proven broken, 168 would-load

`OpenCellRow` calls `FindCellBankForRow` (SHA-256 first, then filename; for `.NANR` rows it resolves the package's first `.NCER`), then `ShowCellBank` pairs the bank's grandparent folder and requires exactly 1 NCGR, 1 NCLR and at most 1 NANR.

Reference workspace has 138 NCER and 108 NANR files (135 + 106 under `TEXTURE_2D\pac`, 3 + 2 under `UNPACKED\data\data\ani`), plus 224 NCGR and 139 NCLR. All 246 cell rows find a file by SHA-256; the association outcome is:

- **Pairing refused: 12 rows** (all `cell`/RECN). The matched package has 2 NCGR, 2 NCLR and 2 NANR (or 3/3/2 in `UNPACKED\data\data\ani`), so `ShowCellBank` throws `The package holds 2 NCGR, 2 NCLR and 2 NANR, so no single pairing is bound.` Example: `fat:102!0!2` `cm_cellobj_mainscr.NCER` -> `TEXTURE_2D\pac\d0007576`.
- **Wrong-named duplicate: 66 rows** (3 `cell` + 63 `cell-animation`). SHA-first matching picks the first sorted file with the same hash; 11 NANR hashes and 20 NCER hashes are shared by multiple workspace files. Example: `fat:102!0!7` `cm_cellobj_subscr_fr.NANR` (155 bytes) matches `TEXTURE_2D\pac\d0036175\entry_00001\obj_quest_list.NANR` and would show the `obj_quest_list` bank, not the row's cell. This is a wrong-asset association.
- **Would-load: 168 rows** (123 `cell` + 45 `cell-animation`). The matched package has 1 NCGR, 1 NCLR and 0 or 1 NANR, so `ShowCellBank` would bind; these are not runtime-verified in the GUI, and duplicate-SHA resolution can still pick another package with the same basename.

Note: an earlier assumption that all 246 cell rows fail because only 5 files were extracted was incomplete; `FindCellBankForRow` searches the whole workspace, including `TEXTURE_2D\pac`, so the measured result above is the current evidence.

### 5. Animation: 15,065 rows route to Models but cannot load as models

`DqixAllFilesRoute` routes `animation` rows (BCA0 10,484, BMA0 2,322, BTA0 1,685, BTP0 574) to `Models`. `OpenMember` falls through to `DispatchMemberFile(file, display, family, directory)`; for `family == "animation"` it calls `ModelBrowser.OpenLooseModel(file)`. The model loader expects a model (BMD0) and writes attached clips into `source.nsbmd` for the apicula geometry converter; an animation file alone is not a model. `AnimationsPage` is not invoked by this path. This is a broken association proven by code path; no per-row runtime sweep was run.

## Built but not hosted yet

| Family | Rows | Panel | Current All Files behavior | Next action |
| --- | ---: | --- | --- | --- |
| battle-action | 1,011 | `DqixBattleActionPreviewPanel` in `DqixGameplayData.cs`; headless proof 1,011/1,011 parsed, 0 refused, 117,236 records, 1,011 bitmaps | Named no-panel: `No viewer for battle-action entries yet.` | Host the panel in the main window and route All Files to it (next round; do not edit `DqixGameplayData.cs` in this branch) |
| event-script | 736 | `DqixEventScriptPreviewPanel` in `DqixGameplayData.cs`; headless proof 736/736 parsed, 0 refused, 646,542 instructions, 736 bitmaps | Routes to Event scripts tab; `OpenEventScriptRow` shows the header preview text using the shared `DqixEventScriptPreview` reader | Host the full panel in the main window (next round) |

## No viewer / named no-panel families

| Category / format | Rows | Named reason | Classification |
| --- | ---: | --- | --- |
| unreferenced / unknown | 7,463 | `Unknown entry: no viewer can be chosen for it.` | non-asset gap rows |
| package / NARC | 6,049 | `No viewer for package format NARC yet.` | package rows; Packages panel lists top-level `.gp2` only |
| battle-action / BACT | 1,011 | `No viewer for battle-action entries yet.` | built, not hosted |
| unknown / unknown | 607 | `Unknown entry: no viewer can be chosen for it.` | 259 `.svn-base`, 342 `.bin`, 6 ROM loose |
| package / PAC | 466 | `No viewer for package format PAC yet.` | package rows; no All Files route |
| data-table / NAT | 303 | `No viewer for data table (NAT) yet.` | no reader/viewer |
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
| **Total** | **16,114** | | |

Accounting check: 1,011 battle-action + 455 no-reader/viewer (`data-table` 303 + `effect-table` 107 + `screen-layer` 38 + `sound-defines` 4 + `minimap-manifest` 3) + 6,522 package + 13 script DAT + 607 unknown + 7,506 non-asset (`code` 42 + `rom-region` 1 + `unreferenced` 7,463) = **16,114** no-panel rows. The 620-row difference is 13 script DAT + 607 unknown. The 7,506 non-asset rows are not preview targets; the 7,463 `unreferenced` gap rows are excluded from the 96,568 non-gap denominator.

## Unverified associations (not counted as broken)

- **Text (49,041 rows)**: 48,751 DQIX-text-table + 290 NAT route to Text. `DispatchMemberFile` materializes the row and calls `TextBrowser.OpenFile`; matrix evidence is 23,214 decoded of 24,009 with 795 refused and no family-wide preview run. The 290 NAT text rows are not reconciled to decoded tables; treat as unverified/possible named refusal, not proven broken.
- **Font (25 rows)**: all 25 are MES members of `pack/font.gp2`; `OpenFontRow` materializes then calls `FontBrowser.OpenMes`. 3/25 previews recorded; MES reader headless-proved; per-row unverified.
- **Model (8,822 rows)**: BMD0 rows route to Models; `OpenMember` -> `DispatchMemberFile` -> `ModelBrowser.OpenLooseModel` path is valid; per-row load unproven (matrix gap).
- **Package GPC2 (1,671 rows)**: all 1,671 match recursive workspace `.gp2` names uniquely and all headers are `GPC2`; `OpenPackageRow` calls `PackageView.SelectPackage(row.OriginalFilename)`. Per-row panel open not runtime-tested.
- **Movie (6 rows)**: all 6 MODS match `TEXTURE_EXPORT/files.csv` and workspace `.mods`; in-app playback untested.
- **Audio (3 rows)**: 3/3 SDAT exist in workspace; matrix says 3/3 read/listed; only 1/3 rendered/played.
- **Scripts (1,559 rows)**: 1,055 script rows + 504 `.bats` rows; v1/14 headless probe parsed all 1,559 (0 refused among routed rows); GUI not checked. 13 script DAT rows are no-panel refusals.
- **Maps (2,111 hit rows)**: 268 OBG, 1,178 COL2, 665 BMBL candidates match; matrix notes Maps tab previews OBG and collision layer is hosted inside the 3D area view; BMBL-level preview is not proved.

## Machine-readable list

`docs/workbench/all-files-broken-viewer-associations-2026-12-16.csv` has one row per family/format with routed rows, association status, affected rows, evidence and next action.
