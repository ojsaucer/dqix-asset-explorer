# V1.0 acceptance ledger, 2026-12-16 (Agent 4)

This ledger records status per capability together with the exact exe it was proven on. Status words are limited to Planned, Implemented, Integrated, Synthetically Verified, Real-data Verified, Manually Accepted, Certified. A narrower acceptance is not promoted to a wider one. No capability is Certified; the manual `accept:release` stage has not run.

Inputs: exe `C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe` (299,844,438 B, SHA-256 `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e`, version `1.0.0+4aeaaaf46111.4aeaaaf4611172e74b819e1c00d21f970e151869`); ROM `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` (SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`); clean-room fresh root `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-16-agent4`.

## Per-capability status

| Capability | Status | Proven on exe | Evidence / remaining proof |
|---|---|---|---|
| Portable artifact identity, packaging and version | Integrated; Synthetically Verified; Real-data Verified | `4aeaaaf46111` | Size/hash/version match; pipeline `3204991739` all automatic jobs success; clean-room step 1. Local ROM-free gate on canonical `a2a8f91` PASS 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0 |
| Fresh preparation from retail ROM (F1 apicula fix, Nitro restored) | Integrated; Synthetically Verified; Real-data Verified | `4aeaaaf46111` | Clean-room step 4: exit 0, `Complete: True`, 12 executed stages, 3,304,893 ms; 16,026 assets / 21,042 occurrences; 21,171 candidates / 21,127 images / 12,520 review rows; 0 missing-tool rows; pinned apicula SHA-256 `b546d359...97d8` in `Runtime\tools`; 109 fresh-workspace checks |
| Universal Inventory and All Files data | Integrated; Synthetically Verified; Real-data Verified | `4aeaaaf46111` | Fresh clean-room inventory 104,031 entries; 8,193 discovered/opened/0 refused containers; 8,191 with children; 8,574 unknown; 309 refused; `tdata` 5 parsed with 17 children each (85 child rows); normalized fresh inventory 71,842,743 B SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` = canonical; normalized summary SHA-256 `dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45`; real-checkpoint audit suite 50 checks, 0 failed. The accepted workspace `b-0cf8eb52468f` still predates `UNIVERSAL_INVENTORY` |
| Map association and 3D map selector | Manually Accepted (map selector only); Real-data Verified (headless) | `4aeaaaf46111` | Jay manually passed the map selector on this exe ("Working perfectly!"); headless probe on the clean-room workspace 11/11 checks. Effective selector count 419 linked / 250 unlinked (245 supported, 5 blocked); direct `.bmmp` loader refs cover 417, plus the world special fixed pair `O00a`,`O00b` through `O00M0001` = 419. Cases: `C01M0001` 10 choices; `C01M1401` auto `C01M14`; `O00M0001` -> `O00a,O00b`; `D17M0401` blocked `D17M04` (`Missing BMBL shared texture bank: D1704T1`); `F21M0001` blocked `F21` (`Missing BMBL shared texture bank: F201M00T1`); linked blocked `D17M04,F21,H07` |
| Movie family batch export and playback (headless) | Integrated; Synthetically Verified; Real-data Verified | `4aeaaaf46111` | Clean-room step 7 `-MovieBatch` exit 0: 6 rows, 6 of 6 MP4, 6 proved, 0 refused, 0 staging leftovers; all six reference sizes/SHA-256 match; optional `-MoviePlay` exit 0, 1196/1196 frames at 12 fps, 102.459 s, `player.png` 6,017 B. Movies cycle visual acceptance was only on `aed6aa4c3d63` |
| Headless validation and self-check | Integrated; Synthetically Verified; Real-data Verified | `4aeaaaf46111` | Clean-room step 5: `-ValidateOnly` exit 0 with `startup ok (Ready)`; `-SelfCheck` exit 0 with `SELF-CHECK: all sections opened`, no FAIL |
| Fixed-name performance metrics | Real-data Verified (partial by design) | `4aeaaaf46111` | Clean-room step 6 `-PerformanceProbe` exit 0: workspace_open 5994, inventory_load 1483, all_files_first_page 1550, page_change 4, area_3d 4681, export 66, export_verify 8 ms; window_cold_start / model_preview_first_frame / texture_page `not measured: needs window` (not a pass) |
| Clean-room procedure, headless steps 0-7 and 9 | Integrated; Synthetically Verified; Real-data Verified (headless) | `4aeaaaf46111` | One authorised fresh-root run from a new folder; steps 0-7 and 9 pass, no step failed; isolation pass (exe/ROM accepted checkpoint unchanged; no forbidden folders beside exe; no process left). Step 8 NOT TESTED, so full clean-room acceptance is not complete. See [clean-room-2026-12-16.md](../release/clean-room-2026-12-16.md) |
| 13-step GUI checklist (All Files, hex, search, filters, nested navigation, unknown/refused, extraction, dialogs) | Manually Accepted on `178ddad67bda` only | `178ddad67bda` only | Passed by Jay on `178ddad67bda` (SHA-256 `5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab`), before the F1 and map-selector changes. Not yet passed on `4aeaaaf46111`; agent did not open a window |
| On-screen clean-room step 8 | Planned; NOT TESTED on this pass | Not tested | Requires Jay or an observer on the fresh workspace: window opens, All Files 104,031 rows / 209 pages, hex, search, unknown/refused details, extract/hash, Movies six rows/play ~100 s, Fit/Fill/1:1, splitter persistence, Export selector `256x192`/`768x576`, clean close. Not a pass until observed |
| Movies visual cycle (preview colour, list, pacing, Fit/Fill/1:1, splitter, export colour, Export selector) | Manually Accepted on `aed6aa4c3d63` only | `aed6aa4c3d63` only | Passed by Jay on `aed6aa4c3d63` on 2026-12-15 18:25. Not re-accepted on `4aeaaaf46111`; headless MovieBatch/MoviePlay pass on `4aeaaaf46111` |
| Release acceptance / certification | Not Certified | - | Manual `accept:release` not run; clean-room step 8 NOT TESTED; 13-step GUI checklist not passed on `4aeaaaf46111` |
| Older exe `e0faa896b350` | Integrated; Synthetically Verified; Real-data Verified | `e0faa896b350` | F1 fresh preparation proof (16,026 / 21,042) and prior gate; history, superseded by `4aeaaaf46111` for this ledger |
| Older exe `178ddad67bda` | Integrated; Synthetically Verified; Manually Accepted | `178ddad67bda` | 13-step GUI checklist acceptance only; F1 defect on fresh preparation; history |

## Items that still need a GUI look from Jay

1. **13-step GUI checklist on `4aeaaaf46111`** — all 13 items in [gui-acceptance-2026-12-15.md](gui-acceptance-2026-12-15.md); passed on `178ddad67bda` only.
2. **Clean-room step 8 on `4aeaaaf46111`** — the 8 on-screen items listed above, using the fresh clean-room workspace; NOT TESTED.
3. **Optional: Movies cycle on `4aeaaaf46111`** — the visual acceptance was on `aed6aa4c3d63`; the headless movie outputs pass on `4aeaaaf46111`, but a quick visual look is still advised because the fresh workspace now restores Nitro textures.

The map selector was already manually accepted by Jay on `4aeaaaf46111` and does not need another look unless he wants one.

## Rule and isolation checks

- ROM-free gate stayed ROM-free (synthetic fixtures only): PASS 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0 on canonical `a2a8f91`.
- Real-ROM checks ran as real-checkpoint / fresh-ROM evidence on the fresh root; no ROM-derived assets were committed.
- Accepted workspace `ws-a2\...\b-0cf8eb52468f` was not modified; its checkpoint remains 4,465 B SHA-256 `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483`.
- Skips are not passes.
