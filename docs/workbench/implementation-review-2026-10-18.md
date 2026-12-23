# Workbench implementation review

Date: 2026-10-18. Review only; no implementation fixes applied.

Execution hand-off: [AGENT-HANDOFF.md](AGENT-HANDOFF.md). Use it for prioritized
assignments, regression requirements, ownership, and completion gates.

## Outcome

Useful standalone foundations exist, but the planned portable research workbench is
not implemented end to end. Do not release this tree as a completed workbench.
Passing synthetic module tests do not satisfy G0-G4 acceptance gates.

Review scope: changed launch/startup files, all new core workbench modules and their
tests, contracts/audits, reference data, and release packaging. The pre-existing
`DqixAreaScenes.cs` modification was not attributed to this work or changed.
No full clean-machine, real-ROM pilot, external-drive, or manual UI verification
was performed in this review.

## Verified results

- `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixWorkbenchAcceptance.ps1`:
  all 10 scripts passed, including monster provider and integration tests.
- `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1`:
  all 17 existing ROM-free readiness suites passed. These do not cover the newly
  introduced packaged startup dependency closure or the additional negative probes.
- Source-only packaging succeeded and claimed 62 required files verified, but the
  resulting package omits seven files newly required by startup. Packaging success
  therefore does not prove runnable output.
- Additional synthetic probes confirmed invalid project-name serialization,
  ineffective locking, tampered cache acceptance, invalid research import acceptance,
  omitted bit-range conflict detection, and unsupported Verified classification.
- The supplied reference index has zero resolved symbols and incorrect citations.

## Findings, ordered by implementation priority

### R01 — Blocking: startup dependencies missing from release

`Initialize-DqixViewerStartup.ps1:32-42` now hashes/compiles these files:

- `DqixDiagnostics.cs`
- `DqixPortableProject.cs`
- `DqixDecompReference.cs`
- `DqixResearchStore.cs`
- `DqixMonsterRelationshipProvider.cs`
- `DqixBrowserShellModel.cs`
- `DqixPreparationCache.cs`

None is in `dqix-release-files.json`. Once checkpoint loading reaches helper
verification, a new release cannot complete startup. `DqixDiagnostics.ps1` is also
absent, silently disabling the new optional diagnostics load in packaged startup.
Research workflow is not registered in startup either.

Fix the runtime dependency closure, not just this seven-file list. Add a packaged
launcher/initializer smoke test using synthetic validated inputs, then run the actual
clean-room gate. Update allowlists, notices, fingerprints, and documentation together.

### R02 — High: project locking permits concurrent writers

`DqixPortableProject.ps1:69-81` throws for a live lock inside a catch block that
swallows that same exception, then removes/replaces the live lock. Two immediate
lock calls both succeed. Lock creation is also check-then-write, not exclusive.

Use exclusive acquisition with ownership-aware release and conservative stale-lock
handling. Test actual simultaneous processes, not only lock-file presence.

### R03 — High: durable project safety is largely unimplemented

`DqixPortableProject.cs:60-61` interpolates an unescaped display name into JSON.
Creating a project named `Name "quoted"` yields invalid JSON. Use a real serializer.

`RestoreProject` at lines 119-123 recursively deletes the target before copying and
without proving the backup is readable/valid, safely separate, or complete. Failure
can destroy the working project. `BackupProject` uses second-resolution destinations,
overwrites files, follows directory recursion, and does not reject a backup inside
its source. Redesign as validated, fresh, staged backup/restore operations.

There is no implemented project reader/migration pipeline, recovery journal,
version enforcement, reconnect workflow, or relocation of hash-bound prepared
receipts. `DqixWorkspace.ps1:14-18` still consumes absolute paths. Moving the default
workspace from LocalAppData to the app folder does not implement relocatable projects.

Research export (`DqixResearchStore.cs:988-999`) writes directly to the destination;
do not reuse that as a durable save transaction without a recovery-safe writer.

### R04 — High: cache validation is not an integrity check

`DqixPreparationCache.cs:52-62` calls `ComputeKey`, which overwrites `CacheKey`, then
compares the recomputed value against itself. A deliberately tampered key is accepted.
`ParseReceipt:127-141` similarly replaces the stored key before verification.

`IsCorrupt` computes and discards a hash, and `ResultHash` is never compared to an
output. Nonempty corrupt results are not verified. `StageDirectory` accepts unsafe
stage paths; byte bounds, scheduling, and disk eviction are not implemented.
`WriteReceipt` deletes the old file before moving the replacement.

Keep this module out of checkpoint acceptance until it verifies expected stage,
context, dependencies, stored key, and actual outputs without mutating evidence.
Prefer reusing the existing verified preparation/receipt machinery where possible.

### R05 — High: monster relationships certify unevidenced input

`DqixMonsterRelationshipProvider.cs:130-141` labels any nonempty archive/model pair
Verified without reading a member or requiring an evidence proof. A nonexistent
archive is sufficient. The provider consumes synthetic/prejoined JSON, not ROM records.

Node IDs use display stems/symbols instead of source-bound/module-aware identities;
edge IDs are order-dependent counters. There is no normal monster-to-model reference
edge, and texture sharing depends on string IDs rather than established source identity.

Implement the real record/archive/material evidence adapter; require provenance per
edge, deterministic IDs, and explicit unresolved states. Do not connect these labels
to the UI as established facts in their present form.

### R06 — High: offline references are not an upstream-format importer

`DqixDecompReference.cs:286-294` accepts bespoke JSON only, not upstream YAML,
symbols.txt, delinks.txt, or relocation files. No reproducible real-source extraction
step bridges this gap in the delivered implementation.

`data/reference-index/decomp-reference-config.json` contains truncated symbols
(`NSBXX_LinkTEX`, `ExtractFileFromGP`), single-character paths (`i`, `s`), local/private
paths treated as repository paths, and a source entry associating
`NSBXX_UnlinkTEX0FromMDL0.cpp` with `InitializeModelAnimationFromMAM`.
The generated index has zero resolved symbols. It relabels older lead citations
with a different global commit without demonstrating revalidation.

Rebuild a small pilot index from exact upstream files at a verified pin, recording
the generation command/input hashes. Verify paths, symbols, modules, addresses,
source range semantics, and individual citations. Do not conflate delink binary
address ranges with source line numbers. Resolve duplicate addresses by module
(`BuildIndex:315-345` currently counts addresses globally).

### R07 — High: research import/conflict handling can discard information

`PreviewImport` accepts `{"schemaVersion":1,"claims":[{}]}` as valid; required IDs,
source pins, and record shapes are insufficiently enforced. Missing/wrongly typed
metadata-only flags are not rejected. Duplicate IDs are reported but remain applicable.
`FromJson` bypasses preview/schema validation when called directly.

`ProposalEquals:391-401` omits bit ranges; proposals differing only in bit offsets
produce zero conflicts and are treated as duplicates. Entity conflicts are ignored;
claim equality omits review history. ApplyImport can repeat conflict entries.

Unify validation at every entry, validate referential integrity and all persisted
semantic fields, and add adversarial round-trip/conflict tests. The UI workflow also
needs stable proposal/claim/review links and authorship rather than empty claim authors
and review record IDs pointing only at the selected asset.

### R08 — Incomplete: redesigned UX and research workflow are not connected

`DqixTextureViewer.cs` has no references to the new shell, project, research,
relationship, or preparation-cache modules. U1/U2 deliver state models, not navigator,
inspector, proposal-editor, or conflict-resolution controls. Compilation alone does
not make these features accessible.

Implement one real vertical slice before claiming UI/workflow completion. Preserve
all existing categories/exports and instrument context retention and responsiveness.

### R09 — Incomplete: actionable launcher diagnostics

The hidden VBS launcher still shows only an exit code and a vague possible folder.
`Write-Host` diagnostic locations are invisible in the normal hidden launch path.
Open logs, Copy summary, Export report, initialization-failure fallback, and child
process output capture are not integrated. Stage/error handling is generic.

Unify PS/C# diagnostics schemas and redaction. Add portable failure delivery that
works if normal initialization or writing to the portable root fails. Keep any
emergency fallback location explicit and avoid claiming the historical Code 1 cause
has been identified.

### R10 — Verification and documentation overstate implementation

Contract tests validate hand-authored fixtures, not implementation outputs against
the contracts. Lock tests never attempt a second acquisition; cache tests never
tamper with keys/results. The acceptance runner lacks timeouts and drains redirected
stdout/stderr sequentially, risking a deadlock for sufficiently verbose failures.

`docs/workbench/release-notes-draft.md` describes migration, recovery, and failure
safety that code does not yet implement; its claim that the monster test fails is
now stale. UX baselines have no measured numbers and manual result tables are empty.
An audit calls the planning pin stale without demonstrating commit ancestry; reconcile
pins by evidence rather than local-file recency.

## Honest completion assessment

| Package | Current assessment |
| --- | --- |
| D1-D3 / C1 | Useful documents/fixtures; real upstream verification and measured G0 incomplete |
| R1 | Standalone logging plus limited startup hooks; actionable failure UX missing |
| P1 | Basic creation/path/backup helpers; critical bugs and migration/recovery missing |
| I1 | JSON reference transformer; actual upstream import and trusted pilot index missing |
| A1 | Substantial in-memory store/exchange model; validation/conflict/durable safety gaps |
| L1 | Synthetic relationship builder, not verified ROM-backed pilot |
| U1/U2 | State models only; actual controls and main-form wiring missing |
| F1 | Small receipt prototype; unsafe validation, no measured pipeline optimization |
| O1 | Organization proposal; compiled-host deferral is appropriate |
| Q1 | Passing module runner and draft checklists; packaged/clean-machine G2-G4 incomplete |

## Recommended next assignments

Do not issue another broad "finish all waves" assignment. Use these bounded tasks
with regression tests reproducing the findings and explicit deliverable demonstrations.

1. **Integrator: restore package correctness and diagnostics.** Own startup, launcher,
   allowlist, build wiring, and packaged smoke test. Resolve R01/R09 first. Do not
   release merely because source-only packaging or standalone compilation succeeds.
2. **Worker A: durable storage safety.** Own portable-project/research transaction
   helpers and tests. Resolve R02/R03; implement read/version/migration/reconnect and
   actual relocation using synthetic receipts, with simultaneous-process fault tests.
3. **Worker B: trustworthy research data.** Own importer/provider/reference data and
   evidence tests. Resolve R05/R06; deliver a reviewed, reproducible pilot index and
   one real ROM record -> container -> model/material -> code chain. Coordinate
   source identities with Worker A; no edits to live UI/launcher.
4. **Worker C: research correctness, then UI components.** Resolve R07 with strict
   schemas and linked review records before building proposal/evidence/conflict
   controls. Integrator alone wires the main form. Avoid shared-file edits with A by
   keeping A's transaction writer separate from C's research model changes.
5. **After these converge: integrated pilot.** Open/create project, select real asset,
   inspect trustworthy references, propose/review, save, close/reopen, export/import,
   and move the project. Demonstrate through actual controls, not API calls only.
6. **Then performance and release.** Fix or replace R04 before cache integration;
   record baseline and accepted budgets, run full existing regression/clean-room
   tests, and record fresh-user/external-drive/manual UX results. Correct docs to
   distinguish implemented, verified, and deferred behavior.

Defer broad folder moves, compiled-host adoption, new asset categories, and ROM
editing until this small integrated workflow is safe and demonstrably usable.
