# GitLab CI test reporting and required jobs, 2026-12-15

## Why GitLab showed zero test cases

Pipeline #105 (`3201808107`, commit `915b7ac8`) passed the 139-suite ROM-free gate, but GitLab
reported zero test cases. The cause was the job artifact configuration, not a test failure:

- `test:rom-free-gate` ran `ci/Run-DqixPipeline.ps1 -Stage test`.
- The gate printed `GATE-SUITE|...` lines and wrote `dist/gate-summary.txt` (plain text only).
- `.gitlab-ci.yml` uploaded only `dist/gate-summary.txt` under `artifacts.paths`. It declared no
  `artifacts.reports:junit` file.
- GitLab's test report and "Tests" tab read JUnit XML reports. Plain text logs and summary files do
  not create test cases, so the count was zero even though all 139 suites passed.
- The runner log and gate log confirm the 139-suite PASS result, 0 failures and exit 0.

## Implementation in `6ed0f54`

The gate now emits a JUnit XML report from the **same suite results**, with no duplicate suites and
no weakened assertions:

- `Test-DqixPublicReadiness.ps1` accepts an optional `-JunitPath`. Only CI passes it; direct runs
  keep the same behavior. `Write-JunitReport` writes one `<testcase>` per suite in the existing
  `$script:suiteTimings` list, so the suite count remains 139.
- Status mapping: a suite that reported `skipped` becomes `<skipped>` with its skip line; a suite
  with a nonzero exit becomes `<failure>` with its output tail; a passing suite that printed an
  internal skip report gets `<system-err>` with those lines. Passes stay passes; skips are not
  recorded as passes.
- The report is written on both normal completion and gate exceptions, and closed with the
  UTF-8/no-BOM `XmlWriter`.
- `ci/Run-DqixPipeline.ps1` creates `dist`, passes `-JunitPath <repo>\dist\gate-junit.xml` to the
  gate, and fails the stage if the report is missing on success.
- `.gitlab-ci.yml` keeps `dist/gate-summary.txt` and adds
  `artifacts.reports.junit: "dist/gate-junit.xml"` for `test:rom-free-gate`.

Local verification at `6ed0f54` used the focused tests plus a gate run with `-JunitPath` to inspect
the XML count, skip mapping and parseability. CI verification of the new report on the pipeline
for `6ed0f54` is recorded in the runner log/artifact when that pipeline completes; GitLab's web
report still cannot be fetched on this PC without an API token.

## Required versus optional CI jobs

The comments at the top of `.gitlab-ci.yml` now separate the jobs:

| Job | Control | Required? | Upload |
|---|---|---|---|
| `docs:check` | automatic when documentation changes | Required when it runs | none |
| `smoke:runner` | automatic | Required | none |
| `validate:repository` | automatic | Required | none |
| `build:desktop` | automatic | Required | none |
| `test:rom-free-gate` | automatic | Required | `dist/gate-summary.txt` and JUnit `dist/gate-junit.xml` |
| `package:portable` | automatic | Required | `dist/artifact.json` (and published exe on the build host) |
| `build:linux-portable` | manual | Optional (`allow_failure: true`) | none; compile-only check |
| `accept:release` | manual, tag pipelines only | Human gate (`allow_failure: false`) | none; records owner acceptance only |

`build:linux-portable` remains optional. It is not a Linux deliverable and stops before publishing
because the preparation manifest needs the built Windows exe. No job in this change presses Play.
There is no GitLab API token on this PC; Jay must press Play if he wants the optional Linux check
or the manual acceptance job run.

## Related records

- [RELEASE-EVIDENCE-CHECKLIST.md](../release/RELEASE-EVIDENCE-CHECKLIST.md)
- [BUILD-RECEIPT.md](../release/BUILD-RECEIPT.md)
- [resource-accounting-contract.md](../specs/resource-accounting-contract.md)
