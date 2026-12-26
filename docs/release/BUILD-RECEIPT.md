# Build receipt, canonical head

One receipt per canonical head. Older figures keep their own commit.

## Latest artifact head `0a822d4863bc03797924ee70a099331ec4aac07b`, 2026-12-26

| Field | Value |
|---|---|
| Date | 2026-12-26 |
| Branch | `release/v1.0-integration` (canonical) |
| Source/artifact commit | `0a822d4863bc03797924ee70a099331ec4aac07b` (`--no-ff` merge of Agent 3 `work/v1-viewer-completion` tip `f56031b1f98c39dbd06f7e9f44f4a62a26dd09f6` onto `24d3836a32429821348d6499b99064e94a3bf9d2`; includes Agent 2 coverage-completion merge `2332f3e`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-0a822d4863bc.exe` |
| Size | 301,228,886 bytes |
| SHA-256 | `9b63231e488b972863d429aed6715eca150555eb5468eb52203ac124fb2600a3` |
| VersionReport | `0.8.0+0a822d4863bc.0a822d4863bc03797924ee70a099331ec4aac07b` |
| `-Version` output | `DQIX Asset Explorer 0.8.0+0a822d4863bc.0a822d4863bc03797924ee70a099331ec4aac07b`; `path: C:\Users\johnn\Desktop\dqix-wt\v1-viewer-defects\dist\DQIXAssetExplorer.exe`; `sha256: 9b63231e488b972863d429aed6715eca150555eb5468eb52203ac124fb2600a3`; exit 0 |
| Built by | Local package build on the normal-DPI host: `ci/Run-DqixPipeline.ps1 -Stage package` (publish + verify, 8 checks PASS) then `ci/Save-DqixArtifact.ps1`; `dist/artifact.json` schema 1, commit `0a822d4863bc03797924ee70a099331ec4aac07b`, .NET SDK `10.0.405`, `BuiltAtUtc` 2026-12-26T02:37Z. Pipeline `3248487183` manual job `package:portable` (19318589282) rebuilt the same commit and produced the same 301,228,886 bytes and SHA-256 |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with apicula and FFmpeg inside |
| Use | Current integrated exe. Not checked by hand; no clean-room run on this head; `accept:release` did not run; nothing is Certified |

### Pipeline `3248487183` of this head

| Job | Id | Duration | Result |
|---|---|---|---|
| `smoke:runner` | `19318589278` | 30.09 s | success |
| `validate:repository` | `19318589279` | 49.10 s | success |
| `build:desktop` | `19318589280` | 58.39 s | success |
| `test:rom-free-gate` | `19318589281` | 941.40 s | success; PASS all 151 suites, 15 skip reports from 12 suites, exit 0; coverage ledger verifier PASS |
| `package:portable` | `19318589282` | 207.53 s | success (manual, played); `SAVE ARTIFACT: PASS`, bytes 301,228,886, SHA-256 `9b63231e...600a3` |
| `build:linux-portable` | `19318589283` | 31.90 s | failed, `allow_failure: true` (optional): FFmpeg archive download is 9 bytes, pin is 179,597,070 |
| `accept:release` | not run | - | manual tag-only human gate |

## Previous artifact head `6b50b5e5dd60d687708e80c563ddc3388cb367f8`, 2026-12-15

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Source/artifact commit | `6b50b5e5dd60d687708e80c563ddc3388cb367f8` (merge of `a2/map-links-2026-12-16` at `ba58aba` into `a454013`, which merges `v1/05-allfiles-batch-fixes` at `4549dcb` [code `b1e70ab`] and `qa/v1-acceptance-2026-12-16` at `92849d9`; on top of `4aeaaaf`; includes the clean-room report/ledger, desktop All Files/batch fixes and 31 `.dat` map-code links) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe` |
| Size | 299,869,014 bytes |
| SHA-256 | `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76` |
| VersionReport | `1.0.0+6b50b5e5dd60.6b50b5e5dd60d687708e80c563ddc3388cb367f8` |
| `-Version` output | `DQIX Asset Explorer 1.0.0+6b50b5e5dd60.6b50b5e5dd60d687708e80c563ddc3388cb367f8`; `path: C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`; `sha256: 009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`; exit 0 |
| Built by | job `19020415628` `package:portable`, pipeline `3205338495`, on the Windows runner `dqix-windows-jay-pc`; `dist/artifact.json` says commit `6b50b5e5dd60d687708e80c563ddc3388cb367f8`, `BuiltAtUtc` `2026-12-16T02:24:21Z`, .NET SDK `10.0.405`, schema 1 |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with apicula and FFmpeg inside |
| Use | Current integrated exe. Jay manually ran this exact file on his own PC on 2026-12-15 19:52 (America/Denver) and reported "it works correctly", then confirmed "yes" that he checked all four items: (1) All Files shows the missing-inventory message and the "Build inventory..." button on a workspace with no inventory; (2) batch extract shows a progress bar and Cancel works; (3) the 31 new `.dat` map links show in the 2D to 3D map selector; (4) all 13 steps of the GUI acceptance checklist pass on this build. Scope: those four items only. Headless clean-room run on this exe (fresh root `cleanroom-6b50b5e-2026-12-15`): steps 0-7 and 9 pass; step 8 (on-screen) is NOT TESTED. Nothing is Certified; `accept:release` did not run |
| Later record | Records commits after `6b50b5e` change docs or tests only; executable code is the same as `6b50b5e`, and the exe commit string stays `6b50b5e` |

### Release tag identity decision, 2026-12-16

Jay's decision, word for word: "tag maps to the build I already checked".

- The release tag (not created yet) will point at canonical head `69a9549a91cfedb4e297d36eb94a8aee6f6036d1`, or a later docs-only head with the same product code as `6b50b5e5dd60`.
- The build Jay manually accepted is `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`, 299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, source `6b50b5e5dd60d687708e80c563ddc3388cb367f8`.
- Canonical head `69a9549` is `6b50b5e` plus docs-only commits (`cb185b7`, `8a8c964`, merge `69a9549`); no code file changed.
- Pipeline `3205438347` on `69a9549` packed `C:\ci\artifacts\DQIXAssetExplorer-69a9549a91cf.exe`, 299,869,014 bytes, SHA-256 `ede5cc538048ab7636298b99fdb208e3366fb3250e709f4725783e7eafebe022`. It has the same size and product code as the accepted exe and differs only by the embedded commit name (`69a9549a91cf` instead of `6b50b5e5dd60`). Jay did not check the `69a9549a91cf` exe by hand; his acceptance stays on the `6b50b5e5dd60` exe.
- All automatic jobs of pipeline `3205438347` passed: `docs:check` 11.795 s (`19021122530`), `smoke:runner` 9.443 s (`19021122531`), `validate:repository` 16.725 s (`19021122532`), `build:desktop` 27.494 s (`19021122533`), `test:rom-free-gate` 447.555 s (`19021122534`), `package:portable` 91.453 s (`19021122535`). `accept:release` not run; nothing Certified.

### Pipeline `3205338495` of this head

| Job | Id | Duration | Result |
|---|---|---|---|
| `docs:check` | `19020415623` | 13.194 s | success |
| `smoke:runner` | `19020415624` | 11.559 s | success |
| `validate:repository` | `19020415625` | 22.284 s | success |
| `build:desktop` | `19020415626` | 36.410 s | success |
| `test:rom-free-gate` | `19020415627` | 525.625 s | success; PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; gate metric total 510,546 ms; `GATE-END|2026-12-15T19:22:47.7776593-07:00|510546|JAY`; gate summary records commit `6b50b5e5dd60...`; writes/verifies `dist/gate-junit.xml` and uploads it as the JUnit report |
| `package:portable` | `19020415628` | 92.513 s | success; `dist/artifact.json` records commit `6b50b5e5dd60...`, size 299,869,014, SHA-256 `009f95a5...7c76` |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

### Map selector and acceptance on this head

- `ba58aba` (`Add .dat map-code loader links to minimap associations`) is merged at `6b50b5e`. It adds `.dat` map-code loader links (`0x68` -> `<code>.bmmp`; maplist9 `0x67` map ID in `.bmmp` `0x6B`/`0x6C` list), adding 31 proven links: coverage is 450 of 669 3D maps linked and 219 unlinked. Tests updated: `Test-DqixAreaModelManifest.ps1` pins 31 evidence rows and `Test-DqixMapAreaNavigation.ps1`; both passed in the gate.
- Owner acceptance, 2026-12-15 19:52 (America/Denver): Jay ran `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe` himself on his own PC (SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, source `6b50b5e5dd60d687708e80c563ddc3388cb367f8`, canonical at `cb185b7d3004d3d3ea30b6132d3a99c8ba9b2615`). His words: "it works correctly", then "yes" when asked if he checked all four items: the missing-inventory message and "Build inventory..." button on a workspace with no inventory; batch extract progress bar and working Cancel; the 31 new `.dat` map links in the 2D to 3D map selector; and all 13 steps of the GUI acceptance checklist. This covers the map selector on `6b50b5e5dd60` including the 31 new links (Jay earlier passed the selector on `4aeaaaf46111` with "Working perfectly!").
- `4549dcb` (`b1e70ab`) contains desktop All Files/batch fixes: missing-inventory message names workspace and expected file; `Build inventory...` offered when the ROM is set; batch extraction runs off the UI thread with progress and cancel; fixed PowerShell `$cacheDirectory` overwriting `$CacheDirectory` in `Initialize-DqixViewerStartup.ps1`. Worker headless checks passed (`Test-DqixAllFilesPage.ps1` 160 checks, `Test-DqixViewerStartup.ps1` 59 checks, helper drift 5 pairs/18 checks), and the merged CI gate passed. Jay's 2026-12-15 19:52 manual check confirmed the missing-inventory message and button and the batch progress bar and Cancel on this build; it does not report that he clicked "Build inventory..." to build an inventory.
- `92849d9` records the first clean room on the previous `4aeaaaf46111` exe (fresh root `cleanroom-2026-12-16-agent4`, headless steps 0-7 and 9 PASS, step 8 NOT TESTED) and the acceptance ledger.
- New headless clean room on `6b50b5e5dd60` from fresh root `cleanroom-6b50b5e-2026-12-15`: preparation exit 0, 2,409,247 ms, 12 executed stages, 16,026 assets / 21,042 occurrences, 104,031 inventory entries, 0 missing-tool rows; validate/selfcheck exit 0; PerformanceProbe exit 0; MovieBatch 6 of 6 reference hashes; MoviePlay 1196 frames in 102.575 s; AllFilesPage real 162 checks; map probe 17/17 (450 linked / 219 unlinked, 31 new `.dat` links); everything suite 50 checks; isolation 15/15; step 8 NOT TESTED. See [clean-room-6b50b5e-2026-12-15.md](clean-room-6b50b5e-2026-12-15.md).

### Verification on this head

| Check | Result |
|---|---|
| Local artifact check | `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe` exists, 299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, ProductVersion `1.0.0+6b50b5e5dd60.6b50b5e5dd60d687708e80c563ddc3388cb367f8`; `-Version` exited 0 with the output above |
| Pipeline artifact metadata | `C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json` matches the copied exe: commit `6b50b5e5dd60d687708e80c563ddc3388cb367f8`, 299,869,014 bytes, SHA-256 and VersionReport agree; schema 1, `BuiltAtUtc` `2026-12-16T02:24:21Z`, SDK `10.0.405` |
| Gate evidence | Runner log records `docs:check`, `smoke:runner`, `validate:repository`, `build:desktop`, `test:rom-free-gate` and `package:portable` success with the durations above; gate log `C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-49df5c4e42904919adf86dc2a47af967.log` and `dist\gate-summary.txt` record PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0, commit `6b50b5e5dd60...`, total 510,546 ms on `JAY` |
| Test registry | `Test-DqixTestRegistry.ps1` ran in the gate and passed on this head |
| Fresh preparation (inherited proof) | `Test-DqixFreshPreparationCounts.ps1` passed on the `e0faa896b350` exe (same preparation code): 16,026 assets / 21,042 occurrences, 21,171 candidates / 12,520 review / 21,127 images, 0 missing-tool rows, pinned apicula SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`; clean-room fresh-root preparation on `4aeaaaf46111` and `6b50b5e5dd60` also passed headlessly (on `6b50b5e`: 2,409,247 ms, 16,026 / 21,042, 104,031 inventory entries, 0 missing-tool rows) |
| Clean-room run | Fresh root `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-6b50b5e-2026-12-15`: headless steps 0-7 and 9 PASS, step 8 NOT TESTED; 12 executed stages, 2,409,247 ms (40.15 min), 16,026 assets / 21,042 occurrences, 104,031 inventory entries, normalized inventory SHA-256 `7087e312...d4802`; validate/selfcheck exit 0; PerformanceProbe exit 0; MovieBatch 6 of 6 reference hashes; MoviePlay 1196 frames in 102.575 s; AllFilesPage real 162 checks; map probe 17/17; everything suite 50 checks; isolation 15/15. Earlier clean-room run on `4aeaaaf46111` (`cleanroom-2026-12-16-agent4`) also passed headless steps 0-7 and 9, step 8 NOT TESTED; see [clean-room-6b50b5e-2026-12-15.md](clean-room-6b50b5e-2026-12-15.md) and [clean-room-2026-12-16.md](clean-room-2026-12-16.md) |

### What this file is not proved to do

- The manual check on `6b50b5e5dd60` covers only the four items Jay confirmed: the missing-inventory message and "Build inventory..." button, the batch extract progress bar and Cancel, the 31 new `.dat` map links in the map selector, and the 13-step GUI checklist. It is not the manual `accept:release` gate, so nothing is Certified.
- The clean room ran headlessly on this exe (steps 0-7 and 9 pass); step 8 (on-screen) on the fresh `6b50b5e` clean-room workspace is NOT TESTED (and remains NOT TESTED on the earlier `4aeaaaf46111` workspace). Jay's 13-step checklist pass on `6b50b5e5dd60` on his own PC does not close clean-room step 8 on the fresh clean-room workspace.
- The report does not say that Jay clicked "Build inventory..." to build an inventory; it confirms the message and button show. Headless checks cover the offer and the worker extraction; a visual look remains only if Jay wants another pass.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder compared.
- `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL was absent; skipped is not passed.
- `build:linux-portable` (manual optional) has no result on this pipeline; `accept:release` did not run.

## Previous artifact head `4aeaaaf4611172e74b819e1c00d21f970e151869`, 2026-12-15

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Source/artifact commit | `4aeaaaf4611172e74b819e1c00d21f970e151869` (merge of `fix/map-area-3d-selector` at `a77e3a3bbd4501e878e452e1c3242ddc509c4ded` into `b85b3f04f05f135cf11bb9d2c7320c9b73b8cdae`; contains F1 fix `ceefbbd`/`e0faa89` and the loader-linked 3D map selector) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe` |
| Size | 299,844,438 bytes |
| SHA-256 | `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e` |
| VersionReport | `1.0.0+4aeaaaf46111.4aeaaaf4611172e74b819e1c00d21f970e151869` |
| `-Version` output | `DQIX Asset Explorer 1.0.0+4aeaaaf46111.4aeaaaf4611172e74b819e1c00d21f970e151869`; `path: C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe`; `sha256: 63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e`; exit 0 |
| Built by | job `19017892042` `package:portable`, pipeline `3204991739`, on the Windows runner `dqix-windows-jay-pc`; `dist/artifact.json` says commit `4aeaaaf4611172e74b819e1c00d21f970e151869`, `BuiltAtUtc` `2026-12-16T00:17:09Z`, .NET SDK `10.0.405`, schema 1 |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with apicula and FFmpeg inside |
| Use | Current integrated exe. Jay manually passed the map selector on this exact file: "Working perfectly!". The 13-step GUI checklist was passed on `178ddad67bda`, not yet on this file. Clean room on this exact exe ran once from a fresh root on 2026-12-16: headless steps 0-7 and 9 passed; step 8 (on-screen) is NOT TESTED; see [clean-room-2026-12-16.md](clean-room-2026-12-16.md) |
| Next artifact | `6b50b5e5dd60` adds desktop All Files/batch fixes and 31 `.dat` map-code links on top of `4aeaaaf`; clean-room headless pass and map-selector manual acceptance belong to `4aeaaaf46111` only |

### Pipeline `3204991739` of this head

| Job | Id | Duration | Result |
|---|---|---|---|
| `docs:check` | not scheduled | - | this merge changes no `docs/**/*` or `*.md` file, so the job rule does not add it; local `ci/Run-DqixPipeline.ps1 -Stage docs` passed on the records commit |
| `smoke:runner` | `19017892038` | 16.761 s | success |
| `validate:repository` | `19017892039` | 32.545 s | success |
| `build:desktop` | `19017892040` | 49.241 s | success |
| `test:rom-free-gate` | `19017892041` | 665.913 s | success; PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; gate metric total 644,959 ms; `GATE-END|2026-12-15T17:14:43.6336389-07:00|644959|JAY`; writes/verifies `dist/gate-junit.xml` and uploads it as the JUnit report |
| `package:portable` | `19017892042` | 145.886 s | success; `dist/artifact.json` records commit `4aeaaaf46111...`, size 299,844,438, SHA-256 `63c0f0d6...325e` |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

### Map selector and acceptance on this head

- `a77e3a3` (`Filter the 3D map selector to loader-linked areas per 2D map`) is merged at `4aeaaaf`. `DqixAreaScenes.cs` and `DqixTextureViewer.cs` read the `minimap.gp2` `.bmmp` loader scripts for the 2D-to-3D association (opcodes `0x66`, `0x6E` and `0x70`), keep only linked 3D maps in the selector, auto-select a single supported match and ask the user to choose when several exist. Tests updated: `Test-DqixMapAreaNavigation.ps1`, `Test-DqixAreaModelManifest.ps1`, `Test-DqixMapAreaAutoSelectReal.ps1` and `tests/workbench/helper-port-drift.json`.
- Loader-based map coverage: 419 of 669 3D maps have a 2D map; 250 do not (245 supported, 5 blocked). Direct `.bmmp` loader references cover 417 manifest areas; the selector also includes the world special fixed pair `O00a`/`O00b` (via `O00M0001`), giving the effective 419 linked.
- Owner acceptance, 2026-12-15: Jay manually passed the map selector on the exact `4aeaaaf46111` exe by name and SHA-256, with the words "Working perfectly!". This covers the map selector only. It is not a pass of the 13-step GUI checklist on this exe; that checklist was passed on `178ddad67bda`.
- The F1 apicula fix (`ceefbbd`, merged `e0faa89`) is included and was proved headlessly on the real ROM with the `e0faa896b350` exe: 16,026 assets, 21,042 occurrences, 0 missing-tool rows, 12 executed stages, pinned apicula in `Runtime\tools`. Clean room on this exact `4aeaaaf46111` exe ran once from fresh root `cleanroom-2026-12-16-agent4` on 2026-12-16: headless steps 0-7 and 9 passed; step 8 (on-screen) is NOT TESTED. See [clean-room-2026-12-16.md](clean-room-2026-12-16.md).

### Verification on this head

| Check | Result |
|---|---|
| Local artifact check | `C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe` exists, 299,844,438 bytes, SHA-256 `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e`, ProductVersion `1.0.0+4aeaaaf46111.4aeaaaf4611172e74b819e1c00d21f970e151869`; `-Version` exited 0 with the output above |
| Pipeline artifact metadata | `C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json` matches the copied exe: commit `4aeaaaf4611172e74b819e1c00d21f970e151869`, 299,844,438 bytes, SHA-256 and VersionReport agree; schema 1 |
| Gate evidence | Runner log records `smoke:runner`, `validate:repository`, `build:desktop`, `test:rom-free-gate` and `package:portable` success with the durations above; gate log `C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-09d2fbec9d1640e6b52a0e7a5b32a296.log` and `dist\gate-summary.txt` record PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0, commit `4aeaaaf46111...`, total 644,959 ms on `JAY` |
| Test registry | `Test-DqixTestRegistry.ps1` ran in the gate and passed on this head |
| Fresh preparation (inherited proof) | `Test-DqixFreshPreparationCounts.ps1` passed on the `e0faa896b350` exe (same preparation code): 16,026 assets / 21,042 occurrences, 21,171 candidates / 12,520 review / 21,127 images, 0 missing-tool rows, pinned apicula SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8` |
| Clean-room run on this exe | Fresh root `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-16-agent4`: preparation exit 0, 3,304,893 ms (55.08 min), `Complete: True`, 12 executed stages, no recovery/INCOMPLETE; fresh checkpoint 4,517 B SHA-256 `588e9b18...451e` validated with 16,026 assets / 21,042 occurrences; fresh inventory 104,031 entries (raw 71,842,769 B SHA-256 `26fd9a0c...d96`, path-normalized 71,842,743 B SHA-256 `7087e312...d4802` canonical); review 12,520 rows, 0 missing-tool; pinned apicula present; 109 fresh-workspace checks pass. Validate/selfcheck exit 0; PerformanceProbe exit 0; MovieBatch 6 of 6 with reference hashes, 0 staging leftovers; MoviePlay exit 0, 1196 frames at 12 fps, 102.459 s; isolation pass (exe/ROM/accepted checkpoint unchanged; no forbidden folders beside exe; no process left). Step 8 on-screen NOT TESTED. See [clean-room-2026-12-16.md](clean-room-2026-12-16.md) |
| Everything suite on fresh inventory | `Test-DqixUniversalInventoryReal.ps1 -RomPath <rom> -Inventory <normalized fresh inventory> -Workspace <fresh build> -Receipt <receipt>`: exit 0, 50 checks, 0 failed; VSL_structural 104031/104031, VSL_reslice 104031/104031, 0 errors; tdata parsed 5 with 85 child rows |
| Map association probe | 11/11 checks on the clean-room workspace: 669 areas (661 supported, 8 blocked); effective 419 linked / 250 unlinked (245 supported, 5 blocked); linked blocked `D17M04,F21,H07`; `C01M0001` 10 choices, `C01M1401` auto `C01M14`, `O00M0001` -> `O00a,O00b`, `D17M0401` blocked `D17M04` (`Missing BMBL shared texture bank: D1704T1`), `F21M0001` blocked `F21` (`Missing BMBL shared texture bank: F201M00T1`) |
| Local ROM-free gate on canonical successor `a2a8f91` | PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; 933,337 ms (2026-12-15 18:12-18:27 local) under the concurrent clean-room preparation; log `C:\Users\johnn\Desktop\v1-acceptance\qa-agent4-2026-12-16\gate-a2a8f91.log` |

### What this file is not proved to do

- No owner pass of the 13-step GUI checklist is recorded on the `4aeaaaf` exe. Jay passed that checklist on `178ddad67bda`, and separately passed the map selector on `4aeaaaf` with "Working perfectly!". Clean-room step 8 also still needs a GUI look from Jay; see [v1-acceptance-ledger-2026-12-16-agent4.md](../workbench/v1-acceptance-ledger-2026-12-16-agent4.md).
- Clean room headless steps 0-7 and 9 passed on `4aeaaaf46111`; step 8 (on-screen) is NOT TESTED, so full clean-room acceptance is not complete. `build:linux-portable` and `accept:release` did not run.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder compared.
- Direct GitLab web UI test-case count and the uploaded JUnit file were not fetched without an API token; CI job success and the gate log/summary are the available evidence.

## Previous artifact head `e0faa896b350ce87a3aece02ceb1c2d694ceb0d4`, 2026-12-15

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Source/artifact commit | `e0faa896b350ce87a3aece02ceb1c2d694ceb0d4` (merge of `fix/bundled-apicula-toolpath` at `ceefbbd931a560fa2549b1aea54ad787c68ddd75` into `f902aef6685da9b6931f0ab587b10154a5a35fe4`; fixes finding F1) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-e0faa896b350.exe` |
| Size | 299,832,150 bytes |
| SHA-256 | `9ae4d9ef48136d824063d38f3d7257daccc137536905fbcb6f1651fc0fbad3a9` |
| VersionReport | `1.0.0+e0faa896b350.e0faa896b350ce87a3aece02ceb1c2d694ceb0d4` |
| `-Version` output | `DQIX Asset Explorer 1.0.0+e0faa896b350.e0faa896b350ce87a3aece02ceb1c2d694ceb0d4`; `path: C:\ci\artifacts\DQIXAssetExplorer-e0faa896b350.exe`; `sha256: 9ae4d9ef48136d824063d38f3d7257daccc137536905fbcb6f1651fc0fbad3a9`; exit 0 |
| Built by | job `19013744753` `package:portable`, pipeline `3204467050`, on the Windows runner `dqix-windows-jay-pc`; `dist/artifact.json` says commit `e0faa896b350ce87a3aece02ceb1c2d694ceb0d4`, `BuiltAtUtc` `2026-12-15T21:59:32Z`, .NET SDK `10.0.405`, schema 1 |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with apicula and FFmpeg inside |
| Use | Supersedes `178ddad67bda` for fresh preparation. Jay passed the 13-step GUI checklist on `178ddad67bda`; the UI code here is the same, but fresh preparation now shows the restored Nitro textures and the full 16,026 / 21,042 counts, so a checklist re-run on this exact file is recommended before calling it Manually Accepted |
| Later record | A later records commit adds this receipt and corrects only the new check script's exit-code capture; executable code is the same as `e0faa89`, and the exe commit string stays `e0faa89` |

### Pipeline `3204467050` of this head

| Job | Id | Duration | Result |
|---|---|---|---|
| `docs:check` | not scheduled | - | this merge changes no `docs/**/*` or `*.md` file, so the job rule does not add it; local `ci/Run-DqixPipeline.ps1 -Stage docs` passed on the final records commit |
| `smoke:runner` | `19013744749` | 42.570 s | success |
| `validate:repository` | `19013744750` | 66.711 s | success |
| `build:desktop` | `19013744751` | 49.476 s | success |
| `test:rom-free-gate` | `19013744752` | 1557.213 s | success; PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; gate metric total 1,517,153 ms; `GATE-END|2026-12-15T14:55:22.8273482-07:00|1517153|JAY`; writes/verifies `dist/gate-junit.xml` and uploads it as the JUnit report. The longer duration is measured under two concurrent headless real-ROM preparations on the same PC |
| `package:portable` | `19013744753` | 269.719 s | success; `dist/artifact.json` records commit `e0faa896b350...`, size 299,832,150, SHA-256 `9ae4d9ef...d3a9` |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

### F1 fix and checks on this head

- **Cause:** `CandidateNitro.ReadInfoBatch` in `src/DqixDesktop/Preparation/CandidateNitro.cs` looked for `apicula.exe` at `sourceRoot\apicula-latest-windows\apicula.exe`. A single-file release exe has source root `C:\ci\artifacts\` with no apicula beside it, so it never used the verified copy that automatic preparation extracts into `<workspace>\Runtime\tools\apicula-latest-windows\apicula.exe`. The `178ddad` fresh run (reproduced on the real ROM at `C:\Users\johnn\Desktop\v1-acceptance\a1-apicula-2026-12-15\repro-178ddad.log`, exit 0, `Complete: True`) ended at 9,505 assets / 11,821 occurrences, 11,879 candidate rows / 16,681 review rows / 11,879 images, and 5,111 review rows saying `The Nitro metadata tool could not be started`. Its 2D summary matched the accepted workspace exactly (77,359 inputs, 79,365 files, 11,326 PNGs, 0 failed, 77,765 unresolved), the area model manifest totals matched, and the inventory was the same 104,031 entries / 8,191 parsed containers. The count gap has one cause: the missing Nitro half.
- **Fix:** resolve apicula with `DqixRuntimeLayout.FindConverter(DqixRuntimeLayout.Workspace, sourceRoot)`, then with the build folder's `Runtime\tools`, and verify the found file against the pinned SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`; the existing missing-tool text is unchanged. `DqixDesktop.csproj` now embeds apicula unconditionally and stops the build when the pinned binary is missing. The allowed bundled-helper list and checksum rule are unchanged: apicula and ffmpeg only.
- **Check:** new `Test-DqixFreshPreparationCounts.ps1` runs the shipped exe headlessly with `-Prepare <rom> -Workspace <root>\ws -NoOpen` into a new root and fails unless exit is 0, `Complete: True`, 12 `executed` stage receipts, no `INCOMPLETE.txt`, checkpoint `Status: validated` and `ArtifactValidated: true` with exactly 16,026 `CanonicalAssets` and 21,042 `Occurrences`, pinned apicula in `<ws>\Runtime\tools`, and zero missing-tool rows in `TEXTURE_CONTEXT\review.csv`. `Test-DqixCleanRoom.ps1` now also rejects any count other than 16,026 / 21,042 and any missing-tool review row. Both scripts are registered `fresh-rom`, `Gate: false`.
- **Fresh real-ROM result:** the `e0faa896b350` exe prepared a new workspace from the real ROM with `Complete: True`, 12 executed stages (extraction 142.6 s, fonts 39.6 s, symbols 33.2 s, textures 1722.6 s, 2d 482.2 s, maps 3.9 s, candidates 619.7 s, context 3.8 s, metadata 24.1 s, library 582.7 s, checkpoint 278.5 s, inventory 24.2 s; 3,983.1 s total under concurrent load). Result: 16,026 assets, 21,042 occurrences, 16,026 verified copies, 21,171 candidate rows, 12,520 review rows, 21,127 candidate images, zero missing-tool rows, pinned apicula in `Runtime\tools`, and 104,031 inventory entries / 8,191 parsed containers. `Test-DqixFreshPreparationCounts.ps1` passed all its checks on a second fresh root.

### Verification on this head

| Check | Result |
|---|---|
| Local artifact check | `C:\ci\artifacts\DQIXAssetExplorer-e0faa896b350.exe` exists, 299,832,150 bytes, SHA-256 `9ae4d9ef48136d824063d38f3d7257daccc137536905fbcb6f1651fc0fbad3a9`, ProductVersion `1.0.0+e0faa896b350.e0faa896b350ce87a3aece02ceb1c2d694ceb0d4`; `-Version` exited 0 with the output above |
| Pipeline artifact metadata | `C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json` matches the copied exe: commit `e0faa896b350ce87a3aece02ceb1c2d694ceb0d4`, 299,832,150 bytes, SHA-256 and VersionReport agree; schema 1 |
| Gate evidence | Runner log records all five automatic jobs success with the durations above; gate log `C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-66ba00d5bc184c98a0f46fb011180190.log` and `dist\gate-summary.txt` record PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0, commit `e0faa896b350...`, total 1,517,153 ms on `JAY`. `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL was absent; skipped is not passed |
| Test registry | PASS: 2,973 registry checks (257 scripts, 11 drivers, 139 gate suites, 5 unverified) before the merge; the gate re-ran `Test-DqixTestRegistry.ps1` and passed on this head |
| Real-ROM fresh check | `Test-DqixFreshPreparationCounts.ps1` passed on a new root with `C:\ci\artifacts\DQIXAssetExplorer-e0faa896b350.exe`; checkpoint `Status: validated`, `ArtifactValidated: true`, `CanonicalAssets: 16026`, `Occurrences: 21042`; 21,171 candidates / 12,520 review / 21,127 images; 0 missing-tool review rows; extracted apicula SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`. Old `178ddad` reproduction and new workspace are under `C:\Users\johnn\Desktop\v1-acceptance\a1-apicula-2026-12-15\`; accepted workspace was not modified |

### What this file is not proved to do

- No owner screen check is recorded on the `e0faa89` exe. Jay passed the 13-step GUI checklist on `178ddad67bda`; UI code did not change, but fresh preparation output changes visibly (restored Nitro textures and full counts), so the checklist should be re-run on this exact file before Manual Acceptance.
- The clean-room gate was not run on this head. It needs Jay's authorization. `Test-DqixFreshPreparationCounts.ps1` was run without a visible window; no GUI was opened.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder compared.
- `build:linux-portable` (manual optional) has no result on this pipeline; `accept:release` did not run.
- Direct GitLab web UI test-case count and the uploaded JUnit file were not fetched without an API token; CI job success and the local writer sample are the available evidence.
- Real-ROM preparation was verified headlessly; validation/self-check and GUI behavior on the fresh workspace were not run in this pass.

## Previous artifact head `178ddad67bdacfb606b1cbc426c2bbab4331a916`, 2026-12-15

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Source/artifact commit | `178ddad67bdacfb606b1cbc426c2bbab4331a916` (docs-only artifact records commit after `065fcf7`; tree includes contract wording fix `0181a13`, merge `c2a038a` of Agent 2 inventory reconciliation reports at `6dbd212`, workflow note `065fcf7`, and the first receipts record `178ddad`; executable code is the same as `44ad09b`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe` |
| Size | 299,832,150 bytes |
| SHA-256 | `5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab` |
| VersionReport | `1.0.0+178ddad67bda.178ddad67bdacfb606b1cbc426c2bbab4331a916` |
| `-Version` output | `DQIX Asset Explorer 1.0.0+178ddad67bda.178ddad67bdacfb606b1cbc426c2bbab4331a916`; `path: C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe`; `sha256: 5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab`; exit 0 |
| Built by | job `19010960499` `package:portable`, pipeline `3204123101`, on the Windows runner `dqix-windows-jay-pc`; `dist/artifact.json` says commit `178ddad67bdacfb606b1cbc426c2bbab4331a916`, `BuiltAtUtc` `2026-12-15T19:57:52Z`, .NET SDK `10.0.405`, schema 1 |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |
| Use | This is the exe for Jay's manual GUI checklist (`docs/workbench/gui-acceptance-2026-12-15.md`); Agent 1 did not open its GUI, so it is not Manually Accepted on this exact file |
| Later record | Any docs-only records commit after `178ddad` does not change this exe's code; the exe commit string stays `178ddad` |

### Pipeline `3204123101` of this head

| Job | Id | Duration | Result |
|---|---|---|---|
| `docs:check` | `19010960494` | 15.354 s | success |
| `smoke:runner` | `19010960495` | 12.180 s | success |
| `validate:repository` | `19010960496` | 19.433 s | success |
| `build:desktop` | `19010960497` | 23.734 s | success |
| `test:rom-free-gate` | `19010960498` | 503.185 s | success; PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; gate metric total 487,477 ms; `GATE-END 2026-12-15T12:56:19.4120654-07:00` on `JAY`; this job also writes/verifies `dist/gate-junit.xml` and uploads it as the GitLab JUnit report |
| `package:portable` | `19010960499` | 95.985 s | success; `dist/artifact.json` records commit `178ddad67bda...`, size 299,832,150, SHA-256 `5f3d348c...2eab` |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

### Verification on this head

| Check | Result |
|---|---|
| Local artifact check | `C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe` exists, 299,832,150 bytes, SHA-256 `5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab`, ProductVersion `1.0.0+178ddad67bda.178ddad67bdacfb606b1cbc426c2bbab4331a916`; `-Version` exited 0 with the output above |
| Pipeline artifact metadata | `C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json` matches the copied exe: commit `178ddad67bdacfb606b1cbc426c2bbab4331a916`, 299,832,150 bytes, SHA-256 and VersionReport agree; schema 1 |
| Gate evidence | Runner log records all six automatic jobs success with the durations above; gate log `C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-860117628b5245aa807ecd0bd833a2aa.log` and `dist\gate-summary.txt` record PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0, commit `178ddad67bda...`, total 487,477 ms on `JAY`. `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL was absent; skipped is not passed |
| JUnit report | The gate job succeeded after `Run-DqixPipeline` verified `dist/gate-junit.xml` exists; `.gitlab-ci.yml` uploads it as `reports.junit`. The XML file was not left in the build folder after the later package job/cleanup, and GitLab UI counts cannot be fetched without an API token; local `Write-JunitReport` sample check remains separate evidence |
| Real-ROM status | Agent 1 did not run real-ROM acceptance on this exe. Other agents' All Files acceptance, inventory reconciliation and QA reports are in `docs/workbench/`; the accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY` |

### What this file is not proved to do

- No owner screen or manual GUI check is recorded for the `178ddad` exe; Jay must run `docs/workbench/gui-acceptance-2026-12-15.md` himself. Agent 1 did not open its window.
- The clean-room gate was not run on this head. `Test-DqixCleanRoom.ps1` targets the retired PowerShell allowlist; draft procedures are in `STATUS.md` section 8 and the agent 4 workbench note.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder compared.
- `build:linux-portable` (manual optional) has no result on this pipeline; `accept:release` did not run.
- Direct GitLab web UI test-case count and the uploaded JUnit file were not fetched without an API token; CI job success and the local writer sample are the available evidence.
- Real-ROM verification of the inventory files or new receipt fields on a fresh workspace was not run by Agent 1.

## Previous artifact head `065fcf778aeccf1c2ec8441883ef6cf3e0b045b9`, 2026-12-15

Kept as history; the latest artifact is `e0faa896b350` above (`178ddad67bda` remains the previously accepted GUI-checklist exe).

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Source/artifact commit | `065fcf778aeccf1c2ec8441883ef6cf3e0b045b9` (docs-only contract wording fix `0181a13`, merge `c2a038a` of Agent 2 inventory reconciliation reports at `6dbd212`, and workflow note correction `065fcf7`; executable code is the same as `44ad09b`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-065fcf778aec.exe` |
| Size | 299,832,150 bytes |
| SHA-256 | `5ff2cbce983379d60e297c705b721debf8ad6be929e36381615da3df2fbd25df` |
| VersionReport | `1.0.0+065fcf778aec.065fcf778aeccf1c2ec8441883ef6cf3e0b045b9` |
| `-Version` output | `DQIX Asset Explorer 1.0.0+065fcf778aec.065fcf778aeccf1c2ec8441883ef6cf3e0b045b9`; `path: C:\ci\artifacts\DQIXAssetExplorer-065fcf778aec.exe`; `sha256: 5ff2cbce983379d60e297c705b721debf8ad6be929e36381615da3df2fbd25df`; exit 0 |
| Built by | job `19010481908` `package:portable`, pipeline `3204063774`, on the Windows runner `dqix-windows-jay-pc`; `dist/artifact.json` says commit `065fcf778aeccf1c2ec8441883ef6cf3e0b045b9`, `BuiltAtUtc` `2026-12-15T19:42:29Z`, .NET SDK `10.0.405`, schema 1 |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |
| Use | Superseded by `178ddad67bda` (Jay's GUI checklist pass) and then by `e0faa896b350` above; same executable code as `178ddad67bda` before the F1 fix |
| Later record | Superseded by the `e0faa896b350` artifact above; kept as history |

### Pipeline `3204063774` of this head

| Job | Id | Duration | Result |
|---|---|---|---|
| `docs:check` | `19010481903` | 15.098 s | success |
| `smoke:runner` | `19010481904` | 11.674 s | success |
| `validate:repository` | `19010481905` | 19.020 s | success |
| `build:desktop` | `19010481906` | 31.023 s | success |
| `test:rom-free-gate` | `19010481907` | 501.884 s | success; PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; gate metric total 485,936 ms; `GATE-END 2026-12-15T12:40:42.2496220-07:00` on `JAY`; this job also writes/verifies `dist/gate-junit.xml` and uploads it as the GitLab JUnit report |
| `package:portable` | `19010481908` | 108.042 s | success; `dist/artifact.json` records commit `065fcf778aec...`, size 299,832,150, SHA-256 `5ff2cbce...25df` |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

### Verification on this head

| Check | Result |
|---|---|
| Local artifact check | `C:\ci\artifacts\DQIXAssetExplorer-065fcf778aec.exe` exists, 299,832,150 bytes, SHA-256 `5ff2cbce983379d60e297c705b721debf8ad6be929e36381615da3df2fbd25df`, ProductVersion `1.0.0+065fcf778aec.065fcf778aeccf1c2ec8441883ef6cf3e0b045b9`; `-Version` exited 0 with the output above |
| Pipeline artifact metadata | `C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json` matches the copied exe: commit `065fcf778aeccf1c2ec8441883ef6cf3e0b045b9`, 299,832,150 bytes, SHA-256 and VersionReport agree; schema 1 |
| Gate evidence | Runner log records all six automatic jobs success with the durations above; gate log `C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-4f0880a17298450ba6ea11225c0c7ead.log` and `dist\gate-summary.txt` record PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0, commit `065fcf778aec...`, total 485,936 ms on `JAY`. `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL was absent; skipped is not passed |
| JUnit report | The gate job succeeded after `Run-DqixPipeline` verified `dist/gate-junit.xml` exists; `.gitlab-ci.yml` uploads it as `reports.junit`. The XML file was not left in the build folder after the later package job/cleanup, and GitLab UI counts cannot be fetched without an API token; local `Write-JunitReport` sample check remains separate evidence |
| Real-ROM status | Agent 1 did not run real-ROM acceptance on this exe. Other agents' All Files acceptance, inventory reconciliation and QA reports are in `docs/workbench/`; the accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY` |

### What this file is not proved to do

- No owner screen or manual GUI check is recorded for the `065fcf7` exe; Jay must run `docs/workbench/gui-acceptance-2026-12-15.md` himself. Agent 1 did not open its window.
- The clean-room gate was not run on this head. `Test-DqixCleanRoom.ps1` targets the retired PowerShell allowlist; draft procedures are in `STATUS.md` section 8 and the agent 4 workbench note.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder compared.
- `build:linux-portable` (manual optional) has no result on this pipeline; `accept:release` did not run.
- Direct GitLab web UI test-case count and the uploaded JUnit file were not fetched without an API token; CI job success and the local writer sample are the available evidence.
- Real-ROM verification of the inventory files or new receipt fields on a fresh workspace was not run by Agent 1.

## Earlier artifact head `44ad09b6033a0c84d818d5a8b114221bb0362421`, 2026-12-15

Kept as history; the latest artifact is `e0faa896b350` above.

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Source/artifact commit | `44ad09b6033a0c84d818d5a8b114221bb0362421` (merge integrating All Files acceptance driver/metrics `13e6191` and workbench reports `d0b12be`, `d01972b`; contains the receipt/JUnit/CI code from `6ed0f54`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-44ad09b6033a.exe` |
| Size | 299,832,150 bytes |
| SHA-256 | `9a56467c9e0d1ddcd0077964fbc79a9c7c8ad824d0b5448794f70613718bdcf7` |
| VersionReport | `1.0.0+44ad09b6033a.44ad09b6033a0c84d818d5a8b114221bb0362421` |
| Built by | job `19009647187` `package:portable`, pipeline `3203959894`, on the Windows runner `dqix-windows-jay-pc`; `dist/artifact.json` says `BuiltAtUtc` `2026-12-15T19:20:51Z`, .NET SDK `10.0.405` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |
| Accepted by the owner | not yet on this exact file; the 2026-12-15 owner visual check was on `aed6aa4` (history below) |
| Later record | Any docs-only records commit after `44ad09b` does not change this exe's code; the exe commit string stays `44ad09b` |

### Pipeline `3203959894` of this head

| Job | Id | Duration | Result |
|---|---|---|---|
| `docs:check` | `19009647182` | 17.835 s | success |
| `smoke:runner` | `19009647183` | 14.647 s | success |
| `validate:repository` | `19009647184` | 25.531 s | success |
| `build:desktop` | `19009647185` | 37.413 s | success |
| `test:rom-free-gate` | `19009647186` | 518.682 s | success; PASS all 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; gate metric total 501,549 ms; `GATE-END 2026-12-15T12:18:53.0119318-07:00` on `JAY`; this job also writes/verifies `dist/gate-junit.xml` and uploads it as the GitLab JUnit report |
| `package:portable` | `19009647187` | 119.310 s | success; `dist/artifact.json` records commit `44ad09b6033a...`, size 299,832,150, SHA-256 `9a56467c...dcf7` |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

### Verification on this head

| Check | Result |
|---|---|
| Local artifact check | `C:\ci\artifacts\DQIXAssetExplorer-44ad09b6033a.exe` exists, 299,832,150 bytes, SHA-256 `9a56467c9e0d1ddcd0077964fbc79a9c7c8ad824d0b5448794f70613718bdcf7`, ProductVersion `1.0.0+44ad09b6033a.44ad09b6033a0c84d818d5a8b114221bb0362421` |
| Pipeline artifact metadata | `C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\artifact.json` matches the copied exe: commit, 299,832,150 bytes, SHA-256 and VersionReport agree; schema 1 |
| Gate evidence | Runner log records all six automatic jobs success with the durations above; gate log records PASS all 139 suites, 14 skip reports from 13 suites, total 501,549 ms on `JAY`. `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL was absent; skipped is not passed |
| JUnit report | The gate job succeeded after `Run-DqixPipeline` verified `dist/gate-junit.xml` exists; `.gitlab-ci.yml` uploads it as `reports.junit`. The XML file was not left in the build folder after the later package job/cleanup, and GitLab UI counts cannot be fetched without an API token; local `Write-JunitReport` sample check produced 4 test cases, 1 skip, 1 failure and 1 system-err as designed |
| Real-ROM status | Agent 1 did not run real-ROM acceptance on this head. Other agents' All Files acceptance/QA reports are in `docs/workbench/`; the accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY` |

### What this file is not proved to do

- The clean-room gate was not run on this head. `Test-DqixCleanRoom.ps1` targets the retired PowerShell allowlist; draft procedures are in `STATUS.md` section 8 and the agent 4 workbench note.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder compared.
- No owner screen check is recorded for the `44ad09b` exe; the owner check above is `aed6aa4`.
- `build:linux-portable` (manual optional) has no result on this pipeline; `accept:release` did not run.
- Direct GitLab web UI test-case count and the uploaded JUnit file were not fetched without an API token; CI job success and the local writer sample are the available evidence.

## Baseline artifact head `915b7ac8ee0d8f56a199c2769e6a277c8decb413`, 2026-12-15 (directive baseline exe)

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Artifact/CI commit | `915b7ac8ee0d8f56a199c2769e6a277c8decb413` (adds documentation only) |
| Effective code commit | `be5faea614c92ef18205510b434f275cfff588c0` |
| Commit difference | `git diff --name-only be5faea..915b7ac8` lists 34 files, all `.md`; no code, test, CI or build file changed. The exe carries the `915b7ac8` commit string but no code changed after `be5faea`. |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe` |
| Size | 299,823,958 bytes |
| SHA-256 | `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279` |
| VersionReport | `1.0.0+915b7ac8ee0d.915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| Built by | job `18992069726` `package:portable`, pipeline `3201808107` (pipeline #105), on the Windows runner `dqix-windows-jay-pc` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |
| Accepted by the owner | not yet on this exact file; the 2026-12-15 owner visual check was on `aed6aa4` (history below) |
| Later canonical commits | `875b9f9` shared resource accounting contract (docs only); `6ed0f54` receipt metadata, JUnit report, CI required/optional separation and tests; `5f382d8`, `d01972b`, `13e6191`, `d0b12be` and `44ad09b` followed; `0181a13`, `065fcf7` corrected contract wording and `c2a038a` merged Agent 2 inventory reports; `178ddad` recorded the fresh artifact. None is in `915b7ac8ee0d`; the latest integrated exe `e0faa896b350` above (with `178ddad67bda` as the previous GUI-checklist pass) is the newer verification record, while this block keeps the baseline evidence. |

### Pipeline of this head

| Job | Id | Duration | Result |
|---|---|---|---|
| `docs:check` | `18992069721` | 20.448 s | success |
| `smoke:runner` | `18992069722` | 11.954 s | success |
| `validate:repository` | `18992069723` | 23.051 s | success |
| `build:desktop` | `18992069724` | 34.963 s | success |
| `test:rom-free-gate` | `18992069725` | 541.560 s | success; PASS all 139 suites, 0 failures, 14 skip reports from 13 suites (10 skipped-status suites + 3 ran with internal skip report), exit 0; gate metric total 525,792 ms |
| `package:portable` | `18992069726` | 130.405 s | success |
| `build:linux-portable` | not started | - | manual optional job; no GitLab API token was available on this PC |
| `accept:release` | not run | - | manual tag-only human gate |

### Verification on this head

| Check | Result |
|---|---|
| Local artifact check | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe` exists, 299,823,958 bytes, SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`, ProductVersion `1.0.0+915b7ac8ee0d.915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| Pipeline evidence | Runner log records all six automatic jobs success and job durations above; gate log records PASS all 139 suites, 14 skip reports from 13 suites, `GATE-END 2026-12-15T05:07:37.0290510-07:00|525792|JAY` |
| GitLab artifact JSON | not fetched: private project API needs a token; the local file and runner log are the available verification. No GitLab API token is used by this project. |
| CI test cases on GitLab | zero for pipeline #105 because the job uploaded only `dist/gate-summary.txt`; fixed in `6ed0f54` (see `docs/workbench/gitlab-ci-reporting-2026-12-15.md`) |
| Gate skips | 14 skip reports from 13 suites; `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL is absent; skipped is not passed |
| Real-ROM status | not verified by this receipt; accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY` and was not re-prepared for this artifact |

### What this file is not proved to do

- The clean-room gate was not run on this head. `Test-DqixCleanRoom.ps1` targets the retired PowerShell allowlist; draft procedure in `STATUS.md` section 8.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder compared.
- No owner screen check is recorded for the `915b7ac8` exe; the owner check above is `aed6aa4`.
- No real-ROM verification of the Universal Inventory files or the new receipt fields in `6ed0f54`; the baseline exe predates those fields and the accepted workspace has no `UNIVERSAL_INVENTORY` folder.
- `build:linux-portable` (manual optional) has no result on this pipeline.

## Previous artifact head, `be5faea614c92ef18205510b434f275cfff588c0`, 2026-12-15

This block records the earlier exe built at `be5faea`; it is kept as history.

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Source commit | `be5faea614c92ef18205510b434f275cfff588c0` (merge of `perf/gate-speed-and-load-metrics-2026-12-15` at `e14e5ca` into `bd7d3d8`, measurements at `be5faea`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-be5faea614c9.exe` |
| Size | 299,823,958 bytes |
| SHA-256 | `a3b46d3739d5684a3379e7a21245dd72a3c5cbe64af132c5becb3b7a704ccbe6` |
| VersionReport | `1.0.0+be5faea614c9.be5faea614c92ef18205510b434f275cfff588c0` |
| Built by | job `18990407519` `package:portable`, pipeline `3201576581`, on the Windows runner `dqix-windows-jay-pc` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |
| Accepted by the owner | not yet on this exact file; the 2026-12-15 owner visual check was on `aed6aa4` (history below) |

### Pipeline of this head

| Job | Id | Result |
|---|---|---|
| `docs:check` (10.8 s) | `18990407514` | success |
| `smoke:runner` (9.5 s) | `18990407515` | success |
| `validate:repository` (15.7 s) | `18990407516` | success |
| `build:desktop` (26.3 s) | `18990407517` | success |
| `test:rom-free-gate` (409.3 s) | `18990407518` | success; PASS all 139 suites, 0 failures, 14 skip reports from 13 suites (10 skipped-status suites + 3 ran with internal skip report), exit 0; gate metric total 396,069 ms |
| `package:portable` (93.2 s) | `18990407519` | success |
| `build:linux-portable` | not started | manual job in `.gitlab-ci.yml`; no GitLab API token was available on this PC to press it |

### Verification on this head

| Check | Result |
|---|---|
| CI gate | PASS, 139 suites, 14 skip reports from 13 suites, exit 0; `Test-DqixPreparationRecovery.ps1` reports SKIP in the clean CI job because the desktop Release DLL is absent |
| Local gate baseline and after | `f59d6d2` 525,340 ms; `e14e5ca` 422,999 ms (-102,341 ms, -19.5%), Workers=1, source `docs/workbench/load-metrics-2026-12-15.md` |
| CI gate comparison | pipeline `3200958429` on `5b7a33b`: 708.852 s; pipeline `3201576581` on `be5faea`: 409.303 s (-299.549 s, -42.3%, runner log + job `18990407518` gate output) |
| Fixed load metrics | `docs/workbench/load-metrics-2026-12-15.md`; current merged-head probe values in the table there |
| Area model manifest | `docs/workbench/area-model-manifest-2026-12-15.md`; full survey 669 areas, 661 supported, 8 blocked, F20 alias recorded |
| Helper compile cache | `docs/workbench/helper-compile-cache.md`; `DQIX_COMPILE_CACHE` |
| Artifact check | `/c/ci/artifacts/DQIXAssetExplorer-be5faea614c9.exe` matches `dist/artifact.json` at 299,823,958 bytes and SHA-256 `a3b46d37...be6` |

### What this file is not proved to do

- The clean-room gate was not run on this head. `Test-DqixCleanRoom.ps1` targets the retired PowerShell allowlist; draft procedure in `STATUS.md` section 8.
- One movie decoder only (bundled FFmpeg Mobiclip); no second decoder compared.
- No owner screen check is recorded for the `be5faea` exe; the accepted check above is `aed6aa4`.
- `build:linux-portable` (manual) has no result on this pipeline.

## Previous head, `aed6aa4`, 2026-12-15

| Field | Value |
|---|---|
| Date | 2026-12-15 |
| Branch | `release/v1.0-integration` (canonical) |
| Source commit | `aed6aa4` (the merge of `fix/movies-export-colour-scale` at `00c5522` into `9600341`) |
| Canonical head at audit start | `ae9f4a8` (2026-12-15; only `STATUS.md`, `CHANGELOG.md` and `BUILD-RECEIPT.md` after `aed6aa4`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-aed6aa4c3d63.exe` |
| Size | 299,668,310 bytes |
| SHA-256 | `15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a` |
| Built by | job `18975803396` `package:portable`, pipeline `3199508398`, on the Windows runner `dqix-windows-jay-pc` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |
| Accepted by the owner | yes: a user visual check by Jay on his own screen, 2026-12-15 18:25, on this exact file by name and SHA-256. His words: "everything seems to be functioning correctly!" It covers the Movies cycle: preview colour, the movie list and selector, playback pacing, Fit / Fill / 1:1, splitter width, the exported MP4 colour in his usual player, the new Export selector fitting the toolbar, and the 768x576 smooth export |

### Pipeline of this head

| Job | Id | Result |
|---|---|---|
| `smoke:runner` | `18975803392` | success |
| `validate:repository` | `18975803393` | success |
| `build:desktop` | `18975803394` | success |
| `test:rom-free-gate` (484.9 s) | `18975803395` | success |
| `package:portable` (79.3 s) | `18975803396` | success |
| `accept` | not run | manual in `.gitlab-ci.yml`; the owner's screen check above is not that job |

### Phase 0 audit, 2026-12-15

Run locally in a clean detached worktree at `ae9f4a8`; `ci/Run-DqixPipeline.ps1 -Stage all` ->
`STAGE all: PASS (22 check(s))`, `EXIT=0`. Evidence: `%TEMP%\dqix-audit-pipeline-ae9.log` and
`%TEMP%\dqix-pipeline-gate-28fa8a90a61d4ebaaa321ac6f66e1d48.log`.

| Check | Result |
|---|---|
| validate | git 2.56.0, .NET SDK 10.0.405, 1,025 tracked files, pinned tools match, test registry PASS 2872 checks (249 scripts, 10 drivers, 139 gate suites, 5 unverified) |
| build | `dotnet build` 0 errors, 11 warnings; publish also showed `IL3000` and `IL3002` single-file warnings |
| test | PASS all 139 ROM-free readiness suites, 622 PASS lines, 12 skip reports from 11 suites, exit 0; skips are not passes |
| package on `ae9f4a8` | 299,668,310 bytes, SHA-256 `0911e9e78831b1afedfa329423c68ec5994c175395747d0f37aa23b1947efda0`, ProductVersion `1.0.0+ae9f4a81fd92.ae9f4a81fd921813ceadf3220b955aaab03db5ca` |
| verify | receipt size/hash match, receipt names HEAD, ProductVersion cites commit, exe alone in an empty folder answers `-Version` exit 0 and writes no side files |
| source identity of latest CI exe | embeds commit `aed6aa4c3d63d1bd6984f7d83e9875b0c69035ec`; canonical `ae9f4a8` differs only in three docs files |
| byte reproducibility | PASS on this machine/toolchain: two clean publishes at `aed6aa4` both 299,668,310 bytes and SHA-256 `15a0fb27...fa6a`, equal to the CI artifact; no cross-machine/SDK/culture/path or second-CI-pipeline proof; `ae9f4a8` docs-only head hash `0911e9e7...7efda0` because commit string differs |

### What this file is not proved to do

- **Movie fidelity, one decoder only.** Every check reads the bundled FFmpeg Mobiclip decoder. No
  second decoder was compared against it, so a decoder fault would look like a correct export.
- **The clean-room gate was not run on this head.** Jay declined it earlier on 2026-12-15. A draft
  portable-exe procedure is in `STATUS.md` section 8; the old `Test-DqixCleanRoom.ps1` calls scripts
  absent from the current 96-file allowlist and is not usable as-is.
- **Byte reproducibility was measured only on this machine/toolchain.** Two clean builds at
  `aed6aa4` (SDK 10.0.405, pinned tools, `bin`/`obj` deleted before each) both gave 299,668,310 bytes,
  SHA-256 `15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a`, equal to this CI
  artifact. Cross-machine/SDK/culture/path, a second CI pipeline, publish-folder side files and full
  app launch remain unproved. `ae9f4a8` differs only in embedded commit/docs (`0911e9e7...7efda0`).
- **`tests/v1-01/Test-DqixMovieExport.ps1` was not run on this exe by anyone.** Its record of 12
  checks and 0 failed, dated 2026-12-14, is on the branch commit `00c5522`, not on this file.
- The suites measured on `ba77607` in the table below were not re-run on this head. They keep their
  own commit.

## Previous head, `ba77607`, 2026-12-14

| Field | Value |
|---|---|
| Date | 2026-12-14 |
| Branch | `release/v1.0-integration` (canonical) |
| Source commit | `ba77607` (the merge of `fix/movies-green-aspect-stage` at `bbec3a0` into `f83936c`, then the helper drift record) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-ba7760723589.exe` |
| Size | 299,664,214 bytes |
| SHA-256 | `706f774109b288ee932a1fb46becee40dacd725ba43a4d416ed877b2afe20d3a` |
| Built by | job `18974381687` `package:portable`, pipeline `3199319433`, on the Windows runner `dqix-windows-jay-pc` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |

## Verification that exists for `ba77607` (not this head)

The table below belongs to the previous head `ba77607` and keeps its own commit. It is not a
verification record for `aed6aa4`.

| Check | Result | Where it is written |
|---|---|---|
| `docs:check` | no result: pipeline `3199319433` has no such job, because the source commit changed no file under `docs` | runner log, pipeline `3199319433` |
| `smoke:runner` (10.5 s) | success | runner log, pipeline `3199319433`, job `18974381683` |
| `validate:repository` (16.6 s) | success | runner log, pipeline `3199319433`, job `18974381684` |
| `build:desktop` (`dotnet build`, 0 errors, 25.9 s) | success | runner log, pipeline `3199319433`, job `18974381685` |
| `test:rom-free-gate` (461.8 s) | success | runner log, pipeline `3199319433`, job `18974381686` |
| `package:portable`, with its disk checks after the publish (91.2 s) | success | runner log, pipeline `3199319433`, job `18974381687` |
| ROM-free gate on this PC | **PASS, all 139 suites, 12 skip reports, exit 0** | `%TEMP%\gate-ba77607.log`, on this exact commit; the 12 skips are named in the log |
| Test registry | PASS, 2866 checks, 248 scripts, 139 gate suites | run on this PC |
| Movies page suite (`tests/v1-01/Test-DqixMovieCatalogPage.ps1`) | PASS, 27 checks, exit 0, on the accepted reference; NOT RUN with exit 2 without a build | run on this PC, `real-checkpoint` |
| Movies page list (`tests/v1-01/Test-DqixMoviePageList.ps1`) | PASS, 11 checks, exit 0, on the accepted reference; 3 of 11 failed on `8d4dd75`; NOT RUN with exit 2 without a build | run on this PC, `real-checkpoint` |
| Movie pacing (`tests/v1-01/Test-DqixMoviePacing.ps1`) | PASS, 12 checks, exit 0, on the accepted reference; 11 of 12 failed on `8d4dd75`; NOT RUN with exit 2 without a build | run on this PC, `real-checkpoint` |
| Movie colour (`tests/v1-01/Test-DqixMovieGreen.ps1`) | PASS, 9 checks, exit 0, on the accepted reference; 2 of 9 failed on `40cb5e5`; NOT RUN with exit 2 without a build | run on this PC, `real-checkpoint` |
| Movie aspect and width (`tests/v1-01/Test-DqixMovieAspect.ps1`) | PASS, 18 checks, exit 0, with no prepared build and no ROM; NOT in the gate | run on this PC, `rom-free`, `Gate: false` |
| Area scenes, real checks | PASS, 56 checks, exit 0, workspace `a5bbe96f69256d97/b-0cf8eb52468f` (clean, prepared 2026-12-14) | `tests/registry.json`, run on this PC |
| Helper pair drift (`Test-DqixHelperDrift.ps1`) | PASS, 18 checks; record refreshed in `ba77607` for 4035 reviewed lines (was 4034) | run on this PC |

The job text of the CI jobs is not readable without an API token, which this project does not use.
The runner log records every job of pipeline `3199319433` that ran as success, with no failure.

## Accepted clean-reference build, 2026-12-14

QA's verified preparation, from Agent 2's prepare and Agent 4's independent check. This folder
replaces `b-50987fd22d0f-35e64eab` as the accepted clean reference. This entry is records only: no
code, no merge and no pipeline ran for it.

| Field | Value |
|---|---|
| Build folder | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` |
| Contents | 154,376 files, 26,993 folders, 1,786,082,501 bytes |
| Prepared from | clean tree `4b74939`, exit 0, 55.36 minutes |
| ROM | `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`, game `YDQE` |
| `INCOMPLETE.txt` | absent |
| Stage receipts | 12 of 12 |
| Listed files on disk | 154,358, 0 missing |
| Data fingerprint | `0cf8eb52…` |
| Application fingerprint | `1631ae82…` |
| Checkpoint | `checkpoint\viewer-checkpoint.json`, 4,465 B, SHA-256 `2DE50779…F3483`, 16,026 assets, 21,042 occurrences, 27 of 27 pins match |
| Stage folders (`Assert-DqixBuildStageFolders`) | accepted, exit 0, integration tree |
| Catalog integrity (`DqixCatalogIntegrity.ps1`) | exit 0: 16,026 assets, 21,042 occurrences, 21,001 native images, 278,697 ms |
| Curated library (`Test-CuratedDqixLibrary.ps1`) | exit 0, `FailureCount` 0 |
| Area scenes, real checks (`Test-DqixAreaScenesReal.ps1`) | PASS, 56 checks, exit 0 |

The area-scenes run used a byte copy of `UNPACKED`, because the path guard rejects junctions. Three UI
checks were skipped with `-SkipUI`, and a skip is not a pass.

### The three limits QA requires beside it

1. **Three of twelve stages are donor bytes.** Extraction (7,521 files), symbols (120) and maps (2) came
   from `b-c4a12209a2e3` under the donor rule. QA rehashed all 7,643 files: every hash equals this
   build's own receipt, every receipt row equals the donor's, and all three stage keys are equal
   (`bb93410e…`, `2811dc8e…`, `30e938ea…`). Extraction was **not** re-run from the ROM on this machine.
   QA says no stage must be made fresh.
2. **Tool checksums are only partly recorded.** The receipts hold 75 dependency rows: 39 with a SHA-256
   and 36 marked `legacy-script-not-shipped`, which is every `.ps1` dependency, 4 of 4 in `maps`. The
   stages ran in C#, so no external tool was needed, but the receipt cannot name a script version.
3. **`VIEWER_USER_DATA\startup-cache\` is in the build.** It holds `build.lock`, `catalog.bin`
   (145,972,845 B) and `startup-31132.json`. These are 3 of the 18 files that no receipt lists. It is
   the application's own warm-start cache: the catalog the exe writes so that the next start can skip a
   rebuild, plus the lock that says a start owns it. A build folder therefore carries live application
   state, not only preparation output.

No timing and no window result is claimed for this build. None was taken on it.

### The count change, as QA measured it

The build holds 16,026 assets and 21,042 occurrences. The previous accepted build held 15,961 and
20,954. The whole delta is +65 assets and +88 rows:

- **+65 assets**, the localised sprite parts: `de` 9, `es` 9, `fr` 14, `it` 13, `Unknown` 20. They carry
  **67 occurrence rows**. No old id is lost.
- **+25 rows** on 5 existing assets whose localised members are pixel-identical parts:
  `sg12_en_f000_part02_2502f58ddb303c3b` +10, `sg12_en_f000_part03_3cfc7d4e3b84af0f` +10,
  `al_qu_f000_part03_21e86fe5eca993c0` +3, `sg12_en_f000_part01_a42f339b715f06b6` +1,
  `bt_combo1_en_f000_part01_a51cd59e1fd43301` +1.
- **−4 rows** on `bt_combo1_en_f000_part00` (−2), `bt_combo1_en_f000_part01` (−1) and
  `bt_combo2_en_f000_part01` (−1): all `.svn\text-base` shadow members inside `btarc.nsarc`. Occurrence
  rows holding `svn-base` fall 45 → 41, candidate rows 48 → 44.
- 67 + 25 − 4 = 88. That is the whole delta.

## What this head carries and what it does not

- Merged: `fix/p0-selftest-map-wait` twice (`f242782`, then `42fb649`), `feat/movies-a2` (`fb16c06`) and
  `fix/gap2-movies-catalog` (`0ae02cd`), which changed only the six files it names.
- Merged here: `fix/movies-page-playback` (`9184e7a`) at `49decf6`, which changed only the five files it
  names: `DqixMovieTools.cs`, `src/DqixDesktop/Shell/MoviesPage.cs`, `tests/registry.json` and the two new
  suites.
- Merged here: `fix/movies-green-aspect-stage` (`bbec3a0`) at `d801047`, which changed only the six files
  it names: `DqixMovieTools.cs`, `src/DqixDesktop/DqixTextureViewer.cs`,
  `src/DqixDesktop/Shell/MoviesPage.cs`, `tests/registry.json` and the two new suites. `ba77607` then
  refreshed `tests/workbench/helper-port-drift.json`, because the compiled viewer gained one port-only
  line (`MoviesBrowser.LayoutDirectory`); the loose PowerShell copy has no Movies page. Without that
  record the gate fails `Test-DqixHelperDrift.ps1` (4035 differing lines, reviewed 4034).
- The Movies colour is fixed. The decoder emits `yuv420p(ycgco)`, planar 4:2:0, 12 bits per pixel,
  73,728 bytes for 256x192, and the exporter gave those planes to MPEG-4 as if they were YCbCr. One
  explicit YCgCo to BT.709 conversion now serves preview and export. Measured on the accepted reference:
  the exported frame matches the YCgCo frame (mean abs diff R 3.37 G 2.48 B 3.42, 77 of 49,152 pixels
  over 20) and the preview matches it (0.45/0.19/0.53). The same merge adds the Fit / Fill / 1:1
  selector, a 6 px stage splitter (default 340, minimum stage 160, minimum list 240) and a remembered
  width. Aspect suite: 18 checks, exit 0, no build needed.
- The Movies page now lists its rows from the build catalog (`TEXTURE_EXPORT\files.csv`) through
  `DqixMovieCensus.Read`, the reader `-FamilyProbe movie` uses. No `Directory.GetFiles` or
  `Directory.EnumerateFiles` remains on that path, so the 36-row folder walk is gone. The suite is
  registered `real-checkpoint`, so the gate stays at 139 suites and is not padded to 140.
- Two faults Jay saw are fixed in the same merge. `MoviesPage` had no `Dock = DockStyle.Fill`, so inside
  its tab it kept the `UserControl` default of 150x150 and the 340 px stage left the list at -190 px
  width; the page now fills the tab. The player used the header rate only for a repaint timer and
  published every frame at decoder speed; frame `n` is now held until `n / fps` at that movie's own
  rate, and the timer rounds up. Both new suites fail on `8d4dd75` (3 of 11 and 11 of 12) and pass here
  (11 and 12).
- Unruled, not fixed: `-MovieProbe` throws at its own `Application.SetUnhandledExceptionMode` line
  (`src/DqixDesktop/Program.cs:570`) after a successful export and decode. Agent 3 could not reproduce
  it on `8d4dd75`, `0ae02cd` or `9184e7a`: each build exited 0. The line is inside `MovieProbe` only, and
  `Main` sets the exception mode at line 182, so the page path cannot reach it. The cause is not known.
- Carried gap, not a pass: `Test-DqixLibraryStage.ps1` is not reported, because the library has the
  same pixels at a different stored resolution.
- The movie census is corrected to Agent 4's independent verification. Meaningful preview and the full
  intersection are "not tested"; one movie export is confirmed (TD) and five are read from a record.
- The area-scenes suite is split, not dropped: `Test-DqixAreaScenes.ps1` keeps its synthetic checks in the
  gate, and `Test-DqixAreaScenesReal.ps1` holds the real checks as `real-checkpoint`. The gate runs 139
  suites, and `ci/Run-DqixPipeline.ps1` pins that number on purpose.
- The accepted language set names `de`, `es`, `fr`, `it` and `Unknown` beside `English` and `Neutral`, in
  `DqixCatalogIntegrity.ps1`, `New-DqixViewerCheckpoint.ps1` and `Test-CuratedDqixLibrary.ps1`.

## What was not verified on `ba77607` (2026-12-14 snapshot)

These limits are kept as written for `ba77607`. For `aed6aa4`, see "What this file is not proved to
do" above; Jay's visual acceptance covers the Movies cycle on the exact exe/hash.

- The clean-room gate did not run. It needs a ROM and the owner's approval.
- Byte-for-byte reproducibility was not measured: this commit has not been built twice.
- Meaningful movie preview was not tested. A window was not opened.
- The full movie intersection was not tested.
- The Movies page was not seen drawn. The suite reads the listing through `MovieListing`, and no window
  was opened.
- The fixed Movies page was not seen on a screen, and this exe was not opened. The screen check on this
  exe is still pending, and so is the pacing check in a real window.
- The colour fix is proved by pixel measurement only. The Fit / Fill / 1:1 look, the splitter drag and the
  remembered stage width were not seen on a screen. No window was opened.
- The accepted reference build was prepared from tree `4b74939`, before this merge, so the new listing
  code has not run inside a fresh preparation.
- No fresh ROM preparation was run by Agent 1. A fresh prepare in the standalone app stays unproved.
- A window was not opened from this file.

The receipt commit itself moves the branch by one document commit and is pushed with `-o ci.skip`.
The build it names is the pipeline above, and no code differs.

## History

| Source commit | Path | Size | SHA-256 |
|---|---|---:|---|
| `6b50b5e` | `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe` | 299,869,014 | `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76` |
| `4aeaaaf` | `C:\ci\artifacts\DQIXAssetExplorer-4aeaaaf46111.exe` | 299,844,438 | `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e` |
| `e0faa89` | `C:\ci\artifacts\DQIXAssetExplorer-e0faa896b350.exe` | 299,832,150 | `9ae4d9ef48136d824063d38f3d7257daccc137536905fbcb6f1651fc0fbad3a9` |
| `178ddad` | `C:\ci\artifacts\DQIXAssetExplorer-178ddad67bda.exe` | 299,832,150 | `5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab` |
| `065fcf7` | `C:\ci\artifacts\DQIXAssetExplorer-065fcf778aec.exe` | 299,832,150 | `5ff2cbce983379d60e297c705b721debf8ad6be929e36381615da3df2fbd25df` |
| `44ad09b` | `C:\ci\artifacts\DQIXAssetExplorer-44ad09b6033a.exe` | 299,832,150 | `9a56467c9e0d1ddcd0077964fbc79a9c7c8ad824d0b5448794f70613718bdcf7` |
| `be5faea` | `C:\ci\artifacts\DQIXAssetExplorer-be5faea614c9.exe` | 299,823,958 | `a3b46d3739d5684a3379e7a21245dd72a3c5cbe64af132c5becb3b7a704ccbe6` |
| `ba77607` | `C:\ci\artifacts\DQIXAssetExplorer-ba7760723589.exe` | 299,664,214 | `706f774109b288ee932a1fb46becee40dacd725ba43a4d416ed877b2afe20d3a` |
| `49decf6` | `C:\ci\artifacts\DQIXAssetExplorer-49decf68a274.exe` | 299,660,118 | `623532fb11dd93aae5465ff385407841108804fab8eed40f37a0347eb6ae6461` |
| `00f0574` | `C:\ci\artifacts\DQIXAssetExplorer-00f0574b7331.exe` | 299,660,118 | `f7b126a06bf1b017db21defa250dbf86683b2bbc5296481f2099017ac4004837` |
| `3887f5d` | `C:\ci\artifacts\DQIXAssetExplorer-3887f5d88064.exe` | 299,656,022 | `02752c7e7b34af2f1abd06b693f5cca88353a16cb86984a4e665588b863422af` |
| `7b884f1` | `C:\ci\artifacts\DQIXAssetExplorer-7b884f16cf10.exe` | 299,656,022 | `8b12dde5e2884d7caf74e6feeef4ef154fc3b5288cb6154b0b7d56688d13ebcc` |
| `a22e3f2` | `C:\ci\artifacts\DQIXAssetExplorer-a22e3f25ad0f.exe` | 299,647,830 | `ae5dba0efb16ec353513962a5d05bdf0485dde14e48107e178879a616fff01b1` |
| `6cdd062` | `C:\ci\artifacts\DQIXAssetExplorer-6cdd062a65e5.exe` | 299,623,254 | `e5de11d1d18b7f37c59efec799ea1f38b5012c38623c4250b67edb4b54b2ece8` |
| `5a76262` | `C:\ci\artifacts\DQIXAssetExplorer-5a762620d2aa.exe` | 299,623,254 | `d848568b31237d5bbb4d95bbc9e09a9c29ebfde306b3f416a35970243d3ed05e` |
| `156d26d` | `C:\ci\artifacts\DQIXAssetExplorer-156d26d4b4d5.exe` | 299,623,254 | `6f9d2957fafd317b48f2dff73e0b5178b8022702d28508b531ab69e22f069d8c` |
