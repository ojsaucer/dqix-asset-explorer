# Bounded correction execution

## Candidate freeze and fresh preparation (2026-10-21)

Owner authorized candidate freeze and fresh ROM preparation. The canonical candidate
is the clean-room output, not the earlier development bundle.

- Exact source: 93 release files, tree SHA256
  `E569E539F24BE8BB3D0DC53CFFF8F2F4C4088B53B3BC98EFFA2D74A2779000FA`;
  HEAD `76c109e98c7fe47ae46df4c545591d127fe2e6a3`. The full registered gate passed
  **46/46 rows** (`%TEMP%\opencode\workbench-candidate-freeze.log`); source hashes
  were unchanged before and after.
- Clean-room: `C:\q\cand-20261021-191428` (log
  `%TEMP%\opencode\candidate-cleanroom-20261021-191428.log`). App manifest
  SHA256 `B1A3CD7D2F7F37D5D67D307E145906FC417F67E7FA1ACD418C5815F71C7BC7F3`
  (93 entries); archive SHA256
  `BBCD4358905510C2D877B3119F328ADBC762FA64C9A8F36ED3A39C511929461E`
  (extracted and rechecked: 93 files, zero mismatches).
- Fresh checkpoint: SHA256
  `F26141158D4ED709CB452C4C74445EBB81197A0AB431EC68A8304390453F7EFF`;
  `CanonicalAssets=15961`, `Occurrences=20954`, map rows 268. Launcher validation
  passed; `GameAssetsPublished=false`.
- R2 against the frozen app/fresh checkpoint: **45 PASS**
  (`C:\q\r2-20261021-195545\output\evidence.json`); the extracted archive also
  passed **45/45** (`C:\q\r2-archive-20261021-202054\output\evidence.json`).
- Q2 disposable internal-NTFS relocation: **44 checks PASS**
  (`C:\q\q2-20261021-195815\q2-evidence.json`). The test-owned old root was
  unavailable; explicit plan/apply repair, default flat `DQIX_DATA` launch, saved
  selection and research project reopen passed. `startup-cache` copied without its
  private ACL was preserved aside and recreated by the launcher; an NTFS move
  preserves the ACL. This is a copy-fixture limitation and is recorded, not hidden.
- F2 canonical performance: **PASS**, no failed checks
  (`C:\q\f2-20261021-201426\output\performance.json`). Warm search 272.342 ms,
  native preview 46.429 ms, map preview 93.178 ms, cold first useful 12,491.5 ms,
  first model 45,073.402 ms, heartbeat p95 103.331 ms, peak working set 293.9 MiB,
  cache flat at 142,310,643 bytes. The F1 overage remains historical; no budget was
  changed.
- Freeze metadata: `candidate-freeze-20261021.json`. A Q2 setup pointer initially
  resolved the canonical checkpoint and rewrote its path field; it was restored
  byte-for-byte from the untouched disposable copy and verified at `F261...7EFF`
  before Q2 and F2. No canonical app, asset, or checkpoint content remains changed.
- No commit, publication or release occurred. H3a/H2b manual findings, independent
  human/visual/DPI and exFAT/power-loss acceptance remain open/Blocked.

## Final re-review and corrected-byte evidence (2026-10-20)

This section is authoritative for the current corrected tree. Earlier sections are
retained as historical records.

- Independent free-DeepSeek re-reviews returned:
  - `Q1-rereview.md`: no blocker in Q1-1/Q1-2; 36/36 synthetic probes and 14/14
    custom-path recovery probes passed. Residual low-severity items are recorded
    there; hidden-scope and portable-root guards were added and are covered by
    `Test-DqixRepairReviewCorrections.ps1` (14 PASS).
  - `checkpoint-rereview.md`: B1/B1b/B2 fixed; R1 (viewer additive early dispatch
    could admit a newly appeared map index), R2 (OBG cohort hashed against process
    CWD) and R3 (non-additive viewer omitted a newly appeared index) were
    reproduced. They are corrected by removing the early dispatch, failing closed
    on map-index appearance, binding the delegated map hash, and resolving OBG
    `SourcePath` against the explicit `SourceRoot`. Targeted suites: 56 viewer
    checkpoint, 53 ROM checkpoint, 67 map-source checks PASS.
  - `acceptance-rereview.md`: duplicate-citation rollback, investigation-error
    visibility, cache-growth semantics, timeout model evidence and test gaps were
    found. Citation refusal now restores the pre-action pending identity (a refused
    duplicate keeps the applied citation and disabled action); investigated-asset
    failures are shown at `InvestigationStatus`; the parent timeout marks a model
    failure; cache growth measures the documented startup application cache, with
    the prepared-workspace model cache reported separately. Targeted suites: 44
    research-review checks, 60 viewer-selection checks, 50 performance contracts
    PASS. The test now uses the actual viewer bridge and covers Cancel.
- `Test-DqixObgIntegration.ps1` passes with `FailedTests = {}` after the explicit
  `SourceRoot` cohort correction.
- Current final source compiles (`compile ok`). Final development bundle (not a
  candidate): `%TEMP%\opencode\dqix-final3-bundle-20261020-224538`, release
  manifest SHA256 `2DF1195DAA374707FBB6F65EAA204EFD0E1ADF616DFD87DD4467964062203DA9`.
  Packaged R1 against that bundle: **45 PASS**
  (`%TEMP%\opencode\r1-final3-20261020-224544`).
- Corrected-byte F1 was run with unchanged budgets. Three runs are retained as
  failures on the unchanged `warm-search` 500 ms ceiling:
  - `perf-out-final3b-20261020-224609`: **539.686 ms**;
  - `perf-out-final3c-20261020-225020`: **550.235 ms**;
  - `perf-out-profile-20261020-225730`: **653.72 ms** (profile overhead; also
    heartbeat p95 **230.204 ms** over the 200 ms ceiling).
  The two non-profile runs passed every other budget, including startup-cache
  stability at `155876771` bytes. The prepared-workspace model cache still grows
  and is reported separately; it is not counted as startup application cache. No
  warm-up cycle was added, no sample was dropped, and no budget was relaxed.
- **Owner disposition (2026-10-20):** the warm-search overage is accepted as
  within acceptable limits. This is an accepted deviation, not a technical pass:
  F1 remains `Fail`, the 500 ms budget and failed samples are unchanged, and the
  failure is no longer treated as a candidate-readiness blocker. Candidate
  freeze/preparation still require the separate explicit long-operation approval.
- Final integrated acceptance: **35/35 registered scripts PASS**, exit 0,
  `%TEMP%\opencode\workbench-final3.log`. The master runner actually registers 35
  scripts (the earlier “36” note was a counting error); the checkpoint producer
  suites are run separately and pass 56/53/67. Release safety: **108 PASS**
  (`release-safety-final3.log`); public readiness: **all 17 ROM-free suites PASS**
  (`public-readiness-final3.log`). Human, visual/DPI and exFAT/power-loss
  acceptance remain Blocked/Not tested.

## Authorized 10-minute continuation

Owner authorized one bounded implementation window after the credit-saving pause.
No candidate freeze, preparation, clean-room, commit or publication is included.

- Q1-1 correction implemented: map planning now receives the actual selected
  checkpoint and scope, including custom paths; missing maps are evaluated against
  that checkpoint, stage-checkpoint receipts use its actual relative path, and
  dependency inventory lists the actual checkpoint/pointer. In-place v1 status
  also refuses invalid map evidence rather than reporting Current.
- Q1-2 correction implemented: selected workspace and immediate ROM scopes are
  checked for pending repair before explicit-checkpoint use or diagnostics.
  Pending-state failure diagnostics go to task temp space rather than mutating
  the pending workspace. Detached checkpoints pointing to a still-present older
  root cannot bypass this guard.
- New `Test-DqixRepairReviewCorrections.ps1`: **10 PASS**, including real launcher
  detached-checkpoint refusal, no workspace writes, successful custom-path map
  relocation, and both-missing custom-path maps refusing all mutation.
  Log: `%TEMP%\opencode\repair-review-ten-minute.log`.
- Affected reruns: workspace relocation **90 PASS** (`workspace-ten-minute.log`),
  source repair UI/reconnect **91 PASS** (`repair-ui-ten-minute.log`), compile
  `compile ok` (`compile-ten-minute.log`). All logs are under `%TEMP%\opencode`.
- At that point the new regression was registered; the “36” count was later
  corrected to 35 actual registrations. The final 35/35 integrated pass and
  158-check recovery rerun are recorded in the authoritative section above.
- Acceptance subagent returned implemented findings 2/3/4: citation failures now
  clear pending identity and report at the action; validation precedes editor
  mutation; repeated citation apply is refused/disabled; failed investigated
  asset loads clear the old preview and cancelled selection publishes no new
  preview; cache sequences reject every adjacent increase, including 1,2,2,
  1,2,2,3 and 2,1,2. Targeted results: **49 performance contracts**, **42 research
  review checks**, **57 viewer-selection checks PASS**. Evidence directories:
  `%TEMP%\opencode\performance-contract-4fe29d4c3a8148dd9ab6069763f67ec2`,
  `%TEMP%\opencode\research-review-5775149cd3f0`,
  `%TEMP%\opencode\vrs-172a3ba0b6fc`.
  These are authored fixes, not independent sign-off; navigation/full acceptance,
  packaged research and real F1 were not rerun for these final changes.
- Checkpoint subagent returned B1/B1b/B2/B3 implementations: frozen manifest
  sets now refuse disappearance/appearance/change; additive delegation binds the
  captured map hash; legacy map paths must be fully qualified local drive paths,
  with adversarial process-CWD tests; the development OBG cohort caller now
  requires and passes SourceRoot and enforces 268 rows. Results: **56 viewer
  checkpoint**, **53 ROM checkpoint**, **67 map-source checks PASS**; all eight
  scripts parse cleanly. Logs: `%TEMP%\opencode\final4-Test-DqixViewerCheckpoint.ps1.log`,
  `final4-Test-DqixRomCheckpoint.ps1.log`, `final4-Test-DqixMapSources.ps1.log`.
  B3 is parse-checked/fail-closed but has no full functional corpus fixture run;
  reviewer subset concern was not reproduced (current producer/index has 268).
  Source-label provenance remains explicitly unverified.
- Historical continuation note (superseded): the final re-review, integrated
  acceptance, R1 and F1 results are in the authoritative section at the top of
  this file. Candidate freeze/preparation was never authorized by that bounded
  window and has not occurred.

## Credit-saving checkpoint

Owner reported low credits: no new work is being launched. Existing free
DeepSeek reviews and integrated regression may finish; do not poll them.

- Latest corrected tree: compile PASS, release safety **108 PASS**, public
  readiness **17 suites PASS**. Logs under `%TEMP%\opencode`:
  `CompileAll2-review-corrected.log`,
  `Test-DqixReleaseSafety-review-corrected.log`,
  `Test-DqixPublicReadiness-review-corrected.log`.
- New research/performance suites independently rerun: **34/46 PASS**, logs
  `Test-DqixResearchReviewCorrections-integrated.log` and
  `Test-DqixCandidatePerformanceContract-integrated.log`.
- Development bundle (not a frozen candidate):
  `%TEMP%\opencode\dqix-corrections-development-20261020-194023`, manifest SHA256
  `CD9FFB1628488D4D30BF4402A4FFAA62F74128C5DCDEE95E3755E366DFF384E3`.
- Packaged R1 against that bundle and existing prepared data: **45 PASS**;
  `%TEMP%\opencode\r1-corrections-output-20261020-194046`.
- Historical integrated run (superseded by final 35/35): **33/33 PASS**, exit 0,
  `%TEMP%\opencode\workbench-corrections-final.log`.
- Checkpoint independent review returned **not complete / blocker open**; see
  `checkpoint-review.md`. B1 reproduced deletion during ROM-checkpoint validation
  yielding `Status=validated` with an Inputs map hash but no map Manifest entry.
  B1b identifies the analogous viewer additive-delegation race. B2 demonstrated
  drive-relative spelling accepted as legacy absolute under a data-root process
  CWD (existing negative tests pass for the wrong reason). B3 identifies the
  `New-DqixObgCohort.ps1` development caller incompatible with the new root/corpus
  contract. All three original suites still passed 51/48/65, so those passes do
  not close the review findings. Fix and rerun targeted race/CWD probes before
  claiming checkpoint correction complete or freezing any candidate.
- Transaction re-review returned **not Q1/Gate C sign-off**; see `Q1.md`.
  Q1-1 (High): map planning hardcodes the default checkpoint. With a custom
  checkpoint and both map indexes missing it can return NotApplicable and apply
  successfully while the selected checkpoint still references missing maps.
  Q1-2 (Medium): a selected `-Workspace` with pending recovery is not checked when
  a detached explicit checkpoint points to a still-present older workspace.
  Q1-3 records unsigned/local package-integrity and stale historical-report
  limitations, not independent authenticity or current-bundle certification.
  Independent synthetic evidence: `%TEMP%\opencode\q1-probes\run-357dd35baaa04337bd267bb47d21f929`.
- Acceptance re-review completed; see `acceptance-review.md`. Independent helper
  reruns passed **46 performance / 34 research**; inspected current packaged R1
  passed **45**, matching viewer/panel hashes. Remaining findings: no F1
  measurement on corrected bytes (old single-match timing PASS is historical,
  not accepted by the current aggregation); citation-apply failure/status and
  repeat-apply lifecycle; failed investigated-asset load retaining an old preview;
  and cache-growth checks accepting net-growth sequences such as 1,2,2.
  These require correction/remeasurement before acceptance completion.
- All three free independent review reports have returned. Next work is to
  resolve their concrete findings, then repeat affected review/regression.
  No new correction work is launched while
  paused for credits. The
  already-started integrated run loaded 33 scripts; two newly registered scripts
  have the explicit passing results above. Do not claim a 35-script master pass.
- Latest real performance measurement for the new harness is NOT run. Historical
  timing results do not certify these bytes. No freeze, new preparation, human
  acceptance, commit or publication performed. Fresh preparation remains subject
  to separate explicit approval.
- Resume with DeepSeek free subagents only:
  `opencode/deepseek-v4.1-flash-free`. Preserve all uncommitted work and
  pre-existing `DebugCleanRoom.ps1`.

The assignment is being implemented, not merely handed back. Preserve all prior
work. No fresh preparation, clean-room run, publication or commit is authorized.

## 1. Repair transaction/recovery and concurrency — implemented, under review

- Repair stages all intended replacements and retains originals outside managed
  stages before publishing `repair.recovery.json`. Pointer replacement is last.
- `-Recover` validates a read-only rollback plan; `-Recover -Apply` explicitly
  restores originals. Ordinary apply and readers refuse pending transactions.
  Direct checkpoint startup checks physical ancestry for pending repair.
- Recovery checks ROM identity, exact target allowlists, safe paths, all original
  and intended hashes/lengths, current original-or-intended states, checkpoint/map
  binding and relocation/receipt semantics. Unexpected third-state bytes refuse
  the entire recovery before writes. The journal remains through recovery.
- A named, scope-specific global mutex serializes cooperating repair/recovery
  writers. Abandoned ownership does not bypass pending-state validation.
- Map planning now validates the 268-row inventory, distinct identities and exact
  native OBG layout from the same bytes hashed. Nested scope inventory and CLI
  map-content serialization were corrected.
- Targeted evidence: **158 portable-map checks PASS**, including actual child
  termination after journal publication and every replacement, termination during
  rollback, repeat recovery, backup/target/journal tamper and competing writers.
  Log: `%TEMP%\opencode\map-review-fixes.log`.
  Retained fixture: `%TEMP%\opencode\dqix-portable-map-43f082914a5246fdbf6375db3b83c84c`.
- Workspace relocation: **90 checks PASS**, including interrupted recovery of a
  custom safe checkpoint path; log `%TEMP%\opencode\workspace-review-fixes2.log`.
  Real power-loss/exFAT behavior is Not tested.
- Initial independent review found detached-checkpoint pending-state bypass,
  incomplete journal dependency sets, planning/backup races, unsafe exception
  rollback, custom-path incompatibility, and missing evidence-chain tolerance.
  Those paths were corrected and negative regressions added. A fresh DeepSeek
  reviewer is independently re-reviewing them and running synthetic probes.

## 2. Checkpoint validation/adversarial tests — implemented, under review

Separate implementation agent corrected explicit data-root requirements,
268-source/distinct identity validation, same-snapshot source hash/layout checks,
and unsafe path/device alias handling. Legacy contained sources remain supported.

Targeted PowerShell results:

- `Test-DqixViewerCheckpoint.ps1`: **51 assertions PASS**.
- `Test-DqixRomCheckpoint.ps1`: **48 checks PASS**.
- `Test-DqixMapSources.ps1`: **65 checks PASS**.

Resolved-source-path uniqueness now rejects 268 different labels aliasing one
file. Scope limitation: supplied inventory labels are trusted input, not an
independent corpus-membership authority. These validations do not certify that a
complete path/hash pair was assigned the correct human/source label.

## 3. UX/performance acceptance — implemented, under review

Separate implementation agent corrected scrollable layouts, visibility and
accessibility assertions, explicit investigation selection, citation invalidation
and viewer/shell error lifecycle. Search measurement now requires a completed new
search generation and representative multi-match query, and retains the unchanged
debounce-inclusive 500 ms budget. Added per-sample GC/CPU diagnostics, cache-state
and root-isolation validation, non-vacuous cache checks and failure logs.

Targeted ROM-free results:

- Research navigation after review fixes: **69 checks PASS, 0 automated findings**.
- Research review regressions: **34 PASS**.
- Performance helper contracts after review fixes: **46 PASS**.
- Shell binding: **65 PASS**; dark mode: **33 PASS**; window lifecycle: PASS.
- Latest UX evidence: `%TEMP%\opencode\researchnav-04d9d6e29f59\ux-audit.json`.

No real-cohort remeasurement or genuine human/physical-DPI acceptance is claimed
for these new bytes. Historical passing and failing performance samples remain.

## 4. Independent review/integrated regression — running

Two fresh read-only technical review agents are inspecting (a) transaction/recovery
and (b) checkpoint plus UX/performance corrections. Neither authored the code it
is reviewing. Findings must be resolved and relevant paths re-reviewed before
candidate readiness. Full workbench acceptance is running with logs at
`%TEMP%\opencode\workbench-corrections-integrated.log`.

The initial integrated run failed (retained): the expanded interruption suite
exceeded its old five-minute orchestration timeout and a research-selection test
assumed the now-removed implicit investigation asset selection. The runner now
gives that expanded synthetic suite an explicit 15-minute bound, preserves timeout
diagnostics, and uses `-STA`; application performance budgets are unchanged.
The selection test now explicitly selects the first asset while retaining its
bridge assertion, and adds a no-implicit-selection check: **54 PASS**, log
`%TEMP%\opencode\research-selection-corrections.log`.

Compile, release safety (**108**) and public readiness (**17 suites**) passed the
first corrected tree; logs `%TEMP%\opencode\CompileAll2-corrections.log`,
`Test-DqixReleaseSafety-corrections.log`, `Test-DqixPublicReadiness-corrections.log`.
They must be rerun on the final review-corrected bytes before candidate readiness.

Acceptance review additionally found persisted-reference mismatch on existing
proposals, stale citation-check results, dropped cold-worker navigation maxima,
lost failing-worker partial measurements and stale citation enablement. The
implementation owner corrected these, plus operation-owned error clearing,
accurate model-cache write boundaries and wrapper warm-sample validation. The
latest targeted counts above include those regressions. A fresh DeepSeek reviewer
is inspecting the corrected acceptance paths; no freeze approval is claimed.

The two new ROM-free regression scripts are registered in the master runner:
`Test-DqixResearchReviewCorrections.ps1` and
`Test-DqixCandidatePerformanceContract.ps1`. Integrated rerun log:
`%TEMP%\opencode\workbench-corrections-final.log`. The already-started run loaded
the prior 33-script list; the new scripts also need explicit results or a later
35-script run. Do not label an unfinished run passed.

## 5. Candidate and external gates — not started

Do not freeze or prepare a candidate ahead of steps 1–4. Fresh preparation remains
subject to separate explicit approval; independent human/DPI acceptance remains
an external facility requirement. Existing bundles do not certify this tree.
