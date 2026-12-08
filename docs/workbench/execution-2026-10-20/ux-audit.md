# U1 research navigation audit and U2 implementation record

Date: 2026-10-20. Scope: actual WinForms main form and `DqixResearchPanel` controls
using a synthetic 4x4 PNG library and a disposable research project. No ROM,
checkpoint, game asset, source index or original project was read or changed.
Font scaling is simulated with `Form.Scale`; this is not physical per-monitor DPI
acceptance. Production UI was read-only during U1; U2 then implemented the approved
slice below.

Harness: `Test-DqixResearchNavigationAcceptance.ps1` (`43` checks, `0`
findings after U2). Latest evidence:
`%TEMP%\opencode\researchnav-1942fb0169fb\ux-audit.json`; six readable
screenshots are retained in the run directory. Earlier `5`-finding and
`2`-finding audit runs remain as development evidence.

## Baseline findings and U2 resolution

| Rank | Baseline finding (U1) | U2 resolution | Verification |
| --- | --- | --- | --- |
| 1 | Research content collapsed at the supported `980x650` minimum and simulated font scaling: `ResearchPages` height was `0`, making every research action unreachable. | The project top strip is a fixed-height, scrollable strip whose height adapts to the panel; the investigation page uses a scrollable evidence panel with a `170` px evidence/preview area. | `MinimumResearchPagesHeight=113`; normal evidence `304x170`; cumulative `1.25x` height `121`; cumulative `1.5x` height `31`. |
| 2 | The only investigation entry was buried on the third sub-tab and framed as a hardcoded record action with no bridge from the proposal/selected-asset area. | Added `OpenSourceInvestigation` ("Source investigation..."), a named bridge that selects the investigation tab without running it; the action now carries an accessible description and the status states "Bounded pilot: numeric record 2". | Harness checks the bridge is named, opens the tab, and does not run; checks the record scope in text and accessible description. |
| 3 | Evidence was `361x56`, preview `180x56`, and the citation action was below the fold. | Evidence and preview now sit in a `170` px panel (`304x170` details, `220x170` preview); added `GoToCitationCheck` ("Citation check...") which scrolls to and focuses `CheckCitations`. | Harness checks the jump is named, focuses the citation action, and requires evidence/preview height; citation below-fold is mitigated by the jump. |
| 4 | Selected-asset identity was an unnamed free-text label. | `assetLabel` now has `Name="SelectedResearchAsset"` and `AccessibleName="Selected research asset"`, with an accessible description. | Harness checks the control name and accessible name after selecting an asset. |
| 5 | Investigation failure appeared only in the main viewer status, not at the action. | `StartMonsterInvestigation` now writes `Investigation unavailable: ...` to `InvestigationStatus` for a missing prepared workspace or missing prior citation; a source-index failure on the worker-completion path also writes the reason at the action. | Harness clicks the action with a synthetic library missing the prepared workspace and asserts the reason appears at the action, the viewer stays idle, and research is unchanged. The source-index and stale-error paths remain open follow-ups. |
| 6 | Citation-created structured pins had `contentFingerprint=null`; the reviewed SHA256 remained only in rationale text. | `ManualPin()` now copies the selected citation's `contentFingerprint` only while repository/commit/region/module/address/symbol still match; `PrepareAssetChange` and `SelectRow` clear the pending citation. | Repo real-data workflow saved a pin with `contentFingerprint=b9e4548...`; R1 final packaged verification still waits for the rebuilt candidate. |

The post-U2 harness reports no residual finding. An independent read-only code
review on 2026-10-20 found additional verification and lifecycle gaps that the
harness does not assert:

- Fixed after review: a new investigation result now clears any prior
  investigation preview; `GoToCitationCheck` is disabled until a research
  session exists; and the minimum-height documentation now records `113` rather
  than `76`.
- Open, non-blocking for the bounded slice: a missing source-index failure is
  shown at `InvestigationStatus` on the worker-completion path but does not
  update the viewer `LastError`/shell error; a later successful investigation
  does not clear that stale viewer error; `ShowInvestigation` implicitly selects
  the first asset, which can trigger preview selection without a separate user
  choice; the harness's citation-jump assertion checks focus but not visibility
  inside the client area; evidence/preview dimensions are only asserted at normal
  size; and the accessibility walk only records controls that already have an
  accessible name. R1 covers the successful investigation/citation path and the
  structured fingerprint; the U2 harness does not.
- These findings do not add a schema change, automatic citation, automatic
  review, or guessed relationship. They are retained for the next usability or
  independent-review pass rather than being reported as passes.

## Behaviors verified by the U1/U2 harness

- The real `ShellMode` control opens the Research inspector tab, and the research
  panel shares the same `DqixBrowserShellModel` instance.
- Three research sub-tabs exist: proposals/local review, import/export and source
  investigation. The proposal page exposes a named bridge to the investigation
  tab without running it.
- The investigation action, cancel, citation, status, evidence, preview, texture
  choice and source-function choice all exist and expose accessible names.
- Selecting an observed asset updates the session identity, the named
  `SelectedResearchAsset` control and the visible label.
- Observed evidence is on a separate page from the proposal form; switching tabs
  retains the draft and selected asset; no proposal is created by navigation.
- The proposal filter and main browse search remain distinct; clearing the filter
  does not overwrite the main search.
- A missing citation index produces an explicit "Citation check unavailable"
  state, the citation jump focuses the action, and the store stays byte-identical.
- A failed investigation is shown at the investigation status, stays idle and
  leaves research unchanged.
- 24 rapid research-tab changes leave a valid tab and the control tree intact.
- The supported `980x650` minimum keeps a positive research tab height (`113`).
- Dark theme reaches the research panel, fields and evidence surface; light theme
  restores them.
- No duplicate mnemonics were found (the research panel currently uses none); all
  research action buttons/check boxes expose accessible names.
- Six recorded UI artifacts are readable images; the synthetic source PNG remains
  byte-unchanged.

## U2 implementation notes

Changed production files: `DqixResearchPanel.cs` and `DqixTextureViewer.cs` (error
routing only). No research schema change. The top project strip is no longer
auto-sized without bound; it scrolls. The investigation evidence is a fixed-height
scrollable panel so the text and preview are readable without shrinking to a few
pixels. The citation jump is a discovery aid, not a mutation or automatic check.

Tests to keep green: `Test-DqixViewerShellBinding.ps1`,
`Test-DqixNavigation.ps1`, `Test-DqixDarkMode.ps1`,
`Test-DqixResearchNavigationAcceptance.ps1`, `Test-DqixResearchWindow.ps1`, and
the R1 packaged harness after the candidate is rebuilt.
