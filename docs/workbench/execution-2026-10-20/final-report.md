# Goal-alignment execution: final report

## Candidate freeze, fresh preparation, and candidate acceptance (2026-10-21)

The owner authorized candidate freeze and fresh ROM preparation. The exact current
source bytes passed the full registered gate (**46/46 rows**), then the canonical
clean-room candidate was built and prepared once. This is candidate acceptance
evidence, not release or human acceptance.

- Source: 93 release files, source-tree SHA256
  `E569E539F24BE8BB3D0DC53CFFF8F2F4C4088B53B3BC98EFFA2D74A2779000FA`;
  HEAD `76c109e98c7fe47ae46df4c545591d127fe2e6a3`; no source change during the gate.
- Candidate app: `C:\q\cand-20261021-191428\app`; 93 manifest entries, manifest
  SHA256 `B1A3CD7D2F7F37D5D67D307E145906FC417F67E7FA1ACD418C5815F71C7BC7F3`;
  archive SHA256
  `BBCD4358905510C2D877B3119F328ADBC762FA64C9A8F36ED3A39C511929461E`;
  extracted-archive verification found 93 files and zero mismatches.
- Fresh data: checkpoint SHA256
  `F26141158D4ED709CB452C4C74445EBB81197A0AB431EC68A8304390453F7EFF`;
  15,961 canonical assets, 20,954 occurrences, 268 maps. The checkpoint and app were
  built by the clean-room run, not by reusing the earlier development bundle.
- R2: **45/45 packaged research checks PASS** on the build directory
  (`C:\q\r2-20261021-195545`) and **45/45 PASS** on the extracted archive
  (`C:\q\r2-archive-20261021-202054`).
- Q2: **44 pre/post relocation checks PASS** on an internal-NTFS disposable copy
  (`C:\q\q2-20261021-195815\q2-evidence.json`). The test-owned old root was
  unavailable; default flat `DQIX_DATA` discovery, saved selection and research
  project reopen passed. The copied derived cache lost its private ACL and was
  preserved aside; the moved launcher recreated a private cache. That is a
  copy-fixture limitation, not a canonical byte change.
- F2: **PASS**, no failed checks (`C:\q\f2-20261021-201426\output\performance.json`):
  cold first useful 12,491.5 ms / 60,000; warm first useful 11,324.1 ms / 30,000;
  warm search 272.342 ms / 500; native preview 46.429 ms / 250; map preview
  93.178 ms / 250; heartbeat p95 103.331 ms / 200; first model availability
  45,073.402 ms / 180,000; peak working set 293.9 MiB / 1,024; cache flat at
  142,310,643 bytes.
- Freeze record: `candidate-freeze-20261021.json`. A Q2 setup pointer initially
  resolved the canonical checkpoint path; it was restored byte-for-byte from the
  untouched disposable copy and verified at `F261...7EFF` before Q2 and F2. No
  canonical app, asset, or checkpoint content remains changed.
- Still Blocked/Not tested: independent human/visual acceptance, real 150%/200% DPI
  confirmation, and exFAT/removable-media/power-loss acceptance. H3a/H2b manual
  findings remain open. No commit, publication, or release was performed.

**Latest technical closeout:** thumbnail shutdown is integrated and synthetically
verified: **39/39 stable-source suites PASS**, **108 release-safety checks PASS**,
**17/17 public-readiness suites PASS**, and the integrator's fresh-source independent
P2 replay **4/4 PASS**. See `thumbnail-shutdown-integration-closeout.md`. A second
agent rereview hit a usage limit; it did not provide sign-off. This closes the bounded
shutdown implementation, not native-model performance/cache, candidate or human gates.

**Thumbnail follow-up:** implementation has now returned; see
`thumbnail-shutdown-fix.md` and the latest section of `parallel-closeout.md`.
Independent review and the 39-script integration run are pending. The historical
gate labelled 37/37 actually contains 38 passing rows; this was a count error,
not a newly passed or failed test. New acceptance results must use actual counts.

**Latest continuation (2026-10-21):** this is not a final acceptance report. Read
`parallel-closeout.md` for new verification and the confirmed thumbnail shutdown
lifecycle defect, which is not covered by earlier integrated green. Candidate
readiness requires that local engineering finding to be resolved or explicitly
dispositioned. R4 image containment and dependency default resolution were corrected
and tested; the final compact-root registered regression is **37/37 PASS**, exit 0,
with no changes to its five snapshotted corrected source/test files during execution
(`%TEMP%\opencode\f02e63e\workbench.log`). The separately reproduced thumbnail
diagnostic still fails; fresh preparation and human/DPI acceptance remain unperformed.

Date: 2026-10-20. Base HEAD: `76c109e98c7fe47ae46df4c545591d127fe2e6a3`.
Disposition: **Candidate frozen and technically validated; human/visual/DPI and
exFAT/power-loss acceptance remain Blocked/Not tested. The earlier F1 warm-search
deviation is historical; F2 on the frozen candidate passes all budgets.**
The bounded correction order in `correction-handback.md` has been implemented;
the authoritative current evidence is at the top of `correction-progress.md`.
Another preparation run is not authorized or the next step.

Final re-review update: the three independent re-reviews returned and their
concrete findings were corrected. The final source compiles; targeted suites pass
(14 repair-review, 158 portable-map, 90 workspace, 91 repair-UI, 56/53/67
checkpoint/map, 50 performance-contract, 44 research-review, 60 viewer-selection).
Packaged R1 passes 45 checks on development bundle
`%TEMP%\opencode\dqix-final3-bundle-20261020-224538` (manifest SHA256
`2DF1195DAA374707FBB6F65EAA204EFD0E1ADF616DFD87DD4467964062203DA9`).
Corrected-byte F1 remains technically **failed** on the unchanged warm-search
500 ms ceiling: retained runs measured 539.686, 550.235 and 653.72 ms; the profile
run also measured heartbeat p95 230.204 ms over its 200 ms ceiling. The two
non-profile runs passed every other budget, including startup-cache stability at
`155876771` bytes. No warm-up was added, no sample dropped, and no budget relaxed.
**The owner accepted this overage as within acceptable limits on 2026-10-20; it
is an accepted deviation, not a technical pass.** Final integrated acceptance is
**35/35 registered scripts PASS** (the master runner registers 35, not 36;
checkpoint suites pass separately at 56/53/67). Release safety is 108 PASS and
public readiness is 17/17 suites PASS. Human, DPI and exFAT/power-loss gates
remain Blocked/Not tested; no candidate freeze or preparation has occurred.

## Candidate/source identity

**Superseded for candidate identity by the frozen candidate at the top of this
report.** The historical statements below describe the pre-freeze development tree;
the canonical candidate is `C:\q\cand-20261021-191428` with the hashes recorded in
`candidate-freeze-20261021.json`.

Independent re-reviews returned. `Q1-rereview.md` found no blocker in the two
originally reported Q1 paths; `checkpoint-rereview.md` and
`acceptance-rereview.md` reproduced concrete remaining defects, which were
corrected and retested. Current evidence is in `correction-progress.md` (158
portable-map, 90 workspace, 14 repair-review, 56/53/67 checkpoint/map, 44
research-review, 60 viewer-selection checks; 35/35 integrated scripts).
**Gate C is technically verified with the owner-accepted F1 deviation; F1 remains
Fail.** Candidate freeze/long-operation approval and candidate/human acceptance
remain outstanding; human/DPI and exFAT/power-loss coverage is not supplied by
that disposition. Older
performance passes and bundles below are historical only; crash recovery is
implemented and covered by the portable-map interruption suite.

- No candidate was frozen. All changes remain uncommitted in the working tree; no
  commit, publication, release, or clean-room preparation was performed.
- Reference ROM (located, not copied): 268,435,456 bytes, SHA256
  `A5BBE96F69256D973C145D92E69BB8813B6F07EDF28ABFD9D69B9C2C75599B32`.
- Development data: existing R3 prepared workspace/checkpoint
  `...\b-b5c37d1a7365\checkpoint\viewer-checkpoint.json`, SHA256
  `DDBE2F3BF07E16DB608F74025E2EAE219681E1BF2B5FC995C1201FA3EEF98062`.
- Current final3 development bundle (not a frozen candidate):
  `%TEMP%\opencode\dqix-final3-bundle-20261020-224538`; release manifest SHA256
  `2DF1195DAA374707FBB6F65EAA204EFD0E1ADF616DFD87DD4467964062203DA9`.
- Historical post-fix development bundle (superseded by final3):
  `%TEMP%\opencode\dqix-postfix-bin-20261020-182859` (93 files, includes the
  pinned converter); release manifest SHA256
  `436A5095ABA509C82B6BF0109133C7422580A78CC1F2156E92FCC3164BB27B6E`.
  Viewer `1136BF12...6F2BE1A`; research panel `1BE84EA9...54612D5F`.
- Pre-existing untracked `DebugCleanRoom.ps1` was preserved. No reset, force
  deletion, or broad file move was performed.

## Changed work

- Portable map contract: `DqixWorkspace.ps1`, `Export-DqixMapSources.ps1`,
  `Repair-DqixPreparedWorkspace.ps1`, checkpoint producers/callers,
  `DqixTextureViewer.cs`, and map/relocation tests.
- Research usability: `DqixResearchPanel.cs` and investigation error routing in
  `DqixTextureViewer.cs`.
- Measurement: new `Measure-DqixCandidatePerformance.ps1`; `Measure-DqixNavigation.ps1`
  is now an explicit-argument compatibility entry point.
- Acceptance/evidence: new `Test-DqixFreshPackageResearch.ps1`,
  `Test-DqixPortableMapRelocation.ps1`, `Test-DqixResearchNavigationAcceptance.ps1`;
  master runner registration; this status/report set.
- No research-schema, ROM, asset-identity, selection, or persistence schema change
  was introduced.

## Gate results

| Gate | Status | Evidence / blocker |
| --- | --- | --- |
| A — preflight/contract | Verified | `status.md` I0/frozen contract; HEAD and facilities recorded. |
| B - synthetic integration | Verified (synthetic) | Full acceptance 35/35; portable relocation 158 checks with old root absent; actual map preview; compile ok. |
| C - integrated synthetic gate | Verified (technical; F1 deviation owner-accepted) | Full acceptance 35/35, release safety 108 checks, ROM-free readiness 17/17; re-review findings corrected; owner accepted F1 warm-search overage. |
| D — frozen candidate/clean-room | Blocked | Separate explicit long-operation approval was not granted. |
| E — candidate acceptance | Blocked | Depends on Gate D candidate; R2/Q2/F2 were not run. |
| F — human/visual acceptance | Blocked | No independent human reviewer and no separate genuine 100/150/200% DPI environment; agent screenshots are not human evidence. |

## Verification actually run

- `CompileAll2.ps1` -> `compile ok`.
- `Test-DqixWorkbenchAcceptance.ps1` -> **35/35 registered scripts PASS**.
  Log: `%TEMP%\opencode\workbench-final3.log`.
- `Test-DqixReleaseSafety.ps1` -> 108 checks PASS.
  Log: `%TEMP%\opencode\release-safety-final3.log`.
- `Test-DqixPublicReadiness.ps1` -> all 17 ROM-free suites PASS.
  Log: `%TEMP%\opencode\public-readiness-final3.log`.
- `Test-DqixMapSources.ps1` -> 67 checks PASS; `Test-DqixViewerCheckpoint.ps1`
  -> 56 PASS; `Test-DqixRomCheckpoint.ps1` -> 53 PASS.
- `Test-DqixPortableMapRelocation.ps1` -> 158 checks PASS; latest evidence
  `%TEMP%\opencode\dqix-portable-map-421d8686e1da47b887dac54f1fef40a0`.
- `Test-DqixWorkspaceRelocation.ps1` -> 90 checks PASS.
- Historical U2 `Test-DqixResearchNavigationAcceptance.ps1` -> 43 checks, 0 findings;
  evidence `%TEMP%\opencode\researchnav-1ba3905918f9\ux-audit.json`.
- `Test-DqixFreshPackageResearch.ps1` against the final3 development bundle ->
  45 packaged checks PASS; evidence `%TEMP%\opencode\r1-final3-20261020-224544`.
  Historical post-fix 45-check result retained at
  `%TEMP%\opencode\r1-postfix-bin-output-20261020-183720`.
- Historical pre-correction F1 development full run PASS: one cold + three warm samples; maximum warm
  search `410.7 ms`, native preview `122.7 ms`, map preview `60.3 ms`, model
  availability `44,287.5 ms`, peak `328.7 MiB`, heartbeat p95 `180.5 ms`/max
  `452.0 ms`, and cache bytes unchanged across warm cycles. Evidence:
  `%TEMP%\opencode\perf-out-postfix4-20261020-183322\performance.json`.
  A preceding run (`perf-out-postfix3-20261020-182905`) failed at native preview
  `496.7 ms`; both outcomes and earlier misses are retained in `status.md`.
  These are historical pre-correction measurements, not F2 candidate measurements;
  the corrected-byte F1 runs above fail warm-search and are authoritative.

## Independent re-review performed (technical only)

Three read-only DeepSeek free re-reviews were run on the corrected bytes:
`Q1-rereview.md`, `checkpoint-rereview.md` and `acceptance-rereview.md`. They are
technical review, not independent human/DPI acceptance.

- `Q1-rereview.md`: no blocker in Q1-1/Q1-2; 36/36 probes and 14/14 custom-path
  recovery probes passed. Hidden-scope and portable-root guards were added after
  its residual low findings.
- `checkpoint-rereview.md`: B1/B1b/B2 fixed; R1 (additive early-dispatch map
  admission), R2 (cohort process-CWD hashing) and R3 (non-additive appeared map)
  were reproduced, then corrected. Suites pass 56/53/67.
- `acceptance-rereview.md`: duplicate-citation rollback, investigation error
  visibility, cache semantics, timeout evidence and test gaps were corrected.
  Suites pass 44/60/50. Source-label corpus provenance remains explicitly
  unverified by design; the v1 in-place absolute-row status remains Current
  (legacy compatibility), and the low-severity junction/receipt notes remain
  documented rather than converted into passes.

## Remaining original-product limits

- Fonts/Battle UI/Symbols producers remain optional/incomplete.
- Local review is not upstream acceptance; no independent human review.
- NTFS relocation is synthetic/development evidence; exFAT, external media,
  power-loss and different-drive-letter cases are Not tested.
- No candidate bundle is frozen; prior results do not certify later bytes.
- Model preview/cache conditions are measured on existing derived data, not a
  fresh candidate.

## Safe recovery/resume instructions

1. Preserve the implemented corrections, returned technical re-reviews and final3
   evidence. The older repair/recovery design and open-findings lists are historical,
   not a request to reimplement completed correction work.
2. For an actual interrupted repair, inspect the plan using
   `Repair-DqixPreparedWorkspace.ps1 -Workspace <root> -Scope <rom-scope> -Recover`;
   only explicit `-Recover -Apply` restores originals. Preserve the journal/backups
   and do not bypass `RecoveryRequired` with preparation or `-Force`.
3. Retain the owner-accepted F1 warm-search deviation without changing the budget
   or failed samples; it is no longer a candidate-readiness blocker but is not a pass.
4. Await approval. Freeze/hash a candidate only with explicit approval, then proceed to separately
   approved fresh preparation and candidate/human acceptance. Do not reuse
   development evidence as candidate certification. Missing human/DPI facilities
   remain blocked.

Completed bounded scope is in `correction-handback.md`; current results are at the
top of `correction-progress.md`. No freeze, preparation, clean-room, commit or
publication approval is implied.

## Stop state

No commit, release, publication, upstream action, ROM preparation, or destructive
change was performed. The worktree, retained backups, and evidence directories
are the resumable state.
