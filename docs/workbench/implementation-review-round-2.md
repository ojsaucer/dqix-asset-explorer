# Workbench implementation review — round 2

Date: 2026-10-18. Review only; no runtime implementation changed.

## Verdict

Changes improve several standalone components, but do not complete the hand-off.
Blocked for release and not ready for a meaningful new-user research-workflow test.
`completion-status.md` generally acknowledges this; do not interpret its module
test results as completed product gates.

## Verification performed

- `Test-DqixWorkbenchAcceptance.ps1`: all **16** scripts passed (status doc says 15).
- `Test-DqixPublicReadiness.ps1`: all **17** existing ROM-free suites passed.
- Ran the actual `Open-DqixResearchWindow.ps1` in a fresh PowerShell 5.1 STA process:
  exit 1, `Cannot find type [DqixResearchWindow]`.
- Exercised actual panel handlers in an isolated compiled STA process, without
  opening modal dialogs or exporting files.
- Probed restore/import/identity behavior using synthetic data in an isolated scratch
  directory. No user project was restored, deleted, or altered.
- Compared new parser code with exact upstream `symbols.txt` and `delinks.txt` at
  `ZevyaDev/dqix-decomp@0b9299991f2a03717689e531c64804f909bafd98`.
- Did not run the real-ROM clean-room gate, manual DPI/accessibility checks, or
  external-drive tests. The other agent reports clean-room hangs; not independently
  diagnosed or resolved by this review.

## Confirmed improvements

- Release allowlist includes the previously missing startup helpers and PS wrappers.
  Existing release safety tests now verify 81 files. The old seven-file omission is
  resolved, although actual packaged initialization is still not tested.
- Quoted project display names are escaped rather than producing malformed JSON.
- Locking now uses exclusive creation and rejects a known live PID instead of
  swallowing its own lock error. Current concurrency test passes; it tests a second
  acquisition after a delay, not a simultaneous creation/stale-recovery race.
- Cache-key validation no longer overwrites the stored key before comparison.
- Proposal conflict comparison now includes bit ranges.
- Default containment classification is Hypothesis unless `SourceVerified` is true.
  This prevents the original unconditional Verified result, but does not validate proof.
- Real WinForms panel/window classes exist, though the delivered controls and launch
  path are not a functional research workflow.

## Findings

### F01 — High: restore still accepts invalid data and destroys the target (R03)

Location: `DqixPortableProject.cs:128-163`, especially 147-157.

Staging the copy does not make restore safe. Validation only searches for the text
`"schemaVersion"`; it neither parses JSON nor enforces supported versions, and a
backup without project.json is accepted. The target is recursively deleted before
the final directory move, with no retained old-target recovery path.

Confirmed using an isolated target with a research sentinel and a backup containing
`{"schemaVersion":999, NOT VALID JSON`: restore succeeded and the sentinel disappeared.
No genuine user data was involved. CopyDirectory also follows directory recursion
without enforcing the proposed reparse-point boundary.

Required: validate the complete backup/project and schema, stage and verify it,
retain/rename the previous target for rollback, and recover failures between directory
operations. Fault tests must exercise the actual operation, not just path existence.

### F02 — High: research launcher fails in a fresh process (R01/R08)

Location: `Open-DqixResearchWindow.ps1:10-18`;
`Test-DqixResearchWindow.ps1:9-17`.

The launcher dot-sources stores/shell helpers but never compiles the window, panel,
or workflow classes. Its `New-Object DqixResearchWindow` fails with exit 1. The passing
test explicitly compiles all six files itself, so it does not exercise that launcher.

Required: one authoritative loading/compilation path shared by the app, launcher,
and tests, exercised in a fresh process from the packaged output. Missing-dependency
cases must yield actionable diagnostics.

### F03 — High: proposal UI invents code provenance and loses review linkage (R07/R08)

Location: `DqixResearchPanel.cs:111-158`;
`DqixResearchWorkflow.cs:243-301`.

OnPropose creates a pin for hard-coded commit/USA/arm9/address `0x02000000` rather
than a selected, evidenced code reference. A user can propose a name with no asset
selected at all. Handler probes confirmed an empty AssetId and that generated address.
OnReview uses literal author `reviewer`; it stores the event only in editor state,
not the research store, and its recordId is the empty/unrelated AssetId.

Export uses fixed `proposal:ui` and a shared system-temp destination; a second export
hits duplicate-ID handling, and the destination can overwrite another project's
files. Import and conflict buttons only display instructions to use APIs/PowerShell.
The result grid has no data or selection binding; search updates only a string.

Required: bind real selected source identities and references; block incomplete
actions; use unique persistent proposal IDs and real author/reviewer inputs; persist
linked review records; use user-chosen/project-scoped exports and working import/
conflict controls. No placeholder provenance may enter a real report.

### F04 — High: parsers do not parse actual upstream formats (R06)

Location: `DqixDecompReference.cs:285-365`;
`Test-DqixDecompUpstreamFormats.ps1:15-29`.

An actual symbol line is:

```text
func_ov014_02184700 kind:function(arm,size=0x364) addr:0x02184700
```

The new parser treats the `=` in `size=...` as symbol assignment and returns
`0x364) addr:0x02184700` as the address. An actual delink block is:

```text
src/Menu/Overlay_14/BestiaryUpdate.cpp:
    complete
    .text start:0x02184700 end:0x02184a64
```

The parser returns zero ranges. Its test uses invented `Foo = 0x1234` and
`arm9 0x1000 0x2000` formats, not the repository formats. Config import still expects
bespoke JSON. The existing reference index still has zero resolved symbols and
incorrect/truncated source associations from the first review.

Required: parser tests based on the actual grammar, reproducible pin-bound generation,
module-scoped identities, verified citations, and separate binary ranges/source lines.
Do not claim upstream import based on these synthetic-format tests.

### F05 — High: research validation and conflict handling remain lossy (R07)

Location: `DqixResearchStore.cs:345-418`, `486-637`, `695-809`, `830-850`.

Confirmed:

- A claim with `sourcePin: {}` passes preview validation.
- Duplicate claims with the same ID pass preview validation.
- Histories with equal event counts but opposite rationales produce zero conflicts.

ClaimEquals compares only history length, not event content. Entity changes are
still absent from conflict detection, and direct FromJson has its own weaker partial
validation path. References, required record types/IDs, and link integrity are not
centrally enforced. Durable exports still write directly to their final destination.

Required: one validation/serialization boundary for every entry point, full semantic
comparison or explicit lossless merge rules, atomic application, and durable save
transactions. Verify adversarial imports preserve the original store on failure.

### F06 — High: stable IDs and verified evidence are still not established (R05)

Location: `DqixMonsterRelationshipProvider.cs:101-156`, `184-195`, `247-258`.

The supposedly deterministic ID appends an enumeration counter. Reordering records
changes IDs for the same edge; confirmed by rebuilding the same two records in reverse
order. Entity IDs remain model stems/relative strings, and there is no normal direct
monster-to-model link or full ROM-backed evidence adapter.

Setting a public `SourceVerified=true` on an arbitrary nonexistent archive is enough
to receive Verified classification. This boolean is not proof validation. The core
real-ROM pilot remains unimplemented.

Required: scope stable identities by immutable source/context, remove order-dependent
suffixes, and classify confidence from validated evidence objects produced by trusted
readers. Demonstrate one complete real chain, plus missing-proof negatives.

### F07 — High: actual portable project workflow remains unconnected (R03/R08)

Locations: `DqixWorkspace.ps1:14-18`, `DqixTextureViewer.cs`,
`Test-DqixRelocationSimulation.ps1:55-95`.

The main form still does not use the project/research/shell modules. Project migration,
source reconnect, transactional durable saves, and receipt rebind/rebuild are missing.
Workspace receipts still store/read absolute paths. The new relocation test copies
standalone synthetic JSON/cache files, then reads them directly; it neither opens a
moved prepared workspace through the actual launcher nor disconnects the old source.

Required: implement the complete save/open/reconnect path and test moved hash-bound
prepared data with the original location unavailable. More copy/parse tests cannot
establish relocatable application operation.

### F08 — Medium: verification/documentation still overstate guarantees (R09/R10)

- `Test-DqixPackagedStartup.ps1:14-26` verifies allowlisted file presence, not startup.
- `Test-DqixResearchWindow.ps1` instantiates a panel without showing or exercising it.
- The acceptance runner still sequentially drains stdout/stderr without child timeouts.
- VBS failure handling searches the app diagnostics folder for the newest log, not
  necessarily this run or the configured workspace; its JSON extraction is not a
  parser. Open/copy/export actions and unwritable-root fallback are not integrated.
- Cache result verification exists as a separate helper, not a unified validity gate.
  Crash recovery and safe parsing remain incomplete; do not use this module to
  certify existing preparation checkpoints.
- Release notes claim `.recovery.json`, preserved interrupted writes, and schema
  guarantees that the project code does not implement. There are contradictory
  stale compilation statements and inaccurate counts/status descriptions.

Required: run launchers and actual handlers, add bounded child process tests, record
fault/manual evidence, and correct the claims. Test names must match what is tested.

## Next execution sequence

Keep the original hand-off, but require these concrete checkpoints before broad work:

1. STORAGE-A: fix F01 and transaction/version/relocation safety. No further backup/
   restore confidence claims until invalid/future backups preserve a real target.
2. Integrator: fix F02 with a packaged fresh-process launch test; replace file-presence
   smoke claims with actual initialization evidence. Then integrate the main form.
3. EVIDENCE-B: fix F04/F06 against actual source formats and real validated resources.
   Deliver one usable chain, not more placeholder index entries.
4. RESEARCH-C: fix F03/F05; demonstrate real input -> linked proposal/review -> durable
   reopen -> import/conflict -> explicit export through controls.
5. Integrator: demonstrate the relocated offline end-to-end workflow (F07), then rerun
   full regression/clean-room gates and measured/manual acceptance (F08).

Reject another completion hand-back consisting only of green standalone suites or
additional unconnected classes. The next review needs a working integrated pilot
and the negative cases above, with honest blocked/untested labels.
