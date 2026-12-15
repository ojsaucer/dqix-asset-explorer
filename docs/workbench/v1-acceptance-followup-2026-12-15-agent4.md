# V1.0 acceptance follow-up, 2026-12-15 (Agent 4)

Dated record. Branch `qa/v1-acceptance-2026-12-15` on top of canonical
`release/v1.0-integration` `e3d6b83` (itself on top of `178ddad`). Worktree
`C:/Users/johnn/Desktop/dqix-wt/agent4-qa`.

Status vocabulary used here: Planned, Implemented, Integrated, Synthetically
Verified, Real-data Verified, Manually Accepted, Certified.

| Item | Status |
| --- | --- |
| Fresh-exe preparation and inventory verification on `178ddad` | Real-data Verified (inventory and receipts); fresh library/checkpoint finding F1 open |
| Memory and synchronous batch-extraction assessment | Assessed; no code change; see observations O-1/O-2 |
| All Files 144 vs 146 check reconciliation | Real-data Verified |
| Real-checkpoint VSL/accounting audit suite (D4) | Implemented, registered, Real-data Verified |
| Clean room | Not run; waits on Jay's explicit authorization |
| Manual/on-screen acceptance | Remaining |
| V1.0 certification | Not Certified |

Inputs:

- Executable: `C:/ci/artifacts/DQIXAssetExplorer-178ddad67bda.exe`, 299,832,150 B,
  SHA-256 `5f3d348c341b5a9f42eec78835d55f05ba206f903db510572a994e2ddc4b2eab`,
  version `1.0.0+178ddad67bda.178ddad67bdacfb606b1cbc426c2bbab4331a916`, pipeline
  `3204123101`.
- ROM: `C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds`, 268,435,456 B, SHA-256
  `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (unchanged).
- Canonical inventory: `C:/Users/johnn/Desktop/v1-acceptance/qa-agent4-2026-12-15/inv-run1/universal-inventory.json`,
  71,842,743 B, SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`;
  summary SHA-256 `dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45`.
- Accepted readonly workspace:
  `C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f`.
  Its `checkpoint/viewer-checkpoint.json` stays 4,465 B and SHA-256
  `2de507798c25c1546bee28d3951e73db5a3a891522a09ed14053fe29ef2f3483`.
- Evidence root: `C:/Users/johnn/Desktop/v1-acceptance/qa-agent4-2026-12-15`.

## Job 1: fresh-exe preparation and inventory

Headless run, no visible window:

```
DQIXAssetExplorer-178ddad67bda.exe -Prepare C:/Users/johnn/Desktop/v1-acceptance/rom/dqix.nds \
  -Workspace <ROOT>/ws -NoOpen
```

with `DOTNET_BUNDLE_EXTRACT_BASE_DIR=<ROOT>/extract`, where
`ROOT=C:/Users/johnn/Desktop/v1-acceptance/qa-agent4-2026-12-15/exe-178ddad-2026-12-15`.

Result: exit 0, `Complete: True`, no `INCOMPLETE.txt`, build
`b-251d452f2153`, data fingerprint
`240abff18eb365d40bf902e1e21646bdf41d19ba2614e9500d1b9cf768a0677a`;
started 13:03:28 and ended 13:36:40 MST (about 1,992 s / 33.2 min). All 12
stage receipts exist and are `executed`, not `reused`:

| Stage | Duration |
| --- | --- |
| extraction | 70.4 s |
| fonts | 18.7 s |
| symbols | 8.0 s |
| textures | 802.3 s |
| 2d | 172.2 s |
| maps | 4.2 s |
| candidates | 125.9 s |
| context | 3.3 s |
| metadata | 10.5 s |
| library | 390.3 s |
| checkpoint | 236.0 s |
| inventory | 118.0 s |

Area model manifest built after the 12 stages: 669 areas (661 supported, 8
blocked), 26.9 s.

New receipt fields verified by
`qa-agent4-2026-12-15/verify-fresh-178ddad.ps1` (91 checks PASS, exit 0, log
`qa-agent4-2026-12-15/verify-fresh.log`):

- Every one of the 12 stage receipts has `PreparationVersion`
  `1.0.0+178ddad67bda.178ddad67bdacfb606b1cbc426c2bbab4331a916` and `RomSHA256`
  `a5bbe96f...9b32`.
- `preparation-run.json` and `preparation-identity.json` carry the same
  `PreparationVersion` and `RomSHA256`; the run record says `Complete: true`.
- `stage-inventory.json`: `Mode: executed`, `PreparationVersion` and `RomSHA256`
  as above, `InventorySHA256` `1ce15d659494df7088c4dd5970c8607df0d8ab3a60ad826ebf24d6f34f2a6841`,
  `InventorySchemaVersion: 1`, `InventoryEntryCount: 104031`,
  `InventoryGenerationMilliseconds: 117261.2853`, `InventorySummaryPath:
  UNIVERSAL_INVENTORY/universal-inventory-summary.json`, `InventorySummarySHA256`
  `3b3588df4bde0bdd0e75703b3704f671eec1a680296525e9e5c621ce95630a2e`,
  `ActionMilliseconds: 117295`, `TotalMilliseconds: 117295.7749`. Both inventory
  and summary file records in the receipt match the actual fresh bytes and
  lengths.

Inventory match:

- Fresh `universal-inventory.json` is 71,842,786 B, SHA-256
  `1ce15d659494df7088c4dd5970c8607df0d8ab3a60ad826ebf24d6f34f2a6841`; fresh summary
  is 8,356 B, SHA-256
  `3b3588df4bde0bdd0e75703b3704f671eec1a680296525e9e5c621ce95630a2e`.
- The raw fresh bytes differ from the canonical inventory only in the embedded
  `Summary.WorkspaceCheck.Workspace` host path. Replacing only the JSON-escaped
  fresh build path with the JSON-escaped accepted workspace path gives exactly
  71,842,743 B and SHA-256
  `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`; the summary
  normalizes to SHA-256
  `dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45`.
- Fresh summary checks: 104,031 entries; containers discovered/opened/refused
  8,193/8,193/0; 8,191 opened containers with child rows (audit); layers
  7,516/89,044/8/7,463; unknown 8,574, refused 309, unique 55,471, duplicate
  occurrences 48,560, duplicate groups 7,499; byte partition overlap 0, covered
  256,237,874, gap 12,197,582, unexplored 0; workspace 7,521 files matched,
  0 mismatch, 0 missing.
- The real-checkpoint audit run against the normalized fresh inventory and the
  fresh build workspace passed all 50 checks (`qa-agent4-2026-12-15/inv-fresh-audit.log`,
  `inv-fresh-audit-receipt.json`): VSL structural 104,031/104,031, VSL reslice
  104,031/104,031, reslice errors 0, workspace 7,521 verified files
  (256,085,005 B). It took 122,837 ms on the fresh build.

Headless validation on the fresh workspace:

- `-ValidateOnly -Workspace <ROOT>/ws` exit 0, log ends `startup ok (Ready)`;
  full log has no fail/error/exception text.
- `-SelfCheck -Workspace <ROOT>/ws` exit 0, log ends `SELF-CHECK: all sections
  opened`; full log has no fail/error/exception text.

Finding F1 (fresh library and checkpoint counts differ from the accepted
reference):

- Fresh `checkpoint/viewer-checkpoint.json` is 4,550 B, SHA-256
  `e28165a1cf2220fa9ddfc7a0702f02f574c8d2056d90045a43623569134a2b2d`,
  `Status: validated`, `ArtifactValidated: true`, `CanonicalAssets: 9505`,
  `Occurrences: 11821`. The accepted reference has 16,026 assets and 21,042
  occurrences (4,465 B, hash above).
- Cause seen in the fresh evidence: the standalone executable cannot start the
  external Nitro metadata tool. Fresh `TEXTURE_CONTEXT/review.csv` has 16,681
  review rows, starting with `Context inspection failed: The Nitro metadata
  tool could not be started: apicula-latest-windows\apicula.exe`; fresh
  `TEXTURE_CANDIDATES/summary.json` has 11,879 candidate occurrences and 11,879
  images, while the accepted reference has 21,171 occurrences and 21,127
  images. `CandidateNitro.cs` starts
  `apicula-latest-windows/apicula.exe` under the source root; the folder exists
  in the repository/workspace root but not next to the artifact in
  `C:/ci/artifacts`.
- The inventory is independent of this tool and still matches the canonical
  inventory. The fresh checkpoint is `validated` but is not byte-identical to
  the accepted reference, and the clean-room procedure Step 4 pass criteria
  list 16,026 assets / 21,042 occurrences and say to report a different count.
  Treat F1 as an open fresh-preparation defect/limitation to resolve or
  explicitly accept before clean-room/certification, not as silently accepted
  evidence.

## Job 2: memory and synchronous batch extraction

Assessment from Agent 3's measured evidence and code inspection; no
optimisation done.

Measured numbers:

- Whole application process: All Files browse working set 867.6 MB, peak 868.0
  MB; export 865.6 MB working set, 867.9 MB peak.
- Page-only driver (PowerShell host, not the app): 118.7 MB before load, 287.1
  MB after load (+168.4 MB for the 71.8 MB inventory, about 1.62 KB per entry),
  234.8 MB after browse, 271.9 MB after single export, 253.7 MB after batch
  export.
- First page load 3,573–3,664 ms; single-row extraction about 2.2 s; the
  synchronous batch path measured 2,238 ms and 2,300 ms for 100 rows in the
  probe/perf suite, and 3,011.6 ms for 100 varied rows (755,580 B) in the real
  driver; hash verification 832.3 ms.
- Code: `AllFilesPage.cs` click handler `extractSelected.Click` calls
  `PromptExtractSelected()` (around line 895/1,682), which calls
  `ExtractSingle`/`ExtractBatch` directly on the UI thread; `MaxBatchFiles =
  500`; there is no worker or cancel path in `ExtractBatch`.

Requirement check:

- No accepted requirement sets a numeric memory limit or a latency threshold
  for All Files. `docs/workbench/ux-performance-baseline.md` has proposed
  placeholders only and explicitly calls them "not accepted thresholds" (UI
  heartbeat no greater than 100 ms unresponsive gaps during filtering/export;
  peak memory TBD). The All Files and resource-accounting contracts require
  bounds, workspace protection, exact extraction and auditable resources, not
  a memory or batch-latency number.
- Therefore neither item is a defect against a stated accepted requirement.
  They are performance risks / user-visible limitations.

Recommendation:

- Accept for V1.0 with the limitation documented, provided Jay records the
  actual budget decision. To extrapolate: 500 rows at the measured 100-row rate
  is roughly 11–15 s of frozen UI in the worst case (unmeasured; linear
  assumption only).
- The 868 MB figure cannot be attributed to All Files alone: the page-only
  driver shows only +168.4 MB for the loaded inventory, and the app's warm
  startup library/catalog (about 16k rows in the accepted workspace; 9,505 in a
  fresh build) is already in the 868 MB process. A clean attribution needs one
  in-app measurement before and after All Files load, not the current mix.
- Backlog (post-V1.0 or before certification if a budget is adopted): move batch
  extraction to a worker with progress and cancel; avoid holding all decoded
  row bitmaps/hash state; set and record a memory budget. Do not change code in
  this turn.

## Job 3: All Files 144 vs 146 checks

Cause in `Test-DqixAllFilesPage.ps1`:

- With no `-Inventory`, the suite sets `$explicitInventory = $false`, resolves
  the default inventory inside the workspace (`<Workspace>/UNIVERSAL_INVENTORY/
  universal-inventory.json`), and runs two extra default-path checks (lines
  651–653): the default inventory path is inside the workspace folder, and it is
  not in the user temp folder.
- With an explicit `-Inventory`, `$explicitInventory = $true`, the suite calls
  `SetInventoryPath` itself (line 649), and those two default-path checks are
  skipped. My earlier run passed an explicit `-Inventory`; Agent 3's run passed
  only `-Workspace` and `-Rom`, so Agent 3 ran the two default checks.

Reproduced both counts on the same canonical inventory (temporary workspace
with `UNIVERSAL_INVENTORY/universal-inventory.json` and summary copied in, ROM
the real ROM):

- No `-Inventory`: `PASS: 146 checks. Mode: real data.` load 9,442 ms,
  totalElapsed 58,022 ms, exit 0 (`qa-agent4-2026-12-15/allfiles-count-146.log`).
- With `-Inventory <workspace>/UNIVERSAL_INVENTORY/universal-inventory.json`:
  `PASS: 144 checks. Mode: real data.` load 9,212 ms, totalElapsed 54,197 ms,
  exit 0 (`qa-agent4-2026-12-15/allfiles-count-144.log`).

Correct number: **146** for the documented real-ROM invocation with the
default in-workspace inventory. **144** is the count only when `-Inventory` is
explicitly overridden, which intentionally omits the two default-path checks.
Both runs passed; this is an invocation-dependent count difference, not a test
failure or a defect in the suite.

## Job 4: real-checkpoint VSL/accounting audit (D4)

Added `Test-DqixUniversalInventoryReal.ps1` at the repository root and
registered it in `tests/registry.json` as:

- Area `coverage`, Classification `real-checkpoint`, Gate `false`, Params
  `RomPath` and `Workspace` required true.
- It is a real-data suite and is NOT part of the ROM-free gate. The existing
  ROM-free gate suite `Test-DqixUniversalInventory.ps1` remains the gate's
  evidence for the synthetic rules; it was not skipped or replaced. The new
  suite was run unskipped on real data here, not merely registered.

What the suite does: reads the ROM and inventory independently of app helpers;
implements its own LZ10/LZ11 and GPC decoders and reslicer; checks ROM identity,
inventory/summary identity and counts, entry layers, every entry's structural
payload identity and VSL reslice hash, duplicates/unknown/refused/partial
counters, container tree depth/children/kinds (including CountOffset containers),
byte partition and exact gap rows, workspace check and every workspace file
length/SHA-256.

Canonical accepted inventory + accepted workspace run (before the fresh run):

- `PASS: 50 universal inventory real-checkpoint audit checks`, 0 failed, elapsed
  38.7 s, exit 0; receipt
  `qa-agent4-2026-12-15/inv-real-audit-receipt.json`, log
  `qa-agent4-2026-12-15/inv-real-audit.log`.
- TE=104,031; layers 7,516/89,044/8/7,463; UCH=55,471, DO=48,560, duplicate
  groups 7,499, unknown 8,574, refused 309, PDR=0; containers
  8,193/8,193/0 with 8,191 with children; kinds CountOffset 5, GPC1 2, GPC2
  1,671, NARC 6,049, PAC 466, maxDepth 3; Tdata parsed 5 children 85;
  VSL_structural 104,031/104,031; VSL_reslice 104,031/104,031; reslice_errors
  0; byte partition rom 268,435,456, fat 255,277,289, region 960,585, gap
  12,197,582, overlap 0, covered 256,237,874, unexplored 0, gapRowsExact true;
  workspace 7,521 rows / distinct / verified files, bytes 256,085,005;
  inventory SHA `7087e312...4802`, summary SHA `dc01556b...2c45`.
- Fresh normalized inventory + fresh build workspace run: PASS 50 checks, 0
  failed, elapsed 122,837 ms, exit 0; same VSL and accounting lines, workspace
  7,521 verified on the fresh build
  (`qa-agent4-2026-12-15/inv-fresh-audit.log`,
  `inv-fresh-audit-receipt.json`).

Contract correction now matches the audit: the CountOffset containers
`fat:7514!0..4` have 17 children each (85 child rows), PDR=0 for this producer,
and `Summary.PartiallyDiscoveredEntries` is a schema-v2 field only. D4 is
closed for the canonical inventory and for the fresh normalized inventory.

## Completed

- Ran fresh headless preparation and inventory on the 178ddad executable from
  a new workspace; verified all 12 stage receipts, new receipt fields, summary
  counts, byte-for-byte canonical inventory after path-only normalization, and
  50-check real audit on the fresh build.
- Verified headless `-ValidateOnly` and `-SelfCheck` pass on the fresh
  workspace.
- Assessed Agent 3's memory and synchronous batch-extraction observations
  against the contracts and baseline; classified them as risks, not defects
  against accepted requirements; wrote a recommendation.
- Reconciled 144 vs 146 with code reference and direct reproduction of both
  invocations.
- Implemented and registered the real-checkpoint VSL/accounting audit suite;
  passed 50/50 checks on canonical and fresh normalized inventory.
- Ran the local ROM-free readiness gate to completion: PASS, 139 suites, 14
  skip reports from 13 suites, exit 0 (run concurrently with the fresh
  preparation; 1,295,833 ms local, versus CI pipeline 487,477 ms). No skipped
  suite is reported as passed.
- Wrote this dated report and updated the two documentation indexes.

## Verified

- Executable hash/size/version, ROM hash/size, canonical inventory/summary
  hashes, accepted workspace checkpoint hash unchanged (91-check fresh
  verification script, exit 0).
- Fresh preparation: exit 0, `Complete: True`, 12 executed stage receipts, no
  reused stages, build activated, data fingerprint recorded.
- Fresh inventory: 104,031 entries, 8,193 opened containers, 8,191 with
  children, 71,842,743 bytes and canonical SHA-256 after removing only the
  workspace path difference; summary accounting and byte partition match;
  workspace 7,521 matched.
- Fresh inventory stage receipts: all seven new Inventory* fields and
  PreparationVersion/RomSHA256 present and correct.
- Fresh headless validation: exit 0, `startup ok (Ready)`; self-check: exit 0,
  `SELF-CHECK: all sections opened`.
- Real-checkpoint audit: 50/50 checks, VSL structural 104,031/104,031 and
  reslice 104,031/104,031, 0 errors, on canonical and fresh normalized copies.
- All Files suite: 146 checks default, 144 checks with explicit `-Inventory`;
  both exit 0 on real data.
- Local gate: PASS all 139 ROM-free suites, 14 skip reports from 13 suites
  (skips are not counted as passes); `Test-DqixTestRegistry.ps1` PASS 2,967
  checks (256 scripts, 11 drivers, 139 gate suites, 5 unverified).
- Fresh checkpoint finding: recorded, not hidden; accepted workspace remains
  untouched.

## Remaining

- Resolve or explicitly accept finding F1 (fresh standalone preparation cannot
  start `apicula-latest-windows\apicula.exe`; library/checkpoint are
  9,505/11,821 rather than accepted 16,026/21,042). Decide whether the release
  artifact must ship/locate the Nitro tool or whether the clean-room expected
  counts and fresh-workspace evidence must be amended with an explicit limit.
- Clean-room procedure is still not run; it needs Jay's explicit authorization.
- Manual/on-screen acceptance (visible window, interactive viewer, human
  view of metrics) is still outstanding.
- No artifact was rebuilt from this turn's commit; the verified executable is
  the pipeline `3204123101` artifact built from `178ddad`.

## Measurements

- Fresh preparation: 1,992 s wall (13:03:28–13:36:40 MST), stages as listed
  above; inventory stage action 117,295 ms, generation 117,261.3 ms, total
  117,295.8 ms.
- Fresh inventory: 71,842,786 B raw, 71,842,743 B and canonical SHA after
  path-only normalization; summary 8,356 B raw.
- Real-checkpoint audit: 38.7 s canonical accepted workspace; 122.8 s fresh
  build workspace; 50 checks, 0 failures both.
- All Files suite: 146 checks default (load 9,442 ms, total 58,022 ms); 144
  checks explicit inventory (load 9,212 ms, total 54,197 ms) on canonical
  inventory.
- Agent 3 measurements quoted for the assessment: application 867.6 MB working
  set / 868.0 MB peak browse; page-only driver 118.7 MB before load, 287.1 MB
  after load (+168.4 MB), 234.8 MB after browse, 271.9 MB single, 253.7 MB
  batch; 100-row batch 2,238 ms / 2,300 ms probe and 3,011.6 ms real driver;
  hash verification 832.3 ms; first load 3,573–3,664 ms; heartbeat 146 ticks /
  505.3 ms max gap.
- Local gate: 1,295,833 ms total (concurrent with preparation); 139 suites,
  14 skip reports from 13 suites, exit 0. CI reference: 487,477 ms.

## Defects

- **F1 (open, real material):** Fresh preparation from the standalone 178ddad
  exe misses the external Nitro tool (`apicula-latest-windows\apicula.exe`), so
  16,681 candidate review rows say the context inspector failed; fresh
  candidate occurrences are 11,879 vs 21,171 accepted, fresh library is 9,505
  assets / 11,821 occurrences and fresh checkpoint is 4,550 B SHA-256
  `e28165a1...b2d` vs accepted 16,026 / 21,042 / 4,465 B
  `2de50779...3483`. Inventory is unaffected and matches canonical. The
  clean-room procedure expects 16,026/21,042 and says a different count is a
  finding to report. No app code was changed in this turn.
- **No defect in the 144 vs 146 discrepancy:** both counts are correct for their
  invocation; 146 is the full default-path count.
- **No defect against an accepted requirement for memory or synchronous batch
  extraction:** unaccepted baseline placeholders only; see O-1/O-2.
- **Observations O-1/O-2 (risks, not defects):** ~868 MB whole-process working
  set with warm app and All Files (page-only driver adds 168.4 MB); 100-row
  batch extraction 2.2–3.0 s synchronous on the UI thread (500-row cap;
  extrapolated ~11–15 s linear worst case, unmeasured). Accept for V1.0 with
  documented limitation and post-V1 worker/progress/cancel backlog, or set a
  budget explicitly.
- **Closed from earlier cycle:** D1 contract text corrected by Agent 1
  (CountOffset `fat:7514!0..4`, 85 child rows, PDR 0, schema-v2
  PartiallyDiscoveredEntries); D4 closed by this report's real-checkpoint
  audit.

## Integration

- Files changed in this worktree: new `Test-DqixUniversalInventoryReal.ps1`;
  `tests/registry.json` entry; this report;
  `docs/workbench/README.md` and `docs/README.md` index links. No
  ROM-derived assets are staged or committed.
- Local gate passed before merge: `PASS: all 139 ROM-free readiness suites
  with 14 skip report(s)`, exit 0. `docs:check` and the tests registry suite
  passed on the final tree.
- Merged into `release/v1.0-integration` and pushed to remote `gitlab-dqix`
  after those checks; no force-push, no branch deletion, no GitHub in the
  critical path. Commit and remote head are reported in the turn summary.

## Next action

Jay/Agent 1 should decide F1 (ship or resolve the Nitro tool path for the
standalone exe, or explicitly adopt revised fresh-prep expected counts and
document the limit) before clean-room authorization and certification; then
authorize the clean room and arrange manual on-screen acceptance. Performance
items stay in backlog unless a budget is adopted.

## Blockers

- Clean-room execution requires Jay's explicit authorization.
- Manual/on-screen acceptance requires a person with a visible window.
- F1 needs an owner decision or fix before the clean-room pass criteria can be
  met as written.

## Time spent

These are approximate working minutes for this follow-up turn:

- Investigation: 45 min (receipts/code/contracts, 144 vs 146 code path, memory
  and batch source, fresh checkpoint finding cause).
- Implementation: 30 min (real-checkpoint audit suite, registry entry,
  verification script).
- Integration: 10 min (index updates, staging, commit, merge, push).
- Debugging: 20 min (audit/suite iteration and script fixes, normalization
  path handling).
- Testing: 65 min (50-check audit runs, fresh prep wait ~33 min, headless
  validation/self-test, 146/144 reruns, local gate ~22 min).
- Documentation: 20 min (this report and index updates).
