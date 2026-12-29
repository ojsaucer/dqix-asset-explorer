# Avalonia shell acceptance — 2026-12-29

## Target

- Artifact: `C:\ci\artifacts\DQIXAssetExplorer-0cabd113.exe`
- Size: 49,097,728 bytes
- SHA-256: `df8bc7c7144120a334d5c820dd0d7971bd16b4d4b4344f13a450631c5cbe965b`
- Source: `0cabd11` on `work/agent3-avalonia-ui-2026-12-29`
- Version from launcher: `0.8.0`
- Prepared acceptance workspace: `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
- No ROM was read or written. No ROM-derived assets were added to the repository. Only this document is added on the branch.

## Verdict

The shell opens the prepared catalog, every visible catalog page has the expected count, the Items page detail matches the index for names, prices, secondary stats, recipes, book links, shop slots and Unknown labels, and the 15 sampled recipes match ingredients, results, book links and the raw `success` field.

There are three real UI defects and one minor display inconsistency:

1. **Equipment detail loses all recipe, book and shop data.** `equipment:<id>` records show empty Recipes/Availability tabs even though the index has links for the same item ID. The Items page shows them correctly.
2. **Items Statistics omits Attack and Defence.** Items detail removes both rows from the semantic statistics table; the Equipment page shows them correctly.
3. **Alchemiracle variant recipes show only the minimum chance as a flat "Success X% · Verified".** The raw index value matches, but the range and stat condition are not shown.
4. **Category naming is inconsistent inside the same detail view.** Statistics says `Headgear`, `Body armour` or `Tool or consumable` while the subtitle and `Item type` row say `Head`, `Body` or `Tools` from the index category names.

No crash, exception text, blank page or frozen screen was seen in GUI use. Two first-attempt automation/startup transients happened; both succeeded on one retry.

## Method (real GUI, not headless)

The artifact was launched as a real desktop process for every check. Navigation and tabs were clicked with real Win32 mouse input (`SetCursorPos`/`mouse_event`) after bringing the window to the foreground; text and states were read with UI Automation and screenshots were captured with `PrintWindow` for visual inspection. No headless renderer or synthetic result file was counted as GUI verification.

Test display: physical 1920×1080 at 150% DPI (logical 1280×720). The app window measured 1918×1070, so the full window fits the physical screen. All 21 page screenshots were inspected through a contact sheet; two full-size detail screenshots were inspected by eye (`items-20004` Recipes and `items-12170` Statistics). The other detail tabs were checked by UI Automation text plus the exception/error scan, not by eye.

The target embeds an item/recipe index at `0cabd11`. Its core arrays are identical to the branch index used for comparison: `items` 1,178, `recipes` 470, `recipe_books` 58 shelf rows (345 recipe-book placements), `shops` 37 (559 slots), `categories` 9. The branch index only adds `shop_stock` and `alchemy_behavior`. Names were checked against `SEMANTIC_INDEX/semantic-index.json`; visual-evidence checks were checked against `data/character-assembly-index.json` at `0cabd11`.

## 1. Launch and prepared workspace integrity

### Results

- The target launcher started the Avalonia window and loaded the prepared catalog.
- Load diagnostics: `Warnings: []`, `LoadError: null`; `Counts`: items 1,178, equipment 944, recipes 470, recipe-book links 345, shop slots 559, search pool 95,540, reference records 4,476.
- Reported app load timings on the page sweep: 2,863.7 ms total (textures 1,810.1, semantic 2,524, inventory 2,220.6, fonts 62.7, links 143.7). Detail jobs loaded in 2.3–7.1 s of app time.
- The workspace was passed with `--workspace`; preferences and diagnostics were written outside the workspace (temp) for the sweep, so no workspace preference file was changed.

### Before/after file lists

| Item | Before | After |
|---|---|---|
| Snapshot time (UTC) | 2026-12-29T15:29:04Z | 2026-12-29T16:10:52Z |
| File path list | 166,208 paths, SHA-256 `7948682d2e1b118a63b5640405ae7efc5b8452c24fc41614e2bb0f1b063354ff` | 166,326 paths, SHA-256 `db37cff5a500f1fe49585e9f75cd1560ecaa94021603de10f9e760051f318868` |
| Added / removed path sets | — | 118 added, 0 actual removals |
| Key file hashes | 14 files | 14/14 identical |

The raw `cmd dir` before list transliterated eight fullwidth lookalike characters to ASCII (`qtｌ_01` → `qtl_01`, `msｌ` etc.). After NFKC normalization the eight apparent removals and eight apparent additions are the same paths; the files on disk have `LastWriteTime` 2026-12-14, before QA, so they were not rewritten. No other path was removed or changed.

Key hashes unchanged (before = after):

- `preparation-identity.json` `5f391ce8…95ab5`
- `checkpoint/viewer-checkpoint.json` `2de50779…f3483`
- `stage-checkpoint.json` `d1c8b025…4800b`
- `startup-cache/catalog.bin` `6341a003…14fe`
- `SEMANTIC_INDEX/semantic-index.json` `10c832b5…ac58`
- `SEMANTIC_INDEX/semantic-index.manifest.json` `98453e38…b6615`
- `SEMANTIC_INDEX/state.json` `82b93d71…56d9`
- `TEXTURE_LIBRARY/assets.csv` `d3523640…a62d5`
- `TEXTURE_LIBRARY/assets.json` `d2446036…da6a7`
- `TEXTURE_LIBRARY/summary.json` `c0de70d9…40a3`
- `TEXTURE_EXPORT/files.csv` `1695aa13…fde76`
- `TEXTURE_EXPORT/summary.json` `4f72be1d…31b7`
- `FONT_MASK_LIBRARY/manifest.json` `401c1f5d…c982`
- `FONT_MASK_LIBRARY/seal.json` `6a536b63…19d2`

### Workspace additions and concurrent activity

The workspace was **not idle** during the QA window. Another non-QA process was publishing another Avalonia artifact (`DQIXAssetExplorer-83576e0.exe` from the `agent3-avalonia` worktree) and running model conversions that created `VIEWER_USER_DATA/model-cache/pending-*` folders. Those writes are not from the target shell.

Added files at the after snapshot (118 total):

- Target shell runtime/cache writes (20 files):
  - `Runtime\app\e9b0a4eb6ea2652f\` — 5 files, including `DQIXAssetExplorer.exe` (101,187,614 B), apicula payload files and `payload.sha256` (`e9b0a4eb…16e336`); created 08:46:41.
  - `Runtime\bundle\DQIXAssetExplorer\` — 11 extracted native DLLs across `DX9jp-k5niUZ\` (3) and `Dr6Il84nZRNS\` (8).
  - `Runtime\tools\` — 4 new files: apicula `LICENSE.txt`/`SOURCE.txt`, dotnet `LICENSE.txt`/`ThirdPartyNotices.txt`. Existing `ffmpeg.exe` and apicula executable were already present.
- Concurrent non-QA writes (98 files):
  - `Runtime\app\3e4849fff1599459\` — 30 files; `Runtime\app\bf3ec0d209cb0f29\` — 30 files.
  - `Runtime\bundle\DQIXAssetExplorer.Avalonia\Dr6Il84nZRNS\` — 8 files.
  - `VIEWER_USER_DATA\model-cache\pending-*` — 30 files in 6 pending folders at snapshot (further pending folders appeared after the snapshot).

Conclusion for this check: prepared catalog and asset files were not deleted or changed; key hashes are identical. The target shell only adds launcher runtime/tool-cache files under `Runtime`. The before/after comparison cannot attribute every added non-catalog file exclusively to the target because a concurrent model-proof process was writing to the same workspace. Only the 14 key files were content-hashed before and after; the other ~166k files were compared by path list, not full content hash.

## 2. Page counts

Each navigation button was clicked once with real mouse input. Counts were read from the visible `BrowserTitle`/`BrowserCount` UI Automation elements. Expected counts were computed independently from workspace source files: `TEXTURE_LIBRARY/assets.csv`, `TEXTURE_EXPORT/files.csv`, `FONT_MASK_LIBRARY/manifest.json`, `SEMANTIC_INDEX/semantic-index.json` and the embedded item/recipe arrays.

| Page | UI count | Source-expected | Match | Notes |
|---|---:|---:|---|---|
| Monsters | 438 | 438 | yes | 9 realized virtualized rows |
| Characters | 974 | 974 | yes | |
| Equipment | 944 | 944 | yes | |
| Items | 1,178 | 1,178 | yes | includes equipment subset |
| Maps | 669 | 669 | yes | counts `.amdj` files |
| Skills | 0 | 0 | yes | **placeholder page** |
| Effects | 2,620 | 2,620 | yes | |
| Models | 13,105 | 13,105 | yes | counts `.nsbmd` files |
| Animations | 16,551 | 16,551 | yes | `.nsbca` + `.nsbta` + `.nsbma` + `.nsbtp` |
| Textures | 16,026 | 16,026 | yes | |
| Sprites | 1,459 | 1,459 | yes | counts `.spr` files |
| Audio | 7 | 7 | yes | 7 realized rows |
| Movies | 6 | 6 | yes | 6 realized rows |
| Fonts | 539 | 539 | yes | manifest `Entries` |
| Text | 593 | 593 | yes | `.nat` |
| Scripts | 0 | 0 | yes | **placeholder page** |
| Data tables | 670 | 670 | yes | `.dat` |
| All files | 77,359 | 77,359 | yes | `files.csv` rows |
| Favorites | 0 | dynamic | n/a | empty until starred |
| Recent | 14 | dynamic | n/a | populated by the page visit |
| Settings | (heading only) | special view | n/a | preferences view |

Placeholder pages:

- **Skills** — hard-coded empty category; message: “No skill catalog is present in this prepared workspace yet. Effect textures are available under Effects.”
- **Scripts** — zero matching rows in the prepared inventory; message: “No script catalog is present in this prepared workspace yet.”

No catalog page had a wrong count. Favorites and Recent are dynamic views, and Settings is a special preferences panel, not a resource-count page.

## 3. Items and Equipment detail

### Sample coverage

- **37 Items rows** on the Items page: 26 base samples across all 9 categories (including 4 tools) plus 11 additional recipe-result IDs so all 15 sampled recipes have result details. Base sample IDs:
  - Weapons: 20004, 20007, 20024, 20028
  - Shields: 21000, 21009, 21001
  - Body: 13001, 13007, 13162
  - Legwear: 16094, 16215, 16256
  - Head: 12170, 12171, 12193
  - Gloves: 15000, 15286
  - Footwear: 17100, 17120
  - Accessory: 18000, 18004
  - Tools: 22000, 22071, 22077, 22093
- **22 Equipment rows** on the Equipment page: every non-tool base sample above.

For each row the dialog was opened with the item/equipment selection, and Preview, Statistics, Recipes and Availability were read; Equipment rows also had Variants read (22×5 tabs; Items rows 4 tabs including Preview).

### What matched

- **Names**: all 37 Items and 22 Equipment detail titles match the semantic English item name (case-insensitive; the detail title capitalises the first letter).
- **Prices**: all sampled Buy/Sell values match the index. Buy `-1` becomes `Buy Unknown` in both subtitle and `Buy · Verified`; Sell is always numeric (index range 0–45,000, no negative sentinel) and displays the index value including 0. Item type/subtitle categories match the index category name.
- **Secondary stats** on Items: Magical might, Magical mending, Max HP, Max MP, Agility, Deftness, Block chance, Evasion and Critical match the semantic metadata values for every sampled row.
- **Equipment stats**: Attack and Defence on the Equipment page match the item index values (for example 20004 = 7/0, 20007 = 45/0, 20024 = 35/0, 20028 = 168/0, 21000 = 0/21, 21009 = 0/5, 12170 = 0/47, 18000 = 4/0). Tools carry `-1/-1` in the index and have no Equipment record. Variants tab rendered model/texture relation rows without error.
- **Drops**: neither the item/recipe index nor the character-assembly index contains a drop table or drop field. The app shows no drop list and invents no drop rows. Drops therefore cannot be “matched” from these indexes; availability is the check that applies.
- **Items Availability and Recipes** matched the index for all 37 Items rows:
  - Shop slots checked on the Items page (e.g. 20004 has Shop #0 slot 1 and Shop #32 slot 4; 22000 has 15 shop rows; 13001/15000/17100 etc. show their slots) all match shop number, slot, rate and kind, and every value ends `Verified slot; location Unknown`.
  - Book placements on the Items page (e.g. 20007 has Book #7 for Recipe #2 and Book #38 for Recipe #3; 22071 has 29 book rows; 18004 has 8) all match book number/file/map/case and are labelled `Verified placement`.
  - Empty-tab messages are correct when the index has no link: “No recipe link is recorded for this item.”, “No recipe book placement is recorded for this item's recipes.”, “No shop slot is recorded for this item.”

### Defect 1 — Equipment detail drops recipes, book links and shop slots

For every Equipment row that has links in the index, the Equipment page shows empty Recipes and Availability tabs. The same item ID shows the data correctly on the Items page. Affected sampled rows (15 of 22 Equipment rows):

| Equipment row | Index data missing on Equipment page | UI shown |
|---|---|---|
| `equipment:12170` | Recipes #327, #329 | “No recipe link…” |
| `equipment:12171` | Recipe #330 | “No recipe link…” |
| `equipment:13001` | Recipes #244, #253; 2 book placements; 1 shop slot | empty Recipes/Availability |
| `equipment:15000` | 1 shop slot | “No shop slot…” |
| `equipment:16094` | Recipes #285, #287; 2 book placements; 1 shop slot | empty Recipes/Availability |
| `equipment:17100` | 1 shop slot | “No shop slot…” |
| `equipment:18000` | Recipes #410, #412, #413; 2 book placements | empty Recipes/Availability |
| `equipment:18004` | Recipes #186, #222, #338, #343, #413, #422, #423, #424; 8 book placements; 2 shop slots | empty Recipes/Availability |
| `equipment:20004` | 2 shop slots | “No shop slot…” |
| `equipment:20007` | Recipes #2, #3; 2 book placements | empty Recipes/Availability |
| `equipment:20024` | Recipe #14 | “No recipe link…” |
| `equipment:20028` | Recipes #15, #17 | “No recipe link…” |
| `equipment:21000` | Recipe #201; 1 shop slot | empty Recipes/Availability |
| `equipment:21001` | Recipe #188; 1 book placement; 1 shop slot | empty Recipes/Availability |
| `equipment:21009` | Recipe #211 | “No recipe link…” |

Totals on the sampled rows: 12 Equipment rows missing 26 recipe links, 6 rows missing 17 book placements, 8 rows missing 10 shop slots (26 mismatch records across the two tabs). The other 7 sampled Equipment rows (12193, 13007, 13162, 15286, 16215, 16256, 17120) have no index links, so their empty tabs are correct.

Likely cause in source: `ApplyEmbeddedItemResearch` builds `recordsByItemId` from the item records and attaches `RecipesMade`/`RecipesUsed`/`ShopPlacements` only to those item records; the parallel `equipment` records (`gear`) receive prices, Attack/Defence and visual evidence but not the recipe/book/shop collections.

### Defect 2 — Items page Statistics hides Attack and Defence

For all non-tool sampled Items rows, the Statistics tab contains no Attack or Defence row, although the index provides both and the Equipment page shows both. Examples:

- `item:20004` copper sword: Attack 7, Defence 0 omitted on Items; Equipment shows `Attack · Verified 7`, `Defence · Verified 0`.
- `item:20007` steel broadsword: 45 / 0 omitted.
- `item:20024` rusty sword: 35 / 0 omitted.
- `item:20028` supernova sword: 168 / 0 omitted.
- `item:20029` hypernova sword: 180 / 0 omitted.
- `item:21000` warrior's shield: 0 / 21 omitted; `item:21009` rusty shield: 0 / 5 omitted.
- `item:13001` Tussler's top: 0 / 31; `item:12170` wonder helm: 0 / 47; `item:15286` Dragon warrior gloves: 0 / 10; `item:18000` strength ring: 4 / 0.

Source `PreparedWorkspaceCatalogService.cs` removes `Attack`, `Defence` and `Price` from the item statistics list at item-research application time and does not re-add Attack/Defence for item records; Equipment records get `Attack · Verified` / `Defence · Verified` explicitly. This means a user reading the Items page cannot see combat stats for gear; it is missing data, not a wrong number.

### Minor display inconsistency — Category label

The Statistics tab `Category` row uses friendly labels while the subtitle and `Item type · Verified` row use the index category name. Confirmed on 17 sampled detail views:

- `Head` vs `Headgear` — IDs 12170, 12171, 12193 (Items and Equipment)
- `Body` vs `Body armour` — IDs 13001, 13007, 13162 (Items and Equipment)
- `Tools` vs `Tool or consumable` — IDs 22000, 22071, 22077, 22093, 22124 (Items)

The values are semantically related but inconsistent within one detail page and not identical to the index category name.

## 4. Recipes

15 recipes were sampled across fixed recipes, recipe-book-taught recipes, alchemiracle base rows and hidden/variant rows. For each, the result item's Recipes and Availability tabs were opened. Ingredients, result and success were compared with `data/items-recipes/item-recipes-index.json`; book links were compared with `recipe_books`.

| Recipe # | Result ID | Ingredients (ID×qty) | Success index / UI | Book links | Type |
|---:|---:|---|---|---|---|
| 1 | 20000 | 20005×1; 18002×1; 12400×1 | 100% / match | #23 C/203/4 | fixed |
| 2 | 20007 | 20006×1; 22071×1; 22093×1 | 100% / match | #7 X/4202/1 | fixed |
| 3 | 20008 | 20007×1; 22071×2; 22077×1 | 100% / match | #38 D/7804/0 | fixed |
| 4 | 20009 | 20003×1; 22119×3; 22073×1 | 100% / match | #23 C/203/4 | fixed |
| 5 | 20011 | 20010×1; 22100×3; 22018×1 | 100% / match | #24 M/2103/4 | fixed |
| 6 | 20012 | 20006×1; 22072×1; 22077×1 | 100% / match | #1 M/1902/0 | fixed |
| 7 | 20014 | 20013×1; 18003×1 | 100% / match | #33 M/2308/0 | fixed |
| 17 | 20028 | 20027×1; 22111×3; 22264×3 | 100% / match | none | alchemiracle base (points to 18) |
| 18 | 20029 | 20027×1; 22111×3; 22264×3 | 10% / match | none | variant (fallback 17) |
| 34 | 20522 | 20521×1; 22111×3; 22259×3 | 100% / match | none | alchemiracle base (points to 35) |
| 35 | 20523 | 20521×1; 22111×3; 22259×3 | 10% / match | none | variant (fallback 34) |
| 329 | 12170 | 12189×1; 22111×3; 22263×3 | 100% / match | none | alchemiracle base (points to 330) |
| 330 | 12171 | 12189×1; 22111×3; 22263×3 | 10% / match | none | variant (fallback 329) |
| 408 | 17416 | 17415×1; 22111×3; 22260×3 | 100% / match | none | alchemiracle base (points to 409) |
| 470 | 22124 | 22092×2; 22024×1; 22008×1 | 100% / match | #10 M/1312/4 | fixed |

All 15 recipes:

- **Ingredients**: names, IDs and quantities match the index. “Makes this item” vs “Uses this item as an ingredient” subtitles are correct (e.g. Recipe #2 makes 20007; Recipe #3 uses 20007; Recipe #15 uses 20028).
- **Result**: result name and ID match (names compared case-insensitively; UI uses lower-case item names in result/ingredient rows).
- **Book links**: all 8 sampled recipes with book placements show the exact book number, file, map and case and are labelled `Verified placement`; the 7 sampled recipes with no placement show no book row. No book titles or map names are invented.
- **Success raw value**: every sampled UI value equals the index `success` field (`100%` for 12 rows, `10%` for rows 18/35/330). 426 fixed rows and 22 base rows all carry `100`; 22 variant rows carry `10` or `20`.

### Defect 3 — Alchemiracle variant success is shown as a fixed minimum percentage

The raw `success` field matches, but for variant rows the index stores the **minimum** chance, with the maximum and stat thresholds in `unknown.v10`/`v11`/`v12` (and `v8` as the stat selector). The UI labels it flatly `Success X% · Verified`:

- Recipe #18 (result 20029): UI `Success 10% · Verified`; index `success=10`, `v10=40`, `v11=300`, `v12=999`.
- Recipe #35 (result 20523): UI `Success 10% · Verified`; index `success=10`, `v10=40`, `v11=300`, `v12=999`.
- Recipe #330 (result 12171): UI `Success 10% · Verified`; index `success=10`, `v10=50`, `v11=300`, `v12=999`.
- Unsampled variant #409 (result 17417) has `success=20`, `v10=50`, `v11=300`, `v12=700`; the same flat label would understate its maximum.

The 22 variant rows are the ones with `fallback != -1`; the paired base rows have `alchemiracle != -1` and UI shows `Success 100% · Verified` without showing the alchemiracle target or variant chance. The app also does not show recipe field 13 or an alchemiracle learning source; those remain documented Unknowns and no invented value is shown.

## 5. Unknown labels

- **Buy Unknown**: 19 sampled Items/Equipment rows with index `buy = -1` show `Buy Unknown` in the subtitle and `Unknown` in `Buy · Verified` (IDs: 12170, 12171, 13007, 13162, 15286, 16215, 16256, 17120, 17416, 20024, 20028, 20029, 20522, 20523, 21009, 22071, 22077, 22093, 22124). No negative sentinel is displayed. Index `sell` has no negative values (0–45,000), and 0 is shown as `0`, not Unknown.
- **Style Unknown**: every sampled Equipment row shows `Style · Unknown` / “No verified per-item style value is present in the equipment rows.” 22/22 match.
- **Visual effect**: 8 sampled Equipment rows have per-item evidence in `character-assembly-index.json`; all 8 match exact label, state and evidence text:
  - `equipment:20024` Rusty sword — `Visual effect · Verified` — Separate geometry.
  - `equipment:21009` Rusty shield — `Visual effect · Candidate attachment` — Separate geometry.
  - `equipment:12193` Alefgard helm — `Visual effect · Candidate attachment` — Separate geometry + texture change.
  - `equipment:13162` Dragon warrior armour — `Visual effect · Verified resource role` — Replacement.
  - `equipment:15286` Dragon warrior gloves — `Visual effect · Verified resource role` — Texture change.
  - `equipment:16256` Dragon warrior trousers — `Visual effect · Verified resource role` — Separate geometry.
  - `equipment:17120` Celestial shoes — `Visual effect · Verified resource role` — Texture change.
  - `equipment:18000` Strength ring — `Visual effect · Candidate` — No visual effect.
  - The other 14 sampled Equipment rows show `Visual effect · Unknown` with the default “No per-item visual effect finding is recorded in the character assembly index.” message.
- **Shop location**: every shop row shown on the Items page ends `Verified slot; location Unknown`; no map location is invented.
- **Book location**: book rows show only file/map/case placement and `Verified placement`; subtitle states book titles and physical locations are not inferred.
- **Unknown types and absent fields**: no sampled index row has a missing category, so the “Unknown type” fallback was not exercised. No drop rows, recipe field 13, or alchemiracle learning value are invented. All checked Unknown labels match the index/source absence rule.
- **Minor related label note**: `Category` uses friendly labels (`Headgear`, `Body armour`, `Tool or consumable`) instead of the index category names (`Head`, `Body`, `Tools`); see the display inconsistency in section 3.

## 6. Crashes, errors, blank pages and frozen screens

- **Page sweep**: 21 pages, real clicks, no exception text in UIA, no blank page, no frozen screen; every page rendered and changed the title/count. 21 screenshots captured; contact sheet inspected. `Warnings=[]`, `LoadError=null`.
- **Detail sweep**: 59 detail jobs completed (37 Items + 22 Equipment; 61 launches because 2 first attempts were retried), all tabs clicked and read; 0 warning entries, 0 load errors, 0 final click errors, 0 final non-alive observations. 46 detail screenshots captured across 11 jobs.
- **Two first-attempt automation/startup transients** (both succeeded on one retry; neither reproduced; no app exception text shown):
  1. `items-20024`: first launch exited before a window; recorded error text: `child exited before window; launcher exit -1` (2,554 ms). Retry succeeded: detail title “Rusty sword”, all 4 tabs read (21,131 ms).
  2. `equip-15000`: first run failed in the UI Automation client read with `Exception calling "FindAll" with "2" argument(s): "Catastrophic failure (Exception from HRESULT: 0x8000FFFF (E_UNEXPECTED))"` (19,082 ms). Retry succeeded: detail title “Warrior's gloves”, all 5 tabs read (22,584 ms).
  - Because neither failure repeated twice for the same reason, the stop-and-report rule was not triggered. No app-side crash dialog, stack trace or blank window was observed.
- **Not exercised in the detail sweep**: opening audio/movie playback, map/model GPU viewports (the app shows “Preview unavailable” placeholders), export dialogs, folder picker when launched with no `--workspace`, and resizing/minimising. These need Jay’s own screen.

## 7. Steps that need Jay’s own screen

Headless/automated runs do not replace these visual/manual checks:

1. **Normal launch without test arguments**: start the exe by double-click (or with only `--workspace`), observe the launcher preparation/progress window, choose the workspace through the folder dialog, and confirm the main window opens with the expected default page and preferences location.
2. **Read-only workspace fallback**: start against a read-only prepared workspace and confirm the launcher falls back to `%TEMP%\DQIXAssetExplorer` without a user-visible error; our run used a writable workspace.
3. **Display/DPI and window controls**: check appearance on Jay’s actual monitor(s), scale factors and window sizes; resize, maximise, minimise, and confirm no clipped controls or unreadable text. Our evidence is 1920×1080 at 150% DPI only.
4. **Manual mouse/keyboard flows**: scroll long lists (e.g. Items/Fonts), sort and filter, global search, browser search, favourites star/Ctrl+D, Recent, Settings/theme changes, Back/Forward, Preview/Textures/Variants tabs and the Export dropdown. Our page/tab clicking used real input; these other flows were not clicked through.
5. **Visual-only states**: inspect preview stage rendering for Monsters, Characters, Textures, Effects, Fonts, Sprites, Maps, Models, Animations, Audio, Movies and Text; confirm whether the “Preview unavailable” placeholders are acceptable in the proof build. Audio/movie playback was not exercised.
6. **Reproduce the three defects by eye**:
   - Items: `item:20004` → Statistics (no Attack/Defence) vs Equipment: `equipment:20004` → Statistics (ATK 7, DEF 0). Items Availability (2 shop slots) vs Equipment Availability (“No shop slot…”).
   - Recipes: `item:20029` / `item:20523` / `item:12171` → Recipes tab shows flat `Success 10% · Verified`.
   - Category label: `items:12170` → Statistics `Headgear` vs subtitle `Head`.
7. **Persistence**: close and reopen with default preferences; verify favourites, recent items, selected page and window layout persist where expected, and confirm no unintended files appear in the prepared catalog folders.
8. **Concurrency check**: confirm no other build/model-proof process is using the same workspace when Jay runs acceptance, so the workspace delta can be attributed cleanly.

## Measurements (summary)

- Target: 49,097,728 B; SHA-256 `df8bc7c7144120a334d5c820dd0d7971bd16b4d4b4344f13a450631c5cbe965b`; version 0.8.0.
- Page views clicked: 21; source-backed catalog counts matched: 18/18; wrong counts: 0; placeholder pages: 2 (Skills, Scripts).
- Detail jobs: 59 total; Items rows 37 (26 base + 11 recipe-result-only); Equipment rows 22; tabs read: 37×4 + 22×5 = 258; final launch/read failures: 0.
- Recipes sampled: 15; ingredients/results/book links matching: 15/15; raw success values matching: 15/15; sampled book links: 8; alchemiracle rows sampled: 7 (4 base, 3 variants).
- Workspace before/after: 166,208 → 166,326 paths; 118 added (20 target runtime/tool files, 98 concurrent non-QA model-proof/runtime files); 0 actual removals after fullwidth filename normalization; key hashes 14/14 unchanged.
- Screenshots: 21 page screenshots + 46 detail screenshots.

## Completed

- Read the target artifact identity and source at `0cabd11`; verified embedded core item/recipe arrays equal the branch index arrays.
- Ran real GUI launch/catalog load, 21-page click sweep, 59 detail jobs (37 Items, 22 Equipment), 15-recipe check and Unknown-label check against workspace source files and semantic/assembly index.
- Captured before/after workspace file paths and 14 key-file hashes; accounted for target runtime writes and concurrent non-QA workspace writes.
- Wrote this acceptance note.

## Verified

- Shell launches, loads the prepared catalog with zero warnings/load errors, and does not modify or delete prepared catalog files.
- All 18 source-backed catalog page counts match; only Skills and Scripts are placeholder/empty pages.
- Items and Equipment names, prices, secondary/Attack/Defence stats (on Equipment), shop slots, book links, recipe links (on Items) and Unknown labels match the index for sampled rows.
- 15 sampled recipes match ingredients, result, book links and raw `success` values.
- No app exception text, blank page or frozen screen was seen in GUI use.

## Remaining

- Fix Equipment detail recipe/book/shop attachment and re-run Equipment acceptance.
- Decide whether Items Statistics should show Attack/Defence for gear, or document that stats live only on Equipment.
- Make alchemiracle variant success display show the range/condition instead of a flat verified minimum; optionally show the alchemiracle relationship for base rows.
- Unify Category display naming with index category names (or document friendly labels).
- Jay’s own-screen checks listed in section 7.
- Clean attribution of workspace additions requires an idle workspace; concurrent model-proof process was active during this run.

## Defects

1. **Equipment detail loses recipe/book/shop research data** — 15/22 sampled Equipment rows affected; concrete IDs and counts in section 3. Items page correct for the same IDs. Likely cause: research attaches only to item records, not the parallel equipment records.
2. **Items Statistics omits Attack and Defence** — all non-tool sampled Items rows; Equipment page shows them correctly. Source removes labels 493/494 without re-adding for items.
3. **Alchemiracle variant success shown as flat minimum verified value** — sampled recipes #18, #35, #330 show `Success 10% · Verified` while index max/range fields exist; 22 variant rows globally affected; base rows show `100%` without alchemiracle context.
4. **Minor: Category label inconsistency** — Statistics `Headgear`/`Body armour`/`Tool or consumable` vs subtitle/Item type `Head`/`Body`/`Tools` on 17 sampled views.
5. **Transient automation/startup only** — one launcher exit `-1` before window and one UIA `0x8000FFFF` read error; both succeeded on retry; not app-side GUI defects observed.

## Integration

- No release merge, no full gate, no new exe build, no ROM write, no index/schema change.
- Evidence (scripts, JSON, screenshots, before/after snapshots) remains under `%TEMP%\a4-work\shell-qa`; it is not committed.
- Branch `work/agent4-items-2026-12-29`: commit this document only and push to `gitlab-dqix`.

## Next action

Fix the Equipment research-record gap first (attach recipe/book/shop collections to equipment records or share the same research object), then the Items Attack/Defence display and alchemiracle success/range label; rebuild only after review, then re-run this acceptance pass. Jay should also run the section 7 manual checks on his own screen.

## Blockers

- None for this QA verdict.
- Limitation: the prepared workspace was being written concurrently by a non-QA model-proof process, so non-catalog additions cannot all be attributed to the target; key-file hashes and path removals were still confirmed unchanged.
- Limitation: only 14 key files were content-hashed before/after; remaining workspace files were compared by path list, not full-content hashes.
