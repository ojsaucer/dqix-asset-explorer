# Review after credit refresh

Date: 2026-10-19. Review only; no runtime files changed.

## Summary

Research persistence and actual-control coverage advanced significantly beyond the
last parent-reviewed storage checkpoint. The integration is not complete in the main
viewer, and real-ROM asset/code research, full relocation, and shared-shell UX remain
outstanding. Continue with bounded fixes, not another rewrite or preparation loop.

## Verified accomplishments

The reviewer reran `Test-DqixWorkbenchAcceptance.ps1`: all **19** scripts passed.
This includes the 45-check actual-control workflow, strict research schema tests,
storage/recovery/locking, research window, and packaging tests.

Source inspection confirms:

- DqixResearchSession is included in main/standalone compilation, fingerprints,
  and release allowlist. Older viewer test compile lists received missing helpers.
- Projects hold a lease through research sessions. Save uses the journaled research
  writer rather than treating export as persistence.
- Proposal IDs/authorship are allocated at creation; reviews link proposals/claims;
  project reopen restores all five collections.
- Import preview and per-record conflict controls are implemented. Invalid imports
  and unresolved conflicts do not mutate the target. Prior/incoming packages are kept.
- Manual code references require explicit input and acknowledgement; they remain
  hypotheses, not manufactured verified evidence. Unsupported research is retained
  for read-only inspection rather than silently overwritten.
- Main/standalone closing consults save/discard/cancel and releases the owned session.
- Font-measured navigation sizing, mnemonics, and accessible labels were added.
  Actual owner rechecks at high DPI and accessibility are separate acceptance items.

These are meaningful synthetic/storage advances, not proof of usable real-ROM naming.

## Findings and remaining gaps

### 1. Blocking integrated research: asset selection bypasses the session

`DqixTextureViewer.cs:2805-2806` calls
`researchPanel.Workflow.ProposalEditor.SelectAsset(..., researchStore)`.
The implemented panel/session entry point is `researchPanel.SelectAsset(id,label)`.
The old route never populates session.SelectedAssetId, never updates panel navigation
history, and reassigns the editor to the viewer's original borrowed store after a
project switch.

Confirmed with current real library, a disposable synthetic project, and the actual
main viewer Inspect method:

- Main viewer selected asset: populated.
- Old editor selected asset: populated.
- Durable session selected asset: empty.
- Old editor's store equals current session store: false.
- Attempt to create session proposal: `Selected asset is required.`

The 45-check panel test explicitly calls panel.SelectAsset, so it bypasses this defect.
Add a regression using the actual main-viewer selection path, including selection
before project open, after project switch, and return to an existing project. Preserve
dirty editor changes and make the selected asset visible in the panel.

### 2. Evidence/index remains a scaffold, not a trustworthy reference feature

The configuration still contains truncated symbols, missing addresses, and an
association from NSBXX_UnlinkTEX0FromMDL0.cpp to InitializeModelAnimationFromMAM.
Single-character/local paths from earlier generation are not valid repository citations.
Status reports zero resolved symbols; this is not merely a mangled-name matching issue.

Some actual upstream parser branches were added, but config import remains bespoke
JSON. Binary start/end ranges remain conflated with source-line ranges in the types.
No reproducible reviewed end-to-end generation pipeline or packaged offline index
is established. Do not introduce fuzzy name matching as verified linkage.

The monster provider still permits Verified from caller-supplied SourceVerified plus
nonempty repository/commit strings. Real ROM evidence has not been implemented.
ResearchStore conservatively rejects writable Verified edges until a proof adapter
exists; preserve that distinction during integration.

### 3. UI/UX work is partial and regression coverage is uneven

Research now has real controls, but the main left/center/right workbench shell is
still not connected to the shell model. The research panel itself does not implement
the planned shared navigation/search across game contexts and asset/code relationships.

Manual checklist records open defects: scene/area dark theme and a preview/library
render artifact. DPI navigation and accelerators were fixed in source but await
owner verification. AccessibleName probes are not a real screen-reader session.

### 4. True portability/migration remains open

The prepared workspace still contains absolute references. Root-copy simulations do
not prove reopen/reconnect with old paths absent. Versioned research schema 2 has
conservative read-only handling; reviewed migration from older durable data is not
implemented. Projects currently require explicit creation/opening, not auto-restoration.

### 5. Status documentation needs preparation recovery facts corrected

The earlier `dc-fee07aeb` immutable run completed, rather than remaining stalled:

- extraction: 43.7s
- textures: 609.8s
- 2D: 438.1s
- candidates: 632.2s
- context: 81.4s
- metadata: 235.6s
- library: 383.5s
- checkpoint: 406.4s

Its INCOMPLETE marker is absent, prepared-workspace.json exists, and its
startup-validation.log records 15961 canonical assets, 20954 occurrences, 1446 sprite
sources, zero map sources, and a successful internal launcher-validation result.
This ROM-only catalog is smaller than the historical 113340-asset private library;
do not claim historical parity.

The outer supervisor was previously lost and no outer launcher.log was found. Thus
this is useful completed preparation/internal validation, NOT a fresh certification
of the current checkout or proof the outer clean-room harness finished. Preserve and
reuse it for bounded integration tests; do not restart preparation merely to obtain
another result. Any final binary gate must identify its exact app snapshot.

## Recommended next steps

1. Fix the main-viewer research selection bridge and add actual main-form regression
   tests. Demonstrate select -> project -> proposal -> save/reopen in the running app.
2. Deliver one real asset/code naming investigation using reviewed source metadata
   and source-bound ROM evidence. Generate a small valid offline reference index.
   This is the owner's highest-priority feature; prioritize it over more abstractions.
3. Repair the two recorded visual defects and verify DPI/keyboard behavior on the
   same workflow. Integrate shared-shell controls incrementally, not a framework rewrite.
4. Implement/review actual prepared-project relocation/reconnect and safe migration
   with the original path unavailable, then measure external-drive performance.
5. Only after those fast/integration gates: decide whether the retained preparation
   and targeted validation suffice for testing, or a final approved clean-room run
   is needed for the exact release candidate.

Most new work remains uncommitted/untracked. Preserve it and consider a reviewed,
privacy-checked Git checkpoint before another broad execution pass; do not stage
generated assets, local decomp snapshots, or private test results indiscriminately.

## Addendum (2026-10-19, after this review)

- The scene/area dark-theme defect recorded above was fixed in source later on
  2026-10-19 for both the map and Models area launch paths (including the
  associations form). Owner re-verification is still pending; this review snapshot
  otherwise stands as written.
- The preview/library render artifact remains open; the read-only reproduction
  attempt is recorded in `docs/workbench/render-artifact-investigation.md` (not
  reproduced in the tested configurations).
