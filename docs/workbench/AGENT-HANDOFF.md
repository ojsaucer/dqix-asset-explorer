# Agent hand-off: complete the portable research workbench

> Historical hand-off from 2026-10-18; its baseline and commands keep that date.
> Current release state is in `docs/release/STATUS.md` and `docs/README.md`.

Date: 2026-10-18. Status: ready for execution, not release approval.

## Mission and authority

Continue the existing work; do not restart or rewrite it wholesale. Fix the reviewed
correctness/safety defects, integrate a real usable workflow, and supply release
evidence. Subagent delegation is explicitly requested for bounded independent tasks.

Read in order:

1. This hand-off: execution order, ownership, required demonstrations.
2. `docs/workbench/implementation-review-2026-10-18.md`: findings R01-R10 and evidence.
3. `DQIX-PORTABLE-RESEARCH-WORKBENCH-PLAN.md`: agreed product scope and full requirements.
4. `docs/workbench/contracts/` and relevant audit reports: proposed API/schema contracts.

The original product requirements still apply. This hand-off supersedes optimistic
completion claims, not the original scope. Contracts may need correction; document
and approve changes centrally before consumers implement incompatible versions.

## Agreed product requirements

- Fully self-contained operation on a supported Windows PC: app, settings, projects,
  research, caches, and outputs can live together on an external drive.
- Support casual browsing and contributor research, prioritizing asset-to-code naming
  work without exposing all technical complexity in the default view.
- Offline browsing/research; no mandatory checkout. Optional local source navigation.
- Preserve durable research, selections, supported exports, original bytes/identities,
  palette/evidence distinctions, and protected-input rules.
- Staged migration with backup and an old-release/old-project fallback.
- Smooth, organized UI/UX is a deliverable, not deferred polish.
- No ROM rebuilding, automatic upstream renaming/submission, painting UI, mandatory
  framework replacement, new regional support, or exhaustive identification this pass.

## Verified starting state

The reviewer ran these successfully against the working tree:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-DqixWorkbenchAcceptance.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1
```

All 10 workbench scripts and all 17 existing ROM-free suites passed. Source-only
packaging also succeeded. These results do NOT establish safe project persistence,
accurate research evidence, runnable packaged startup, or completed UI integration.
New negative probes exposed defects despite those green suites.

Most new modules are standalone models. `DqixTextureViewer.cs` does not connect the
new shell/project/research workflow. G0 measurements and G2-G4 end-to-end evidence
remain incomplete. No clean-machine/external-drive/manual acceptance is established.

Before starting, inspect `git status` and preserve all existing work. Most workbench
files were untracked at review time. `DqixAreaScenes.cs` had a pre-existing modification:
do not attribute, revert, or overwrite it without investigation. Do not discard any
other agent/user changes. Tests create local artifacts; never publish those blindly.

## Execution model

The tasked agent is the coordinating integrator. Use at most three implementation
workers concurrently unless there is demonstrably independent work beyond that.
Assign explicit files/tests and use separate worktrees where practical. The
integrator owns shared launch/build/form integration and merges verified changes.

First freeze these minimal interfaces: project open/save/path resolution, durable
transaction writer, stable entity/evidence IDs, reference snapshot loading, and
proposal/review links. Existing aliases and independent models are not proof of a
coherent contract. Remove ambiguity through contract tests against actual outputs.

Workers must not edit another worker's files, weaken safety checks, invent evidence,
or silently add dependencies. Shared contract changes go through the integrator.

### Shared files: integrator only

- `Open-DqixTextureViewer.cmd`, `Open-DqixTextureViewer.vbs`.
- `Start-DqixTextureViewer.ps1`, `Initialize-DqixViewerStartup.ps1`.
- `DqixWorkspace.ps1`, preparation orchestration entry points.
- `DqixTextureViewer.cs`, shared compile lists and startup fingerprints.
- `Build-DqixRelease.ps1`, `dqix-release-files.json`, dependency verification.

Workers supply adapters and precise integration instructions for these files.

## Stage 1 — restore release correctness and harden foundations

Run the following assignments concurrently after assigning the shared interfaces.

### INTEGRATOR-1: packaged startup and diagnostics (R01, R09)

Own launchers, startup, packaging, diagnostics modules/tests, and packaged smoke tests.

1. Reproduce missing runtime dependency closure in a fresh source-only package.
   Startup requires seven new C# files absent from the allowlist; diagnostics PS1
   is absent too. Research workflow is not registered. Decide which modules are
   actually needed, then synchronize allowlists/compile lists/fingerprints/notices.
2. Add a test that runs the packaged initializer with synthetic validated inputs,
   not just package enumeration. Test both missing and present required dependencies.
3. Make hidden-launch errors actionable: actual stage/cause, actual log location,
   Open logs/Copy summary/Export report where feasible, and a visible fallback when
   normal initialization fails. Hidden `Write-Host` alone is insufficient.
4. Capture child preparation output and preserve error causes. Align PS/C# diagnostic
   schemas; export allowlisted, redacted data only. Handle an unwritable/disconnected
   root explicitly without claiming that all platforms support fully write-free startup.
5. Retain supported CLI paths and explicit legacy opt-in. Do not claim the historical
   external Code 1 cause is identified; it remains unknown.

Gate A: packaged synthetic startup succeeds; injected failures identify cause/stage
and provide a usable diagnostic path through the normal hidden launcher.

### STORAGE-A: durable project safety (R02, R03)

Own `DqixPortableProject.cs/.ps1`, their tests, and new isolated transaction/recovery
helpers. Do NOT edit research model files; agree on the writer API with RESEARCH-C.

1. Replace manually interpolated JSON with proper serialization; test quotes,
   backslashes, newlines, and non-ASCII display names.
2. Fix swallowed live-lock errors and check-then-write races. Test two actual processes
   competing for a lock, ownership-aware release, corrupt locks, and stale handling.
3. Replace delete-first restore with validated staged recovery. Reject unsafe source/
   destination overlap, nested backups, reparse escapes, and collisions. Preserve
   existing data when copying, validating, or replacing fails.
4. Implement real project read/version enforcement, backup-before-migration, recovery
   records, and durable save transactions. Fault-test interruption/disk-full behavior;
   unsupported removable-filesystem guarantees must be disclosed.
5. Implement relative-path project storage and reconnect/relocation support. Enumerate
   embedded absolute prepared-receipt paths and rebind/rebuild with integrity preserved.
   Integrator wires the workspace service. Do not disable containment/hash checks.

Gate B: a synthetic project and hash-bound prepared data survive relocation, reopen,
cache deletion, and interrupted saves; a second writer cannot acquire the project.

### EVIDENCE-B: trustworthy decomp/monster data (R05, R06)

Own `DqixDecompReference.cs/.ps1`, `DqixMonsterRelationshipProvider.cs/.ps1`, their
tests, `data/reference-index/`, and a reproducible reference generation tool.

1. Reconcile pins by inspecting exact upstream commits; do not choose a pin merely
   because a local file calls it newer. Review reference:
   `ZevyaDev/dqix-decomp@0b9299991f2a03717689e531c64804f909bafd98`.
   Existing evidence also cites `9d6df1df52c08f9e07cf39deb357c38e1c7e0037` and
   `bde5d45becd39067f75b57466d9560b5826e0769`. Preserve per-claim provenance.
2. Import actual upstream config/symbol/delink/relocation inputs, or provide an
   explicit reproducible build-time adapter into the runtime index format.
   Runtime remains offline; do not require users to build the decomp.
3. Replace malformed reference data. Verify exact symbols, module/address identity,
   paths, range semantics, and immutable citations against source. Binary address
   ranges are not line numbers. Handle same addresses in different overlays correctly.
4. Require source-bound proof before classifying containment as Verified. Replace
   counter-based IDs and stem/symbol-only keys with deterministic scoped identities.
5. Deliver a small real-ROM pilot connecting monster record -> nested archive member
   -> model/material/texture -> relevant code. Reuse existing verified readers.
   Include direct monster-to-model links and explicit shared/unresolved relationships.
   Never promote visual guesses or a generic loader association into specific proof.
6. Keep public tests synthetic; local ROM evidence stays private. Review metadata
   redistribution and notices. Do not ship source excerpts without rights review.

Gate C: regenerate the reviewed index reproducibly; demonstrate at least one complete
real chain and negative cases for missing evidence, collisions, and shared textures.
If ROM/source access blocks verification, stop and report the exact missing input.

### RESEARCH-C: import/model correctness (R07)

Own `DqixResearchStore.cs/.ps1`, `DqixResearchWorkflow.cs/.ps1`, and corresponding tests.
Consume STORAGE-A's transaction writer; do not implement a competing persistence layer.

1. Unify schema validation across direct parse, preview, and apply. Enforce required
   IDs/types/pins, supported versions, referential integrity, bounds, metadata flags,
   valid URLs, and explicit duplicate/conflict behavior.
2. Compare every semantic field: bit ranges, entity changes, review history, etc.
   Fix duplicated conflict reporting. Imports must not silently discard information
   or partially mutate the store when validation fails.
3. Link claims/proposals/evidence/reviews using persistent IDs; retain authorship and
   history. Review a proposal/claim, not merely an asset. Keep local review distinct
   from upstream acceptance and build validation.
4. Connect durable saving to transactions; separate collaboration export from project
   persistence. Test reopen/export/import, conflicts, stale pins, and failure recovery.

Gate D: adversarial imports are rejected without mutation; all semantic differences
surface as conflicts; persisted proposals/review links round-trip without loss.

## Required negative regression cases

Make these actual tests, not just comments or hand-authored fixture assertions:

- Two live project lock acquisitions: second rejected, including simultaneous processes.
- Project display name `Name "quoted"`: valid round-trip JSON.
- Restore failure and backup-inside-source: original data retained; operation rejected safely.
- Tampered cache key/output: rejected without rewriting the supplied evidence first.
- `{"schemaVersion":1,"claims":[{}]}`: rejected at every applicable import entry.
- Same proposal ID, different bit ranges: conflict, not silent duplicate.
- Changed entity/review history under the same ID: conflict or explicit merge policy.
- Nonexistent archive plus arbitrary model stem: never Verified containment.
- Same numeric code address in different modules: distinct identities.
- Packaged startup: all required helpers and optional diagnostics behavior exercised.

## Stage 2 — integrate one real, smooth UI workflow (R08)

Begin implementation against frozen interfaces; complete only after Gates A-D.

- RESEARCH-C implements actual proposal/evidence/review/import-conflict controls in
  new desktop files, not more model aliases. Test user actions and validation feedback.
- STORAGE-A, once safe persistence is complete, owns shell components around
  `DqixBrowserShellModel`: navigator, results/preview layout, inspector, state retention.
  Transfer explicit new file ownership before work; no research-store edits.
- EVIDENCE-B supplies adapters binding actual selected assets to verified evidence.
- Integrator composes controls in the main form and connects project creation/open,
  reconnect, save, research navigation, and exports. Preserve every existing category
  and supported native/preview/metadata export distinction.

Use progressive disclosure for Explore/Research; consistent search/filter/layout/
export controls; back/forward context retention; visible empty/loading/error states;
keyboard navigation, themes, resizing, long labels, and high-DPI behavior. Background
work must be cancellable/bounded and stale results must not replace current selection.

Gate E demonstration, through actual controls:

1. Start from the distributed app and a supported ROM, no development checkpoint,
   historical private package, local checkout, or network dependency.
2. Create/open a project and find a real monster-related asset.
3. Follow asset -> model/material -> cited code, retaining browsing context.
4. Author a purpose-based proposal with evidence, author, and uncertainty.
5. Save and close; reopen and review. Export/import on a second project with explicit
   conflict handling. Review history and source pins remain intact.
6. Move portable root/project, reopen offline, reconnect external sources if needed,
   and repeat preview/research/export. Existing selections remain valid.

## Stage 3 — performance, recovery, and release evidence (R04, R10)

1. Before integrating `DqixPreparationCache`, fix or replace its self-comparing key,
   discarded result hash, unsafe paths/writes, and incomplete eviction. Prefer reuse
   of existing validated preparation receipts over redundant infrastructure.
2. Measure startup, preparation, search, preview, UI heartbeat, memory, and cache size
   on documented internal/external storage. Agree numeric budgets from that baseline.
   No performance improvement claims based solely on model tests.
3. Test actual implementation outputs against contracts. Give test runners timeouts
   and concurrent stdout/stderr draining; test a noisy failure and a hung child.
4. Re-run the two existing commands above and relevant export/selection/protection
   regressions, then the real binary clean-room gate:

   ```powershell
   powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixCleanRoom.ps1 -RomPath "<supported-ROM-path>"
   ```

5. Record fresh-user and external-drive tests: NTFS/exFAT as available, non-ASCII/
   space paths, drive-letter changes, unwritable root, disconnects, low space,
   multiple ROMs, missing dependencies, corrupt caches, cancellation, interrupted
   migration, offline launch, theme/DPI/keyboard behavior, and supported exports.
6. Update acceptance matrix and release notes. State implemented vs verified vs
   deferred behavior separately; remove nonexistent migration/recovery guarantees.
   The earlier monster compilation failure is stale: its test passed during review.
7. Audit final bundles for game/private data, reference licensing, dependency closure,
   and correct user-facing portable setup instructions. Do not remove needed safety
   gates to obtain a passing result.

Gate F: completed acceptance evidence and release recommendation. Untested platform/
filesystem/manual cases remain explicit blockers or disclosed limits requiring an
approved support-scope decision, not implied passes.

## Worker reporting and final hand-back

Each worker returns owned/changed files, API/schema changes, tests actually run,
private/manual cases not run, remaining defects, and exact integrator wiring steps.
Integrator verifies merged results; worker self-reports are not acceptance evidence.

Maintain `docs/workbench/completion-status.md` with task ID, implemented status,
verification evidence, open blockers, and next owner. Keep reports free of private
paths/game data. Where the review proves stale after concurrent changes, record the
new evidence rather than blindly repeating a fix.

Final response must provide:

- Resolved R01-R10 findings and remaining issues, with relevant file locations.
- Gates A-F and original G0-G4 status, honestly distinguished.
- Exact tests/results and recorded UX/performance/clean-room evidence.
- Migration/recovery/old-release fallback instructions and any limitations.
- A clear recommendation: ready for another user test, ready for release, or blocked.

Do not stop at green standalone tests, more planning files, or compilation-only UI
models. The milestone is a safe, working, demonstrably portable research workflow.
