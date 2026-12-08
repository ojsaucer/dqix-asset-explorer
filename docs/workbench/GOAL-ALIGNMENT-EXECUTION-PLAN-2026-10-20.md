# Goal-alignment execution plan

Date: 2026-10-20. Status: ready for assignment; **not execution or release approval**.
Scope: turn the current portable research workbench into a better evidenced,
relocatable, usable release candidate. Continue existing work; do not restart it.

## 1. Authority, outcome, and completion

This document specifies future execution. Creating it does not authorize a ROM
preparation, clean-room run, publication, or destructive action. When assigned this
plan, the integrator executes all authorized stages below, not just the first green
test. The earlier safety rules remain in force.

The outcome is one identified candidate bundle that:

1. Supports a fresh-ROM-backed naming investigation without a developer checkpoint,
   local decomp checkout, private evidence package, or network dependency.
2. Preserves research, selections, source identity, and supported exports after
   relocation when the old location cannot be accessed.
3. Makes the demonstrated asset/evidence/citation/proposal workflow discoverable
   through actual controls, without presenting guesses as verified relationships.
4. Has consistent setup instructions, measured performance, and explicit limits.
5. Has independent technical review and recorded acceptance results.

Use exactly these task statuses: Pending, Running, Implemented, Verified, Blocked.
Implemented is not Verified. A gate passes only with its listed evidence.
The plan is **Complete** only when every mandatory gate passes. A blocked human,
hardware, permission, or correctness gate is never converted into a pass, deferment,
or narrower support claim merely to finish. If execution cannot continue, deliver a
single Blocked handback identifying the missing dependency and resumable state;
do not call that completion. Workers do not ask the owner questions.

## 2. Binding product decisions (no worker preference questions)

- Windows PowerShell 5.1 / current .NET Framework; no new dependency or UI framework.
- Flat bundles default to `DQIX_DATA`; retain existing marked app/data layout and
  explicit workspace overrides. No silent adoption of historical private data.
- Offline normal use. Keep the reviewed `e40c44b` pin; do not update upstream data,
  expand reference coverage, infer semantic names, or alter research schemas.
- Original asset identities and bytes are immutable. Source/native/derived/unknown
  distinctions, full-hash checks, protected outputs, and separate baskets survive.
- Fonts/Battle UI/Symbols remain optional for this milestone. Show why unavailable;
  do not ship private packages or claim completion of their ROM-backed producers.
- No ROM rebuilding, painting UI, automatic upstream actions, full-game coverage,
  compiled-host spike, broad file moves, or persistent external-source schema work.
- Existing session-only external reconnect remains explicitly labelled. Persistent
  external reconnect and optional producers are named follow-ups, not hidden passes.
- Use the existing USA reference ROM only. Verify its full hash against recorded
  acceptance before use; never print private input paths in committed evidence.
- No changes to user display settings, network adapters, user processes, mounted
  devices, or original project/source directories to make tests possible.

## 3. Coordinator and worker protocol

One integrator, at most three active workers. Use separate worktrees for code work
where practical; explicitly transfer approved commits/diffs into the main tree.
Never reset/discard other work. At initial inspection the only untracked item was
`DebugCleanRoom.ps1`; inventory again and preserve whatever exists at execution.

Integrator exclusively owns:

- `DqixTextureViewer.cs`, `Start-DqixTextureViewer.ps1`,
  `Initialize-DqixViewerStartup.ps1`, `Initialize-DqixSymbolsHelpers.ps1`.
- `Open-DqixTextureViewer.cmd/.vbs`, `Invoke-DqixRomPreparation.ps1`,
  `Prepare-DqixWorkspace.ps1`, `New-DqixRomCheckpoint.ps1`.
- `Build-DqixRelease.ps1`, `dqix-release-files.json`, `CompileAll2.ps1`,
  `Test-DqixWorkbenchAcceptance.ps1`, `Test-DqixCleanRoom.ps1`.
- Final merging, shared-contract decisions, acceptance/status/release documentation,
  candidate builds, and any approved long ROM operation.

Workers may edit only their task's owned files. Dependencies and shared files are
read-only. Request ownership changes from the integrator, not the owner. Integrator
resolves by giving one worker exclusive ownership after the other has handed back;
never permit concurrent edits to the same file. New helper files must use the task
prefix below and require explicit integrator registration before use.

Every worker returns a report at `docs/workbench/execution-2026-10-20/<TASK>.md`:

1. Base commit, changed files, behavior, exact integration patch/instructions.
2. Commands actually run, exit codes, assertions and retained local evidence paths.
3. Negative cases, identity/persistence/security impact, and unresolved failures.
4. Acceptance criteria individually marked Pass/Fail/Not run with evidence.

No auto-committing generated data. Public tests are synthetic; private results stay
outside Git. Review reports for paths/game data before committing. Tests use unique
task-owned temporary directories under `%LOCALAPPDATA%\Temp\opencode`; preserve
failure evidence. A worker may close only its own windows/processes. Do not run
preparation, use `-Force`, delete runs, or retry a long operation on its own authority.

### Predefined exception handling

| Situation | Required action |
| --- | --- |
| Source differs from a historical finding | Inspect current behavior, retain a regression test, report Already implemented with evidence; do not repeat a stale fix. |
| New dependency/schema/identity redesign seems necessary | Stop that change; supply the smallest reproducer and alternatives to integrator. Integrator must retain current contracts or mark gate Blocked. |
| Test fails | Capture primary exception/stdout/stderr; diagnose and fix within ownership. Retry once after a specific change, not blindly. |
| Intermittent failure | Preserve both outcomes, add bounded diagnostic coverage; do not remove assertions or label fixed without cause/evidence. |
| Missing ROM, human reviewer, genuine DPI environment, or device | Continue independent work; record the specific acceptance row Blocked. Never fabricate its substitute. |
| Missing approval for preparation/clean-room | Reuse existing data for development only; mark fresh-candidate gate Blocked. Do not solicit owner questions from workers. |
| Performance misses a target | Profile once, implement bounded safe fixes, remeasure. Do not relax budgets or skip validation. |
| Scope cannot be completed safely | Integrator records Blocked with exact resume instructions; no substitute abstraction or completion claim. |

## 4. Schedule and dependency graph

```text
I0 inventory + contract checkpoint
  -> parallel: P1 portable maps/repair | R1 fresh workflow harness | U1 UX audit/harness
  -> I1 integrate P1 and R1; portable synthetic gate
  -> parallel: U2 research UX | F1 measurement harness | Q1 independent portability review
  -> I2 integrate UX + measurement wiring; full synthetic/regression gate
  -> I3 freeze candidate and approved clean-room preparation (one run)
  -> parallel on that candidate: R2 fresh research | Q2 relocate/reopen | F2 measurements
  -> I4 resolve candidate failures, manual/human acceptance, documentation
  -> I5 final candidate audit and completion decision
```

Parallelism is for disjoint work, not independent interpretations of contracts.
U2 edits only research components while F1 edits measurement tooling and Q1 is
read-only. Integrator handles main-form changes serially. R2/Q2/F2 use separate
copies/projects and isolated cache/output roots; never compete for a project lease.

## 5. I0 — integrator preflight and contract checkpoint

Before dispatch:

1. Record `git status --short`, HEAD, existing changes and available storage. Read
   `CREDIT-SAVER-HANDOFF.md`, original product plan, completion status and this plan.
   Ignore historical model/pricing instructions as authority to choose a model;
   use the current session configuration, never spawn paid workers implicitly.
2. Identify the existing R3 fresh prepared workspace from the recorded acceptance;
   read-only validate its pointer/checkpoint hashes. Do not reconstruct it by guessing
   paths or start another preparation. Locate the reference ROM without copying it.
3. Record available filesystem/device/DPI facilities and whether an actual independent
   human review can be performed. Do not mount a volume or change the owner's settings.
4. Create `execution-2026-10-20/status.md` with task/gate, owner, base SHA, status,
   evidence, next dependency. Record permission for long operations separately as
   Granted/Not granted; absent explicit approval means Not granted.
5. Freeze a narrow map path contract: **new public map rows store `SourcePath`
   relative to the prepared data workspace**. Reader receives an explicit data root,
   resolves once, rejects traversal/rooted relative fields/reparse escapes, then
   validates SHA256 before use. Source labels and OriginalId do not change. Legacy
   absolute rows remain readable only under existing validated workspace containment;
   relocation is explicit, plan-first, backed up and hash-preserving.
6. P1 inventories dependent manifest/receipt hashes before changing anything. The
   integrator approves its ordered rewrite/validation protocol in the status file
   before P1 implements legacy repair. No global string replacement or blanket
   acceptance of a new hash. Do not introduce a new durable schema version here.

**Gate A:** ownership, inputs, path contract and hash-dependency inventory recorded;
no existing work lost. Missing long-run permission does not block synthetic work.

## 6. Wave 1 assignments

### P1 — relocatable map producer and explicit repair

Owned: `Export-DqixMapSources.ps1`, `Repair-DqixPreparedWorkspace.ps1`,
`DqixWorkspace.ps1`, `Test-DqixMapSources.ps1`, `Test-DqixWorkspaceRelocation.ps1`;
new `Test-DqixPortableMapRelocation.ps1` if isolation makes it necessary.

1. Implement I0's path contract using existing safety helpers. Update producer callers
   through integrator-supplied wiring if a data-root argument is needed.
2. Identify every map reader, checkpoint reference and receipt affected. Give the
   integrator precise reader/caller patches; do not edit its shared files.
3. Extend explicit repair for legacy map indexes: plan lists every changed file and
   dependent hash; validate old bytes and proposed source hashes first; retain backups;
   stage changes; update only approved dependencies; revalidate; roll back on failure.
   If the existing transaction cannot safely cover the set, refuse that legacy case
   without mutation and report Blocked; never partially repair it.
4. New relative rows need no CSV rewrite after a move. Preserve all 268 source rows,
   source identities and hashes; keep zero native admissions/palette guesses.
5. Tests: fresh relative rows; two distinct roots; old source absent; spaces/non-ASCII;
   traversal/rooted/reparse escape; missing/tampered OBG; bad original manifest hash;
   plan-only writes nothing; interrupted/denied repair retains last valid state;
   repeated apply is safe; legacy unmoved data still works. Exercise actual reader
   and launcher validation, not only a path helper.

Run targeted map/relocation tests. Hand back the dependency protocol and reader wiring.

### R1 — candidate-specific research acceptance harness

Owned: `Test-DqixMonsterNamingWorkflow.ps1`; new
`Test-DqixFreshPackageResearch.ps1`; no production research code in this task.

1. Parameterize app directory, checkpoint, portable project root and output root so
   the harness compiles/runs **packaged files**, not repository production files.
   Fail if runtime dependencies fall back to the checkout/private checkpoint.
2. Build one control-driven path: open fresh prepared catalog -> Investigate ID 2 ->
   select exact observed texture -> explicit pinned citation -> purpose-based local
   hypothesis -> save/close -> reopen -> local review -> export -> second project
   import -> deliberate same-ID semantic conflict -> explicit resolution -> reopen.
3. Assert authorship, review links, source pin, source identity, uncertainty, selection
   persistence and byte-unchanged originals. Clear labels distinguish automated local
   review from independent human acceptance. No fabricated Verified edge.
4. Add cancellation/unavailable states and tampered-source refusal with no durable
   mutation. Never change source bytes outside a disposable fixture/copy.
5. Capture candidate file hashes, environment, checkpoint identity, exact actions,
   primary failure and outputs. No fresh preparation inside this harness.

Use existing R3 data for harness development, clearly label it development evidence.
Final verification must wait for I3's exact candidate preparation.

### U1 — bounded UX audit and regression harness

Owned: `Test-DqixViewerShellBinding.ps1`, `Test-DqixNavigation.ps1`,
`Test-DqixDarkMode.ps1`; new `Test-DqixResearchNavigationAcceptance.ps1`.
Production UI is read-only in this task.

1. Inspect actual controls for the ID 2 workflow. List at most six concrete friction
   defects, ranked by preventing discovery, understanding, navigation or recovery.
2. Specify and test expected behavior: selected asset visibly identified; investigation
   action reachable; observed resources and pinned citations separated from proposals;
   relationship/source navigation retains prior query, section, selection and preview;
   unavailable/error reasons actionable; technical details do not overwhelm Explore.
3. Extend tests around existing DPI nav sizing, mnemonic collisions, theme propagation,
   resize/occlusion/repaint, rapid tab changes, and the recorded preview/library artifact.
   Font scaling is a simulation, never genuine Windows DPI acceptance.
4. Supply exact main-form changes to integrator. Do not invent relationships to fill
   empty panes; show explicit absence. Preserve test assertions and primary exceptions.

**I1 / Gate B:** integrator independently inspects diffs, wires P1/R1 dependencies,
runs targeted map/relocation/research/selection tests, and proves a synthetic moved
workspace opens with maps using an inaccessible original root. U1 hands back a fixed
UX punch list for U2. No fresh preparation yet.

## 7. Wave 2 assignments

### U2 — implement the research usability slice

Owned: `DqixResearchPanel.cs`, `DqixResearchWindow.cs`, `DqixBrowserShellModel.cs`,
`Test-DqixResearchWindow.ps1`, `Test-DqixBrowserShellModel.ps1`.
Other research persistence/workflow/session classes are read-only dependencies.

Implement U1's approved punch list with existing controls/adapters. Required minimum:
visible selected identity and project/save state; discoverable investigation entry;
evidence/citation/proposal distinction; retain navigation context; explicit empty and
failure states; keyboard reachable actions and accessible names. Integrator wires
main-form hooks. No new research schema, automatic citations, auto-review, guessed
relationships, full navigator rewrite, or expanded identification coverage.

Shared shell Query currently has two writers (main search and proposal filter).
Keep their distinct visible purposes explicit; do not silently synchronize unlike
queries or lose the browsing query on returning from Research. Fix via existing
state/navigation facilities, with an actual-control regression.

### F1 — portable, cohort-aware performance harness

Owned: `Measure-DqixNavigation.ps1`; new `Measure-DqixCandidatePerformance.ps1`.
Production caching/startup remains integrator-owned or read-only.

1. Remove harness dependence on the historical checkpoint and hardcoded 113,340 count.
   Accept explicit candidate/checkpoint/cache/output arguments. Record measured
   cohort, source/dependency fingerprints, storage, warm/cold conditions and samples.
2. Measure launcher-to-first-useful-results, warm search, native/map preview, first
   model availability, UI heartbeat delay, peak working set and cache bytes. Separate
   initialization, model indexing and time-to-visible-window. Report three warm samples
   and one cold **application-cache** sample; do not claim OS disk-cache coldness.
3. Initial milestone budgets on the available internal NTFS machine: warm first useful
   results <=30s; cold app-cache <=60s; warm search <=500ms; native/map preview <=250ms;
   first model availability <=180s; warm peak <=1GiB; steady browsing heartbeat p95
   <=200ms and maximum <=1s. Cache must show no monotonic growth over three identical
   warm cycles without new inputs. These are ceilings, not claims of excellent UX.
4. Export individual samples and maximums, not averages that hide misses. Include any
   GUI-test interference. External-device numbers are separate; do not infer them.
5. Give integrator a ranked cost report if budgets fail. Only bounded existing-path
   optimizations are in scope; new caching architecture is not authorized.

### Q1 — independent safety review

Read-only production review. Owned report only: `execution-2026-10-20/Q1.md`.
Reviewer must not be P1/R1 author and must not approve its own implementation.

Inspect portable path containment, legacy compatibility, staged map/receipt updates,
rollback/concurrent writes, source hash checks, packaged-file enforcement, adversarial
tests and UI evidence labels. Run targeted negative probes on synthetic task-owned
fixtures. Check proof is source-bound rather than a caller-supplied flag. Findings
return to original owner/integrator; repeat review only on changed relevant paths.

**I2 / Gate C:** integrate U2/F1; resolve Q1 correctness findings; register new synthetic
tests (private tests remain opt-in); compile; run `Test-DqixWorkbenchAcceptance.ps1`,
`Test-DqixPublicReadiness.ps1`, `Test-DqixReleaseSafety.ps1`, and affected saved-selection,
preview/export/timing/protected-input regressions. Execute PowerShell UI tests with
`-NoProfile -STA -ExecutionPolicy Bypass`. Record exact commands/results. No failed
assertion may be removed to obtain green. Run full suites once at this milestone,
not after every edit.

## 8. I3 — freeze candidate and obtain fresh preparation evidence

Integrator only. Mandatory gate; requires the separate explicit approval preserved
by the existing handoff. Never infer it from assignment to write this plan.

1. Record source SHA and file hashes including approved uncommitted changes, dependency
   hashes, unique run root and disk requirements. Do not package unrelated changes.
2. Build the candidate through the existing clean-room gate with the explicit ROM and
   unique workspace: `Test-DqixCleanRoom.ps1 -RomPath <reference> -Workspace <fresh-run>`.
   Use the existing 120-minute child bound; drain logs concurrently. Quiet logs are
   not evidence of a stall. No duplicate run, `-Force`, or killing another process.
3. The clean-room bundle is the canonical candidate. Hash it and produce its archive
   without including prepared data. Use that bundle's resulting checkpoint for R2/Q2/F2.
   Do not build a subtly different second candidate and reuse the first one's label.
4. Also prove flat-bundle default `DQIX_DATA` discovery without another extraction:
   copy the fresh generated workspace into a task-owned clean candidate extraction,
   explicitly repair/validate relocation, launch without explicit checkpoint, and
   label this honestly as relocated fresh data, not a second first-run preparation.
5. Preserve stdout/stderr, actual launcher result, preparation receipt and stage timings.
   Verify nonempty catalog, 268 hash-bound maps, sprites, lazy Models and explicit
   optional sections. Do not require private/full-library parity.

**Gate D:** real clean-room harness passes for the frozen candidate; separate default
discovery passes; no checkout/private-package/network dependency in ordinary runtime.
If production code changes afterward, this candidate loses acceptance applicability:
rerun affected gates, then any necessary fresh preparation only with approval. Never
claim earlier results certify later bytes.

## 9. Wave 3 — acceptance on identical candidate bytes

### R2 — fresh candidate research and review packet

R1 worker runs its completed harness against I3's candidate/fresh checkpoint, not the
historical checkpoint. Build a metadata-only packet with the existing builder. Test
its checksums, redactions, import and conflict path. Verify a recipient can open the
packaged standalone research window without prepared game data; fix packaging/index
path wiring through integrator if needed. Update reviewer instructions to the actual
tested entry point. No source checkout required to read or check citations.

### Q2 — relocate with original unavailable

Independent Q1 reviewer, no implementation ownership. Use a disposable complete copy
of candidate/data/projects. Record byte/record inventories before and after. Move that
copy to a second spaces/non-ASCII root, then make the **test-owned original copy**
unavailable (rename only that copy; never original R3/user inputs). Reopen offline,
apply only explicit repair where needed, and verify:

- Textures, Sprites, Maps, first model preview and optional-section statuses.
- Research proposals/review history/citations and saved selections survive.
- Existing native and preview exports retain their distinct guarantees.
- Tampered/missing source fails closed; recovery/repair does not alter source bytes.
- No stale reference succeeds by accidentally reading the old copy.

Also execute a different drive-letter NTFS move and exFAT device case **only if such
test-owned facilities are already available**. Otherwise record those rows Not tested;
the milestone is an internal-NTFS relocation candidate, not externally certified.
This explicit milestone limit does not close original external-drive G4 acceptance.

### F2 — measure the candidate

F1 worker runs the four startup samples and three warm navigation/cache cycles on an
isolated candidate copy. Apply F1 budgets without changing them. Integrator fixes
bounded misses, then repeats affected measurements. Report external media unavailable
when applicable; disclose storage conditions in user-facing performance guidance.

**Gate E:** R2 real chain/import/conflict/reopen, Q2 old-root-unavailable NTFS move and
F2 numeric budgets all pass on the frozen candidate or a revalidated successor.

## 10. I4 — independent human/visual acceptance and truthful documentation

1. A second agent performs independent technical evidence review and returns defects;
   this is **not** a human second-person review. Do not count it twice.
2. A genuine second human reviews the metadata-only packet using its packaged entry
   point and records identity/date, records reviewed, uncertainty, findings and outcome.
   No owner questions from workers: if no human is available, this gate is Blocked and
   the integrator supplies a ready-to-run packet/instructions. Do not invent authorship.
3. Verify the existing theme/DPI/keyboard fixes in genuine 100/150/200% test environments
   where available, without changing owner settings. Recheck focus, Alt collisions,
   resize, long labels, theme propagation and the preview/library repaint artifact.
   Agent-controlled GUI actions/screenshots remain agent verification, not a human
   usability session. Preserve that label. A human confirms the workflow is usable.
4. For the render artifact, execute the existing investigation matrix plus resize,
   occlusion/restore and rapid preview/grid changes. If reproduced, fix and regress.
   If not reproduced, retain the reported issue as Open/not reproduced; do not declare
   it fixed. It is a disclosed known issue only if it does not obscure required actions
   in the candidate acceptance run; otherwise Gate E/visual acceptance fails.
5. Integrator updates `README.md`, `docs/workbench/release-notes-draft.md`,
   `completion-status.md`, `acceptance-matrix.md`, `CREDIT-SAVER-HANDOFF.md`,
   `manual-verification-checklist.md`, and reviewer instructions together:
   - Actual `DQIX_DATA` default/overrides, safe relocation/backup/recovery instructions.
   - Honest measured startup/preparation/model indexing times, no unqualified “fast”.
   - Optional Fonts/Battle UI/Symbols and their still-unfinished ROM-only producers.
   - Source/derived evidence limits, local review vs upstream acceptance.
   - Exact clean-room result; remove stale blanket “hangs/not run” statements without
     deleting historical incident records; correct obsolete counts and capability claims.
   - Actual marked portable layout versus conceptual future directory structure.
   - NTFS verified versus untested exFAT/removable-drive/power-loss cases.
6. Do not silently close original G0–G4/A–F. Map this milestone's evidence to each,
   leaving original broader acceptance open where external/manual coverage is absent.

**Gate F:** genuine human review/usability evidence exists, required real DPI cases
are recorded, known defects honestly dispositioned, and documentation agrees with
source and candidate evidence. Missing facilities remain blockers to this gate, not
requests for the owner to make implementation decisions.

## 11. I5 — final verification and stop rule

Integrator verifies the exact final candidate manifest and dependency closure, no
ROM/extracted assets/private receipts/logs/test artifacts in bundle, no changed input
bytes, all mandatory Gate A–F results and all worker findings resolved or explicitly
allowed by the known-issue rule above. Documentation-only edits do not require ROM
preparation, but any shipped runtime bytes must match the acceptance evidence.

Write `docs/workbench/execution-2026-10-20/final-report.md` containing:

- Source/candidate identity and package hashes; changed-file summary.
- Each task and Gate A–F with evidence, exact commands and exit results.
- Fresh research, independent review, relocation, UX and performance outcomes.
- Safe upgrade/rollback instructions; remaining original-product limitations.
- Recommendation: Complete / ready for targeted user testing / Blocked. Complete
  requires every mandatory gate here; it does not mean every original product goal,
  new filesystem or optional asset producer is certified.

Do not finish after code, compilation, synthetic green, package enumeration or one
screenshot. Do not publish a release, submit upstream work, or clean retained runs.
Stop only after the final audit is Complete, or with the explicit Blocked handback
required by section 1 when an external dependency makes completion impossible.
