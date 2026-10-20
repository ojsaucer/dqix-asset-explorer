# Preview/library render-artifact investigation

Date: 2026-10-19. Read-only reproduction attempt for the manual gate-5 defect
recorded in `docs/workbench/manual-verification-checklist.md`.

Status: **not reproduced in the tested configurations; the defect remains open.**
No code was changed for this record. This is not a fix, a pass, or a human review.

## Reported symptom

Owner note (verbatim): "An artifact displays part of the loaded library grid in
between the viewer preview pane and the library grid itself. Not tied to a specific
checklist row; reproduce in the default inspector layout."

## Method

- Launched the real viewer against the private prepared workspace used for the
  manual run (read-only; no ROM preparation, extraction or clean-room run; caches
  and selections under a temporary local folder). Full library loaded; map index
  attached.
- Captured two ways: own-window `DrawToBitmap` renders and live screen captures
  (`CopyFromScreen`) after raising the window, so stale-pixel artifacts would not
  be hidden by a forced re-render.
- States tested: startup frames through first results; no selection and first row
  selected; grid scrolled; details and tile/grid layout; splitter moved right,
  left and back; window at 1200x760, default (~1300x740) and maximized; light and
  dark themes; Textures/Sprites/Maps round trips.
- Environment: 1280x720 logical desktop, 144-DPI system scaling, application
  DPI-virtualized (`DeviceDpi` 96). Default window is larger than the logical
  desktop, so default-size states were also rendered off-screen via `PrintWindow`.
- Layout source reviewed: one `SplitContainer`; the library displays (texture
  grid, sprite grid, tile gallery) are mutually exclusive `Dock=Fill` children of
  `Panel1`; the inspector tabs and heading are in `Panel2`; the splitter distance
  is set in the `Shown` handler.

## Result

- No captured state showed library-grid content between the preview pane and the
  grid. The splitter region remained the normal splitter/pane background and the
  grid stayed clipped to `Panel1`.
- One transient layout state appeared in a metrics snapshot taken immediately
  after results appeared, before the layout settled: `SplitterDistance` 799 on a
  991-px split, `Panel2` 188 px (below its 400-px minimum), heading tools wrapped
  to 313 px. The next message-loop turn produced a normal split (distance 495) and
  normal captures. Whether this transient could resemble the owner's artifact is
  unproven; it was not captured as a visual artifact.
- Captures are retained only in the local review temp folder and are not committed
  (they derive from the private prepared workspace).

## Limits and next step

- "Not reproduced" does not mean absent: only the tested machine, desktop scale,
  window states, theme states and prepared workspace were covered.
- The owner should re-check with the exact display scale, window state
  (default/maximized), theme, section, and the first action before the artifact
  appears. A screenshot from the owner would let this record name the state.
- Keep the gate-5 defect open until the owner re-checks or the state is identified.
