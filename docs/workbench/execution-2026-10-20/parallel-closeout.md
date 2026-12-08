# Parallel closeout — 2026-10-20 / 2026-10-21 continuation

## Latest thumbnail follow-up

**Current disposition: integrated and synthetically verified.** The corrected
stable-source gate is **39/39 PASS**, with zero changes to the six snapshotted
files; release safety **108 PASS** and public readiness **17/17 PASS**. An independent
integrator replay of the original P2 bitmap-lifetime failures now passes all four
checks against fresh current-source compilation. The requested agent rereview was
blocked by a usage limit, not completed. See
`thumbnail-shutdown-integration-closeout.md` for full provenance and limits.
The earlier review requests and mixed-source run below are historical, not current
blockers. Native-model cache measurement, safe orphan policy and candidate/human
acceptance remain outside this bounded shutdown fix.

**Independent review: request changes.** The fresh 43-check regression passes,
but a separate synthetic probe confirms final shutdown can free images still
referenced by live grid controls, causing repaint exceptions during retained
timeout/failure states. See `thumbnail-shutdown-independent-review.md`. The original
worker is correcting borrowed-image lifetime and adding the independent cases to
the regression. The in-flight master run covers the earlier implementation, not
the forthcoming correction; its result cannot close this finding.

The earlier master returned **39/39 script results PASS**, but the source-stability
check found **3 changed files** during execution and therefore the supervisor
returned exit **1**. Log: `%TEMP%\opencode\hf81210\acceptance.log`; identities
and changed-file list are in its sibling `result.json` and `source-before.json`.
This is mixed-source regression evidence, **not acceptance of a fixed snapshot**.
Re-run the milestone only after the bitmap-lifetime correction and re-review finish.

The authorized worker implemented token-aware factories, bounded/observable drain,
current and retired model-store accounting, resource release after quiescence,
reversible viewer-close preflight, and post-drain measurement sampling. See
`thumbnail-shutdown-fix.md`. The author reports **43 new lifecycle checks PASS**
and all **7 targeted suites exit 0**, with exact hashes/logs under
`%TEMP%\opencode\tg-7adbb2`. These are targeted implementation results, not yet
independent or full integration acceptance. A separate reviewer and full registered
master run are in progress; no production changes are planned while those execute.

**Registration correction:** AST inspection finds **39 distinct current scripts**.
Counting actual PASS rows in the historical `f02e63e\workbench.log` finds **38**,
not the earlier stated 37. The new lifecycle regression adds one, yielding 39.
The historical run still exited 0; its earlier numeric label was incorrect.

No forced-exit orphan reclamation, total model-cache bound, ROM-backed remeasurement,
new candidate, fresh preparation or human acceptance is claimed by this fix.

Scope: authorized short parallel verification/correction pass. No ROM preparation,
clean-room run, candidate freeze, commit, publication, or cache deletion.

## Changes

- Reconciled `README.md`, execution `status.md` and `final-report.md`: portable
  defaults, current development evidence, accepted F1 deviation and remaining gates.
- Fixed `Verify-DqixDependencies.ps1` resolving an empty default workspace under
  `powershell.exe -File`. It now resolves the default in the script body against
  the application script root, never the working directory.
- Added `Test-DqixDependenciesDefaults.ps1`, registered for future master runs:
  default and explicit verification from an unrelated directory succeed; an
  explicit missing workspace is refused. All **3 probes pass**.
- Corrected the metadata reviewer guide to launch `Open-DqixResearchWindow.ps1`
  without prepared data and use the packet's index through `DqixCitationCheck.ps1`.
  The default nested index is absent from the flat public bundle; the guide now
  explains that limitation rather than sending a no-ROM reviewer through preparation.
- Closed the occurrence-image reparse-containment finding R4 with the existing
  safe-path helper, before pixel reads. The expanded checkpoint suite passed
  **60 assertions**, no skips, both in the worker and independent integrator rerun
  (`%TEMP%\opencode\v19841b.log`). See `occurrence-containment-closeout.md`.

## Results available

- Independent checkpoint suites: **56 + 53 + 67 = 176 checks PASS**, exits 0/0/0.
  See `checkpoint-closeout-verification.md` for file hashes and retained earlier
  long-fixture-path failures. Arbitrarily long paths are not certified.
- Release/path/discovery safety: **108 PASS**, including a repeat after the
  verifier correction. Log: `%TEMP%\opencode\parallel-closeout-release-after-default-fix.log`.
- Public readiness: **17/17 ROM-free suites PASS**. Evidence root:
  `%TEMP%\opencode\parallel-closeout-release-ccddc7b2ec3c`.
- Full binary dependency verification: **92 required files verified**, including
  the pinned converter. Both explicit and corrected default invocations pass.
- Latest prior development bundle: **93 manifest entries, zero hash mismatches**.
  Its actual standalone research script opened a visible research window and closed
  normally with no prepared data. Evidence:
  `%TEMP%\opencode\standalone-reviewer-visible-f9649c582735\result.json`.
  An initial hidden-process probe did not detect a visible window; EnumWindows
  confirmed its hidden research form and it was closed normally. The corrected
  visible launch is evidence of startup only, not packet import or human review.

The master run launched with the prior **35-script** list. The new dependency
regression was tested separately and registered afterward, so the next master run
will contain **36** scripts. Do not describe this run as a 36-script integrated pass.

## Returned integration/package results

- The 35-script integrated master returned **30 PASS / 5 FAIL**, exit 1. Retained
  log: `%TEMP%\opencode\parallel-closeout-workbench-06cf9e6dae99\workbench.log`.
  Relocation simulation, workspace relocation, portable map relocation and repair UI
  failed creating/copying deeply nested fixture files; research navigation explicitly
  refused the overlong project root. This pass had unnecessarily nested TEMP/TMP
  under the long run name, exposing Windows path-length limits. None is reported as
  a pass. A compact-root targeted rerun returned **3 PASS / 2 FAIL**, exit 1:
  relocation simulation (26), portable-map relocation (158), and research navigation
  (69) passed; workspace relocation failed its checkpoint rollback assertion, and
  repair UI failed its diagnostic-location assertion. Evidence:
  `%TEMP%\opencode\c5a20f0\results.json`. These remaining failures are under
  independent diagnosis; they must not be attributed to path depth without proof.
  No application assertions were changed for the rerun.
- A fresh **development** binary archive was built with **93 manifest entries**,
  **zero manifest mismatches**, and **zero source/package differences** across
  packaged files. Manifest SHA256:
  `78976E4C61DE2D84C6648A306A5A5E571CF8E54968E6BDF26BAAB53EB3E68B99`.
  Archive SHA256:
  `003383A594C22F769D15AD66AEB60299CD17F769DBBD8C5C87702C605E65623C`.
  Directory: `%TEMP%\opencode\parallel-closeout-package-676158b86130\app`.
- That package's actual default dependency command passed from an unrelated working
  directory. Its packaged research workflow passed **45 checks**, exit 0, using the
  existing R3 checkpoint. Log/evidence are in the same package run's `research.log`
  and `research\`. This is not fresh-ROM/candidate acceptance.
- Built a six-file metadata-only review packet from the closed, task-owned primary
  development project, with the corrected reviewer guide and **zero checksum
  mismatches**. The packaged citation CLI reports **2 citations / 2 exact matches**,
  exit 0. Packet:
  `%TEMP%\opencode\parallel-closeout-package-676158b86130\review-packet-acd2ab`;
  results: that run's `packet-result.json` and `packet-citation-check.log`.
  It is labelled an automated development demonstration, not a human-reviewed
  naming proposal or candidate certification. No packet was sent or published.
- Final-source public readiness repeat: **17/17 PASS**, exit 0. Log:
  `%TEMP%\opencode\p69b0ea\public-readiness.log`.

The **36-script** short-root master returned **34 PASS / 2 FAIL**, exit 1:
workspace rollback and repair-diagnostic assertions, matching the independently
diagnosed defects below. Log: `%TEMP%\opencode\ga38de0\workbench.log`. That run
is retained as a failure, not retroactively relabelled by later fixes.

### Compact-root failures diagnosed and corrected

- `rollback-short-root-diagnosis.md` independently reproduced a real recovery
  filename-length asymmetry: target 216, ordinary write temp 253, old rollback temp
  261 characters. `Restore-DqixRepairBackup` now uses a short unique sibling filename
  without changing flush/replace/hash/recovery semantics. New
  `Test-DqixRepairRestorePathLength.ps1` passes the exact boundary, byte-exact restore,
  retained backup and no-temp-residue checks. Workspace relocation rerun at the
  **same previously failing compact TEMP** passes **90 checks**, exit 0:
  `%TEMP%\opencode\c5a20f0\workspace-after-restore-name-fix.log`.
- `diagnostic-short-root-diagnosis.md` reproduced the console wrapping that invalidated
  the old stderr-substring test. The repair-UI test now uses `-FailureSummaryPath`
  and asserts the reported JSON exists, its parent is exactly the selected
  workspace's diagnostics directory, and its content records checkpoint relocation.
  All existing exit/status/no-scope-mutation assertions remain. Same-root rerun:
  **95 checks PASS**, exit 0:
  `%TEMP%\opencode\c5a20f0\repair-ui-raw-summary-fix.log`.

The rollback boundary regression is now registered for future master runs, bringing
the list to **37**. The final compact-root run returned **37/37 PASS**, exit 0,
with **zero changes** to the five snapshotted corrected source/test files during
execution. Log: `%TEMP%\opencode\f02e63e\workbench.log`; `result.json` and
`source-before.json` are retained alongside it. This verifies the registered
synthetic gate, not the deliberately failing thumbnail-shutdown diagnostic,
fresh candidate preparation, human review or external-drive acceptance.

The new development archive predates any subsequent continuation source corrections;
later changes require new package identity and affected verification.

## New actionable findings

`cache-performance-closeout-review.md` identifies orphaned `pending-*` model-cache
directories outside committed-entry eviction. Inventory observed 45 such directories
(887,775 bytes); shutdown-interrupted thumbnail cleanup is strongly supported but
not dynamically reproduced. The committed conversion cache has existing soft
eviction, so a broad cache rewrite is not justified. Next engineering work is a
bounded thumbnail cancellation/drain/disposal fix and a synthetic shutdown regression,
followed by safe orphan ownership/recovery design. Do not delete existing staging
directories or claim total-model-cache stability from startup-cache measurements.

Continuation: `Test-DqixThumbnailShutdownProbe.ps1` now **dynamically reproduces a
shutdown lifecycle failure**, exit 1. Store disposal returns while a factory runs;
real browser disposal leaves its list/grid stores undisposed and cached bitmap memory
retained. `ActiveWorkers` reports zero with two thumbnail factories still active.
Task-owned factories demonstrate post-disposal writes and were subsequently drained
without timeout. See `thumbnail-shutdown-reproduction.md` for exact observations.
This is a deliberately failing standalone diagnostic, **not registered** in the
synthetic acceptance runner and not a repair. Historical orphan attribution remains
unproven. Cancellation/drain/resource disposal is the next local engineering blocker.

The same review identifies actual launcher-path timing, model-phase heartbeat,
and first-model timing decomposition gaps. Existing F1 search deviations remain
failures against unchanged budgets, with the recorded owner acceptance intact.

Actual packaged `Start-DqixTextureViewer.ps1` was subsequently measured without new
preparation: cold application-cache loading feedback **2.963s**, main visible
**16.912s**; warm loading feedback **2.890s**, main visible **12.921s**. Both owned
forms closed normally and the prepared checkpoint hash stayed unchanged. These are
script-invocation-to-visible-window measurements, not CMD/VBS overhead or established
first-useful-result timing. See `launcher-timing-closeout.md` and the standalone
`Test-DqixLauncherTimingProbe.ps1`; they do not relax performance budgets.

## Remaining gates

No frozen candidate, fresh corrected-code preparation, R2/Q2/F2 acceptance, genuine
human review or real DPI acceptance was established. External-drive/exFAT/power-loss
cases remain untested. R4 occurrence-image containment is now corrected and tested;
the low-severity additive post-validation output-artifact finding remains documented
in the checkpoint review. Preserve the original untracked `DebugCleanRoom.ps1` and
all existing work.
