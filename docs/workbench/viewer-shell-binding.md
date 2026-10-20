# Viewer shell binding (U1 integration slice)

Date: 2026-10-19. Status: implemented and synthetically verified; **not** a release
certification. No real ROM, ROM preparation/extraction, clean-room run, or manual
acceptance was performed. This slice binds the existing `DqixBrowserShellModel` into
the main viewer form; it adds no new panes, control rewrites, services or storage.

Changed files: `DqixTextureViewer.cs` (binding), `Test-DqixViewerShellBinding.ps1`
(new test), `Test-DqixWorkbenchAcceptance.ps1` (registration only, 25 -> 26 scripts),
this document. `DqixBrowserShellModel.cs` and `DqixResearchPanel.cs` are unchanged.

## One shared model instance

`DqixTextureViewer`'s field `researchShell` was renamed to `browserShell`; it is still
created once (`DqixBrowserShellModel.Create()`) and passed to
`researchPanel.Attach(researchStore, browserShell)`. `DqixResearchPanel.Shell` therefore
returns the exact same object the form drives (asserted with `ReferenceEquals` in the
test). Query, mode, panes, selection/preview identities, status, the generation guard
and the preview-pause flag all live on that one instance and survive mode switches.

## Mode control and semantics

Added in the existing search toolbar (the `filters` FlowLayoutPanel next to the `Search`
box):

| Item | Value |
| --- | --- |
| Control `Name` | `ShellMode` |
| `AccessibleName` | `Explore / research mode` |
| `Text` | `Mode: Explore` / `Mode: Research` (current mode) |
| `AccessibleDescription` | states the switch action and that layout, picks, search, filters, drafts and the library are unchanged |
| Click handler | `Guard(...)` -> `ToggleShellMode()` |

Visible behavior:

- **Enter Research**: `browserShell.SetMode(Research)`; selects the real `ResearchTab`;
  the last non-Research inspector tab is remembered (tracked continuously from
  `InspectorTabs.SelectedIndexChanged`, so it also works for section-driven tab changes).
- **Enter Explore**: `browserShell.SetMode(Explore)`; restores the remembered tab
  (Preview, index 0, when nothing valid was remembered).
- Selecting the `ResearchTab` directly also sets the shared mode to Research. Leaving
  Research by clicking another inspector tab does not flip the mode back: the mode control
  (or the Research tab) governs the mode, and the Explore transition always restores the
  last browse tab.
- The switch does not collapse panes (`browserSplit.Panel1Collapsed` is untouched), does
  not clear picks/search/filters, does not navigate assets or sections, does not reload
  the library, and does not discard research drafts. Existing tab behaviors
  (Models/Map navigation, `ModelBrowser.Suspend`) keep their current logic and guard.

## Bound state

| Model field | Bound from | When |
| --- | --- | --- |
| `Mode` | `ShellMode` control / direct Research tab | on switch |
| `Query` | `Search.TextChanged` (in addition to the existing 100 ms debounce) | every change, including suppressed navigation sets |
| `Filter` | `Category=…; Subcategory=…; Source=…` (only non-empty, from the real filter combos) | render and section navigation |
| `GridLayout` | `tileGallery.Visible` (tile-gallery layout active in Textures/Sprites) | render, section navigation, grid toggle |
| `Sort` | not bound: the viewer has no sort control; stays null | - |
| `SelectedIdentity` | `Inspect(DqixViewerAsset)` | every selection change |
| `LoadedPreviewIdentity` | accepted preview-load completions only | see stale guard |
| `PreviewContext` | native accepted load -> asset id; sprite accepted load -> sprite source name | with `LoadedPreviewIdentity` |

The research panel's proposal filter (`DqixResearchPanel.searchBox`) independently writes
the same `Query` field. Sharing is intended: the panel and the main search box keep their
own text controls, and the viewer never reads `Query` back into `Search.Text`, so there is
no feedback loop. The most recent writer owns the field until the next write.

### Panes (page-bounded, no invented data)

- `LeftPane.AssetTypes` = the six real browse sections (Textures/Sprites/Maps/Models/
  Fonts/Symbols); `SelectedAssetType` = the active section.
- `LeftPane.Contexts` = the category combo entries (the real `library.Categories` list);
  `SelectedContext` = the active category filter.
- `LeftPane.Collections` = saved-group names from the `SavedSelection` combo (also
  refreshed when the combo reloads after a save); `SelectedCollection` = the combo text.
- `LeftPane.Queues` = **empty by design**: the viewer has no queue surface.
  `SelectedQueue` = "".
- `CenterPane.Results` = `DqixBrowserEntry.FromDescriptor` entries (identity, label,
  loading/ready/unavailable state only; no capability flags are invented) for **exactly
  the rows rendered on the current page** (<= 100 per render). The 15k+ asset cohort is
  never expanded into the model. `CenterPane.Page` = the current zero-based page.
- `RightPane.Identity` = entry for the inspected asset (Loading on selection, Ready after
  an accepted preview load, Unavailable with the real error message after an accepted
  but failed load).
- `RightPane.Technical` = the fields the viewer already displays: `Size`, `Category`,
  `Uses`, `Source`. `Relationships`, `CodeReferences`, `Evidence` and `Notes` stay empty:
  the main viewer holds no verified relationship/evidence/code-reference table, so nothing
  is invented and nothing is copied from the research store.

## Status mapping

`browserShell` status is refresh-driven and written alongside the existing user-facing
strings (no existing status text was rewritten):

- `SetLoading()`: start of `RenderPage` (search/filter/paging page rebuild) and start of
  `DeriveModelAssets` (the one-time 3D-model image-set scan).
- `SetEmpty()`: end of `RenderPage` when the rendered page has zero rows (the existing
  zero-match branch).
- `SetReady()`: end of `RenderPage` when rows were rendered.
- `SetError(message)`: the existing `ShowError` path (`LastError` + `status.Text`), which
  `Guard` and the preview/archive/export failure paths already funnel through.
- `SetUnavailable(reason)`: Maps section when no verified map index is attached (the
  existing "no verified map index is attached" message). A null library cannot reach the
  browsing code, so no no-library branch is invented.

Preview loads report through `LoadedPreviewIdentity`/`AcceptResult` instead of flipping
status, so a discarded preview load can never leave a stuck Loading state.

## Stale guard and preview pause

- At preview-load start (`Inspect` and `LoadSprite`) the viewer captures
  `int shellToken = browserShell.BeginBackgroundOperation()`. `LoadedPreviewIdentity` and
  `PreviewContext` are updated only when the existing behavioral guard accepts the result
  (`version == loadVersion` for native, `version == spriteVersion` for sprites) **and**
  `AcceptResult(shellToken)` is true. Two rapid `Inspect` calls therefore leave only the
  final identity accepted and the discarded load can never overwrite it.
- Thumbnail workers keep their existing `thumbnailVersion` cancellation/rebuild semantics;
  the monster-pilot `BackgroundWorker` path is untouched (no async conversion, no
  cancellation changes).
- On every `InspectorTabs.SelectedIndexChanged` (including section navigation),
  `UpdatePreviewPauseState()` runs: Preview and Sprite preview tabs call
  `ResumePreviews()`; every other tab (Details, Models, Maps, Fonts, Battle UI, Research)
  calls `PauseInactivePreviews()`. The animation timer is not touched: no new pause/start
  calls, so visible playback timing and the existing hidden-3D-animation suspension
  (`ModelBrowser.Suspend`) are unchanged.

## Progressive disclosure

The mode automatically drives `ShowTechnicalFields` (Explore false, Research true). The
viewer does not hide evidence, remove tabs, or auto-toggle the explicit `Details` or
`Advanced...` controls; those remain user-driven exactly as before. The technical-field
disclosure is therefore the model flag, while the existing viewer toggles keep gating
what is actually rendered.

## Deliberately not bound

- No layout redesign: no new panes, no splitter/control changes; only the `ShellMode`
  button was added to the existing toolbar.
- No invented capabilities, queues, relationships, code references, evidence or notes.
- No async conversion and no changes to background-worker cancellation/rebuild semantics.
- `Sort` stays null (no sort surface exists).
- The Maps/Models/Fonts/Symbols sub-browsers are not mirrored into `CenterPane.Results`;
  the shell panes track the shared Textures/Sprites browse surface and shared chrome.

## Test evidence

- `Test-DqixViewerShellBinding.ps1` (new; fresh STA process, synthetic 3-asset library,
  real main form and controls): **PASS 65 checks**. Covers the default Explore mode and
  the mode control's accessible name; entering Research and returning to Explore through
  the actual control (Research tab, `ShowTechnicalFields`, remembered-tab restore
  including a direct Research tab visit); query sharing with the panel (`ReferenceEquals`
  on the model instance); picks/search/page preserved across mode switches; library
  reference and count unchanged; `Inspect`/rapid-`Inspect` selection and accepted-preview
  identities with the stale guard; right-pane identity/Technical fields; zero-match
  `IsEmpty` and matching `IsReady`; page-bounded results mirroring the rendered rows;
  left-pane contexts/types/collections/queues; `Filter`, `GridLayout`, `Sort`; preview
  pause on leaving/returning to preview tabs; unsaved research draft preserved.
- `Test-DqixViewerResearchSelection.ps1`: **PASS 43 checks** at this slice (now 53
  after session-retained reconnect).
- `Test-DqixEndToEndWorkflow.ps1`: **PASS 45 checks** (unchanged).
- `Test-DqixWorkbenchAcceptance.ps1`: **26/26 scripts PASS** (new script registered).
- `Test-DqixReleaseSafety.ps1`: **PASS 105 checks**.
- `Verify-DqixDependencies.ps1 -Workspace <repo> -SourceOnly`: **89 required files**
  verified; the release manifest is unchanged.
- `CompileAll2.ps1`: compile ok. `git diff --check`: clean. All commands above ran on
  synthetic fixtures only (2026-10-19, working tree; no ROM preparation).

## Limits

- Synthetic library only (three 4x4 PNGs): no real checkpoint, no measured performance,
  no high-DPI/theme/keyboard manual verification, no screen-reader pass.
- The mode control has no mnemonic/keyboard shortcut; it is reachable by tab order.
- Status is refresh-driven by design; a preview load reports through the accepted
  identity, not by flipping Loading/Ready.
- The direct Research tab keeps the mode honest, but the mode flag never *selects* tabs
  other than Research/restore; tab semantics remain user-driven.
- Pane population is exercised through the synthetic page; real-cohort behavior relies on
  the existing <= 100-row page bound rather than a large-scale run.
- `DqixTextureViewer.cs` keeps its pre-existing mixed CRLF/LF line endings; only touched
  lines were added with LF (matching the previous slice's convention) so `git diff --check`
  stays clean.
