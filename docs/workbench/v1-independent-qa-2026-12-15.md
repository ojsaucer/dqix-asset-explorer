# Independent V1.0 acceptance QA, 2026-12-15

Agent 4, independent QA. Report baseline: `915b7ac8ee0d8f56a199c2769e6a277c8decb413`
(pipeline #105, job `3201808107`). Canonical fetched during the work: `5f382d8`
(`875b9f9` accounting contract, `6ed0f54` receipt metadata). The baseline executable
predates `6ed0f54`; no executable was built from the later canonical head.

Status words used here: **Real-data Verified** means this agent ran the check on the
retail ROM and read the saved output. **Synthetically Verified** means a fixture only.
**Manually Accepted** and **Certified** are not claimed.

## Inputs and method

| Item | Value |
|---|---|
| ROM | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, 268,435,456 B, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` |
| Accepted workspace | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` (read only) |
| Executable | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe`, 299,823,958 B, SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279` |
| Machine | `JAY`, Intel Core i7-9750H (6 cores, 12 logical), 15.8 GB RAM, Windows 11 Home build 26300 |
| Evidence root | `C:\Users\johnn\Desktop\v1-acceptance\qa-agent4-2026-12-15` |

The accepted workspace was used read only for inventory, All Files and extraction.
The executable and performance probe ran against a full copy (`ws-copy`) because
startup writes a cache and extracts bundled tools. The accepted checkpoint hash after
all tests is still `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483`
(4,465 B). No app window was opened.

## Completed

- Reproduced the universal inventory independently from the ROM and the accepted
  workspace: 104,031 entries, 50.99 s, exit 0.
- Audited the counts and source-location accounting against the shared contract.
- Re-extracted seven representative rows (flat, nested, container, refused, unknown,
  gap, region), re-read every saved file and hashed it.
- Ran the real-data All Files test against an independent inventory and the accepted
  workspace; checked its counts, paging, search/filter, extraction and saved bytes.
- Verified the pipeline #105 executable by size, SHA-256, `-Version`, `-ValidateOnly`,
  `-SelfCheck` and `-MovieBatch`.
- Reviewed all 14 CI skip reports from 13 suites and classified each.
- Compared the 525.8 s CI gate with the 423.0 s local gate and identified the cause.
- Recorded a repeatable fixed-name performance baseline (three probe runs) and RAM.
- Wrote a corrected clean-room procedure for the current C# portable executable.
  It was **not executed**.

## Verified

### Inventory and accounting (Real-data Verified)

Independent output: `inv-run1/universal-inventory.json`, SHA-256
`7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`; summary
`dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45`.

| Check | Independent result |
|---|---|
| Total entries (TE) | 104,031; equals layers 7,516 ROM + 89,044 members + 8 regions + 7,463 gaps |
| Unique contents (UCH) | 55,471 |
| Duplicate occurrences / groups | 48,560 / 7,499; `TE - UCH` reconciles |
| Identification | 34,650 identified, 60,807 probable, 8,574 unknown, 309 refused |
| Unknown split | gaps 7,463; members 1,105; ROM 6 |
| Refused formats | BMED 12, BMMP 283, DAT 13, SADL 1 |
| Containers | 8,193 discovered, 8,193 opened, 0 refused; CountOffset 5, GPC1 2, GPC2 1,671, NARC 6,049, PAC 466; max depth 3 |
| Byte partition | ROM 268,435,456 = FAT 255,277,289 + regions 960,585 + gaps 12,197,582; overlap 0; matches true; unexplored 0 |
| Workspace check | 7,521 files; 7,521 mapped/matched; 0 mismatch, missing or unmapped |
| Structural VSL | 104,031 of 104,031 rows pass parent, depth, range, cycle, child-count and hash-format checks |
| Duplicate links | 0 failures; unknown and refused overlap 0 |

The audit is in `inv-audit.txt`. The first range check falsely flagged 1,609 member
rows because it compared a member range with the parent's stored `Size`; the corrected
check uses `parent.DecompressedSize` when present, else `parent.Size`, and reports 0
range failures. That was a QA check error, not a product defect.

**Contract discrepancy (D1).** The shared contract at canonical `5f382d8` still says
the five `tdata` PAC rows `fat:7514!0..4` are refused with 85 unlisted children. The
independent inventory shows all five as `CountOffset`, `parsing=parsed`, 17 children
each, with 85 child rows present. The inventory is internally consistent; the contract
text and its `PDR` example are stale. Agent 1 owns the contract correction.

### Extraction and saved bytes (Real-data Verified)

`extract-check.ps1` extracted and saved seven rows, then read each saved file again and
hashed it. All seven matched the inventory length and SHA-256; `failures=0`. The flat
workspace file `UNPACKED/data/data/ani/al_qu.spr` also matched its row hash. The rows
covered a flat SPR, a nested BMD0 member, a GPC2 container, a refused BMED, an unknown
LZ10, a gap and the NDS header region. Evidence: `extract-check.log`.

### All Files (Real-data Verified, with a discrepancy)

`Test-DqixAllFilesPage.ps1` ran in real-data mode with the independent inventory, the
accepted workspace and the ROM. Result: **PASS, 144 checks, exit 0**. Counts:
total 104,031, unknown 8,574, wrapper-only 504, refused 309, CountOffset 5 containers
with 85 children. Measurements: load 3,365 ms, 209 pages, 500 rows per page, total test
elapsed 92,986 ms. The three exception lines in the log are deliberate contract-error
checks (wrong `Kind`, missing `SchemaVersion`, duplicate `ResourceId`), not failures.

**Discrepancy (D3).** `tests/registry.json` at canonical claims 146 checks, load
3,993 ms and 27.4 s for the same real-data test. This run executed 144 checks and took
93.0 s. The script has conditional assertions, so the two-check difference is plausible,
but the registry's 146/27.4 s is **not reproduced** and must not be quoted as verified.
The 93.0 s is the whole test (compile, independent scan, extraction and workspace walk),
not a page-load metric.

### Executable from pipeline #105 (Real-data Verified)

- Size and SHA-256 match Jay's baseline exactly.
- `-Version` prints `1.0.0+915b7ac8ee0d.915b7ac8ee0d8f56a199c2769e6a277c8decb413`,
  the same path and SHA-256.
- `-ValidateOnly` on the workspace copy: exit 0, `startup ok (Ready)`, 268 resolved
  rows and 268 map rows.
- `-SelfCheck`: exit 0, all 23 section/control checks pass, `SELF-CHECK: all sections opened`.
- `-MovieBatch`: exit 0, 6 rows, 6 of 6 MP4 files, 0 refused/unverified, 0 staging
  leftovers. The six files and hashes are recorded in the clean-room procedure and
  match the prior accepted reference.
- No app window was opened and no process was left running.

The workspace copy needed one ACL repair: `robocopy` copied the parent's inherited ACL
onto `startup-cache`, so the app correctly refused it. Setting the copy's cache folder
to current-user + SYSTEM only fixed it. This is a copy artifact, not a product defect;
the clean-room procedure creates a fresh root so it does not arise.

### Unknown and refused handling (Real-data Verified)

Unknown rows remain in the inventory and in All Files; 8,574 unknown rows split into
7,463 gaps, 1,105 members and 6 ROM rows. Refused rows remain visible with their reason;
309 refused rows, formats BMED 12, BMMP 283, DAT 13, SADL 1. No refused container row
has `ChildCount=0`. The five `tdata` rows are parsed, not refused. Extraction of a
refused BMED and an unknown LZ10 both returned the exact saved bytes and hash.

### CI skip classification

All 14 skip reports from 13 suites in pipeline #105 are listed. A skip is not a pass.

| Suite | Why it skipped | Classification |
|---|---|---|
| `Test-DqixFontSealedExport.ps1` | No ROM-prepared `FONT_MASK_LIBRARY` / `pack_lv5` font data | **Missing required release coverage**: no real-checkpoint PASS for the font package/banks; the pin, counts, three-bank export and wrong-pin refusal did not run |
| `Test-DqixMapGeometryContract.ps1` | ROM-free test has no prepared map assets | **Acceptable environmental skip**: real-checkpoint `Test-DqixMapGeometryExport.ps1` PASS 2026-12-10 (B01M05, 24 assertions) and `-FamilyProbe map` cover the behavior; evidence is older than this head |
| `Test-DqixPreparationRecovery.ps1` | `DQIXAssetExplorer.dll` absent from the clean CI Release output | **Defect requiring investigation**: the suite passes locally (2026-12-15) but the CI test job does not receive the build output; this is a CI coverage gap, not a data limitation |
| `Test-DqixGpcVerifier.ps1` | Real GPC files absent; synthetic decoders only | **Missing real-data verification**: real GPC2/packed GP1/corruption cases did not run |
| `Test-DqixPreviewBackground.ps1` | Font-mask package absent | **Missing real-data verification**: the four real font-export cases did not run |
| `Test-DqixObg.ps1` | Research source-layout proof CSV not accessible | **Missing real-data verification**: corpus validation did not run; real OBG suites have no registered PASS |
| `Test-DqixOverlayEvidence.ps1` | `UNPACKED\y9.bin` absent | **Missing real-data verification**: real overlay/runtime evidence did not run |
| `Test-DqixOptionalFonts.ps1` (2 reports) | Private `FONT_MASK_LIBRARY` absent | **Acceptable environmental skip**: 21 assertions passed; the two skipped cases are explicitly optional and the private package is not shipped |
| `Test-DqixPlayerPreviewRealSample.ps1` | Real player-model sample bundle absent | **Missing required release coverage**: no real Rusty Sword render evidence for this head |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | Equipment inventory index absent | **Missing real-data verification**: inventory panel cases did not run |
| `Test-DqixSymbolNativeAudit.ps1` | No ROM; native certificate cases mutate a ROM copy | **Missing required release coverage**: six synthetic checks passed, but the three native tamper refusals did not run |
| `Test-DqixTextureCoverage.ps1` (2 reports) | `ev999993200.nsbmd` absent from `TEXTURE_EFFECTS` | **Missing real-data verification**: broad texture candidates have a 2026-12-09 PASS, but this shared-leaf case did not run |
| `Test-DqixTextureEvidence.ps1` | `arrow0.spr` absent | **Missing real-data verification**: native SPR/wide-SPR cases did not run |

The CI gate has one more skip report than the local gate because
`Test-DqixPreparationRecovery.ps1` runs locally and skips in CI. The other 13 reports
are the same.

### Gate timing: 409 s, 423 s and 543 s

Pipeline #105's gate job was 541.560 s; its gate metric is 525,792 ms. The local final
gate on the same code was 422,999 ms. Both ran 139 suites. Comparing the per-suite
times: 131 of 139 suites were slower in CI; median ratio 1.2666, mean 1.275; 110 suites
were more than 1.15x slower and 81 more than 1.25x slower. The largest absolute increases
were PreparationCleanup 19,634→26,660 ms, Symbols 18,411→23,715 ms, ViewerCheckpoint
13,231→18,233 ms, RomCheckpoint 11,966→16,051 ms, ReleaseSafety 5,015→8,069 ms and
AllFilesPage 5,531→8,157 ms.

The slowdown is broad and uniform, not concentrated in a changed suite. The docs-only
pipeline #105 and the earlier code pipeline #3201576581 (410.6 s) run the same code and
the same suite set; the 409.3 s figure was on `be5faea`. The logs contain no CPU or
runner-load telemetry, so the cause is best stated as **shared-runner/machine contention
and run-to-run variance**, not a code regression. The extra skip does not add time. A
regression would show one suite or one stage moving sharply; that is not present.

## Remaining

- **Full VSL hash reslice** of all 104,031 rows was not run. The structural VSL audit,
  seven saved-file extractions and the All Files extraction checks pass, but the
  contract's full "slice every row" test has no registered real-checkpoint suite.
- **Fresh ROM preparation and the clean room** were not run. Jay must authorize them.
- **Window metrics** `load.window_cold_start`, `load.model_preview_first_frame` and
  `load.texture_page` are unmeasured because no window was opened.
- **Search/filter, hex inspection, single extraction and batch extraction** have no
  fixed-name timing metric. Their correctness is covered; their responsiveness is not.
- **No executable for canonical `5f382d8` / `6ed0f54`.** The baseline exe is
  `915b7ac8`; the later receipt fields and CI changes are not in it.
- **No manual acceptance** of the `915b7ac8` exe. The prior owner acceptance is for
  `aed6aa4`.
- The accepted workspace has no `UNIVERSAL_INVENTORY` folder; the independent inventory
  was produced outside it. A fresh preparation is needed for in-workspace evidence.

## Measurements

Full details and per-run values: [v1-performance-baseline-2026-12-15.md](v1-performance-baseline-2026-12-15.md).

| Fixed metric | Median | Worst | Runs |
|---|---:|---:|---|
| `load.workspace_open` (warm) | 16,111 ms | 16,868 ms | 16,111 / 15,427 / 16,868 |
| `load.catalog_build` (cold cache) | 25,257 ms | 26,129 ms | 25,257 / 22,445 / 26,129 |
| `load.inventory_build` | 38,882 ms | 128,682 ms | 128,682 / 30,348 / 38,882 |
| `load.inventory_load` | 4,044 ms | 4,371 ms | 4,044 / 4,371 / 3,219 |
| `load.all_files_first_page` | 4,493 ms | 4,540 ms | 4,493 / 4,199 / 4,540 |
| `load.all_files_page_change` | 12 ms | 13 ms | 6 / 13 / 12 |
| `load.area_3d` | 8,751 ms | 9,413 ms | 9,413 / 7,780 / 8,751 |
| `load.export` | 107 ms | 183 ms | 107 / 183 / 86 |
| `load.export_verify` | 13 ms | 14 ms | 13 / 12 / 14 |

The first `load.inventory_build` run (128.7 s) is a cold-file-cache/contention outlier;
the next two were 30.3 s and 38.9 s. The accepted build's stage receipts total
2,080.6 s (about 34.7 min), but that is a receipt record, not a fresh preparation.
The prior fresh preparation took 55.36 min. Peak headless working set was 29.6 MB
(startup), 29.6 MB (all-section self-check) and 30.1 MB (export probe); GUI idle RAM
was not measured.

## Defects and regressions

| ID | Finding | Severity | Owner / action |
|---|---|---|---|
| D1 | Contract says five `tdata` PAC rows are refused with 85 unlisted children; real inventory has them parsed with 17 children each and 85 child rows | Medium (documentation/accounting) | Agent 1: correct contract and `PDR` example |
| D2 | `Test-DqixPreparationRecovery.ps1` skips in CI because the Release DLL is absent, although it passes locally | Medium (CI coverage) | Agent 1: pass the build output or run the suite in the build job |
| D3 | Registry claims 146 checks / 27.4 s for real All Files; independent run is 144 checks / 93.0 s | Low (evidence accuracy) | Agent 3/1: reconcile the count and quote the measured run |
| D4 | No full VSL hash reslice and no registered real-checkpoint VSL/accounting suite | High for certification | Agent 1/2: add and run the real-checkpoint audit |
| D5 | Canonical `5f382d8` has code after the baseline exe; no exe for `6ed0f54`/`5f382d8` | High for release integration | Agent 1: build and verify a new exe before certification |
| D6 | Window metrics and manual acceptance are unmeasured | Expected gap, not a regression | Agent 3/4: run after Jay authorizes a window check |
| D7 | Fresh preparation/clean room not run | Blocker for final certification | Jay authorization, then Agent 4 |
| D8 | First inventory probe run 128.7 s vs 30–39 s later | Low (variance) | Record worst case; do not optimize from one run |
| D9 | Copy's inherited `startup-cache` ACL was refused by the app | None (copy artifact) | Clean-room uses a fresh root; no product change |

No code regression was found in the checks performed. The gate slowdown is
best explained by environmental variance, not a code regression. The inventory and All Files counts are
consistent with each other and with the independent scan; the only count-level
disagreement is the stale contract text.

## Integration

- QA branch: `qa/v1-acceptance-2026-12-15`, based on `915b7ac8`, merged with canonical
  `5f382d8`; this report and the two companion documents are the only staged files.
- No source, test, CI or registry change was made by this agent.
- The report remains an acceptance record for `915b7ac8`; the canonical head is newer.
- Merge into canonical only after the documents are reviewed; push the QA branch and
  canonical together.

## Next action

1. Agent 1 corrects D1 and D2, builds an executable from the current canonical head,
   and records its hash/version.
2. Agent 1 or 2 registers and runs a real-checkpoint VSL/accounting suite (D4).
3. Jay authorizes the clean room; Agent 4 runs the corrected procedure and records
   actual counts, not the expected ones.
4. Agent 3 or Jay performs the on-screen All Files/movie acceptance and records what
   was observed; window metrics are measured then.
5. Re-run the real All Files test and reconcile 144 vs 146 checks (D3).

## Blockers

- Clean-room execution needs Jay's explicit authorization.
- Manual/window acceptance needs a person at the screen; QA did not open a window.
- Full VSL hash reslice needs a registered real-checkpoint suite or a longer audit run.
- Certification of canonical `5f382d8` needs an executable built from that head.

## Time spent (approximate)

| Activity | Time |
|---|---:|
| Investigation (contract, code, logs, CI, workspace) | 95 min |
| Implementation (QA scripts and evidence setup) | 15 min |
| Integration (fetch, merge, branch) | 15 min |
| Debugging (ACL copy failure, probe arguments, extraction log) | 25 min |
| Testing (inventory, audit, extraction, All Files, exe, probe, movies) | 70 min |
| Documentation (this report, baseline, clean-room procedure) | 45 min |
| **Total** | **265 min (about 4 h 25 min)** |

## What I did and what I need from Jay

I reproduced the real-ROM inventory and its accounting, checked seven saved
extractions byte for byte, audited the real All Files run, verified the pipeline #105
executable headlessly, classified every CI skip, explained the gate-time difference,
and recorded a repeatable fixed-name performance baseline. I also prepared a corrected
clean-room procedure for the current portable exe and did not run it.

I need Jay to authorize the clean room, provide an observer for the on-screen check,
and approve building and verifying an executable from the current canonical head. I
also need Agent 1 to correct the stale `tdata` contract text and the CI recovery-suite
skip, and Agent 1/2 to register the full real-checkpoint VSL audit before V1.0 is
called certified.
