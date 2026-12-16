# Clean-room result on exe 4aeaaaf46111, 2026-12-16

Agent 4, QA worktree `agent4-qa`, branch `qa/v1-acceptance-2026-12-16` (base canonical `a2a8f91`).
Task date 2026-12-16; local clock 2026-12-15 17:59-19:04 -07:00.

## Result

**Headless clean-room PASS: steps 0-7 and 9 pass, no step failed. Full clean-room acceptance is NOT COMPLETE because step 8 (on-screen check) is NOT TESTED.** The agent rule forbids opening a visible window; Jay or an observer must do step 8. The headless steps are Real-data Verified on exe `4aeaaaf46111`. Step 8 stays unaccepted until observed. Nothing is Certified.

Full local evidence with one row per step: `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-16-agent4\evidence\result.md`.

## Inputs

| Item | Value |
|---|---|
| Executable | `C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe`, 299,844,438 B, SHA-256 `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e` |
| `-Version` | `DQIX Asset Explorer 1.0.0+4aeaaaf46111.4aeaaaf4611172e74b819e1c00d21f970e151869`; path and SHA-256 as above; exit 0 |
| ROM | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, 268,435,456 B, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`; read only, unchanged |
| Fresh root | `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-16-agent4` (new, empty workspace at start) |
| Fresh build | `ws\a5bbe96f69256d97\b-251d452f2153` |
| Start free space C: | 11,782,332,416 B |
| Clean-room lock | Announced to master before start; lock marked complete in `C:\Users\johnn\Desktop\v1-acceptance\CLEANROOM-LOCK-2026-12-16.txt` |

## Step results

| Step | Check | Exit / time | Verdict |
|---|---|---:|---|
| 0 | Start record; no DQIX app open; workspace empty | 17:59:42; `ws_initial_count=0` | PASS |
| 1 | Exe size, SHA-256 and `-Version` match | version exit 0 | PASS |
| 2 | ROM size and SHA-256 match | 0 | PASS |
| 3 | Fresh root created; workspace empty | 0 | PASS |
| 4 | `-Prepare <rom> -Workspace <fresh>\ws -NoOpen` | exit 0; 17:59:42-18:54:47; 3,304,893 ms (55.08 min) | PASS |
| 5 | `-ValidateOnly` and `-SelfCheck` on fresh workspace | exit 0 / exit 0; logs 18:59:00 / 18:59:18 | PASS |
| 6 | `-PerformanceProbe` with fresh inventory (optional) | exit 0; log 19:00:57 | PASS (partial by design) |
| 7 | `-MovieBatch`; optional `-MoviePlay` | exit 0 / exit 0; logs 18:59:35 / 19:03:36 | PASS |
| 8 | On-screen check in a window | not run | **NOT TESTED** |
| 9 | Isolation and integrity | 19:03-19:04 | PASS |
| 10 | `evidence/result.md` written | - | PASS |

## Step 4 preparation

- Preparation exited 0 with `Complete: True`; `prepare_ms=3304893`.
- No `INCOMPLETE.txt`; no `recovery-*.json`; 12 `stage-*.json` receipts, all `Mode: executed` with empty `ReusedFrom`: extraction 77,532 ms, fonts 23,941 ms, symbols 9,638 ms, textures 876,527 ms, 2d 153,371 ms, maps 2,730 ms, candidates 568,525 ms, context 2,915 ms, metadata 47,643 ms, library 488,563 ms, checkpoint 204,777 ms, inventory 65,010 ms.
- Checkpoint: 4,517 B, SHA-256 `588e9b185b68a73de28a6e32725d2d14449dbe634055bee4536945bed1c1451e`; `Status: validated`, `ArtifactValidated: true`, `CanonicalAssets: 16026`, `Occurrences: 21042`.
- Fresh raw inventory: 71,842,769 B, SHA-256 `26fd9a0c66ea1f9d27fc7e51ca62a7623cac3f6725ee14b49d44d2eaf2ed4d96`; raw summary 8,339 B, SHA-256 `e45874582a3e3352f44a18340a9e400777e919a30eaf6af40452a744726de866` (both include the fresh workspace path).
- Path-normalized inventory (fresh build path replaced with the accepted workspace path): 71,842,743 B, SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802` = canonical. Normalized summary SHA-256 `dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45` = canonical.
- Inventory summary: TotalEntries 104,031; layers 7,516 ROM / 89,044 member / 8 region / 7,463 gap; containers 8,193 discovered / 8,193 opened / 0 refused; 8,191 with children; unknown 8,574; refused 309; byte partition overlap 0, unexplored 0; workspace check 7,521 files matched.
- `tdata`: `fat:7514!0`..`!4` are `CountOffset`, `parsed`, each 17 children; 85 child rows total.
- Nitro: `review.csv` 12,520 rows, 0 missing-tool rows; candidate summary 21,171 occurrences / 21,127 images / 12,520 review items; pinned apicula converter present in `Runtime\tools` with matching SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`.
- Fresh-workspace verification script: 109 checks pass (counts, hashes, receipts, host isolation, accepted workspace unchanged).

## Step 5-7 details

- Step 5: validate output has `startup ok (Ready)` (resolved rows 268, map rows 268); selfcheck output has `SELF-CHECK: all sections opened` with no `FAIL` line.
- Step 6 fixed-name metrics (ms): `load.workspace_open` 5994, `load.inventory_load` 1483, `load.all_files_first_page` 1550, `load.all_files_page_change` 4, `load.area_3d` 4681, `load.export` 66, `load.export_verify` 8. Window metrics `load.window_cold_start`, `load.model_preview_first_frame`, `load.texture_page` printed `not measured: needs window`; this is not a pass.
- Step 7 MovieBatch: exit 0; `movie rows 6`; `mp4 files written: 6 of 6`; `movies proved 6; refused or unverified 0; rows 6`; `staging leftovers: 0 item(s)`. The exe also writes `movies-census.json`. Six MP4 files match the reference sizes and SHA-256:

| File | Bytes | SHA-256 |
|---|---:|---|
| `TD_nouhin_DS_form.mp4` | 6,219,395 | `07186ADACFA06E90C54B57D4B8B112DA1E62C11088E5E4323B1F39485DB5A24E` |
| `to_be_conteinued_A.mp4` | 289,084 | `863C0B2DC9AAE0B1F96AB1A933503DAE8017FA0294FB4CEA529D000A191C4307` |
| `to_be_conteinued_B.mp4` | 122,713 | `A29B152543F83F1017BD75213F9A024F7AA14C05137DCC8FD51C938B87337ED1` |
| `xenlon_DR_henshu_DS.mp4` | 10,363,882 | `98D15BDDE1210A25535B55E22513901DAB06A49A55C72BE9E106776DF068A57C` |
| `xenlon_OP_A.mp4` | 7,572,727 | `7C57734762FBE5ED1CCEC454FECD918F1691E85CDFEBE66D9A750B8439E4595D` |
| `xenlon_OP_B.mp4` | 6,516,215 | `0E59DA78E191FFD0689EF5FBFA2FDEA283EE197E5984D390492208178DC9C888` |

- MoviePlay (`TD_nouhin_DS_form.mods`): exit 0; declared frames 1196; frames shown 1196; declared rate 12 fps; play seconds 102.459; wall 106,445 ms; `player.png` 6,017 B. Not near 6 s.

## Map association on the clean-room workspace

Probe log `C:\Users\johnn\Desktop\v1-acceptance\qa-agent4-2026-12-16\probe-map-links-4aeaaaf-cleanroom.log`: 11/11 checks pass.

- Manifest: 669 3D map areas, 661 supported, 8 blocked.
- Direct `minimap.gp2` `.bmmp` loader references mention 417 manifest areas (414 supported, 3 blocked).
- **Count reconciliation (master question):** the selector code also treats the world special `O00M0001` as the fixed pair `O00a` and `O00b` (both supported, both manifest areas), although no `.bmmp` loader reference mentions them. Adding these two gives the effective selector count **419 linked / 250 unlinked (245 supported, 5 blocked)**, with linked blocked `D17M04,F21,H07`. The release records' 419/250 is the effective selector count; the extra two linked supported areas are `O00a` and `O00b`.
- Cases: `C01M0001` gives 10 choices `C01,C01M03..C01M12` (all supported); `C01M1401` auto-selects `C01M14` (group `C01M1400`, one supported target); `O00M0001` offers `O00a,O00b`; `D17M0401` maps only to blocked `D17M04` (`Missing BMBL shared texture bank: D1704T1`); `F21M0001` maps only to blocked `F21` (`Missing BMBL shared texture bank: F201M00T1`).

## Everything suite and ROM-free gate

- `Test-DqixUniversalInventoryReal.ps1 -RomPath <rom> -Inventory <normalized fresh inventory> -Workspace <fresh build> -Receipt <receipt>`: exit 0; 50 checks, 0 failed; VSL_structural 104031/104031; VSL_reslice 104031/104031, 0 errors; tdata parsed 5, children 85.
- Local ROM-free gate on canonical head `a2a8f91` (docs-only over `4aeaaaf`): PASS all 139 readiness suites, 0 failures, 14 skip reports from 13 suites, exit 0; 18:12-18:27, total 933,337 ms under the concurrent clean-room preparation. Log `C:\Users\johnn\Desktop\v1-acceptance\qa-agent4-2026-12-16\gate-a2a8f91.log`. Skips are not passes. No real-ROM data is used by the gate.
- CI pipeline `3204991739` on `4aeaaaf`: all five automatic jobs success; test gate 665.913 s, same 139-suite / 14-skip result.

## Step 8: needs a GUI look from Jay

Run the exe with `-Workspace C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-16-agent4\ws` (or the 4aeaaaf exe on the intended workspace) and observe: (1) window opens with no picker/error; (2) All Files 104,031 rows / 209 pages and hex bytes; (3) search/filter; (4) unknown/refused status and details; (5) extract one file and compare SHA-256; (6) Movies six rows, play TD about 100 s with correct colours and pause/stop; (7) Fit/Fill/1:1, splitter persistence, Export selector `256x192` and `768x576`; (8) close normally with no error dialog.

Also still only on `178ddad67bda`: the 13-step GUI checklist. See [v1-acceptance-ledger-2026-12-16-agent4.md](../workbench/v1-acceptance-ledger-2026-12-16-agent4.md) for the per-capability status and exe table.

## Isolation and integrity

Exe and ROM hashes match steps 1-2. Accepted workspace checkpoint `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json` is still 4,465 B, SHA-256 `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483`. No `UNPACKED`, `TEXTURE_EXPORT`, `VIEWER_USER_DATA`, `Diagnostics` or `Staging` folder exists beside the exe in `C:\ci\artifacts`. All outputs are under the fresh root. No `DQIXAssetExplorer` process remains. No ROM-derived asset is committed.

## Defects

No product defect was found in the automated clean-room steps. One stale doc wording remains in the clean-room procedure: its inputs still name exe `915b7ac8ee0d`; this run used `4aeaaaf46111` and the counts above. Step 8 is NOT TESTED, not a pass.
