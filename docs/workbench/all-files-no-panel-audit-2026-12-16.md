# All Files no-panel evidence audit, 2026-12-16

Branch `v1/21-no-panel-evidence-audit` (base `f35dca9`). Audit run against the real inventory:
`C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json`
(SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 rows).
Reference workspace (read-only): `C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658`.
Companion routing audit: `docs/workbench/all-files-routing-audit-2026-12-16.md` and `.csv`.

Method: a temporary compiled probe loads the Release desktop DLL, runs
`DqixAllFilesRoute.Route(row)` over all 104,031 inventory rows, reads real bytes from the workspace
through `DqixArchiveView.Read` for sample and scan checks, and opens the four font-bank rows headlessly
in `DqixTextureViewer`. The reference workspace was read only; no file in it was written.

## Result in one screen

| Measure | Current (v1/21) |
| --- | ---: |
| Inventory rows | 104,031 |
| Viewer targets | **88,932** (85.49% of all 104,031 rows; 92.09% of non-gap 96,568 rows) |
| Named no-panel outcomes | **15,099** (14.51% of all 104,031 rows; 7.91% of non-gap 96,568 rows) |
| Empty outcomes | 0 |
| Distinct viewer targets | 14 (`Game fonts` added for 4 rows) |

The router fix moves **4 `unknown/unknown` font-bank rows** to the existing `Game fonts` viewer.
Compared with v1/20, viewer targets rise by 4, named no-panel outcomes fall by 4, and distinct
viewer targets go from 13 to 14. All other no-panel rows stay on a named reason. No other wrong
association was found.

## No-panel groups by family and reason (15,099 rows)

Largest groups and the five families with no viewer at all are in this one table. Rows are sorted
from largest to smallest; the buckets are `(a)` existing viewer not routed (fixed), `(b)` no viewer
yet, `(c)` non-asset. Percentages use 104,031 all rows and 96,568 non-gap rows; rounding makes the
small columns sum to about 100%.

| Group (family / format) | Rows | % of all 104,031 | % of non-gap 96,568 | Named route reason | Bucket | Real-workspace sample and one-line finding |
| --- | ---: | ---: | ---: | --- | --- | --- |
| unreferenced / unknown | 7,463 | 7.17% | 0.00% | `Unknown entry: no viewer can be chosen for it.` | (c) | `gap:0x00000200`, `unreferenced/0x00000200..0x00004000`, 15,872 B; `Layer=gap`, no FAT entry and no workspace bytes. |
| package / NARC | 6,049 | 5.81% | 6.26% | `No viewer for package format NARC yet.` | (b) | `data/data/effect/et1230.chr`, 10,836 B, head `4E 41 52 43 FE FF 00 01`; NARC archive (4,129 top-level + 1,920 nested members), Packages panel reads only GPC1/GPC2 `.gp2`/`.gpc`. |
| unknown / unknown | 603 | 0.58% | 0.62% | `Unknown entry: no viewer can be chosen for it.` | (b) 338 + (c) 265 | 338 `.bin` plus 265 `.svn` leftovers; `mapname.bin` 8,771 B head `01 00 08 00`; event-localization `.bin` 16 B; `.svn-base` snapshots are version-control metadata. Four font-bank rows from this group moved to `Game fonts` (see fix below). |
| package / PAC | 466 | 0.45% | 0.48% | `No viewer for package format PAC yet.` | (b) | `data/data/ani/bg_btl3.pac`, 14,720 B, head `62 67 5F 62 74 2E 62 6E`; `data/data/ani/comb.gp2!comb_it.pac`, 26,992 B; PAC container, no PAC route and Packages panel cannot read PAC. |
| data-table / NAT | 303 | 0.29% | 0.31% | `No viewer for data table (NAT) yet.` | (b) | `data/data/prm/article.gp2!article_it.nat`, 2,253 B, head `7A 90 4F 00`; `itemdt_w.gp2!itemdt_w_en.nat`, 20,964 B; all 303 bytes found, 0 text-table looks/reads, no NAT reader/viewer. |
| effect-table / BEFF | 107 | 0.10% | 0.11% | `No viewer for effect-table entries yet.` | (b) | `data/data/effect/b105040.chr!b105040.beff`, 456 B, head `24 00 00 00 34 00 00 00`; all 107 bytes found, no BEFF reader/viewer and layout not proved. |
| code (7 formats) | 42 | 0.04% | 0.04% | `No viewer for code entries yet.` | (c) | `overlay/overlay_0000.bin` 123,832 B and `overlay/overlay_0017.bin` 200,172 B; platform code, ARM9/ARM7 images, FAT/FNT/header and overlay table. |
| screen-layer / LI5 | 38 | 0.04% | 0.04% | `No viewer for screen-layer entries yet.` | (b) | `data/data/ani/bgii21.gp2!bgii21_it.pac!lay_iie.lia`, 3,452 B, head `4C 49 35 00 1C 00 00 00`; LI5 screen-layer file, no reader/viewer. |
| script / DAT | 13 | 0.01% | 0.01% | `Refused entry: refused: type byte is not LZ10.` | (b) | `data/data/tmap/param.pac!p_500.dat`, 2,417 B, head `4C 1D 00 00`; refused by the inventory, not a tagged table. |
| package / CountOffset | 5 | 0.00% | 0.01% | `No viewer for package format CountOffset yet.` | (b) | Nested package rows; Packages panel does not list or read CountOffset containers. |
| sound-defines / #def | 3 | 0.00% | 0.00% | `No viewer for sound-defines entries yet.` | (b) | `data/data/sound/bgm.sadl`, 5,755 B, text `#define `; also `se_btl.sadl` and `se_norm.sadl`; defines text, no viewer. |
| minimap-manifest / MBK, MAP | 3 | 0.00% | 0.00% | `No viewer for minimap-manifest entries yet.` | (b) | `minimap.gp2!C01M0000.MBK` 51,158 B head `A5 00 C7 D2`; `minimap.gp2!C01M0000.MAP` 81,643 B head `A3 01 3E E7`; no manifest reader/viewer. |
| package / GPC1 | 2 | 0.00% | 0.00% | `No viewer for package format GPC1 yet.` | (b) | GPC1 rows; Packages panel reads GPC2 `.gp2` top-level packages only. |
| sound-defines / SADL | 1 | 0.00% | 0.00% | `Refused entry: refused: no #def header.` | (b) | `data/data/sound/sound_data.sadl`, 245 B, head `#pragma`; refusal kept exactly. |
| rom-region / banner | 1 | 0.00% | 0.00% | `No viewer for rom-region entries yet.` | (c) | ROM banner region; platform metadata, not a preview asset. |
| **Total** | **15,099** | **14.51%** | **7.91%** | | **(b) 7,328 / (c) 7,771** | |

Say it plainly:

- **(a) Existing viewer the router did not send the row to:** 4 rows, all four prepared fi/fd
  font-bank files in `unknown/unknown` under `data/data/pack_lv5/`. Fixed on this branch.
- **(b) No viewer yet:** **7,328 rows**: package NARC 6,049, package PAC 466, data-table NAT 303,
  effect-table BEFF 107, screen-layer LI5 38, script DAT 13, package CountOffset 5, sound-defines #def 3,
  minimap-manifest 3, package GPC1 2, sound-defines SADL 1, and 338 unresolved `.bin` rows inside
  `unknown/unknown`.
- **(c) Non-asset rows:** **7,771 rows**: unreferenced gap rows 7,463, code 42, rom-region banner 1,
  and 265 `.svn` version-control leftovers (259 `.svn-base` + 6 metadata files) inside `unknown/unknown`.

## Groups over 100 rows: real-workspace evidence

There are six groups over 100 rows, covering 14,991 of the 15,099 rows.

| Group | Rows | Real-workspace sample checked | One-line explanation |
| --- | ---: | --- | --- |
| `unreferenced/unknown` | 7,463 | `gap:0x00000200` and `gap:0x085243BC` from the inventory; `Layer=gap`; no container path and no workspace file | ROM gap rows with no FAT entry and no asset bytes. |
| `package/NARC` | 6,049 | `data/data/effect/et1230.chr` 10,836 B; `data/data/event_lv5/ev13510s087.chr` 5,908 B; `data/data/map/M03M01.amdj` 21,160 B; nested `data/data/pack_lv5/enemy.gp2!b019a_f.mon!b019a_f.cchr`; all start `NARC` | Real NARC containers; the Packages panel handles top-level GPC2 packages only, and no route or viewer for NARC exists. |
| `unknown/unknown` | 603 after fix | `fd_me.bin` 2,416 B, `fd_s7.bin` 1,984 B, `fi_me.bin` 3,473 B, `fi_s7.bin` 3,128 B (the 4 font banks); `mapname.bin` 8,771 B; `ev01350_en.bin` 16 B; `win4.spr.svn-base` 53 B | Four font banks were routed to `Game fonts`; the other 603 are 338 unresolved `.bin` (245 event-localization, 85 tdata, 5 inevent, 3 loose/config) plus 265 `.svn` leftovers. |
| `package/PAC` | 466 | `data/data/ani/bg_btl3.pac` 14,720 B; `data/data/ani/comb.gp2!comb_it.pac` 26,992 B; `data/data/effect/ev001_kenhikari.pac` 14,080 B | Real PAC containers; no PAC reader/viewer and the Packages panel cannot read PAC. |
| `data-table/NAT` | 303 | `article_it.nat` 2,253 B; `itemdt_w_en.nat` 20,964 B; `bstr513_en.nat` 364 B; `bstr227_fr.nat` 368 B; `bstr336_es.nat` 543 B | Real NAT tables with different headers; all 303 have bytes, 0 look like DQIX text tables and 0 parse with the existing `DqixTextTable.Read`; no NAT reader/viewer. |
| `effect-table/BEFF` | 107 | `btarc.nsarc!eb0400.chr!eb0400.beff` 428 B; `b105040.chr!b105040.beff` 456 B; `z026120.chr!z026120.beff` 456 B; all begin `24 00 00 00 34 00 00 00` | Real BEFF effect tables; all 107 bytes exist and `DqixTextTable.Looks` returns true only by header coincidence, but `Read` fails on all 107 (declares 108 strings, block holds 52 to 58); no BEFF viewer. |

Extra scan result: `DqixTextTable.Read` was tried on every no-panel row with readable bytes. It succeeded
on 41 `.svn-base` files under `data/data/scenario/flditem.pac!.svn/text-base/`; those are old
version-control snapshots, not live assets, so they stay on the named no-panel reason instead of
routing to Text. It succeeded on no data-table NAT, screen-layer LI5, unknown `.bin`, script DAT,
sound-defines or minimap-manifest row. BEFF returned `Looks=true` on 107 of 107 and `Read` success on
0 of 107.

## The five families with no viewer at all (455 rows)

| Family | Rows | Format / named reason | Real-workspace sample and plain reason |
| --- | ---: | --- | --- |
| data-table | 303 | NAT / `No viewer for data table (NAT) yet.` | `data/data/prm/article.gp2!article_it.nat` 2,253 B; NAT tables have several layouts, no reader and no viewer. |
| effect-table | 107 | BEFF / `No viewer for effect-table entries yet.` | `data/data/effect/b105040.chr!b105040.beff` 456 B; layout not proved, no BEFF reader and no viewer. |
| screen-layer | 38 | LI5 / `No viewer for screen-layer entries yet.` | `data/data/ani/bgii21.gp2!bgii21_it.pac!lay_iie.lia` 3,452 B; LI5 screen layer, no reader and no viewer. |
| sound-defines | 4 | `#def` 3 / `No viewer for sound-defines entries yet.`; `SADL` 1 / `refused: no #def header.` | `data/data/sound/bgm.sadl` 5,755 B starts `#define `; `sound_data.sadl` 245 B starts `#pragma` and is refused. No viewer for this family. |
| minimap-manifest | 3 | MBK 2, MAP 1 / `No viewer for minimap-manifest entries yet.` | `data/data/pack_lv5/minimap.gp2!C01M0000.MBK` 51,158 B and `!C01M0000.MAP` 81,643 B; no reader and no viewer. |

None of these 455 rows maps to an existing viewer. They keep their named reasons.

## Wrong association found and fixed

The four prepared font-bank files were left as `unknown/unknown` by the inventory, and the router
returned `Unknown entry: no viewer can be chosen for it.` even though the existing `Game fonts` panel
already reads both banks through `DqixGameFont.ReadBank(workspace, "s7"|"me")`.

| Row | Path | Size | Magic | Bank |
| --- | --- | ---: | --- | --- |
| `fat:6452` `fd_me.bin` | `data/data/pack_lv5/fd_me.bin` | 2,416 B | `31 2E 30 00` | `me` |
| `fat:6453` `fd_s7.bin` | `data/data/pack_lv5/fd_s7.bin` | 1,984 B | `31 2E 30 00` | `s7` |
| `fat:6454` `fi_me.bin` | `data/data/pack_lv5/fi_me.bin` | 3,473 B | `31 2E 31 00` | `me` |
| `fat:6455` `fi_s7.bin` | `data/data/pack_lv5/fi_s7.bin` | 3,128 B | `31 2E 31 00` | `s7` |

The fix is limited to an exact leaf name plus a `pack_lv5/` path check in `DqixAllFilesRoute`, an
`OpenGameFontRow` dispatch in `DqixTextureViewer.OpenMember`, and route tests. A file with the same
leaf name outside `pack_lv5` stays on the named no-panel reason.

Real-data before and after counts:

| Run | Total | Viewer | No-panel | Empty | `unknown/unknown` |
| --- | ---: | ---: | ---: | ---: | --- |
| After (this branch Release build) | 104,031 | **88,932** | **15,099** | 0 | 4 viewer `Game fonts` + 603 no-panel |

Against the v1/20 `f35dca9` build: viewer +4, no-panel -4, viewer targets 13 -> 14;
`unknown/unknown` changes from 607 no-panel rows to 4 viewer `Game fonts` + 603 no-panel.

Headless open proof on the real workspace: `DqixTextureViewer.AttachGameFonts(workspace)` loaded 2
banks; `OpenMember(row)` for all four rows selected tab `GameFontTab`, opened `Game fonts` with the
expected bank and decoded glyphs (`me`: 242 glyphs; `s7`: 245 glyphs), and returned
`Game fonts: <file> shows bank <bank>.` Before the fix the same probe returned
`No panel for this format yet (unknown): ... Unknown entry: no viewer can be chosen for it.`
No reference-workspace file was changed.

## Limits

- This is a headless audit. No real application window was shown, clicked or screenshotted. The four
  font-bank rows were opened in a headless `DqixTextureViewer` and selected the `GameFontTab`; a real
  window look is still needed for the visual result.
- The reference workspace is read-only and was not modified.
- All 303 NAT, 107 BEFF, 38 LI5, 265 `.svn` and 253 of the 338 unresolved `.bin` rows (518 of 603
  unresolved unknown rows) had readable bytes and were scanned with `DqixTextTable.Read`; the 85 tdata
  `.bin` rows were not resolved by the nested PAC reader. Package NARC and PAC evidence uses
  representative real-workspace samples plus inventory/FAT counts, not a parse of all 6,515 package
  rows.
- Reconciled after merge: the Agent 2 coverage docs carry the same v1/21 routing totals
  (88,932 viewer targets; 15,099 named no-panel outcomes; 14 viewer targets; 0 empty outcomes)
  and the same v1/21 export totals as the routing audit `.md`/`.csv`.
