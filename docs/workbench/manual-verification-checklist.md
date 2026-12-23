# Manual verification checklist

**Latest owner review:** see
`execution-2026-10-20/owner-review-results-2026-10-21.md` for the 2026-10-21
development build findings (4 Pass / 4 Fail / 1 Skipped), diagnostic checks and
follow-through priorities. The 2026-10-19 record below is historical and does not
supersede the new crash, playback, preview, real-DPI and Research-usability findings.

Status: manual pass recorded 2026-10-19 from owner run. Defects below are real findings,
not acceptance; no code changes were made for this record.

App: WinForms texture viewer (`DqixTextureViewer`). Results are owner-reported unless a
note says otherwise. "Pass" means the row was checked and no defect was observed.

Launch used for this run (no ROM preparation):

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File ".\scripts\Start-DqixTextureViewer.ps1" -CheckpointPath ".\TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json" -SymbolPackageRelative "SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J" -SymbolManifestSHA256 "66FB16A8C417E37A8F87673DB8F139B29906C7F4D10BC17D0DD26502F56AF96A"
```

## Theme (light/dark)

| Check | Steps | Expected | Result |
|---|---|---|---|
| Light theme baseline | Launch app with OS light theme; inspect all tabs. | Readable text, visible icons, no clipped controls. | Pass |
| Dark theme baseline | Launch with OS dark theme; inspect all tabs. | Themed controls; no invisible/low-contrast text. | **Fail (partial)** — dark theme does not apply to the scene / area viewer UI. Other tabs themed; no invisible text reported. |
| Runtime theme switch | Toggle OS theme while app running. | No crash; colors update; layout intact. | Pass |

## High DPI

| Check | Steps | Expected | Result |
|---|---|---|---|
| 100% scale | Set display scale to 100%; launch and resize. | No clipping/overlap; icons/text crisp. | Pass |
| 125% scale | Set display scale to 125%; launch and resize. | Controls scale; no clipped labels/buttons. | Pass |
| 150% scale | Set display scale to 150%; launch and resize. | Layout remains usable; no overlap. | **Fixed 2026-10-19, pending re-verify** — nav column/buttons now size from the measured font instead of fixed 132×56 px (computed at 1.5×: button 166 px, nav 184 px, versus 132/150 at 100%). Re-run at 150% to confirm no clipping. |
| 200% scale | Set display scale to 200%; launch and resize. | All controls reachable; no off-screen actions. | **Fixed 2026-10-19, pending re-verify** — same measured-font sizing; the nav column grows with the label height/width. Re-run at 200%. |
| DPI change at runtime | Move window between monitors of different DPI. | Rescales without crash or clipped controls. | Pass |

## Keyboard navigation

| Check | Steps | Expected | Result |
|---|---|---|---|
| Tab order | Tab through main form and dialogs. | Logical order: search, grid, preview, actions. | Pass |
| Reverse tab | Shift+Tab through same controls. | Reverse of forward order; no traps. | Pass |
| Accelerators | Press Alt+underlined letters. | Matching control activates/focuses. | **Fixed 2026-10-19, pending re-verify** — Alt mnemonics added: sections (Alt+T/S/A/O/F/B), Previous/Next, Search, Dark mode, Grid layout, Clear, Save/Load selection, Cancel export. Re-check activation and collisions. |
| Focus visibility | Tab across controls. | Visible focus rectangle on each. | Pass |
| Activation | Enter/Space on focused button. | Button activates once. | Pass |
| Dialog dismissal | Open dialog; press Esc. | Dialog closes; focus returns. | Pass |
| No trap | Tab within panels/grids. | Focus leaves panel/grid to next control. | Pass |

## Long labels

| Check | Steps | Expected | Result |
|---|---|---|---|
| Long asset names | Load cohort with long filenames; search/filter. | Names truncate with ellipsis; tooltip shows full. | Pass |
| Long button labels | Use localized/long labels; narrow window. | Buttons wrap or ellipsize; no overlap. | Pass |
| Grid columns | Long header/cell text. | Column widths stable; horizontal scroll if needed. | Pass |

## Predictable resizing

| Check | Steps | Expected | Result |
|---|---|---|---|
| Minimum size | Resize to minimum supported. | No clipped essential controls. | Pass |
| Maximum/full screen | Maximize window. | Panels fill space; no excessive gaps. | Pass |
| Splitter drag | Drag splitters slowly and quickly. | Smooth resize; no flicker/crash. | Pass |
| State after resize | Resize then interact. | Selection/filter/preview state preserved. | Pass |

## Accessibility (screen reader names)

| Check | Steps | Expected | Result |
|---|---|---|---|
| Control names | Inspect with screen reader/automation. | Each interactive control has AccessibleName. | Pass (owner-reported). Fixed 2026-10-19: automated probe finds **0** user-facing interactive controls missing `AccessibleName`; only the internal `UpDownEdit` children of `NumericUpDown` remain unnamed, and those are not separately focusable. |
| Grid semantics | Navigate results grid. | Row/column headers and selection announced. | Pass |
| Status updates | Trigger search/export. | Status/progress text announced. | Pass |
| Images | Focus thumbnail/preview. | Descriptive name/alt text provided. | Pass |
| High contrast | Enable high-contrast theme. | Borders/text remain visible. | Pass |

### Residual risk (source inspection, not a manual result)

`AccessibleName` is now set for every user-facing interactive control. The automated probe
sees 87 interactive controls and only two unnamed internal `UpDownEdit` children, which are
part of `NumericUpDown` and not separately focusable. The screen-reader rows above remain
owner-reported; no real screen-reader session was recorded.

## Additional defect seen during manual run

| Check | Result | Notes |
|---|---|---|
| Render artifact between preview and library | **Fail** | An artifact displays part of the loaded library grid in between the viewer preview pane and the library grid itself. Not tied to a specific checklist row; reproduce in the default inspector layout. |

## Automated simulation results (2026-10-18)

| Check | Result | Evidence |
| --- | --- | --- |
| Bundle builds under path with spaces + non-ASCII | Pass | Test-DqixExternalPathBundle.ps1 |
| Source-only bundle has no game data | Pass | Test-DqixExternalPathBundle.ps1 |
| Portable root creation under external-like path | Pass | Test-DqixExternalDriveSimulation.ps1 |
| Project creation under external-like path | Pass | Test-DqixExternalDriveSimulation.ps1 |
| Diagnostics writable under external root | Pass | Test-DqixExternalDriveSimulation.ps1 |
| Relocation preserves research/cache/diagnostics | Pass | Test-DqixRelocationSimulation.ps1 (26 checks) |
| Read-only root writable check | Pass (writable=true on this OS) | Test-DqixExternalDriveSimulation.ps1 |

Manual-only checks (theme/DPI/keyboard) are now recorded above from the 2026-10-19
owner run. Runtime DPI change is a recorded pass. On 2026-10-19 the nav text-clipping and
missing-Accelerator defects were fixed in source and await owner re-verification at
150%/200% and with Alt key presses. The scene/area viewer dark theme was fixed in source
on 2026-10-19 and awaits owner re-verification; the preview/library render artifact
remains open.
