# Acceptance review: research/search/error ownership and performance evidence

Date: 2026-10-20. Reviewer: independent technical subagent (DeepSeek V4.1 Flash
Free). Scope: `DqixResearchPanel.cs`, the research/search/error-ownership paths of
`DqixTextureViewer.cs`, `Measure-DqixCandidatePerformance.ps1`,
`Measure-DqixNavigation.ps1`, `Test-DqixResearchNavigationAcceptance.ps1`, and the
two new ROM-free regressions. Checkpoint/repair work is reviewed separately in
`checkpoint-review.md` and is not repeated here.

This is a technical review only. It is not human acceptance, DPI acceptance,
release approval, or a substitute for Q1. No full acceptance, GUI/DPI run, real
ROM preparation, fresh preparation, or real-cohort performance run was performed
by this review.

## Disposition

**Not candidate-ready.** The scoped citation, invalidation, selection-refresh,
error-ownership, search-generation, all-worker-budget, and failure-persistence
corrections are substantively implemented and the targeted ROM-free suites pass.
However, the only cited F1 PASS is not valid under the corrected harness, and
three scoped lifecycle/test weaknesses remain. The current `correction-progress.md`
already says the latest real performance measurement was not run; the older
`final-report.md`/`status.md` still present the stale F1 run as a PASS and must not
be used for candidate readiness.

## What was verified

| Claimed correction | Verification | Result |
| --- | --- | --- |
| Draft-only citation; existing-proposal pin mismatch prevented | Code inspection plus `Test-DqixResearchReviewCorrections.ps1`; current R1 evidence | Verified. `ApplyInvestigationCitation` and `UseInvestigationCitation` reject a selected stored proposal before changing the editor or store. Refused apply leaves editor, store JSON, and persisted `research.json` byte-identical. R1's current 45-check run exercised the new-draft path. |
| Citation-check results invalidated on context mutation/switch | `Test-DqixResearchReviewCorrections.ps1` (34 PASS) and code paths | Verified for reference-index change, project-source notification, proposal update, save, local review, recovery, successful import, new proposal, project switch, close, and reopen. `CommitEditor` and `RefreshRows(resetEditor)` also invalidate. |
| Selection action refresh | 34-check regression plus code | Verified for browse-away, browse-back, and same-identity `SelectAsset`; the citation action is recomputed from the selected asset, selected source function, writable session, draft state, and busy state. |
| Operation-owned investigation errors vs unrelated errors | 69-check navigation audit plus code | Verified for unrelated pre-existing errors, later unrelated errors, same-text unrelated errors, and restoration of a prior non-texture shell state. The revision guard prevents an investigation completion from clearing an error it does not own. |
| Monotonic search generation; representative multi-match query | 46-check performance contract plus code | Verified in the harness helpers. `Set-SearchAndWait` requires a strictly newer `CompletedSearchGeneration`; `Find-SearchQuery` rejects single-result and whole-catalog queries. The navigation audit also checks equal-count stale results. |
| All-worker navigation budgets, including the cold worker after warm-up | 46-check contract plus code | Verified. `Get-NavigationBudgetChecks $samples.ToArray()` includes the cold worker; synthetic cold-worker misses fail `warm-search`, `native-preview`, `map-preview`, `first-model-availability`, `heartbeat-p95`, and `heartbeat-maximum` even when the warm worker passes. Missing cold-worker observations fail. |
| Failed-worker partial observations and diagnostics persist | 46-check contract plus code | Verified at helper and production-call level. `Fail-WorkerEvidence` retains prior search/native/map samples, phase, error, model failure state, active-phase diagnostics, and process CPU/GC diagnostics; the production catch calls it. |
| Cache states, root isolation, and >=3 warm samples align with the wrapper | 46-check contract plus code | Mostly verified: cold-empty/warm-populated inputs, helper cache-state match, root non-overlap/reparse checks, minimum three warm samples, and the wrapper's `ValidateRange(3,10)` align. The cache-growth assertion itself is too weak; see finding 4. |
| Existing prepared-workspace model-cache writes documented | Harness comments, run record, sample `Cache`, limitations, summary, and code | Verified. The harness states that model measurement may write `VIEWER_USER_DATA\model-cache` under the prepared workspace and that this cache is neither isolated nor cleared. |

## Exact commands and results

### 1. Performance helper contracts (ROM-free)

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixCandidatePerformanceContract.ps1
```

Result: `PASS: 46 ROM-free performance helper checks; no cohort performance measured.`
Evidence: `%TEMP%\opencode\performance-contract-83b30b1d309e45caa4d79cf38fb169d9`.
This covers the all-worker budget fixtures, missing-observation rejection, search
generation readiness, representative-query selection, cold/warm cache-state
validation, cache sequence, failure persistence, and wrapper minimum.

### 2. Research review regressions (ROM-free)

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResearchReviewCorrections.ps1
```

Result: `PASS: 34 synthetic research review correction checks.`
Evidence: `%TEMP%\opencode\research-review-2f0a373af10b`.
This covers draft-only citation refusal, byte-identical persisted research after
refusal, citation-check invalidation on every listed context mutation, project
switch/close/reopen, and the synthetic reviewed-index match.

### 3. Current navigation audit (inspected, not re-run)

`%TEMP%\opencode\researchnav-04d9d6e29f59\ux-audit.json` reports
`Checks=69`, `Findings=0`, generated `2026-10-21T01:35:54Z`, after the current
test/panel/viewer edits. The current test contains 63 static `Check` calls plus
six dynamically executed viewport checks, i.e. 69. The older cited
`researchnav-0a13bba4b008` is a 64-check audit and is not the current harness.

### 4. F1 evidence re-aggregated under the current harness

The cited F1 PASS is
`%TEMP%\opencode\perf-out-postfix4-20261020-183322\performance.json`.
Its package hashes are older bytes:

- release manifest `436A5095...`, viewer `1136BF12...`, research panel `1BE84EA9...`.
- current source/bundle: research panel `6AAB3405...`, viewer `9D3F14E6...`;
  current development bundle `dqix-corrections-development-20261020-194023`,
  manifest `CD9FFB16...`; current R1 evidence uses the same viewer/panel hashes.

Its catalog says `SearchExpectedMatches=1`, and each search sample has only
`Sample`, `Milliseconds`, and `ResultCount`; there is no
`PreviousGeneration`/`CompletedGeneration`/`Diagnostics`. Dot-sourcing the current
`Get-NavigationBudgetChecks` and feeding those samples gives:

```powershell
$path='.\scripts\Measure-DqixCandidatePerformance.ps1'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
foreach($name in @('Value-At','Max-Property','Max-SampleMilliseconds','Get-NavigationBudgetChecks')) {
  $node=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true)
  . ([scriptblock]::Create($node.Extent.Text))
}
$old=Get-Content "$env:TEMP\opencode\perf-out-postfix4-20261020-183322\performance.json" -Raw|ConvertFrom-Json
Get-NavigationBudgetChecks @($old.Samples) $false | Where-Object Budget -eq 'warm-search'
```

```text
warm-search   Actual 410.738   Limit 500   Pass False
```

The current check invalidates the sample because the query is not representative
(`SearchExpectedMatches < 3`) and the generation fields are absent. The old
`performance.json` says `Status=Pass`; that PASS is therefore stale and not
reproducible under the corrected harness. This matches `correction-progress.md`'s
statement that the latest real performance measurement for the new harness was not
run. It is a blocker for claiming F1 verified on the corrected bytes.

### 5. Citation-action failure state (synthetic probes)

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\probe-citation-status.ps1"
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\probe-citation-rationale.ps1"
```

Stored-proposal refusal probe:

```text
SelectedProposalBefore: proposal:7363...
Threw: true
Exception: Investigation citations can only be copied into a new proposal draft...
InvestigationStatusBefore: Source-bound observation ready...
InvestigationStatusAfter:  Source-bound observation ready...
ResearchStatusBefore: UNSAVED | Stored hypothesis proposal in memory...
ResearchStatusAfter:  UNSAVED | Stored hypothesis proposal in memory...
ActionEnabled: false
```

Rationale-overflow probe (new draft, action enabled):

```text
Threw: true
Exception: Evidence plus rationale exceeds the report field limit...
InvestigationStatusBefore: Source-bound observation ready...
InvestigationStatusAfter:  Source-bound observation ready...
ResearchStatusBefore: UNSAVED | Project opened under exclusive lease.
ResearchStatusAfter:  UNSAVED | Project opened under exclusive lease.
ActionEnabledBefore: true
ActionEnabledAfter:  true
PendingCitationSet: true
RationaleLength: 4096
```

### 6. Failed investigated-asset load (synthetic probe)

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\probe-stale-preview.ps1"
```

Result after tampering the selected synthetic PNG and invoking the real
`SelectInvestigatedAsset`:

```text
PreviewBefore: true
Threw: true
Exception: Native PNG changed: asset:probe
PreviewAfterFailedLoad: true
```

### 7. Cache sequence counterexample

Dot-sourcing the current `Test-CacheSequence`:

```powershell
$path='.\scripts\Measure-DqixCandidatePerformance.ps1'
$tokens=$null;$parseErrors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$parseErrors)
$node=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-CacheSequence'},$true)
. ([scriptblock]::Create($node.Extent.Text))
Test-CacheSequence @(1,2,2)
Test-CacheSequence @(1,2,2,3)
```

```text
Test-CacheSequence @(1,2,2)   -> True
Test-CacheSequence @(1,2,2,3) -> True
```

Both have net growth from the first to the last sample. The current check only
rejects three consecutive strictly increasing samples.

## Remaining concrete blockers and findings

### 1. F1 is not measured on the corrected bytes; the cited PASS is stale (blocking)

The corrected harness requires a new completed search generation and a
representative 3..200-match query (`Measure-DqixCandidatePerformance.ps1:88-104,
152-157, 730-738`). The cited `perf-out-postfix4` run used a single-match query and
pre-generation samples from an older bundle. Re-aggregating it under the current
check fails `warm-search`. Do not cite `410.7 ms` or that run as a corrected F1
PASS.

Required disposition: run F1 on the current development bundle (`CD9FFB16...`)
with the current harness and existing prepared data, or keep the old run explicitly
labelled historical. Do not freeze a candidate or call F1 verified until then.

### 2. Citation-application failure is not shown at the investigation action (must fix)

`GuardInvestigation` (`DqixTextureViewer.cs:1592-1595`) catches an apply failure and
only calls `ShowInvestigationError`, which updates the viewer status/shell error.
It does not update `researchPanel.InvestigationStatus`. The citation-only path
calls `GuardInvestigation(delegate { researchPanel.ApplyInvestigationCitation(); })`
at line 1683. `ApplyInvestigationCitation` can throw for a selected stored proposal
or for a rationale that exceeds the field limit (`DqixResearchPanel.cs:275-295`),
and it sets `investigationCitation` before the length check (line 286 vs line 290).
The probes above show the panel action still says "Source-bound observation ready"
after the failure; on the length failure the button remains enabled and the pending
citation is set even though the message says "nothing was replaced". The same
missing refresh leaves the action enabled after a successful apply, so a second
click appends the same citation text again.

Required disposition: route citation-apply failures through a panel-level failure
state (set `InvestigationStatus`, refresh the action, and clear the pending citation
on failure), and add a regression that applies a citation after selecting a stored
proposal and with an over-length rationale. The current 34-check suite tests the
direct stored-proposal refusal and the 69-check/R1 paths test successful apply, but
neither asserts the action-local failure state.

### 3. Failed investigated-asset load leaves the previous preview visible (must fix)

`SelectInvestigatedAsset` (`DqixTextureViewer.cs:1744-1750`) calls `Inspect(asset)`
and then `library.ReadNative(asset)` without clearing the previous investigation
preview first. If the selected PNG is missing or tampered, `ReadNative` throws and
the old preview remains. The probe above reproduces this with
`Native PNG changed`. This contradicts the claim that stale investigation previews
are cleared and can associate the wrong image with a citation. It also ignores
whether `researchPanel.SelectAsset` was canceled by an unsaved-editor prompt, so
the preview can show the new asset while the session selection remains old.

Required disposition: clear the preview before the load (and only publish a preview
for an accepted selection), or clear it in a failure path; add a tampered/missing
PNG regression to the navigation or research-review suite.

### 4. Cache-growth assertion is weaker than its claim (must fix or reword)

`Test-CacheSequence` (`Measure-DqixCandidatePerformance.ps1:66-70`) returns true
for `1,2,2` and `1,2,2,3`. The budget text says "three identical warm cycles must
not strictly increase cache bytes" (`:611`), and the check detail says "All
consecutive triples checked." A single increase within the minimum three warm
samples can pass. The cited old F1 evidence happens to be identical
(`155,876,771` three times), so this is not masking a current failure, but the
assertion is not non-vacuous against a slow leak.

Required disposition: require every adjacent pair to be non-increasing (or require
first == last) and add `1,2,2` and `1,2,2,3` rejection cases to the 46-check
contract.

### 5. Evidence/provenance in the older reports is stale (documentation blocker)

- `final-report.md:71-80` cites the 43-check navigation run and the old F1
  `perf-out-postfix4` PASS. The current harness is 69 checks; current 69-check
  evidence exists at `researchnav-04d9d6e29f59`. The old F1 package hashes are
  `436A/1136/1BE8`, not the current `CD9F/9D3F/6AAB`.
- `status.md:170-190` calls `dqix-postfix-bin-20261020-182859` (manifest `436A...`,
  panel `1BE8...`) the "current post-fix development bundle"; it is older than the
  corrected tree and the current R1 bundle.
- `correction-progress.md` is the current status and correctly reports 69/34/46,
  the `CD9F...` development bundle, R1 45 PASS, and that the latest real
  performance measurement was not run. It also correctly says the existing 33-script
  integrated log is not a 35-script master pass.

Required disposition: update the older reports or explicitly mark them historical.
Do not use their 43/64 counts, old bundle hashes, or old F1 numbers for candidate
readiness. The current R1 evidence at
`%TEMP%\opencode\r1-corrections-output-20261020-194046\evidence.json` is 45 PASS and
matches the current viewer/panel hashes.

## Out of scope / not run

- Full workbench acceptance, release safety, public readiness, shell binding, and
  dark-mode suites were not re-run by this review. The existing
  `workbench-corrections-final.log` is a 33-script run; the two new scripts have
  explicit 34/46 results. Do not call it a 35-script master pass.
- `Test-DqixResearchNavigationAcceptance.ps1` was inspected, not re-run (GUI
  harness). Its current 69-check evidence is cited above.
- F1/F2 real-cohort measurement, R1, ROM preparation, clean-room work, physical
  DPI, and human usability were not run.
- Checkpoint/repair transaction/recovery and checkpoint validation findings are in
  `checkpoint-review.md`; they are not duplicated or dispositioned here.
- No production or test file was edited by this review. The synthetic probes live
  under `%TEMP%\opencode` only.
