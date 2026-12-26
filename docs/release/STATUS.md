# Status, V0.8

**Release renamed to 0.8 on 2026-12-17.** Jay's words: "we just need to rename it to 0.8" and "release and version text, this should not be listed as 1.0 anywhere". The product version is `0.8.0`. Annotated tag `v0.8` marks the canonical head; tags `v1.0.0` and `v1.1.0` were removed from `origin` but remain on `gitlab-dqix` as protected tags until deleted in the GitLab web interface. The branch name `release/v1.0-integration` is unchanged. The 2026-12-16 pause note below is kept as history; old exe rows below keep the version text those builds printed.

## Status at 2026-12-26 (head `0a822d48`)

Date: 2026-12-26. Branch: `release/v1.0-integration` (canonical). Product version stays `0.8.0`; no tag.
Current head: `0a822d4863bc03797924ee70a099331ec4aac07b`, the `--no-ff` merge of Agent 3's `work/v1-viewer-completion` tip `f56031b1f98c39dbd06f7e9f44f4a62a26dd09f6` onto `24d3836a32429821348d6499b99064e94a3bf9d2` (clean). It includes Agent 2's `work/coverage-completion` merge `2332f3e` and the summary pin commit `24d3836`.

**Verified:**

- Local ROM-free gate on the normal-DPI host at `0a822d48`: `scripts/Test-DqixPublicReadiness.ps1` exit 0, 151 suites, 139 ran, 12 skipped, 0 failed, 15 skip reports from 12 suites (a skip is not a pass); gate metric total 671,204 ms, suite run 2,248,639 ms. The three Agent 3 layout test scripts only add 96 DPI and text-rendering harness setup before any control exists; no assertion changed.
- GitLab pipeline `3248487183` on `0a822d48`: **success** (https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/pipelines/3248487183). `smoke:runner`, `validate:repository`, `build:desktop`, `test:rom-free-gate` (941 s, PASS 151 suites, 15 skip reports from 12 suites) and manual `package:portable` (207.5 s) succeeded. Optional manual `build:linux-portable` failed (allow_failure): the pinned FFmpeg download returned 9 bytes instead of the 179,597,070-byte archive. `accept:release` not run.
- Local portable build at `0a822d48` (`ci/Run-DqixPipeline.ps1 -Stage package` and `ci/Save-DqixArtifact.ps1`): `C:\ci\artifacts\DQIXAssetExplorer-0a822d4863bc.exe`, 301,228,886 bytes, SHA-256 `9b63231e488b972863d429aed6715eca150555eb5468eb52203ac124fb2600a3`, version `0.8.0+0a822d4863bc.0a822d4863bc03797924ee70a099331ec4aac07b`. The CI `package:portable` build produced the same bytes and SHA-256.
- Coverage ledger counts (2026-12-26 ledger, ROM scan not rerun; the scoped-refusal policy moved preview from 94,687 / 1,881 to 94,684 / 1,884 non-gap): 104,031 inventory rows, 96,568 non-gap, 7,463 gap; preview yes 94,684 / no 1,884 non-gap; converted export yes 83,579 / no 12,989 non-gap; common-format export yes 95,564 / no 739 / not_run 0 / not_applicable 265 non-gap. Consolidated metric table: `docs/workbench/release-closeout-2026-12-26.md` section 11.

**Not verified / open:**

- No real-ROM clean-room run on `0a822d48`; `gui_verification` stays `not_verified`; the Explorer window was not opened. Nothing is Certified.
- Priority A shield and hat placements are still inferred from rig names and the overlay 23 lookup; no traced call site binds the shield model (`d_s009`/`p_s009` or object 29) to the bone. Priority C search/paging targets are not shown met and startup work is unfinished.
- The optional `build:linux-portable` job is dropped for now because its pinned FFmpeg URL is dead; this is a CI-only change with no effect on the exe at `0a822d4`.
- **D-2 closed (2026-12-26):** an unreadable `prepared-workspace.json` now prints the plain sentence `Cannot read <path>. Access is denied. Choose a file or folder you can read, then run again.` in `-ValidateOnly` and `-SelfTest` (exit 2), instead of `No prepared workspace was found.` / `SELFTEST FAIL: no prepared workspace`. Product code change: `src/DqixDesktop/Workspace/CheckpointLocator.cs` and `src/DqixDesktop/Program.cs` (wording only).
- **D-5 closed (2026-12-26):** `tests/agent4/Verify-DqixContainerIndependent.ps1` no longer hard-codes 7,521 unpacked files. It checks the 5,928 candidates (5,797 high + 131 rare) against the workspace's own file list, so it runs on a 6,060-file or a 7,521-file workspace. All real checks are unchanged.

## Status at 2026-12-19 (head `ea59b806`)

Date: 2026-12-19. Branch: `release/v1.0-integration` (canonical).
Current head: `ea59b80682db6335af3a5a6fc3f5f820b04f1f09`, the merge of `work/agent-gate-turnaround` (`7be7888e0871086014d4051859af7a1d2c551429`, base `9decc2ce5ac3f5bfef3777fcf60f4b350bb50a06`) into canonical. Product version text stays `0.8.0`.

**Verified:**

- Latest built exe is still the 2026-12-15 build at `6b50b5e5dd60d687708e80c563ddc3388cb367f8`: `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`, 299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, pipeline `3205338495`. No newer exe was built for `ea59b806`. The owner acceptance and headless clean-room results on `6b50b5e` (steps 0-7 and 9 PASS; step 8 on-screen NOT TESTED) stay as recorded below.
- ROM-free gate on the quiet PC, from `7be7888` (now merged in `ea59b806`): `Test-DqixPublicReadiness.ps1` exit 0, PASS all 144 suites, 0 failures, 15 skip reports from 13 suites (skips are not passes). Gate total 467,402 ms; external wall time 468,599 ms (468.6 s), against the earlier local baseline of 540,599 ms. The local baseline had 14 reports from 12 suites because that checkout had a Release desktop DLL; the worktree had no Release DLL, so `Test-DqixPreparationRecovery.ps1` reported its existing skip. CI reports 15 from 13 suites. Gate log: `%TEMP%\gate-7be7888.log`; JUnit XML: `%TEMP%\gate-junit-7be7888.xml`.
- The suite count is now 144 (registry has 144 gate entries); older 139-suite runs below are history and keep 139.

**Not verified / open:**

- Real-ROM incremental validation on `9decc2c` reports **NOT EQUAL**. The report is `docs/workbench/incremental-real-rom-validation-2026-12-18/clean-build-equivalence.md`, on branch `work/agent1-real-rom-validation` until merged. Four validation defects are being fixed on branch `work/agent2-validation-fixes`; they are not merged and no fix is claimed to pass yet.
- Nothing is Certified. `accept:release` was not run. Clean-room step 8 (on-screen) is NOT TESTED on `6b50b5e`. No exe build or clean-room run has been done for current head `ea59b806`; those are held until Master says the fixes and cleanup branches are merged.

**Release work paused by Jay on 2026-12-16.** Jay's words: "we should not be worried about a release right now, my apologies. we need to focus all of our efforts on cleaning up functionality for the different viewers." Release work is deferred. Tag `v1.0.0` stays where it is (annotated tag object `5d066a8144dfde4c085ac173e90e0572f12a9881`, commit `300922a95bf6c06fef98cc9d18eb8633ba53775c`); the tag and history are unchanged. Tag pipeline `3208493497` automatic jobs are green. Manual `accept:release` was not run. Nothing is Certified. The round now works on viewer coverage, the All Files default tab, and pipeline speed.

Date: 2026-12-15.
Branch: `release/v1.0-integration` (canonical).
Latest artifact head: `6b50b5e5dd60d687708e80c563ddc3388cb367f8` (pipeline `3205338495`, exe `DQIXAssetExplorer-6b50b5e5dd60.exe`); canonical head is that commit plus records commits. It merges `a2/map-links-2026-12-16` (`ba58aba`), `v1/05-allfiles-batch-fixes` (`4549dcb`) and `qa/v1-acceptance-2026-12-16` (`92849d9`) on top of `4aeaaaf`, adding the clean-room report, desktop All Files/batch fixes and 31 `.dat` map-code links. Previous artifact head: `4aeaaaf4611172e74b819e1c00d21f970e151869` (pipeline `3204991739`, exe `DQIXAssetExplorer-4aeaaaf46111.exe`), where Jay manually passed the map selector and the clean room ran once (headless steps 0-7 and 9 passed; step 8 NOT TESTED). Directive baseline artifact head: `915b7ac8ee0d8f56a199c2769e6a277c8decb413`, built from code commit `be5faea614c92ef18205510b434f275cfff588c0` plus 34 documentation-only files; that baseline remains recorded below. Earlier accepted heads: `aed6aa4` (Movies cycle), `178ddad67bda` (13-step GUI checklist), `e0faa896b350` (F1 fresh-preparation proof); kept below as history.
Phase 0 stabilization audit completed 2026-12-15; Phase 1 Universal Resource Access is merged: the universal resource inventory (`d61e9d4`), the `inventory` stage and the All Files page (`2cfa730`) are in the head at `8a5c6f4`. The area model manifest is built in C# during preparation and startup at `bd7d3d8`. The loader-linked 3D map selector is merged at `4aeaaaf`; `6b50b5e` adds 31 `.dat` map-code links (`ba58aba`), giving 450 of 669 linked and 219 unlinked. The ROM-free gate has 144 suites (139 at the 15 Dec head). Nothing is published. The `accept` CI stage was not run.

The records to read first: `BUILD-RECEIPT.md` (the exe of this head), `RELEASE-EVIDENCE-CHECKLIST.md` (where to find exe, source, hash, pipeline, tests and limits), `BACKLOG.md` (open work), `CHANGELOG.md` (what changed), `docs/README.md` (documentation map), and `docs/workbench/load-metrics-2026-12-15.md` (fixed load metric names and measurements). The machine-readable coverage summary is `docs/workbench/coverage-ledger-summary.json` (human-readable `docs/workbench/coverage-ledger-summary.md`; per-occurrence ledger `docs/workbench/coverage-ledger.csv`; schema 2, 2026-12-18). Earlier `resource-coverage-summary.json` and other stale coverage reports were removed. Everything below the current head block is history and keeps the date it was written; where it disagrees with the current head, the current head wins.

## Current status at 2026-12-15 (artifact head `6b50b5e`; baseline head `915b7ac8`)

| Field | Value |
|---|---|
| Latest artifact commit | `6b50b5e5dd60d687708e80c563ddc3388cb367f8` (merge of `a2/map-links-2026-12-16` at `ba58aba` into `a454013`, which merges `v1/05-allfiles-batch-fixes` at `4549dcb` [code `b1e70ab`] and `qa/v1-acceptance-2026-12-16` at `92849d9`; on top of `4aeaaaf`; contains clean-room report, desktop All Files/batch fixes, 31 `.dat` map links and all earlier F1/map/receipt/All Files code); later records commits are docs/tests only and do not change the exe |
| Release tag and exe identity (Jay's decision, 2026-12-16; paused) | Jay's words: "tag maps to the build I already checked". Annotated tag `v1.0.0` (tag object `5d066a8144dfde4c085ac173e90e0572f12a9881`) points at canonical head `300922a95bf6c06fef98cc9d18eb8633ba53775c`, a docs-only merge head with the same product code as `6b50b5e5dd60`; pushed to `gitlab-dqix`. Tag pipeline `3208493497` automatic jobs success; packed `C:\ci\artifacts\DQIXAssetExplorer-300922a95bf6.exe`, 299,869,014 bytes, SHA-256 `1f1d3cf430cbd003539e42a35f0680b3c2b226403e52c91cb6d8455ad0de3437`. Manual `accept:release` not run; nothing Certified. Release work paused by Jay on 2026-12-16. The build Jay manually accepted is `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`, 299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, source `6b50b5e5dd60d687708e80c563ddc3388cb367f8`. Pipeline `3205438347` on canonical `69a9549` (docs-only commits after `6b50b5e`) packed `C:\ci\artifacts\DQIXAssetExplorer-69a9549a91cf.exe`, 299,869,014 bytes, SHA-256 `ede5cc538048ab7636298b99fdb208e3366fb3250e709f4725783e7eafebe022`: same size and product code, different only by the embedded commit name. Jay did not re-check the `69a9549a91cf` exe by hand |
| Latest portable exe | `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe`, 299,869,014 bytes, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, ProductVersion `1.0.0+6b50b5e5dd60.6b50b5e5dd60d687708e80c563ddc3388cb367f8`; matches `dist/artifact.json` |
| Pipeline of latest exe | `3205338495`: `docs:check` 13.194 s (`19020415623`), `smoke:runner` 11.559 s (`19020415624`), `validate:repository` 22.284 s (`19020415625`), `build:desktop` 36.410 s (`19020415626`), `test:rom-free-gate` 525.625 s (`19020415627`) and `package:portable` 92.513 s (`19020415628`) all success; `build:linux-portable` is manual optional and was not run on this PC (no GitLab API token); `accept:release` not run |
| Pipeline on canonical `69a9549` | `3205438347` (docs-only commits after `6b50b5e`): `docs:check` 11.795 s (`19021122530`), `smoke:runner` 9.443 s (`19021122531`), `validate:repository` 16.725 s (`19021122532`), `build:desktop` 27.494 s (`19021122533`), `test:rom-free-gate` 447.555 s (`19021122534`) and `package:portable` 91.453 s (`19021122535`) all success; packed `C:\ci\artifacts\DQIXAssetExplorer-69a9549a91cf.exe`, 299,869,014 bytes, SHA-256 `ede5cc538048ab7636298b99fdb208e3366fb3250e709f4725783e7eafebe022`; `accept:release` not run; release tag `v1.0.0` created later on `300922a` (tag pipeline `3208493497`) |
| ROM-free gate on latest exe | PASS, 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0. Gate metric total 510,546 ms; `GATE-END 2026-12-15T19:22:47.7776593-07:00` on `JAY`; gate log `C:\Users\johnn\AppData\Local\Temp\dqix-pipeline-gate-49df5c4e42904919adf86dc2a47af967.log`; gate summary records commit `6b50b5e5dd60d687708e80c563ddc3388cb367f8`. `Test-DqixPreparationRecovery.ps1` skipped in clean CI because the desktop Release DLL was absent; skipped is not passed |
| Local ROM-free gate on canonical a2a8f91 | PASS, 139 suites, 0 failures, 14 skip reports from 13 suites, exit 0; 933,337 ms (2026-12-15 18:12-18:27 local) under the concurrent clean-room preparation; log `C:\Users\johnn\Desktop\v1-acceptance\qa-agent4-2026-12-16\gate-a2a8f91.log` |
| Clean room on 6b50b5e5dd60 | New fresh root `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-6b50b5e-2026-12-15` (local 2026-12-15 21:44-22:39): headless steps 0-7 and 9 PASS, no step failed; step 8 (on-screen) NOT TESTED. Preparation exit 0, 2,409,247 ms (40.15 min), 12 executed stages, checkpoint validated with 16,026 assets / 21,042 occurrences, 104,031 inventory entries, 0 missing-tool rows, normalized inventory SHA-256 `7087e312...d4802`; validate/selfcheck exit 0; PerformanceProbe exit 0 (20 required metrics numeric, 3 window metrics not measured); MovieBatch 6 of 6 reference hashes, 0 staging leftovers; MoviePlay 1196 frames in 102.575 s; AllFilesPage real-data 162 checks and synthetic 160 checks; map probe 17/17 (450 linked / 219 unlinked, 31 new `.dat` links); everything suite 50 checks, 0 failed; isolation 15/15. See `docs/release/clean-room-6b50b5e-2026-12-15.md` and `docs/workbench/v1-acceptance-ledger-2026-12-16-agent4.md` |
| Clean room on 4aeaaaf46111 | Earlier run from fresh root `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-16-agent4` on 2026-12-16: headless steps 0-7 and 9 PASS, no step failed; step 8 (on-screen) NOT TESTED. Preparation exit 0, 3,304,893 ms, 12 executed stages, checkpoint validated with 16,026 assets / 21,042 occurrences, 104,031 inventory entries, normalized inventory SHA-256 `7087e312...d4802`; validate/selfcheck exit 0; PerformanceProbe exit 0; MovieBatch 6 of 6 reference hashes; MoviePlay 1196 frames in 102.459 s; isolation pass; everything suite 50 checks, 0 failed; map probe 11/11. See `docs/release/clean-room-2026-12-16.md` and `docs/workbench/v1-acceptance-ledger-2026-12-16-agent4.md` |
| Baseline artifact (directive) | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe`, 299,823,958 bytes, SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`, pipeline `3201808107` (#105), built from code commit `be5faea` plus 34 documentation-only files; gate PASS 139 suites, 14 skip reports from 13 suites, total 525,792 ms. Kept in `BUILD-RECEIPT.md` and `RELEASE-EVIDENCE-CHECKLIST.md` as the baseline exe; it predates the receipt/JUnit changes |
| JUnit/test reporting | Pipeline #105 showed zero test cases on GitLab because it uploaded only `dist/gate-summary.txt` and no JUnit report. `6ed0f54` makes the gate write `dist/gate-junit.xml` from the same 139 suite results (`-JunitPath`, CI only) and upload it under `artifacts.reports.junit`; pipeline `3203959894` test job succeeded including the report existence check. The XML file was not left in the build folder after cleanup and GitLab UI counts need an API token; local writer sample check passed |
| Universal Inventory workflow | Documented in `docs/workbench/universal-inventory-all-files-2026-12-15.md`; accounting contract in `docs/specs/resource-accounting-contract.md` (`875b9f9`). The accepted workspace `b-0cf8eb52468f` predates `UNIVERSAL_INVENTORY`; real-ROM All Files acceptance reports added by other agents are in `docs/workbench/` and are not certified by this status block |
| Merged after `4aeaaaf` for `6b50b5e` | `92849d9` clean-room report and acceptance ledger; `4549dcb` desktop All Files/batch fixes (`b1e70ab`); `ba58aba` 31 `.dat` map-code links; gate PASS on exact merged head |
| Merged 2026-12-15 after `aed6aa4` | `8a5c6f4` universal inventory and All Files access chain (`ed36dc1`), `95d141a` release docs count 139, `5b7a33b` map-area manifest message (`96ada4e`), `bd7d3d8` automatic C# area model manifest and F20 alias (`4da485b`), `5b7d143` helper compile cache and fixed load metrics, `14500c1`/`be5faea` measurements, `875b9f9` accounting contract, `6ed0f54` receipt/JUnit/CI separation, `5f382d8` release records and workflow docs, `d01972b` independent QA reports, `13e6191` All Files acceptance driver/metrics, `d0b12be` All Files reports and `44ad09b` merge |
| Area model manifest | Built by `DqixAreaModelManifestBuilder.Ensure` in preparation and startup; matching manifest reused. Full survey on `b-7cba6c682658`: 669 areas, 661 supported, 8 blocked; F20 bank `F020M00T1` aliases stored `F20M00T1.nsbtx` and is recorded (`StoredName`, `Aliased: true`). See `docs/workbench/area-model-manifest-2026-12-15.md` |
| Map selector | `a77e3a3` merges at `4aeaaaf`: `DqixAreaAssociationReader` reads `minimap.gp2` `.bmmp` loader scripts (opcodes `0x66`, `0x6E`, `0x70`) for the 2D-to-3D association, keeps only loader-linked 3D maps in the selector, auto-selects one supported match and asks the user to choose when several exist. Map link is loader-based: 419 of 669 3D maps have a 2D map; 250 do not (245 supported, 5 blocked). Jay passed the map selector on the `4aeaaaf` exe with the words "Working perfectly!". Effective selector coverage is 419 linked / 250 unlinked: direct `.bmmp` loader refs cover 417 manifest areas, plus the world special fixed pair `O00a`/`O00b` through `O00M0001`. Latest head `6b50b5e` adds `.dat` map-code loader links (`ba58aba`; opcodes `0x68`/`0x67`): 31 proven links, coverage 450 of 669 linked and 219 unlinked. Jay manually confirmed on `6b50b5e5dd60` (2026-12-15 19:52) that the 31 new `.dat` links show in the 2D to 3D map selector; his earlier acceptance was on `4aeaaaf` before those links |
| Helper compile cache | `5b7d143`: one compiled helper DLL per gate run via `DQIX_COMPILE_CACHE`; gate default `Workers = 1`. See `docs/workbench/helper-compile-cache.md` |
| Fixed load metrics | `docs/workbench/load-metrics-2026-12-15.md`; local gate `f59d6d2` 525,340 ms to `e14e5ca` 422,999 ms (-19.5%); CI gate 708.852 s on `5b7a33b` to 409.303 s on `be5faea` |
| Still open on this head | Owner manual checks on `6b50b5e5dd60` were confirmed by Jay on 2026-12-15 19:52 (see Owner acceptance below). Nothing is Certified: manual `accept:release` not run. Clean-room headless steps 0-7 and 9 passed on `6b50b5e5dd60` from fresh root `cleanroom-6b50b5e-2026-12-15`; step 8 (on-screen) is NOT TESTED and needs Jay or an observer on that fresh workspace, so full clean-room acceptance is not complete. Optional Movies-cycle visual re-check on the newer build (accepted on `aed6aa4c3d63` only). `accept` stage not run. One decoder only for movies. `build:linux-portable` manual optional job not started on this PC (no GitLab API token). The 13-step GUI checklist was passed on `6b50b5e5dd60` (2026-12-15 19:52) and earlier on `178ddad67bda`, not on `4aeaaaf46111`. Universal Inventory schema v1 lacks `PFE`, `PDR`, `VSL`, `UnexploredBytes`/`UnexploredRegions` summary fields. See `docs/workbench/v1-acceptance-ledger-2026-12-16-agent4.md` for what still needs a GUI look |
| Owner acceptance | 2026-12-15 19:52 (America/Denver): Jay ran `C:\ci\artifacts\DQIXAssetExplorer-6b50b5e5dd60.exe` himself on his own PC (299,869,014 B, SHA-256 `009f95a55c901a6b5fd9c25a4d461cc0be4fe11d8faa5ee0663def7130ca7c76`, ProductVersion `1.0.0+6b50b5e5dd60`, source `6b50b5e5dd60d687708e80c563ddc3388cb367f8`, canonical at `cb185b7d3004d3d3ea30b6132d3a99c8ba9b2615`). His words: "it works correctly"; he confirmed "yes" that all four items were checked: (1) All Files shows the missing-inventory message and the "Build inventory..." button on a workspace with no inventory; (2) batch extract shows a progress bar and Cancel works; (3) the 31 new `.dat` map links show in the 2D to 3D map selector; (4) all 13 steps of the GUI acceptance checklist pass on this build. Scope: these four items only. Earlier: Jay passed the map selector on `4aeaaaf46111` `DQIXAssetExplorer-4aeaaaf46111.exe` (SHA-256 `63c0f0d624e175e382ab39331d55a265d0681cb173bcab8c614870d673af325e`) with "Working perfectly!"; the 13-step GUI checklist was passed on `178ddad67bda` (SHA-256 `5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab`); the Movies cycle was passed on `aed6aa4c3d63` on 2026-12-15 18:25. No owner check of `e0faa89` or the baseline `915b7ac8` exe is recorded. Clean-room headless steps on `6b50b5e5dd60` (and earlier `4aeaaaf46111`) passed; step 8 on-screen remains NOT TESTED |

**Stop-work, 2026-12-14.** Transport and distribution experiments are stopped by owner directive.
`publish:probe-chunked` is removed from `.gitlab-ci.yml`. `publish:probe` stays manual and dormant;
it uploads nothing unless a person plays it. The chunked probe failed on `piece-0181.bin` with
`schannel: SEC_E_MESSAGE_ALTERED`, the same TLS error as one large send, after 182 pieces had gone
through. Distribution is a release requirement, not a development step.

## Head at aed6aa4, 2026-12-15 (superseded by be5faea)

| Field | Value |
|---|---|
| Integration commit | Code head `aed6aa4`; canonical head at audit start `ae9f4a8` (docs only after it) |
| Portable exe | `C:\ci\artifacts\DQIXAssetExplorer-aed6aa4c3d63.exe`, 299,668,310 bytes, SHA-256 `15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a` |
| Pipeline of this head | `3199508398`: runner smoke, repository validation, build, ROM-free gate and package all success (jobs `18975803392` to `18975803396`) |
| Merged 2026-12-15 | `fix/movies-export-colour-scale` (`00c5522`): the export converts YCgCo to BT.601 and tags the stream `smpte170m` / `tv`, so a standard-definition player shows the colours the preview shows; the Movies page gains an Export selector, `256x192` (default) or `768x576` (3x Lanczos, 4:3 kept) |
| Owner acceptance, 2026-12-15 18:25 | A user visual check by the owner, Jay, on this exact file, by name and SHA-256, on his own screen. His words: "everything seems to be functioning correctly!" It covers the Movies cycle: preview colour, the movie list and selector, playback pacing, Fit / Fill / 1:1, splitter width, the exported MP4 colour in his usual player, the new Export selector fitting the toolbar, and the 768x576 smooth export |
| `accept` stage | Manual in `.gitlab-ci.yml`, and NOT run. The acceptance above is the owner's own screen check, not that job |
| Still open on this head | One decoder only: the bundled FFmpeg Mobiclip decoder, and no second decoder was compared. The clean-room gate was not run (draft procedure in section 8 below; the existing script targets the retired PowerShell allowlist). Byte reproducibility: see section 6 below. `tests/v1-01/Test-DqixMovieExport.ps1` was not run on this exe; its record of 12 checks and 0 failed is on branch commit `00c5522`. The gate stays at 139 suites because that suite is `Gate: false` |
| Suites measured earlier | The movie suites keep the commit they were measured on (`ba77607`) and were not re-run on this head: `Test-DqixMovieCatalogPage.ps1` 27 checks, `Test-DqixMoviePageList.ps1` 11, `Test-DqixMoviePacing.ps1` 12, `Test-DqixMovieGreen.ps1` 9, `Test-DqixMovieAspect.ps1` 18 |

## Phase 0 stabilization audit, 2026-12-15

Agent 1 audit of canonical `release/v1.0-integration` at `ae9f4a8`, in a clean detached worktree. Local log:
`%TEMP%\dqix-audit-pipeline-ae9.log`; gate log:
`%TEMP%\dqix-pipeline-gate-28fa8a90a61d4ebaaa321ac6f66e1d48.log`.

### 1. Canonical integration branch audit

- Remote refs `release/v1.0-integration` on `gitlab-dqix` and `origin` were both at `ae9f4a8` at audit
  start. The shared local worktree `C:/Users/johnn/Desktop/dqix-wt-shell` was on branch
  `chore/remove-powershell-dependency`, not canonical. During the audit another process committed
  its two uncommitted files (`DqixMovieTools.cs`, `src/DqixDesktop/Program.cs`) as `6f78acc` and
  pushed that short-lived branch to both remotes. It is unmerged and not part of canonical. This
  audit did not touch it and worked in a separate worktree.
- Clean tracked worktree at `ae9f4a8`: `ci/Run-DqixPipeline.ps1 -Stage all` -> `STAGE all: PASS (22 check(s))`,
  `EXIT=0`.
  - validate: git 2.56.0, .NET SDK 10.0.405, 1,025 tracked files, pinned tools match, test registry
    `2872 checks (249 scripts, 10 drivers, 139 gate suites, 5 unverified)`.
  - build: `dotnet build` 0 errors, 11 warnings. Publish output also listed `IL3000` and `IL3002`
    single-file warnings.
  - test: all 139 ROM-free readiness suites, 622 PASS lines, 12 skip reports from 11 suites, exit 0.
    Skips are named gaps, not passes.
  - package and verify: exe 299,668,310 bytes, SHA-256
    `0911e9e78831b1afedfa329423c68ec5994c175395747d0f37aa23b1947efda0`, ProductVersion
    `1.0.0+ae9f4a81fd92.ae9f4a81fd921813ceadf3220b955aaab03db5ca`; receipt match, HEAD citation,
    alone-in-empty-folder run and no side-file writes all PASS (`-Version` only in verify).
- Outcome: canonical code builds clean and the ROM-free gate passes. No source failure was found.
  Conflicting status records and the preparation recovery defect below remain the findings.

### 2. Movies acceptance versus coverage records

Agreements after reconciliation:

- All six `.mods` rows agree between the clean reference `b-0cf8eb52468f`, Agent 4's verification and
  the source hashes. Both `TEXTURE_EXPORT/files.csv` files have 77,359 data rows and six `.mods` rows.
- Real code at `ae9f4a8`: `DqixMovieTools.ExportMp4` converts YCgCo to BT.601 and tags `smpte170m` /
  `tv`; the Movies page offers `256x192` (default) and `768x576` (3x Lanczos, 4:3 kept).
  `tests/v1-01/Test-DqixMovieExport.ps1` has 12 checks and 0 failed on branch `00c5522`; it is
  `real-checkpoint`, `Gate: false`, and was not run on the exe.
- Owner acceptance 2026-12-15 18:25 is on the exact `aed6aa4` exe by name and SHA-256, words
  "everything seems to be functioning correctly!". It covers the Movies cycle, not per-movie counts,
  and is not the manual `accept` CI job.

Disagreements found and corrected in the records:

| Record | Disagreement | Action |
|---|---|---|
| `docs/workbench/resource-coverage-summary.json` | `PlayRun` said each movie presented the declared rate while `CapabilityRules.meaningful preview` said `PlaySeconds` 5.932 for a 99.667 s movie made that impossible | Corrected `PlayRun` to decode-completion wording; recorded pacing fix `9184e7a` and two headless pacing measurements; no agent window check |
| Same | Active family still named branch `feat/movies-a2`, date 2026-12-14, catalog `b-251d452f2153`, preview 0 / not tested, and standard-export 6 as if current code | Reconciled to canonical head, clean reference `b-0cf8eb52468f`; owner visual check added; old six export hashes marked historical pre-BT.601; current-code note and missing per-movie proof kept explicit |
| `docs/release/census-movies.json` | App block named old bin exe `D590E78D...`, catalog/movie paths named damaged `b-251d452f2153`, exports were pre-BT.601 256x192 with old hashes | Added historical status and reconciliation block; source rows and hashes unchanged; old byte hashes preserved as historical |
| `docs/release/CAPABILITY-MATRIX.md` | Movies row said `not measured` / one export and footer said no owner sign-off exists | Corrected Movies row and footer; marked historical matrix |
| `docs/workbench/feature-status.md` | Said Movies only expose MODS slices and Mobiclip pictures are unsupported; said no manual acceptance | Archived banner names current MP4/Mobiclip behavior and current records |
| `docs/workbench/per-resource-capability.md` | Movie row still said export 3 of 6 | Archived snapshot banner points to reconciled coverage and spec |
| `docs/release/PROGRESS-REPORT.md`, `INTEGRATION_LEDGER.md`, `PHASE0-CYCLE-START.md`, `docs/workbench/completion-status.md`, `AGENTS.md` | Old heads, exe hashes, 158 MB artifact and old completion-status authority | Historical/archived banners and pointer fixed |
| `docs/release/BACKLOG.md`, `BUILD-RECEIPT.md`, `CHANGELOG.md` | Stale blockers (`fix/p0-selftest-map-wait` unmerged, screen check pending), old table headed as current verification, old reproducibility claim | Reconciled below |

Kept as written: `docs/workbench/movies-verification-2026-12-14.md` and
`docs/workbench/movies-acceptance-2026-12-14.md`. Agent 4's per-movie cells remain unchanged; his
acceptance checklist was not run. `docs/specs/movies-family.md` remains the family contract.

### 3. Stale or conflicting status records

Corrected or archived: the records named in section 2 plus `docs/workbench/completion-status.md`
(archived 2026-10-20), `docs/workbench/feature-status.md`, `docs/workbench/per-resource-capability.md`,
`docs/release/PROGRESS-REPORT.md`, `docs/release/INTEGRATION_LEDGER.md` and
`docs/release/PHASE0-CYCLE-START.md`. `AGENTS.md` now points to `docs/release/STATUS.md` and
`docs/release/BUILD-RECEIPT.md` as current release truth, not the 2026-10-20 workbench file.

### 4. Preparation receipt and integrity issue

What it is, measured on the two builds:

- `C:/Users/johnn/Desktop/v1-acceptance/ws-clean/a5bbe96f69256d97/b-251d452f2153` has
  `INCOMPLETE.txt` ("Preparation is incomplete until all stages and launcher validation succeed."),
  10 of 12 stage receipts; `stage-textures.json` and `stage-recovery.json` are absent. Its
  `TEXTURE_EXPORT/files.csv` is intact: 77,359 data rows, six `.mods` rows. `.textures.partial` and
  `TEXTURE_EXPORT.failed-67bc8a44c35b4580bf9a6f7045a59340` (12,275-row `files.csv`) remain.
- Clean reference `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`
  has 12 of 12 receipts, no `INCOMPLETE.txt`, and `stage-textures.json` present (executed mode).
- Root cause in real code: `src/DqixDesktop/Preparation/PreparationTransaction.cs:247` deletes the
  stage receipt unconditionally in the restore branch before moving `.previous-*` back:
  `if (File.Exists(receiptPath)) File.Delete(receiptPath); if (Directory.Exists(previous)) Directory.Move(previous, target);`.
  The prior output's receipt still described the restored folder, but recovery destroyed it. Direct
  mode had kept the old receipt until that recovery deleted it. Two recovery records in the damaged
  build name `restored-previous` for `textures`.
- App behavior: startup/checkpoint activation refuses this build because `INCOMPLETE.txt` is present
  and the stage receipt is missing; `BuildActivation` checks stage keys but does not verify every
  receipt's file hashes at startup (`StageReceipt.Verify` runs on reuse and during recovery checks).
- Not the movie data: all six `.mods` files are intact and hash-identical in the clean reference. The
  earlier exit-127 repair failure after ~12,000 inspections was not reproduced or re-run in this
  audit. Fix belongs in `PreparationTransaction.Recover` plus a focused interrupted-restore regression
  test, then a fresh preparation/clean-room run. No runtime code changed in this audit.

### 5. Latest portable executable source identity

| Field | Value |
|---|---|
| Path | `C:\ci\artifacts\DQIXAssetExplorer-aed6aa4c3d63.exe` |
| Size / mtime | 299,668,310 bytes; 2026-12-14 17:56:25 -0700 |
| SHA-256 | `15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a` |
| ProductVersion | `1.0.0+aed6aa4c3d63.aed6aa4c3d63d1bd6984f7d83e9875b0c69035ec` |
| Source identity | Cites `aed6aa4`; canonical `ae9f4a8` differs only in three docs files (`STATUS.md`, `CHANGELOG.md`, `BUILD-RECEIPT.md`) |
| Pipeline | `3199508398`: runner smoke, validation, build, gate and package success; no `accept` job ran |
| Embedded tools | FFmpeg 139,274,240 bytes SHA-256 `6e1e81c2...15d15d`; Apicula 1,874,944 bytes |

The artifact directory was not modified. The clean `ae9f4a8` audit build produced a different hash
(`0911e9e7...`) because its commit string is `ae9f4a8`, not `aed6aa4`.

### 6. CI artifact generation and packaging reproducibility

**What was proved.** On this PC with SDK 10.0.405 and the pinned Apicula/FFmpeg, two clean publishes at
`aed6aa4` (each with `src/DqixDesktop/bin` and `obj` deleted first) produced the same file:
299,668,310 bytes, SHA-256
`15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a`. Both equal the CI artifact
`DQIXAssetExplorer-aed6aa4c3d63.exe` byte-for-byte. Build 1 ran 19:12:00-19:14:06, build 2
19:14:10-19:15:58 (`%TEMP%\dqix-repro.log`). The clean `ae9f4a8` audit build also produced
299,668,310 bytes but hash `0911e9e78831b1afedfa329423c68ec5994c175395747d0f37aa23b1947efda0`,
because its embedded commit string is `ae9f4a8`; canonical differs only in three docs files.

**What was not proved.** Reproducibility across machines, OS versions, SDKs, cultures or checkout
paths; a second GitLab CI pipeline build of the same commit; incremental builds over existing
bin/obj; the loose side files in the publish folder (only the exe was compared); and full app
launch/behavior of the rebuilt exe (verify only runs `-Version` alone). No upload or release was run.

### 7. Distribution of the 300 MB executable

- Composition: the exe is 299,668,310 bytes; `tools/ffmpeg/ffmpeg.exe` is 139,274,240 bytes (46.5%
  of the raw exe). `Publish-DqixSingleFile.ps1` hardcodes `-p:EnableCompressionInSingleFile=false`.
- Measured 2026-12-15: .NET Optimal zip of the single exe gives 124,211,862 bytes, 175,456,448 bytes
  smaller (58.6%) in 31.2 s. The temp zip was deleted; it is a transport-size candidate, not adopted.
- Remaining blocker is transport, not local packaging. `.gitlab-ci.yml` uploads only `artifact.json`
  from `package:portable`; `Save-DqixArtifact.ps1` keeps the exe at `C:\ci\artifacts`. The recorded
  chunked probe failed twice at `piece-0181.bin` with `SEC_E_MESSAGE_ALTERED` after 182 pieces; GitHub
  release is blocked by a billing lock. Per directive, no upload experiment was run. A 124 MB zip
  still needs an approved transport test and a functional check before adoption.

### 8. Clean-room verification procedure (draft, NOT RUN)

Jay declined to run the clean-room gate earlier on 2026-12-15. Nothing below was run. The draft
procedure is for his approval.

**Blocking finding in the old script.** `Test-DqixCleanRoom.ps1` stages the allowlisted bundle with
`Build-DqixRelease.ps1` (`dqix-release-files.json` has 96 files), then calls
`Prepare-DqixWorkspace.ps1` and `Start-DqixTextureViewer.ps1` inside that bundle. Neither script,
nor `Invoke-DqixRomPreparation.ps1` / `DqixWorkspace.ps1`, is in the allowlist; the bundle has no
such files. The script targets the retired PowerShell bundle and cannot run against the current C#
release allowlist. It must not be treated as a current gate or run as-is.

**Draft procedure using the current portable exe** (to approve; fresh workspace, never reuse an
existing run folder):

1. Verify the ROM is readable and SHA-256 is
   `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`; choose a fresh workspace
   folder outside the repo and ROM folder. Clean reference size is 1,786,082,501 bytes / 154,376
   files, so allow >= 5 GB free and about 60 minutes (clean reference preparation took 55.36 min).
2. Record canonical commit and exe identity: SHA-256
   `15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a` and ProductVersion citing
   `aed6aa4` (or a newer approved build with its own hash). Copy the exe alone to a fresh app folder
   if proving single-file operation.
3. Run headless preparation with the fresh workspace, capturing stdout/stderr to files in the run
   folder: `<exe> -Prepare "<rom>" -Workspace "<fresh-workspace>" -NoOpen`. Expected exit 0, a new
   build folder under `<rom-hash-prefix>`, no `INCOMPLETE.txt`, and 12 stage receipts.
4. Run headless validation against that workspace: `<exe> -Workspace "<fresh-workspace>" -SelfCheck`.
   Expected exit 0 and every section opened; no window is shown. Check no `startup-error.txt`.
5. Verify the 12 `stage-*.json` receipts, `checkpoint\viewer-checkpoint.json` (validated, positive
   assets/occurrences) and absence of `INCOMPLETE.txt`, `.partial` markers or `.failed-*` folders.
   Record commit, exe/ROM hashes, workspace path, elapsed time, exit codes and receipt count in
   `BUILD-RECEIPT.md` / `STATUS.md`. Do not delete the run folder unless Jay approves.
6. What it would prove: fresh standalone preparation from the ROM, complete stage receipts/
   checkpoint, and headless startup validation. What it would not prove: window painting or
   interaction, movie fidelity (one decoder), per-family content proof, `accept` CI job or
   cross-machine reproducibility.

**Needs from Jay:** explicit approval to run the clean-room gate; confirmation of the ROM path and
read access; a fresh workspace path with about 5 GB free; choice between the current `aed6aa4` exe
or a later build (for example after the recovery fix); permission to create the ~1.8 GB workspace
and later remove it; about 60 minutes; and a decision whether to repair `Test-DqixCleanRoom.ps1`
for the C# allowlist first (separate integration task) or accept this portable-exe procedure as the
clean-room gate for v1.0.

Phase 1 design note (integration requirements for the universal inventory): see
`docs/specs/universal-resource-inventory-integration.md`.

## Head at 2026-12-14 (superseded by `aed6aa4`)

| Field | Value |
|---|---|
| Integration commit | `6cdd062` |
| Portable exe | `C:\ci\artifacts\DQIXAssetExplorer-6cdd062a65e5.exe`, 299,623,254 bytes, SHA-256 `e5de11d1…b2ece8` |
| Pipeline of this head | `3195892608`: runner smoke, repository validation, build, ROM-free gate and package all success |
| Replay in this head | Movie cancel kills FFmpeg at once (`19bc144`), a stopped map export removes its folder (`a0dd8d5`), library output refuses a junction and the viewer names the removed folder (`b131606`); the last upload probe leaves CI (`f040bd3`) |
| Merged 2026-12-14 | `fix/p0-selftest-map-wait` (`f242782`): the one-file build finds the map converter and stops waiting blind. `feat/movies-a2` (`fb16c06`): the movie record type, the duration in the page and six exports; it adds no preparation stage key |
| Merged again 2026-12-14 | `fix/p0-selftest-map-wait` (`42fb649`): A3's four commits after `f242782`. `611c399` finds the prepared map tree and the helpers in both builds; `843c0df` makes startup refuse a workspace whose preparation identity changed; `ee801ed` makes the movie converter die with the app and be found by a built app; `42fb649` reads the area-scenes map data from a prepared workspace |
| Area scenes | Split, not dropped. `Test-DqixAreaScenes.ps1` keeps its synthetic checks in the ROM-free gate; `Test-DqixAreaScenesReal.ps1` is `real-checkpoint` and reads the map tree from a workspace, and prints NOT RUN with exit 2 without one. Real result 2026-12-14: PASS, 56 checks, exit 0, on the accepted clean reference `a5bbe96f69256d97/b-0cf8eb52468f` (clean, prepared 2026-12-14). Three UI checks were skipped with `-SkipUI`, and a skip is not a pass. The gate runs 139 suites |
| Accepted languages | The catalog, checkpoint and curated-library checks accept `English`, `Neutral`, `de`, `es`, `fr`, `it` and `Unknown`. The library writes 16,026 assets; 65 are localised sprite parts, all measured unique |
| Carried gap | `Test-DqixLibraryStage.ps1` is not reported, because the library has the same pixels at a different stored resolution |
| Movies page and census | The page lists its rows from the build catalog through `DqixMovieCensus`, not a folder walk (`0ae02cd`). Two faults are fixed at `49decf6` (merge of `9184e7a`): the page fills its tab, so the list of six can be seen, and frames are paced by each movie's own rate. The list of six is proven headless (`Test-DqixMoviePageList.ps1`, 11 checks, exit 0). Jay's screen is where these faults were found, on the previous build, where the list could not be seen. Pacing is proven by measurement (`Test-DqixMoviePacing.ps1`, 12 checks, exit 0; FFmpeg: 1,196 frames in 99.580 s, 285 frames in 18.942 s). The colour conversion is fixed by measurement (`bbec3a0`, merged at `d801047`): the decoder's `yuv420p(ycgco)` planes now convert to BT.709 for preview and export, and `Test-DqixMovieGreen.ps1` passes 9 of 9 (mean abs diff R 3.37 G 2.48 B 3.42 on the export, 0.45/0.19/0.53 on the preview). The Fit / Fill / 1:1 look, the splitter drag and the remembered stage width still need Jay's screen: `Test-DqixMovieAspect.ps1` passes 18 of 18 headless, and a headless pass is not a screen. None of the movie suites is in the gate, so it stays at 139 suites. The screen check on the new exe is still pending. Labels unchanged: standard export confirmed for TD only; the other five read from a record; meaningful in-app preview NOT tested (needs a window); full intersection NOT tested. Record: `docs/workbench/movies-verification-2026-12-14.md` |
| App code difference since `156d26d` | none: only `.gitlab-ci.yml` and `ci/*.ps1` changed |

Earlier heads: `156d26d` (exe `6f9d2957…9d8c`), `d3cf15a`, `080464d`, `b44fc38`, `6b230a2`.

---

## History, written 2026-12-13

Date: 2026-12-13.
Base commit: `d7acc36` (`csharp-migration`, gate green).
Integration commit at that date: `d3cf15a` (the gate ran on it, green with 11 named skips).

## Acceptance workspace

Both Agent 4 and the owner use this one folder; nobody runs a second preparation:

- Root: `C:\Users\johnn\Desktop\v1-acceptance\ws-clean`
- ROM SHA-256 prefix: `a5bbe96f69256d97`
- Build: `b-251d452f2153`
- ROM file: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`
- Sound archives: `<build>\UNPACKED\data\data\sound\se_norm.sdat`, `se_btl.sdat`

## Artifact (historical, 2026-12-13; superseded by `aed6aa4`)

**Artifact of record at 2026-12-13 (superseded by `aed6aa4`; current receipt in `BUILD-RECEIPT.md`)** (the owner confirmed this file; QA re-tests this hash):

| Field | Value |
|---|---|
| Path | `%TEMP%\dqix-final\DQIXAssetExplorer.exe` (published by `Publish-DqixSingleFile.ps1`) |
| Size | 299,598,678 bytes |
| SHA-256 | `e02bb04a6099ed50cab37ecb4033b491cff37e31660937f7d9185ed8d5686b6b` |
| Version | `1.0.0+d9a3c005bd62.d9a3c005bd62be52d1b0a01a6ae885cb42d3241e` (commit `d9a3c00`) |
| Built by | `Publish-DqixSingleFile.ps1` on 2026-12-13, from a clean tree at a green gate |

The 158,999,442-byte file at `c733619f...` is superseded: it carried no movie decoder and
needed its nine `.cs` helpers beside it. The new file carries the decoder, the three reviewed
data files, the preparation manifest and the nine helpers inside itself; the first start
writes them into `<workspace>\Runtime\tools`, `contract` and `code`.

The 299,582,294-byte file at `e7f46dfe...` (`d3cf15a`) is also superseded: it opened the
folder chooser on every start with no argument. This file keeps the chosen workspace beside
the program and opens it on the next start.

**D-1 witness on that artifact, 2026-12-12.** The packaged exe was started from its publish folder,
because the app reads its own `.cs` copies from beside the exe:

```
cd <publish folder>
.\DQIXAssetExplorer.exe -Workspace "C:\Users\johnn\Desktop\v1-acceptance\ws-clean" -SelfCheck
SELF-CHECK: all sections opened      exit=0
```

It passed the workspace guard with `Program.cs:716` on the normal start path, so **D-1 is ABSENT** for this
build. No window was opened: `-SelfCheck` reaches the same guard and every section without one. The
windowed start is still unmeasured here.

**Second finding from the same run, now fixed.** The exe alone, copied to an empty folder, used to stop
with `The application build output is incomplete: the model code identity needs four files.` The model
code identity now binds four parts: the exe hash, the module id, the assembly version and the runtime
version. The converter and the movie decoder ride inside the exe and the first run writes them into
`<workspace>\Runtime\tools` with a hash check (`apicula.exe` `b546d359…597d8`, `ffmpeg.exe`
`6e1e81c2…15d15d`).

**The lone exe now runs, measured 2026-12-12.** Copied alone into an empty folder it ran
`-Workspace ws-prep3 -SelfCheck` → `SELF-CHECK: all sections opened`, exit 0, and wrote both tools into
the build's `Runtime\tools` with the hashes above. The same single file then exported a textured model:
`-Gltf …\T00GDS01.nsbmd -Out …` → 1 mesh, 1 skin, 1 material, 1 image, `1 of 1 mesh(es) textured`,
exit 0. A movie conversion through the embedded decoder has **not** been run.

| Field | Value |
|---|---|
| Path | `src\DqixDesktop\bin\Release\net10.0-windows\win-x64\publish\DQIXAssetExplorer.exe` |
| Size | 298,275,670 bytes |
| SHA-256 | `e8a5326c6be9d9d1223ef13798f083f49b2bcb1909f3f1fe4a6074ff580cea17` |
| Publish folder | 15 files: the exe, three JSON rule files, nine `.cs` helper copies, two licence texts. The exe does not need them; the folder is not one file yet. |
- Contents audit: **not a single file yet.** The publish folder holds 18 files: the exe, `apicula-latest-windows\apicula.exe`, `tools\ffmpeg\ffmpeg.exe`, three JSON rule files, two licence texts, and nine `.cs` helper copies that the build copies but the app does not read at run time.

## Clean preparation run of record, 2026-12-12

The pipeline prepared the owner's ROM again from the tree, with no script run and no hand edit of stage
output. It finished every stage and validated the launcher in a fresh process:

| Field | Value |
|---|---|
| Build | `C:\Users\johnn\Desktop\v1-acceptance\ws-prep3\a5bbe96f69256d97\b-1d73e6bb6acf` |
| Result | `Preparation complete: launcher validated textures, fonts and candidate-only symbols generated from this ROM.` exit 0 |
| `assets.csv` | 15,961 data rows |
| `occurrences.csv` | 20,954 data rows |
| `.nsbmd` occurrence rows | 9,221 (7,877 distinct source paths). The accepted build `b-251d452f2153` holds 0. |
| Checkpoint | `checkpoint\viewer-checkpoint.json`, SHA-256 `09B2060C7DA7975E5375CE7B8A1DE58343CD3EE3408143F07BB6A3345ABE27FC` |
| Recovery stage | examined 4,658 wrappers, recovered 0, 344 review items |

Zero recovery is a true result, not a broken scan. `TEXTURE_EXPORT` already resolves every Nitro payload,
so no wrapper is left to unwrap. The stage writes `resources.csv`, `review.csv` and `summary.json` with
the counts. A reader must read zero rows there as "this stage found nothing left to unwrap", never as
"the ROM has no models". Model rows come from the texture export, and the library stage still stops the
run when `.nsbmd` rows are 0.

Two defects blocked this run and are fixed: the recovery stage compiled its helper types in two calls
(so `DqixGraphics` could not see `NarcReader`), and `Initialize-DqixViewerStartup.ps1` line 118 held two
merged statements, a syntax error that no suite parsed. All 333 root scripts parse now.

## Cycle 2026-12-12, second half

- **Build identity**: `Assert-DqixBuildStageFolders` (DqixWorkspace.ps1) runs before the first stage and
  before activation. A real empty folder named `UNPACKED` was refused: "UNPACKED has no receipt
  stage-extraction.json". A copied receipt with a foreign stage key was refused: "UNPACKED was written by
  a different stage key". The build of record `b-1d73e6bb6acf` was accepted. Gate suite
  `Test-DqixBuildIdentity.ps1` (4 checks, PASS) keeps it.
- **Movie through the embedded decoder**: `-MovieProbe` on `xenlon_OP_A.mods` wrote
  `xenlon_OP_A.mp4`, 8,453,544 bytes, 256x192 at 12 fps, decode exit 0, 18 frames shown, with
  `<workspace>\Runtime\tools\ffmpeg.exe` (extracted from the exe). `player.png` 115,446 bytes.
- **Containment**: `docs/release/WORKSPACE-CONTAINMENT.md`, grouped by write root; three runs measured;
  the per-site walk is open.
- **Row ownership**: contract published (`docs/release/ROW-OWNERSHIP-CONTRACT.md`). A3's fix is not in the
  tree; the check is not in the gate. Blocker 1 stays open.

## Window proof, 2026-12-12 14:31

The portable exe `3e7a21ae049f89125f157af9ad5f69e1a732c36d4ea89d5d610acc75a4190d9f` (298,275,670
bytes, published from `cb4e5e9`) was started windowed against `ws-prep3` and the screen was captured
while it ran. The window is painted: title `DQIX private library - original images and previews`, footer
`15961 / 15961 unique PNGs | page 1 of 160 | private, no uploads`, a texture preview drawn, and the
section list on the left. That is a real window, not a headless check. The same cycle fixed the
thread-exception-mode crash (F-09) and made the package page follow the checkpoint's build for
`UNPACKED`; the earlier run of that page showed 0 packages.

## Movies, 2026-12-14, branch `feat/movies-a2`

The movie family is complete as a resource family. Agent 2 ran the application's own export path on
all six rows of the accepted build's catalog, then decoded each written file with the bundled FFmpeg.

| Id | File | MP4 bytes | Decoded frames | Duration | Verified |
| --- | --- | ---: | ---: | ---: | --- |
| a006407 | TD_nouhin_DS_form.mods | 6,904,431 | 1,196 | 99.666667 s | yes |
| a006408 | to_be_conteinued_A.mods | 302,152 | 285 | 19 s | yes |
| a006409 | to_be_conteinued_B.mods | 133,143 | 285 | 19 s | yes |
| a006410 | xenlon_DR_henshu_DS.mods | 11,647,051 | 2,310 | 192.5 s | yes |
| a006411 | xenlon_OP_A.mods | 8,453,544 | 1,960 | 163.333333 s | yes |
| a006412 | xenlon_OP_B.mods | 7,286,690 | 1,960 | 163.333333 s | yes |

- `-FamilyProbe movie` exited 0: `movies proved 6; refused or unverified 0; rows 6`.
- Population: six `.mods` rows, every row's bytes and SHA-256 matched the file on disk, and every whole
  file was found in the ROM (6 of 6) at the offsets in `docs/specs/movies-family.md`.
- App build that wrote them: `bin\Release\net10.0-windows\DQIXAssetExplorer.exe`, 162,816 bytes,
  SHA-256 `D590E78DE78966D55A081F9787A0E96C19520A31965611298334D384B55E158D`. The census names it.
- Records: `docs/specs/movies-family.md` (contract and limits), `docs/release/census-movies.json`
  (machine-readable), `BACKLOG.md`, `CHANGELOG.md`.
- **Sound is a named limit.** No path reads it: the container walk does not skip audio blocks, the
  exporter passes `-an`, the player maps video only. All six retail files carry audio codec 0.
- Not done here: no window was opened, and Agent 4 still runs the screen acceptance.

### Playback and batch, measured 2026-12-14 (second pass)

- `-MoviePlay` drove the page's own `DqixMoviePlayer` on all six. Each presented its declared frame
  count at the declared rate: 1,196 at 12 fps, 285 at 15 fps, 285 at 15 fps, 2,310 at 12 fps, 1,960 at
  12 fps, 1,960 at 12 fps. Play seconds were 5.932, 2.622, 3.045, 6.120, 5.656 and 6.358; the player
  decodes faster than real time, so those seconds are decode time, not film length. All six exit 0.
- `-MovieBatch` exported all six in one pass with `progress i of 6` lines, `staging leftovers: 0`,
  `mp4 files written: 6 of 6`, exit 0. With `-CancelAfter 1` the cancel landed 0.024 s into movie 2:
  one MP4 written, no part file, no half-written MP4, no `ffmpeg.exe` left, exit 3.
- The two new switches (`-MoviePlay`, `-MovieBatch`) read no prepared workspace and start no
  preparation. `-FamilyProbe movie` still works and does the same six exports.

### Incident: the accepted build lost its textures receipt

While measuring the player I started `-MovieProbe` with `-Workspace`; that path opens the prepared
workspace, and the build `b-251d452f2153` was treated as stale for stage `textures` because
`DqixPreparationStages.ps1` had been edited (it is a declared dependency of that stage). The run began
re-preparing `textures` in place. I stopped it. The app's own recovery then restored the earlier
output, and the engine's recovery deletes the stage receipt when it restores.

- Restored: `TEXTURE_EXPORT\files.csv` is back at **77,360 rows**, with the six movie rows present.
  The partial output from the interrupted attempt is kept as
  `TEXTURE_EXPORT.failed-67bc8a44c35b4580bf9a6f7045a59340` and must be deleted after the next preparation.
-   **Missing: `stage-textures.json`.** The folder has no receipt, so a consumer that verifies receipts
  will refuse this build. `INCOMPLETE.txt` is present and correct: the preparation is incomplete.
- A repair run of `-Stage textures` was attempted and failed with exit 127 after 12,000 of about 15,000
  inspections, twice in the same place, with no error line. That is a preparation defect, not a movie
  one; it needs the owner's decision and a fresh preparation. The six movie proofs do not depend on the
  catalog beyond the six rows, and those are present.

**Investigated 2026-12-15 (Phase 0 audit, section 4 above):** `PreparationTransaction.Recover` deletes
`stage-textures.json` unconditionally before restoring `.previous-textures`; the restored folder has
intact output (77,359 data rows, six movie rows) but no receipt, and `INCOMPLETE.txt` stays. The
clean reference `b-0cf8eb52468f` has 12/12 receipts and no `INCOMPLETE.txt`. The exit-127 repair
failure was not reproduced or re-run in the audit.

## Build

| Check | Result |
|---|---|
| `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release` | 0 errors |
| `CompileAll2.ps1` | 0 errors |
| `-SelfCheck -Workspace <accepted workspace>` | all sections opened |

## Automated results

| Run | Result |
|---|---|
| ROM-free gate at `3da8350` | 132 suites, 630 PASS, 0 fail, 1 skip report, exit 0. The head after it adds only this record. |
| ROM-free gate at `6b230a2` | 131 suites, 629 PASS, 0 fail, 1 skip report, exit 0 |
| ROM-free gate at `c1902e4` | 131 suites, 629 PASS, 0 fail, 1 skip report, exit 0 |
| ROM-free gate at `d8624d7` | 131 suites, 629 PASS, 0 fail, 1 skip report, exit 0 |
| Skip report | `Test-DqixObg.ps1`: research CSV not accessible. A skip is not a pass. |
| Workspace contract | 73 checks, pass |
| Audio browser | 38 checks, pass |
| Splitter guard | 13 checks, pass, no window |
| Performance probe | 8 rows written, 5 measured, 3 need a window |

The gate ran on the head `7625390` and stayed green. A green gate on an older commit is not used as the head's result.

## Real-ROM results

| Area | Result |
|---|---|
| Preparation | owner's ROM prepared, accepted workspace `a5bbe96f69256d97/b-251d452f2153` |
| Catalog | 9,416 asset rows |
| Audio | 1,900 used SSEQ records, 14,329 notes, 0 refusals |
| Map geometry | C01M14: 9 parts, 1,536 vertices, 512 triangles, collision from `.col2` |
| Model to glTF | one model exported, 140 ms |

## GUI acceptance

Measured on 2026-12-13 against the file of record, by its own hash: window handle 5,900,796, title
`DQIX private library - original images and previews`, 900 x 567, `PrintWindow` returned true, process
alive at 110 s and responding, no `startup-error.txt`, window closed and no process left.

Probes: `tests/qa/Probe-DqixArtifactWindow.ps1` (exit 0),
`tests/qa/Probe-DqixNoPathStart.ps1` (exit 0, both starts). Raw output:
`docs/release/evidence/artifact-probe-2026-12-13-record.txt`.

**The start with no path is fixed and proved.** A start with no workspace argument, and no other
source, opens the folder chooser. When the person chooses a folder and the app uses it, the app
writes one small `workspace.json` beside the program with `Kind: "dqix-last-workspace"` and the
folder it names. The next start reads it, so the same exe opens the same workspace and asks nothing.
The record shares the contract's name and has a different Kind, so the two are never confused. A
folder that cannot take the file is named in one sentence and the workspace stays open.

Measured on a fresh copy of the file of record, alone in an empty folder:

| Start | Result |
|---|---|
| First start, no argument | chooser opened (handle 7,867,288), folder chosen, library opened (handle 3,802,202), record written beside the exe |
| Second start, no argument | library opened (handle 7,998,360), no chooser, 154,202 prepared files and 1,775,987,768 bytes the same before and after, 13 build records the same |

The prepared data is compared by path, length and write time. The folders the app keeps its own
state in are left out and named in the probe output; the window writes its own layout file there on
every close.

## Coverage by type

| Type | State |
|---|---|
| Textures | integrated, exported on the owner's ROM |
| Sprites | integrated, export families pass |
| Maps and collision | integrated; scene placement is open |
| Models and animations | integrated; newer animation work is open on `v1/02` |
| Fonts and Symbols | integrated, suites pass |
| Audio | integrated, measured |
| Movies | integrated; 6 of 6 exported, decoded, played and verified on the owner's ROM; sound is a refusal and a silent drop in the exporter, both named |

## Open tasks (snapshot 2026-12-13; current list in `BACKLOG.md` and the Phase 0 audit above)

1. Fix the build-identity defect (notes 55, 56): a build can hold a stage folder with no receipt, and a
   reused stage is accepted without proof that the current code would write the same output. Before any
   consumer reads a build, assert for every stage folder that a receipt exists, its key matches, and its
   files verify; refuse the build and name the folder otherwise. Decide whether `INCOMPLETE.txt` blocks a
   consumer or only warns.
2. Single-file identity and embedding: the four-file stop and the tools that must ride inside the exe.
3. `SCRIPT_STRINGS` in the Text page and the export.
4. The two refusal proofs on a damaged model and a used export folder.
5. Merge candidates, not merged and not gated: A3's `-ExportAll`/`-ExportTextures`/`-ExportMusic`
   (`v1/04-shell` `265d8ac`, `00af047`, `61239b6`), the movie pacing pair (`555cbae`, `89037d2`), the
   unused-entry skip rule, and the Cancel rule (refuse a cut file, always allow the press).
6. Merge the newer `v1/01`, `v1/02` and `v1/03` commits, one branch at a time, gate each time.
7. Prove workspace confinement by path audit.
8. Triage the CI workflows.
9. Tag `v1.0.0-alpha.1` only when its gate passes.
10. ~~The start with no path~~ Done on 2026-12-13: the chosen workspace is kept beside the program
    and the next start opens it with no chooser. Proved on a fresh copy of the file of record; see
    GUI acceptance. Not proved: a folder that refuses the record file.

## Model count units

Two numbers describe models, and they count different things. Both are recorded so no page claims the
other's quantity:

| Number | Unit | Meaning |
|---:|---|---|
| 8,806 | model files | what the Models page lists: 8,789 distinct paths, 17 files that two paths use, 19 entries that come through `.svn\text-base` copies |
| 13,114 | model occurrences | the older count: one row per place a model appears inside a container, so one file that two archives hold counts twice |

## Issues (snapshot 2026-12-13; statuses superseded by the current head and Phase 0 audit where later work closed them)

**P0** — the single-file artifact could not open a prepared workspace.
- Cause: the launcher unpacks itself to `<workspace>\Runtime\app\<hash>`, which lies inside the chosen
  workspace, and `WorkspaceLocator.AssertPreparationWorkspace` refused any code directory inside the data
  root. Fixed: that layout is accepted as app-managed data under `<workspace>\Runtime`, and a workspace
  that is the app's own program folder is still refused. The artifact was rebuilt on this fix; QA can
  re-test. Not yet re-tested by an agent: the artifact has not been started against a prepared workspace.

**P1**
- The resolver returns 268 rows of a 15,680-row catalog, so the model index starts nearly empty.
  Owner: Agent 3. Not fixed here.
- `SCRIPT_STRINGS` is not offered by the Text page or the export yet (Agent 2's `strings` stage writes
  `cells.csv` and `joined-lines.csv`).
- `v1/01` replay and cancel sweep are not done.
- The embedding (one file with no tools beside it) is designed in the ledger §9 and not implemented.

**P2**
- `-StartupProbe` retired; the hang cause was not found and is not pursued.
- Three performance rows need a window.
- The `dotnet10-compat` suppression is unreviewed.

**P3**
- The research branch's `.col2` notes disagree with the census reader; the reader wins.

## Known limits

- Windowed acceptance is not run by any agent. The owner's 2026-12-15 visual check is one user check on the exact exe/hash, not an agent window test or per-movie proof.
- No branch was merged without a gate run after it.
- A skipped suite is never counted as a pass.

## Blocked

- Publishing and any GitHub release wait for the owner's word.
- CI account-level failures are recorded once as an environment limit, not chased.

## Next gate

Current next work (2026-12-15): keep the documentation map and release records current with the merged head, decide the clean-room procedure and the transport blocker, complete the `build:linux-portable` manual job, and verify the All Files real-ROM proof outside the ROM-free gate. No specialized feature expansion.
