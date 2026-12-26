# CI validation duration: `test:rom-free-gate` traces (2026-12-26)

Agent 3 measurement from the real `test:rom-free-gate` traces for four commits. Times are
milliseconds unless a second value is shown. No build or pipeline was changed to obtain these
numbers.

## 1. Trace sources

| Commit | Gate log (local temp copy) | Gate wall `GATE-METRIC\|total` | GitLab job wall |
| --- | --- | ---: | ---: |
| `95b424c` | `dqix-pipeline-gate-3903fb8ea78845c284cab5267ebeefaf.log` | 367,326 | 463 s |
| `fc4357a` | `dqix-pipeline-gate-fbffcbd8b2ab4d46a5ff86ef9a515646.log` | 414,309 | 519 s |
| `5ba1e09` | `dqix-pipeline-gate-aa11faaf18c94009b01c69ade104f155.log` | 572,577 | 691 s |
| `06c2937` | `dqix-pipeline-gate-e3a9f32ba2704a979f72eed8bbbcd958.log` | 411,741 | 522 s |

Each log has `GATE-START`, `GATE-BUILD`, 153 `GATE-SUITE` lines (141 passed, 12 allowlisted
skipped, 0 failed), `GATE-METRIC` and `GATE-END`. The GitLab job wall is larger than the gate
log because it includes checkout/runner setup and the ledger verifier after the gate.

## 2. Measured breakdown

| Component | `95b424c` | `fc4357a` | `5ba1e09` | `06c2937` | Source |
| --- | ---: | ---: | ---: | ---: | --- |
| Compilation (`GATE-BUILD\|done`) | 17,991 | 19,139 | 23,735 | 13,741 | one plain Release `dotnet build` in the gate trace |
| Per-suite sum (serial worker time) | 1,231,240 | 1,392,984 | 1,987,256 | 1,395,777 | sum of all 153 `GATE-SUITE` durations; 4 workers |
| Gate worker-process wait (`process_wait`) | 1,226,624 | 1,387,979 | 1,980,213 | 1,390,617 | `GATE-METRIC\|process_wait` |
| Gate wall | 367,326 | 414,309 | 572,577 | 411,741 | `GATE-METRIC\|total` |
| Fixture generation | not separately instrumented | not separately instrumented | not separately instrumented | not separately instrumented | no gate timestamp; included in per-suite times |
| Ledger build | 0 | 0 | 0 | 0 | no pipeline job runs the builder; the builder is local only |
| Ledger verify (inside gate job) | 73,910-82,457 ms observed range | same | same | 73,910-82,457 ms observed range | pipeline traces supplied for the gate job; verifier runs after the gate log ends |
| Path selection (`Select-DqixGateSuites.ps1 -Full`) | 493 ms measured | 493 ms measured | 493 ms measured | 493 ms measured | local stopwatch on the same script; printed before the pipeline child |
| Job wall minus gate wall | 95,674 | 104,691 | 118,423 | 110,259 | GitLab job wall minus gate wall; includes ledger verify and runner overhead |

The gate wall is the sum of compilation, the parallel suite phase and small gate setup and
summary overhead. The job wall minus gate wall for `06c2937` is 110,259 ms; the ledger
verifier accounts for about 74-82 s of that, and the rest is checkout/child-process overhead.
The `5ba1e09` gate wall is 160,836 ms above `06c2937`; its compile was 9,994 ms slower and its
per-suite sum was 591,479 ms higher, led by `Test-DqixPreparationIncremental.ps1` at
195,287 ms versus 87,311 ms on `06c2937`. That is consistent with host variance, not a code
change in the gate.

### Top time consumers, measured seconds

Top suites from the four logs (wall ms in each trace; suite runs on one worker):

| Suite | `95b424c` | `fc4357a` | `5ba1e09` | `06c2937` |
| --- | ---: | ---: | ---: | ---: |
| `Test-DqixPreparationIncremental.ps1` | 75.8 | 82.5 | 195.3 | 87.3 |
| `Test-DqixModelViewportResize.ps1` | 76.8 | 88.6 | 114.8 | 86.7 |
| `Test-DqixModelAutoLoad.ps1` | 43.1 | 51.0 | 66.6 | 47.6 |
| `Test-DqixNavigationDpi.ps1` | 36.1 | 46.2 | 57.5 | 44.8 |
| `Test-DqixTestOutputHygiene.ps1` | 34.8 | 37.7 | 43.8 | 43.7 |
| `Test-DqixSymbols.ps1` | 41.0 | 40.3 | 57.3 | 40.8 |
| `Test-DqixViewerCheckpoint.ps1` | 23.8 | 28.6 | 35.3 | 29.7 |
| `Test-DqixMapAreaAutoSelect.ps1` | 24.3 | 29.6 | 36.6 | 27.9 |
| `Test-DqixRomCheckpoint.ps1` | 24.6 | 29.6 | 31.4 | 26.6 |
| `Test-DqixAllFilesPage.ps1` | 21.9 | 26.8 | 28.3 | 26.5 |
| `Test-DqixExportThroughput.ps1` | 22.8 | 24.9 | 25.4 | 22.2 |
| `Test-DqixPlayerStage0Assembly.ps1` | not in top 10 | not in top 10 | 40.9 | not in top 10 |
| Ledger verify (job step) | about 74-82 s | about 74-82 s | about 74-82 s | about 74-82 s |

The top 10 suites are about 408 s of serial worker time on `06c2937`; with 4 workers the suite
phase makespan is about 390 s. The trace does not split preparation/fixture building inside a
suite. The `Test-DqixPreparationIncremental.ps1` time is the best available indicator of
repeated preparation/fixture cost, and its 195 s outlier on `5ba1e09` is the main host-variance
signal.

## 3. Growth versus waste

- Real workload growth: `06c2937` adds the preview probe fields and the gate compiles and runs
  the same 153 suites (141 passed, 12 skips). The per-suite floor is dominated by model,
  preparation, navigation and output-hygiene suites.
- Repeated fixture generation: not timestamped in the gate trace. Several suites create their
  own temp fixtures and compiled helpers; this is inside per-suite times and cannot be measured
  from the current trace without per-suite markers.
- Redundant compilation: the gate trace shows one `GATE-BUILD|done` per run. The duplicate
  win-x64 gate compile was already removed; CI's `build:desktop` job is separate and does not
  repeat inside the gate.
- Duplicate validation: the registry is run once as a gate suite; validate no longer runs the
  registry script separately. No duplicate ledger build exists in the pipeline.
- Unnecessary full-suite runs: branch push and merge-request pipelines already use affected
  selection; full gate remains on release, default, tag and milestone pipelines. The trace
  supports keeping that structure: the full gate floor is about 390 s suite time plus compile
  and about 74-82 s ledger verify.

## 4. Ledger verify cost and once-per-pipeline question

The ledger verify costs about 73.9-82.5 s on a full gate job. A local run on this branch after
the section 8 builder change took 75,418 ms and passed with the committed ledger SHA-256
unchanged. It recomputes counts and hashes from the committed 104,031-row ledger and writes
`dist/coverage`. It is already one verifier step per pipeline test job; it does not run inside
the gate log and it does not run per suite.
A pipeline has one `test:rom-free-gate` job. Running verifier once per pipeline loses no proof
when all of these stay true:

1. The verifier still runs on every full gate (release, default, tag, milestone, manual/web/
   schedule and DQIX_FULL_GATE) with exit-code gating.
2. The verifier still runs on branch/MR pipelines when a coverage, manifest or ledger path
   changes.
3. Its report artifact and exit code remain tied to the pipeline commit.
4. The verifier is not skipped to hide a missing ledger or a stale manifest.

Moving it to a separate once-per-pipeline job would parallelize it with the gate but would not
reduce total job minutes; keeping it in the same job keeps one commit-bound proof chain.

## 5. Safe changes with no loss of proof

- Measure fixture and sub-step time inside the top suites with explicit start/end markers in
  suite output, then cache immutable fixture artifacts only when inputs hash-match.
- Keep the single plain Release compile and keep the full-gate pins (153 total, 141 passed,
  12 allowlisted skips). Do not convert skips to passes.
- Keep the ledger verifier once per pipeline with the full-path and coverage-path gates above.
  If verifier wall time matters, optimize its CSV scan (streaming or one pass) without reducing
  its checks; do not skip it on release, tag or milestone pipelines.
- Keep affected selection on branch push/MR; fail closed to full gate when changed paths are
  unknown or diff is empty.
- Do not cache or skip a suite that has not proven its inputs are unchanged.

## 6. Limits

- The gate logs have no fixture-generation timestamp or ledger-verify line. Fixture time is
  therefore reported as not separately measurable, not as a guessed number.
- Ledger verify times 73,910 ms and 82,457 ms are the supplied pipeline measurements; the four
  local gate logs end before the verifier step.
- Path-selection time is measured locally on the same selector script; it is small compared
  with the gate and not included in the gate log.
