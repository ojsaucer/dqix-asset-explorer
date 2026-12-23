# Acceptance re-review: corrected research/search/error paths

Date: 2026-10-20. Reviewer: independent read-only subagent (DeepSeek V4.1 Flash
Free). This review did not author the changes.

Scope: `DqixResearchPanel.cs`, the research/search/error-ownership paths of
`DqixTextureViewer.cs`, `Measure-DqixCandidatePerformance.ps1`,
`Measure-DqixNavigation.ps1`, `Test-DqixResearchReviewCorrections.ps1`,
`Test-DqixCandidatePerformanceContract.ps1`, and
`Test-DqixViewerResearchSelection.ps1`. Checkpoint/repair transaction and Q1
findings are reviewed separately and are not repeated here.

This is a technical review only. It is not human acceptance, physical-DPI
acceptance, release approval, or a substitute for Q1. This review did not run
full acceptance or a real-cohort performance measurement; the final-byte R1 and
F1 evidence was produced separately and is inspected below. No ROM preparation,
release, or commit was performed. Only targeted ROM-free suites and synthetic
probes were run by this review; no production or test file was edited. The only
repository file written by this review is this report.

## Disposition

**Not candidate-ready.** The prior findings on cache growth, failed-preview
clearing, operation-owned error ownership, all-worker navigation budgets, and
inner-worker failure persistence are substantively fixed and the current
ROM-free suites pass. The final-byte packaged R1 run also passes 45 checks.
However, the final-byte F1 run now fails `warm-cache-no-monotonic-growth`, and
the citation duplicate guard has a concrete state bug: a rejected duplicate
apply clears the pending citation and re-enables the action, so a subsequent
call appends the same citation again.

## Prior findings: verification result

| Prior finding | Result |
| --- | --- |
| Citation-apply failure shown at the investigation action | Fixed for over-length rationale and stored-proposal refusal: `InvestigationStatus` starts with `Citation not copied:` and the pending citation is cleared (`Test-DqixResearchReviewCorrections.ps1`, 42 PASS). The duplicate-apply path is still wrong; see finding 1. |
| No stale citation identity after a refused apply | Fixed for over-length and stored-proposal refusals: pending identity is null, editor fields/rationale are unchanged, store JSON and persisted `research.json` are byte-identical (42 PASS). |
| Duplicate apply disabled | Only immediately after a successful apply. After a rejected duplicate, the action is re-enabled and a third call appends the citation again; see finding 1. |
| Failed investigated-asset load clears old preview | Fixed: `SelectInvestigatedAsset` clears the preview before `Inspect`/`ReadNative`, and `Test-DqixViewerResearchSelection.ps1` passes the tampered-PNG case (57 PASS). The failure is still not surfaced on `InvestigationStatus`; see finding 3. |
| Cancelled selection publishes no new preview | Code inspection: `SelectInvestigatedAsset` returns when the session selection did not become the requested id. The main-viewer Cancel path passes (57 PASS). Cancellation of the investigation texture chooser itself is not covered; see finding 4. |
| Cache growth rejects every adjacent increase | Fixed. 49-check contract passes `1,2,2`, `1,2,2,3`, `2,1,2` rejection; direct probe below returns `False` for each. The final F1 run now fails this check on model-cache growth; see finding 2. |
| Operation-owned errors | Code inspection: `errorRevision`/`investigationErrorRevision`, snapshot/restore of the viewer and shell error state, and revision-gated clearing are present. No new defect found in this path. The 69-check navigation audit was not re-run. |
| All-worker navigation budgets | Fixed. 49-check contract passes cold-worker slow samples for `warm-search`, `native-preview`, `map-preview`, `first-model-availability`, `heartbeat-p95`, and `heartbeat-maximum`, and rejects missing cold-worker observations. |
| Failed-worker partial evidence | Fixed for inner `Invoke-ObservedOperation` failures in `model-index`/`model-preview`: prior samples, phase, error, model failure state, and CPU/GC diagnostics persist (49 PASS). The parent worker-timeout path is still weaker; see finding 6. |
| Final-byte packaged R1 | Resolved by evidence produced after the initial inspection: `r1-final2-20261020-222432` is 45 PASS on the `425E` bundle (viewer `021F`, panel `EBA6`), matching the current source. |
| Final-byte F1 | Run and **FAIL**: `perf-out-final2-20261020-222455` is `Status=Fail`, failed check `warm-cache-no-monotonic-growth` (`157416211 -> 157444395 -> 157458487`). See finding 2. |
| Stale older reports | Partially addressed: top notes now mark older results historical, but section labels and the gate table still call the old bundle/F1 current and verified, and `correction-progress.md` still says real F1 was not run; see finding 5. |

## Exact commands and results

### 1. Performance helper contracts (ROM-free, current source)

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixCandidatePerformanceContract.ps1
```

Result: `PASS: 49 ROM-free performance helper checks; no cohort performance measured.`
Evidence: `C:\Users\johnn\AppData\Local\Temp\opencode\performance-contract-9863625f6ab744dc97df5bf34b118554`.

This includes the cold-worker budget fixtures for all six navigation budgets,
missing-observation rejection, search-generation readiness, representative-query
selection, cache-state validation, `1,2,2`/`1,2,2,3`/`2,1,2` rejection, inner
failure persistence, and the wrapper's `ValidateRange(3,10)` minimum.

### 2. Research review regressions (ROM-free, current source)

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResearchReviewCorrections.ps1
```

Result: `compile ok` then `PASS: 42 synthetic research review correction checks.`
Evidence: `C:\Users\johnn\AppData\Local\Temp\opencode\research-review-a3b1e52405d9`.

This covers draft-only citation refusal, byte-identical persisted research after
refusal, action-local failure text for over-length and stored-proposal cases,
successful citation append, immediate duplicate disable, and citation-check
invalidation on the listed context mutations.

### 3. Viewer research selection (ROM-free, current source)

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixViewerResearchSelection.ps1
```

Result: `compile ok` then `PASS: 57 main-viewer research selection checks.`
Evidence: `C:\Users\johnn\AppData\Local\Temp\opencode\vrs-131ac7c01cd3`.

This includes the tampered investigation PNG case:
`PASS: tampered investigation PNG clears the previous preview and reports the load failure`.
It checks the general `ResearchStatus`, not `InvestigationStatus`.

### 4. Cache sequence direct probe

```powershell
$path='.\scripts\Measure-DqixCandidatePerformance.ps1'
$tokens=$null;$parseErrors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$parseErrors)
$node=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-CacheSequence'},$true)
. ([scriptblock]::Create($node.Extent.Text))
foreach($seq in @(@(1,2,2),@(1,2,2,3),@(2,1,2),@(1,1,1),@(3,2,1,1))){ "{0} -> {1}" -f ($seq -join ','),(Test-CacheSequence $seq) }
```

```text
1,2,2 -> False
1,2,2,3 -> False
2,1,2 -> False
1,1,1 -> True
3,2,1,1 -> True
```

### 5. Duplicate-citation probe (synthetic, current source)

Script: `C:\Users\johnn\AppData\Local\Temp\opencode\probe-duplicate-citation.ps1`.
It creates a synthetic research project, selects the investigated asset and
source function, applies a citation, calls `ApplyInvestigationCitation` again,
then calls it a third time.

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File "$env:TEMP\opencode\probe-duplicate-citation.ps1"
```

```text
compile ok
duplicateRejected=True
pendingAfterFirst=True enabledAfterFirst=False
pendingAfterDuplicate=False enabledAfterDuplicate=True
rationaleUnchangedByDuplicate=True
thirdApplySucceeded=True
rationaleLengthFirst=259 rationaleLengthThird=493
citationOccurrencesFirst=1 citationOccurrencesThird=2
investigationStatus=Citation not copied: This source citation is already in the draft. Edit the rationale or start a new proposal draft before copying it again.
```

This is a concrete remaining defect; see finding 1.

### 6. Old F1 evidence re-aggregated under the current harness

```powershell
$path='.\scripts\Measure-DqixCandidatePerformance.ps1'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
foreach($name in @('Value-At','Max-Property','Max-SampleMilliseconds','Get-NavigationBudgetChecks')) {
  $node=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true)
  . ([scriptblock]::Create($node.Extent.Text))
}
$old=Get-Content "$env:TEMP\opencode\perf-out-postfix4-20261020-183322\performance.json" -Raw|ConvertFrom-Json
Get-NavigationBudgetChecks @($old.Samples) $false | Select-Object Budget,Actual,Limit,Pass | Format-Table -AutoSize
```

```text
Budget                      Actual  Limit  Pass
------                      ------  -----  ----
warm-search                410.738    500 False
native-preview             122.663    250  True
map-preview                 60.259    250  True
heartbeat-p95              180.514    200  True
heartbeat-maximum          451.971   1000  True
first-model-availability 44430.858 180000  True
```

The old run says `Status=Pass`; the current aggregation rejects it because its
query had `SearchExpectedMatches=1` and its samples have no
`PreviousGeneration`/`CompletedGeneration`. The old PASS is historical, not a
corrected-byte F1 result.

### 7. Final bundle, final R1, and final F1 evidence

```powershell
$b="$env:TEMP\opencode\dqix-final2-bundle-20261020-222422"
foreach($n in 'DqixResearchPanel.cs','DqixTextureViewer.cs','release-manifest.json'){
  "$n $((Get-FileHash (Join-Path $b $n) -Algorithm SHA256).Hash)"
}
foreach($d in 'r1-final2-20261020-222432','r1-final-corrections-20261020-222159'){
  $j=Get-Content "$env:TEMP\opencode\$d\evidence.json" -Raw|ConvertFrom-Json
  "R1 $d Result=$($j.Result) Checks=$($j.Checks) Manifest=$($j.PackageFiles.ReleaseManifest) Viewer=$($j.PackageFiles.Viewer) Panel=$($j.PackageFiles.ResearchPanel)"
}
$f1=Get-Content "$env:TEMP\opencode\perf-out-final2-20261020-222455\performance.json" -Raw|ConvertFrom-Json
"F1 Status=$($f1.Status) Failed=$($f1.FailedChecks -join ',') Manifest=$($f1.PackageFiles.'release-manifest.json') Viewer=$($f1.PackageFiles.'DqixTextureViewer.cs') Panel=$($f1.PackageFiles.'DqixResearchPanel.cs')"
$f1.Checks | Select-Object Budget,Actual,Limit,Pass | Format-Table -AutoSize
$f1.Samples | ForEach-Object { "Sample $($_.SampleIndex) $($_.CacheState) CacheBytesAfter=$($_.CacheBytesAfter) Startup=$($_.Cache.StartupCacheBytes) ModelBefore=$($_.Cache.ModelCacheBytesBefore) ModelAfter=$($_.Cache.ModelCacheBytesAfter)" }
```

```text
DqixResearchPanel.cs EBA627513AEF88B98BF5221FB5AE0B00D8C587AB32AB11D181E883D60C1CF8AD
DqixTextureViewer.cs 021F742B5E26A44172A5F8D0DB26510061728F01DE1D50C9F8557E5C6EE9035C
release-manifest.json 425ED6A27579AF29571796376285132C3232B4ABDF25576B208A2C9248006F5B
R1 r1-final2-20261020-222432 Result=Pass Checks=45 Manifest=425ED6A27579AF29571796376285132C3232B4ABDF25576B208A2C9248006F5B Viewer=021F742B5E26A44172A5F8D0DB26510061728F01DE1D50C9F8557E5C6EE9035C Panel=EBA627513AEF88B98BF5221FB5AE0B00D8C587AB32AB11D181E883D60C1CF8AD
R1 r1-final-corrections-20261020-222159 Result=Pass Checks=45 Manifest=425ED6A27579AF29571796376285132C3232B4ABDF25576B208A2C9248006F5B Viewer=021F742B5E26A44172A5F8D0DB26510061728F01DE1D50C9F8557E5C6EE9035C Panel=EBA627513AEF88B98BF5221FB5AE0B00D8C587AB32AB11D181E883D60C1CF8AD
F1 Status=Fail Failed=warm-cache-no-monotonic-growth Manifest=425ED6A27579AF29571796376285132C3232B4ABDF25576B208A2C9248006F5B Viewer=021F742B5E26A44172A5F8D0DB26510061728F01DE1D50C9F8557E5C6EE9035C Panel=EBA627513AEF88B98BF5221FB5AE0B00D8C587AB32AB11D181E883D60C1CF8AD
```

Final F1 checks:

```text
Budget                                                      Actual                                       Limit  Pass
------                                                      ------                                       -----  ----
cold-first-useful-results                                  12633.1                                       60000  True
warm-first-useful-results                                   9938.3                                       30000  True
warm-search                                                243.059                                         500  True
native-preview                                              36.418                                         250  True
map-preview                                                132.242                                         250  True
heartbeat-p95                                              107.128                                         200  True
heartbeat-maximum                                          332.332                                        1000  True
first-model-availability                                 50807.846                                      180000  True
warm-peak-working-set                                        315.6                                        1024  True
warm-cache-no-monotonic-growth 157416211 -> 157444395 -> 157458487 no strict increase across three warm cycles False
sample-count                                                     4                                           4  True
```

```text
Sample 0 cold CacheBytesAfter=155876771 Startup=155876771 ModelBefore=1427462 ModelAfter=1526243
Sample 1 warm CacheBytesAfter=155876771 Startup=155876771 ModelBefore=1539440 ModelAfter=1539440
Sample 2 warm CacheBytesAfter=155876771 Startup=155876771 ModelBefore=1553532 ModelAfter=1567624
Sample 3 warm CacheBytesAfter=155876771 Startup=155876771 ModelBefore=1567624 ModelAfter=1581716
```

The final R1 evidence is 45 PASS on the same `425E/021F/EBA6` bytes as the
current source. The final F1 run is on those same bytes and fails only the cache
growth check: the application cache is stable at `155,876,771`, while the
prepared-workspace model cache grows (`1,539,440 -> 1,567,624 -> 1,581,716`).
The check intentionally sums application plus model cache bytes. This is a real
F1 failure, not a helper-test failure. The run's search samples use
`SearchExpectedMatches=176` with strictly increasing generations
(`2->3`, `4->5`, `6->7`), so the search-generation correction is exercised on
real data. The run is labelled `development` with `HumanReviewPerformed=false`;
it is not F2 candidate evidence or human/DPI acceptance.

### 8. Current navigation audit (inspected, not re-run)

`%TEMP%\opencode\researchnav-04d9d6e29f59\ux-audit.json` reports `Checks=69`,
generated `2026-10-20 19:35:54` local; the current test has 63 static `Check`
calls plus the viewport checks executed by its harness, i.e. 69. This evidence
predates the final bundle (22:09) and was not re-run.

## Ranked findings

Findings are ordered by directness of the defect: the duplicate guard is a
concrete code-invariant failure; the F1 cache-growth failure is the blocking
measurement result. Both must be resolved before candidate readiness.

### 1. Duplicate citation rejection clears the pending identity and re-enables the action (must fix)

`DqixResearchPanel.cs:280-291` catches every `ApplyInvestigationCitationCore`
failure, unconditionally clears `investigationCitation`, sets
`investigationStatus`, calls `RefreshState`, and rethrows. The duplicate guard at
`DqixResearchPanel.cs:295` throws into that same catch. `RefreshState`
(`DqixResearchPanel.cs:386`) then sees a null pending citation and re-enables
`UseInvestigationCitation`. The probe above shows the third call succeeds and the
rationale contains the citation twice.

The status is also misleading: it says `Citation not copied` even though the
citation is already in the draft. Normal button use is protected because the
button is disabled after the first successful apply, but the public method and
the guard invariant are not; any host or future re-enable can duplicate the
citation.

The 42-check suite stops at the second call. `Test-DqixResearchReviewCorrections.ps1:65-68`
asserts that the action was disabled before the duplicate and that the rationale
did not change on the duplicate; it does not assert the action remains disabled,
the pending identity remains set, or a third call is refused. That is why 42 PASS
does not close this.

Required disposition: handle the duplicate guard before the clearing catch (or
only clear the pending identity for failures that invalidate it), keep the action
disabled and the status accurate after a duplicate, and add a regression that
asserts post-rejection state plus a refused third call.

### 2. Final-byte F1 fails cache growth (blocking, real cohort)

The final-byte F1 run `perf-out-final2-20261020-222455` is on the same
`425E/021F/EBA6` bytes as the current source and the final R1 run. It is
`Status=Fail`; every timing budget passes, but
`warm-cache-no-monotonic-growth` fails:

```text
157416211 -> 157444395 -> 157458487
```

The application cache is stable at `155,876,771` in all four samples. The growth
is in the prepared-workspace model cache (`1,539,440 -> 1,567,624 -> 1,581,716`),
which the check intentionally adds to the application cache. This is a real F1
failure, not a helper-test failure: the strengthened adjacent-increase rule is
working and caught it. The older `perf-out-postfix4` PASS remains invalid for the
different reason that its single-match query and missing generation fields fail
the current `warm-search` check (`410.738 ms`, `Pass=False`).

Required disposition: decide whether this model-cache growth is expected. Either
isolate/clear the model cache for F1, or split the budget into a
non-increasing application-cache check and an explicitly justified model-cache
allowance, then rerun F1 on the final bytes. Do not claim F1 PASS from either the
old `410.7 ms` run or the current `perf-out-final2` run.

### 3. Failed investigated-asset load is still not shown at the investigation action (must fix/regression)

`DqixTextureViewer.cs:1744-1757` correctly clears the preview before
`Inspect`/`ReadNative`, and the 57-check tampered-PNG case passes. However, when
`ReadNative` throws, the event wrapper at `DqixTextureViewer.cs:2434` calls
`Guard`, which writes only the general viewer/research status. `investigationStatus`
is not updated and remains the last investigation status message (in the real
flow, `Source-bound observation ready...`). `Test-DqixViewerResearchSelection.ps1:69-71`
checks `panel.StatusText` (general), not `InvestigationStatus`.

This is the same action-local failure gap that was fixed for citation apply, but
for the texture-load action. Required disposition: route the load failure through
the panel investigation status (or a shared failure method) and assert
`InvestigationStatus` in the tampered/missing-PNG regression.

### 4. Investigation-selection test is not isolated and does not cover Cancel (test gap)

`Test-DqixViewerResearchSelection.ps1:50` adds a second
`InvestigationAssetRequested` handler that repeats `viewer.Inspect` and
`library.ReadNative`. The viewer's real handler is already subscribed at
`DqixTextureViewer.cs:2434`, so the tampered-PNG assertion runs through both
paths. The assertion still passes because the real handler clears the preview,
but the extra handler duplicates the same calls, so the test does not isolate
the production path and does not prove the test handler's own behavior.

The test also covers Cancel for main-viewer `Inspect` (`:92-98`) but not Cancel
for the investigation texture chooser. The code path returns before publishing
when the session selection differs, but that specific behavior is not exercised.
Required disposition: remove or narrow the duplicate handler and add a Cancel
case for the investigation chooser.

### 5. Older report labels and correction progress are stale (documentation)

`final-report.md:35-39` still calls `dqix-postfix-bin-20261020-182859`
(`436A/1136/1BE8`) the "Current post-fix development bundle", and
`final-report.md:87-94` still presents the old F1 run as PASS.
`status.md:184-201` repeats the "Current post-fix" label, `status.md:289-298`
presents the old F1 run as the final development PASS, and the gate table at
`status.md:358` says F1 is `Verified (development)` on
`perf-out-postfix4-20261020-183322`.

The top notes at `final-report.md:10-19` and `status.md:14-18` now say older
results are historical, which is a partial fix. The section labels and table are
still contradictory and do not mention the final `425E` bundle.
`correction-progress.md:65` also still says corrected-byte real F1 is not run,
but `perf-out-final2-20261020-222455` now exists and fails cache growth. Required
disposition: mark the old sections/table historical and record the final R1 45
PASS and final F1 cache-growth FAIL against `425E/021F/EBA6`.

### 6. Parent worker-timeout path does not mark model failure state (evidence gap)

`Measure-DqixCandidatePerformance.ps1:643-655` marks a timed-out sample
`Status='Fail'` and adds `Error`, and it preserves the last persisted phase and
samples. Unlike `Fail-WorkerEvidence` (`:136-145`), it does not set
`Model.Status='Fail'`, `Model.FailurePhase`, or refresh the active-phase
diagnostics. The 49-check contract covers inner `Invoke-ObservedOperation`
failures in `model-index`/`model-preview`, not the parent timeout.

This does not create a false pass: the parent run is `Status=Fail` and the
first-model budget would also reject a non-`ok` model. It is an evidence-quality
gap if "all partial failure evidence" includes outer timeouts. Required
disposition: use the same failure marker for the timeout path or add a timeout
fixture that asserts model failure state.

## Residual observations (not ranked blockers)

- After a successful citation apply, editing the rationale does not re-enable the
  action, despite the accessible description saying to edit the rationale before
  copying again. The pending identity remains set until a new draft/selection.
  This is a text/state inconsistency, not a duplicate-append path.
- The cache-growth check sums application-cache bytes and prepared-workspace
  model-cache bytes (`Measure-DqixCandidatePerformance.ps1:764-765`). The
  adjacent-increase rule is fixed, but a model-cache decrease could offset an
  application-cache increase in the combined value. The check text describes the
  combined metric, so this is a scope limitation rather than a failure of the
  stated sequence rule.

## Out of scope / not run

- This review did not run full workbench acceptance, packaged R1, or real-cohort
  F1; it inspected the final-byte R1 and F1 evidence produced separately. No ROM
  preparation, release, or commit was performed.
- No human acceptance or physical 100/150/200% DPI run was performed. The
  existing reports' human/DPI gates remain external blockers.
- The 69-check navigation audit was inspected, not re-run; its evidence predates
  the final bundle.
- Checkpoint/repair transaction, recovery, and Q1 findings are not re-reviewed
  here; see `checkpoint-review.md` and `Q1.md`.

## Post-review disposition (owner, final bytes)

The duplicate-citation rollback, investigation-status error visibility, timeout
model evidence and test gaps were corrected and retested (44 research-review, 60
viewer-selection, 50 performance-contract checks). The cache-growth metric was
narrowed to the documented startup application cache; the prepared-workspace model
cache is reported separately. The corrected-byte F1 still fails the unchanged
500 ms warm-search ceiling (539.686, 550.235, 653.72 ms), so this review's
not-candidate-ready disposition remains correct on performance grounds.
