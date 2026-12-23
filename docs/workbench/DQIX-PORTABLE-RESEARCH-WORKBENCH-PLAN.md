# Portable research workbench implementation plan

> Historical proposed plan from 2026-10-18. It is not current release state; see
> `docs/README.md` and `docs/release/STATUS.md`.

Status: proposed execution plan, 2026-10-18. This document changes no runtime behavior.

## 1. Release outcome

A new user can run the application from an external drive, prepare a supported
ROM, browse through an organized and responsive interface, investigate asset-to-code
connections offline, and export a naming proposal. Moving or upgrading the application
must not lose research, selections, or supported exports.

Prioritize decomp contributors while keeping ordinary asset browsing approachable.
Preserve original asset identities, source bytes, palette/evidence distinctions,
protected-output rules, and existing supported export behavior.

### Included

- Self-contained portable app, settings, projects, caches, diagnostics, and outputs.
- Actionable startup/preparation failures and privacy-reviewed diagnostic export.
- Relocatable project storage, durable annotations, backups, and versioned migration.
- Read-only, revision-pinned decomp metadata; optional local checkout navigation.
- Typed asset/code relationships, naming proposals, and metadata-only collaboration.
- A verified monster/bestiary research pilot.
- A shared browsing/research shell, accessibility, and measured responsiveness.
- Incremental preparation/cache improvements that retain validation guarantees.

### Excluded

- ROM rebuilding, live emulator integration, integrated painting, or generic encoders.
- Automatic upstream renaming, commits, PR submission, or modification of checkouts.
- Exhaustive asset/function identification or new regional ROM support.
- Online collaboration service, mandatory network access, or mandatory decomp build.
- A mandatory UI-framework rewrite or all-at-once conversion to modern .NET.

Future editing receives storage/capability contracts only: immutable originals,
separate change sets and outputs, container-chain identity, and validation separate
from previews. Existing texture round-trip capabilities are not a ROM-writing claim.

## 2. Evidence and existing implementation

Inputs reviewed:

- `README.md`, `DEPENDENCIES.md`, and `dqix-release-files.json` describe the supported
  PowerShell 5.1/.NET Framework deployment and pinned Apicula dependency.
- `Start-DqixTextureViewer.ps1` defaults to LocalAppData and includes a historical
  development-checkpoint fallback. Public startup must not silently select that data.
- `DqixWorkspace.ps1` validates hash-bound receipts using absolute workspace/checkpoint
  paths. Relocation must migrate or safely re-resolve these references, not bypass checks.
- `DqixAssetLinks.cs`, `dqix-asset-links.json`, and `dqix-decomp-leads.json` are useful
  evidence inputs, not a complete per-asset, bidirectional code-reference database.
- `DqixTextureRoundTrip.cs` provides constrained copy-only edits, not ROM reinsertion.
- `DQIX-UI-CONSISTENCY-ROM-ONLY-PLAN.md` contains earlier UI requirements and some
  historical gap statements. Audit actual behavior; do not assume all gaps remain.

Decomp reference reviewed: `ZevyaDev/dqix-decomp`, branch `decomp-matching`, commit
`0b9299991f2a03717689e531c64804f909bafd98`. This is a research reference, not an
instruction to overwrite current evidence pins or certify a new snapshot wholesale.

The repository's contribution guide requires purposeful names, matching symbols,
byte-matching builds, and focused PRs. Its configuration distinguishes regions,
main ARM9, autoload modules, and overlays. Monster definitions and bestiary/zone
code provide pilot candidates. Binary equivalence and semantic confidence remain
separate. Branch docs and source names can be incomplete or provisional.

## 3. Execution rules and subagent boundaries

Use one coordinating integrator and bounded worker assignments. Independent discovery
can run together; implementation parallelism starts only after shared contracts pass.

1. Before editing, inventory `git status`, relevant tests, and current behavior.
   At plan creation `DqixAreaScenes.cs` has an existing modification; preserve and
   investigate it. Recheck status at execution time rather than assuming this list.
2. Give each worker explicit owned files, read-only dependencies, fixtures, and gates.
   Workers must not edit another worker's files or undertake broad cleanup.
3. Only the integrator edits shared entry points, startup compilation/source lists,
   release allowlists, and the main form during concurrent work. Workers supply
   integration instructions or isolated adapters for those files.
4. Use separate worktrees for concurrent implementation when practical. Define how
   changes are integrated; a worker must not reset/discard unrelated work.
5. New shared API/schema changes require a coordinator-approved contract revision.
   Consumers must not silently invent incompatible fields or enum values.
6. Each task returns changed files, behavior, test commands/results, migration impact,
   unresolved risks, and precise integration steps. Never claim unrun tests passed.
7. Keep functional changes separate from mechanical file moves. No broad relocation
   until path/build/release dependencies have been mapped and tested.

Suggested maximum: three implementation workers plus the integrator. Reduce this
when shared-file contention exceeds useful independent work.

## 4. Shared contracts: freeze before parallel implementation

The contract task produces a versioned specification plus synthetic fixtures/tests.
Names below are conceptual; final APIs are chosen during that task.

### Project and paths

- Portable root contains application versions, a mode marker/configuration, settings,
  reference indexes, projects, and diagnostics. Persistent state defaults here, not
  to LocalAppData, the registry, or a developer checkout.
- A project separates `project.json`, durable research/selections/changes, disposable
  generated data/cache, and outputs. Application upgrades never replace project data.
- Persist paths relative to an explicit portable/project root wherever possible;
  never depend on the current working directory or drive letter.
- Owned ROM copies inside projects are optional and require explicit consent.
  External ROM/checkouts may be linked; disconnected sources have a reconnect UI.
- Identity uses full ROM hashes; shortened folder names never establish identity.
  Define source identity through nested containers, member identity, subresource
  identity, and hashes. Display names are not keys.
- Missing source states distinguish readable cached browsing, unavailable previews,
  and operations requiring original bytes. Reconnection revalidates the source.
- Resolve user-chosen external sources explicitly. Reject traversal, rooted paths
  in portable-relative fields, and link/reparse escapes from managed output roots.
  Do not weaken existing protected-input or containment checks.

### Persistence and recovery

- Version every durable schema. Unknown newer schemas open read-only or fail clearly;
  they are never overwritten by an older app.
- Back up before migration; retain old-format data so the previous app remains usable.
  Downgrade means reopening the retained old project, not writing new data with old code.
- Use staged writes, flush/replace where supported, checksums/recovery records, and
  explicit recovery when interrupted. Do not promise power-loss safety on every
  removable filesystem. Test NTFS and exFAT behavior.
- Define project locking/read-only second-instance behavior, cancellation, disk-full,
  disconnect handling, and recovery without overwriting the last valid durable save.
- Deleting caches or regenerating catalogs never deletes research or edits.

### Research model

- Code reference: repository, pinned commit, region, module/overlay, address, with
  current symbol/path and optional content fingerprint as supporting references.
  Addresses are revision-bound; do not assume addresses survive upstream changes.
- Entities include assets, game contexts, code locations, structures/fields, claims,
  evidence, proposals, and review events. Asset names and code names remain distinct.
- Relationships include containment, reference, loading, texture provision, and
  observation. Each edge carries provenance and uncertainty; no substring match is
  promoted into a verified per-asset connection.
- Claim states: Hypothesis, Supported, Reviewed, Rejected, Superseded. Record author,
  reviewer, timestamps, rationale, and review history. Reviewed means locally reviewed,
  not accepted upstream. Build validation has a separate status and scope.
- Field proposals identify their parent type plus offset/bit range when established.
- Upstream changes mark references stale or suggest candidates; never silently remap
  a proposal solely by a matching name or address.
- Versioned metadata-only exchange has stable record IDs, duplicate detection,
  explicit conflict resolution, bounded parsing, and no silent overwrite.

### Services and presentation

- Browser entries expose stable identity, display label, capabilities, unavailable
  reasons, preview recipe, and relationships. Preserve native vs derived distinctions.
- Background jobs expose stage, progress/indeterminate state, cancellation, result,
  and structured failure; UI updates use dispatch and stale-result generation guards.
- Diagnostics include stage/error IDs and nested causes without serializing game bytes.
  Export is opt-in, previewable, allowlisted, and redacts personal paths by default.
- Performance budgets cover cold/warm startup, first useful results, query latency,
  preview latency, UI heartbeat, peak memory, cache growth, and external-drive I/O.
  Set numeric budgets after baseline measurement, before performance acceptance.

## 5. Proposed organization and compatibility policy

Target logical boundaries:

```text
src/Core/       project identity, persistence, jobs, capabilities
src/Formats/    readers, decoding, constrained encoding
src/Catalog/    indexing, search, relationships
src/Research/   references, claims, proposals, exchange
src/Editing/    future change-set contracts only
src/Desktop/    shell, adapters, presentation
tools/         maintenance, research, packaging
tests/         synthetic fixtures and opt-in private ROM tests
docs/          current user/developer/reference documentation
data/          reviewed redistributable rules and reference metadata
```

These are boundaries first, not permission to move every file immediately. Keep
existing build compatibility until a compiled-host spike proves parser, renderer,
WinForms/WPF, dependency, licensing, packaging, and export parity. A compiled,
self-contained host is preferred long-term but is a gated follow-up decision.
Do not describe the current PowerShell app as a dependency-free executable.

## 6. Work packages

### Wave 0: parallel discovery (no runtime edits)

**D1 — Startup and portable-storage audit**

- Inspect launchers, workspace resolution, preparation receipts, dependencies,
  compilation caches, settings, temporary writes, and release assembly.
- Reproduce controlled startup failures; the reported external Code 1 root cause is
  unknown and must not be claimed fixed without evidence.
- Deliver `docs/workbench/startup-portability-audit.md`, dependency/path graph,
  failure matrix, and migration inventory.

**D2 — Research/decomp pilot audit**

- Inspect pinned config, symbol/delink/relocation formats and local evidence inputs.
- Trace representative monster IDs through actual ROM records, archive/model/texture
  references, and code. Identify gaps, shared resources, and regional assumptions.
- Deliver `docs/workbench/research-pilot-audit.md` and a minimal reviewed pilot list.
  Fixtures committed publicly must be synthetic or approved metadata, not game data.

**D3 — UX and performance audit**

- Inventory current controls, adapters, selection state, exports, accessibility, and
  startup/preparation/search/preview costs, including process and verification costs.
- Propose Explore/Research wireframes and progressive-disclosure rules.
- Deliver `docs/workbench/ux-performance-baseline.md`, measured baseline conditions,
  recommended numeric budgets, and existing-workflow preservation checklist.

**Gate G0:** integrator reviews all three reports, resolves scope and budget decisions,
and identifies shared hot spots. An unavailable ROM/hardware test is a stated blocker,
not a fabricated result.

### Wave 1: contracts and first reliability release

**C1 — Contracts and synthetic fixtures (integrator-led)**

- Own `docs/workbench/contracts/` and `tests/workbench/contracts/`.
- Finalize section 4 into field-level schemas/APIs, path semantics, version policy,
  job/error codes, capability behavior, and fixture compatibility tests.
- Decide exact storage and lock/transaction mechanism based on current runtime.
- Assign concrete source/test files to later workers before dispatch.

**R1 — Diagnostics service (worker)**

- Own new diagnostics/redaction code and isolated diagnostics tests.
- Capture startup, compilation, dependency, preparation-child stderr/stdout, and
  runtime failures. Supply Open logs, Copy summary, and Export report UI components.
- Redact paths/usernames and exclude ROM bytes, extracted text, images, environment
  secrets, and arbitrary attachments. Keep detailed local logs distinct from exports.
- Test failure before UI initialization; provide a minimal launcher fallback message
  and log path if the normal error dialog itself cannot load.
- Integrator alone wires `.cmd`, `.vbs`, and startup entry points.

**Gate G1:** frozen contracts and synthetic diagnostics tests pass; a controlled Code 1
shows an actionable stage/cause and usable diagnostic location. Publish a focused
reliability release if warranted; do not wait for the redesigned UI.

### Wave 2: parallel foundations

**P1 — Portable projects and migration**

- Own project/path/persistence helpers and relocation/migration tests.
- Implement portable-root selection, project creation, relative paths, source
  reconnection, writability/space checks, lock handling, backup, recovery, and migration.
- Enumerate embedded absolute paths in prepared data; safely migrate/rebuild affected
  records and refresh dependent hashes instead of disabling integrity verification.
- Retain legacy read/import support; require explicit consent before copying or
  migrating existing LocalAppData/development projects. Never modify those implicitly.
- Integrator wires `DqixWorkspace.ps1` and launcher defaults using the new service.

**I1 — Offline decomp reference importer**

- Own reference parser/index modules, provenance manifests, and synthetic parser tests.
- Import pinned region/module configuration, symbols, source ranges and useful
  relocation references. Label unresolved or ambiguous targets explicitly.
- Generate a small redistributable reference index with provenance, format version,
  source license review/notices, and committed generation recipe. Do not bundle
  source code or large copied datasets before redistribution rights are reviewed.
- Run normal browsing with no checkout/network. Use immutable GitHub links and
  optionally validate a configured checkout/commit before local navigation.
- Updating references is explicit and preserves the previous snapshot and research.
  Never execute build scripts or commands supplied by imported metadata.

**A1 — Research persistence and exchange**

- Own claim/proposal/review persistence and Markdown/JSON import/export tests.
- Implement authorship/history, separate semantic/build statuses, duplicate handling,
  conflict UI models, import preview, and stale-reference states.
- No game images or bytes in default research exports. Validate untrusted packages
  with size/depth limits, schema checks, safe links, and path containment.
- Reserve future change-set schema without claiming editing functionality.

**Gate G2:** P1/I1/A1 pass contract and integration tests. A synthetic project moves
to another root, opens offline, reconnects a source, and retains proposals/reviews.
Crash/disk-full/second-instance tests preserve the last valid durable state.

### Wave 3: relationships and UI, in parallel on frozen foundations

**L1 — Verified monster/bestiary relationship provider**

- Own a new pilot provider and relationship tests; existing resource parsers are
  read-only dependencies unless separately assigned after investigation.
- Link actual source-bound monster records/resources to code references and game
  contexts. Handle shared textures, nested containers, and missing evidence.
- Emit evidence-backed edges, not generic loader-to-every-asset assertions.
- Keep private source hashes out of public test artifacts where inappropriate.
- Demonstrate unresolved data honestly; do not infer semantic field names from layout
  or visual similarity alone.

**U1 — Shared browsing shell (integrator owns main-form wiring)**

- Worker owns new navigator/result/inspector components and adapter tests.
- Left: asset types, contexts, collections, research queues. Center: results/preview.
  Right: identity, relationships, code references, evidence, notes/proposals.
- Explore defaults to approachable details; Research exposes technical information.
- Keep search/filter/layout/export controls consistent, preserve state and selections,
  and retain existing native/preview/metadata export distinctions.
- Support loading/empty/error/unavailable states, keyboard focus, accessible names,
  high DPI, long labels, themes, and predictable resizing.
- Pause inactive previews and reject stale background results.
- Reuse proven previews and adapters; do not rewrite format/rendering engines.

**U2 — Research workflow components**

- Own proposal editor, relationship navigation, evidence/review views, import conflict
  dialog, and isolated UI-model tests. Do not edit U1 components or main form.
- Complete select asset -> inspect references -> propose name -> review -> export.
- Show source pin, uncertainty, stale references, and upstream-acceptance distinction.
- Navigation supports back/forward and preserves prior query/selection/preview context.

**Gate G3:** end-to-end pilot works from a fresh public bundle and supported ROM,
without historical private packages or a local decomp checkout. A second person can
import/review the report. Audit all existing categories for regression even if the
pilot covers only monsters. Optional unavailable content remains clearly unavailable.

### Wave 4: performance, organization, and release hardening

**F1 — Measured incremental preparation and caching**

- Own isolated indexing/cache/job improvements assigned after profiling; integrator
  wires preparation pipeline entry points. Coordinate any shared rendering changes.
- Provide fast metadata discovery and visible partial availability where safe.
  A partial result is not a validated complete checkpoint.
- Stage expensive decoding, prioritize visible results, bound concurrency/prefetch,
  deduplicate conversions, cancel obsolete work, and bound cache memory/disk use.
- Cache keys include source/context/dependency/tool versions. Reuse validated stage
  receipts; corruption and dependency changes trigger the correct rebuild.
- Do not skip integrity checks to hit a speed target. Test external-drive throughput,
  unplugging, reconnect, and recovery as well as internal SSD warm-cache behavior.

**O1 — Mechanical organization and optional compiled-host spike**

- Move only isolated, proven modules in small reviewable batches. Integrator updates
  all source lists, hashes, script-root references, tests, and release allowlists.
- Keep old entry points through thin compatibility wrappers where appropriate.
- Run a time-boxed compiled-host feasibility spike separately. Adopt only with
  explicit parity evidence and an approved migration decision; otherwise defer.

**Q1 — Independent release and regression verification**

- Own acceptance matrix, new synthetic portability/research tests, and documentation.
  Integrator owns final release-script changes and package generation.
- Verify actual packaged launchers on clean supported Windows environments with
  no developer folders, Python, SDK, global converter, checkout, or network.
- Exercise supported NTFS/exFAT external-drive cases, spaces/non-ASCII paths, drive
  letter changes, read-only folders, low disk, missing dependency, corrupt cache,
  cancellation, interrupted migration, multiple ROMs, and disconnected sources.
- Run existing public readiness, release safety, protected-input, preparation,
  selection, native/preview export, timing, and clean-room gates as applicable.
- Verify no game data/private receipts/test outputs enter release bundles.
- Validate theme/high-DPI/keyboard behavior and the numeric G0 performance budgets.

**Gate G4:** release acceptance matrix passes with recorded evidence; any hardware,
ROM, OS, or filesystem cases not tested are explicitly disclosed and cannot be
claimed supported without an agreed scope change.

## 7. Dependency graph and integration ownership

```text
D1 + D2 + D3 -> G0 -> C1 + R1 -> G1
G1 -> P1 || I1 || A1 -> G2
G2 -> L1 || U1 || U2 -> G3
G3 -> F1 -> O1 integration -> Q1 final verification -> G4
```

Q1 can author tests early; final verification runs on the integrated release.
O1's compiled-host spike can run independently after G2 if it does not touch the
release path. Mechanical moves must not overlap feature edits to the same files.

Integrator-exclusive hot spots unless ownership is explicitly transferred:

- `Open-DqixTextureViewer.cmd`, `Open-DqixTextureViewer.vbs`.
- `Start-DqixTextureViewer.ps1`, `Initialize-DqixViewerStartup.ps1`.
- `DqixWorkspace.ps1`, preparation orchestration entry points.
- `DqixTextureViewer.cs` main-form composition and shared startup fingerprints.
- `Build-DqixRelease.ps1`, `dqix-release-files.json`, dependency verification.
- Existing files with unrelated in-progress user changes.

## 8. Worker assignment template

```text
Task ID and outcome:
Required context: this plan + frozen contracts + relevant audit report
Owned files (explicit paths):
Read-only dependencies / forbidden edits:
Inputs and public synthetic fixtures:
Required behavior and failure states:
Acceptance tests and commands:
Compatibility / migration / security constraints:
Integration handoff (no edits to shared entry points):
Return: changed files, tests actually run, limitations, and integration instructions
Stop and ask coordinator when: contract changes, ownership overlap, new dependency,
  data migration ambiguity, private-data publication risk, or protected-input impact
```

## 9. Upstream questions and non-blocking defaults

Ask decomp leaders about naming-only contributions, naming/address-suffix conventions,
preferred evidence/report format, authoritative branch, coordination, regional build
expectations, and research-artifact sharing. Confirm the pilot's usefulness.

Until answered: local proposals only; purpose-based suggestions; immutable source
citations; Markdown + versioned JSON; no code edits or upstream submission; preserve
regional scope and do not claim maintainer acceptance. These defaults allow work on
storage, diagnostics, UI, and local research without blocking on upstream discussion.

## 10. Final definition of done

- A fresh packaged app runs with all persistent state in its portable root by default;
  normal operation needs no network or decomp checkout. Platform prerequisites are
  documented honestly; packaging does not imply a new cross-platform support claim.
- A controlled startup/preparation failure gives an actionable report even when
  normal UI initialization fails. The unknown historical Code 1 is not falsely diagnosed.
- Projects survive relocation, cache rebuild, upgrade, and interrupted durable saves;
  old-release fallback uses preserved compatible data.
- A fresh-ROM user completes the verified asset-to-code pilot, authors a proposal,
  exports/imports it, and reviews conflicts without shipping game assets.
- Existing supported exports, source integrity, selections, timing distinctions,
  palette/evidence boundaries, and optional-section behavior do not regress.
- The UI meets the G0 usability/performance acceptance criteria, with measured results
  and manual keyboard/high-DPI checks, not just screenshots or synthetic unit tests.
- Release notes describe migration, backup/recovery, portable operation, known limits,
  and deferred editor work. All gates and remaining limitations are recorded.
