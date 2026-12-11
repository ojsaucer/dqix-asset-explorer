# Scene/area viewer dark theme (gate 5)

Date: 2026-10-19. Fix for the manual gate-5 defect recorded in
`docs/workbench/manual-verification-checklist.md` ("Dark theme baseline"): the main
viewer theme recolored `DqixTextureViewer` and its tabs, but the standalone
scene/area browser (`DqixAreaBrowser`) and the source-evidence form
(`DqixAreaAssociationsForm`) never received it, so they stayed light.

## What was fixed

- `DqixAreaScenes.cs` now carries a small, local, dependency-free palette
  (`DqixAreaTheme`) with the same dark values as `DqixViewerTheme`: window
  `32,34,40`, field `38,41,47`, control surface `52,56,64`, text `230,232,236`,
  border `80,86,96`, selection back `64,96,140`, hover `70,76,86`, pressed
  `90,100,115`. No in-repo compile list that omits `DqixTextureViewer.cs` was
  found, but the palette deliberately stays independent of the viewer theme type so
  the standalone area forms never gain that coupling; no dependency on
  `DqixViewerTheme` was added.
- Both forms expose `public bool DarkMode`, default `false` (today's exact light
  appearance). Setting it applies to the whole control tree: form/window, split,
  table/flow/panel window surfaces, labels (transparent + text), buttons
  (flat surface + text + border/hover/pressed), text boxes, numeric up/down,
  combo boxes (flat in dark), list boxes and list views. Setting it back to
  `false` restores `SystemColors.Control`/`Window`/`ControlText`,
  `FlatStyle.Standard` and `UseVisualStyleBackColor = true`.
- The owner-drawn `AreaThumbnails` gallery (`DrawMode.OwnerDrawFixed`) paints the
  dark field, light text and the theme selection color in dark mode; captured
  thumbnail images and pixel content are untouched.
- The 3D viewport `surface` keeps its fixed dark canvas color in both themes; no
  rendered pixel is recolored.
- When the browser opens `DqixAreaAssociationsForm` (Model associations button),
  it propagates its `DarkMode`.
- At the map-area launch path in `DqixTextureViewer.cs`, the map browser carries
  the viewer theme state and sets `.DarkMode` on both the
  `DqixAreaAssociationsForm` (evidence-only path) and `DqixAreaBrowser` (3D
  preview path) before `Show(FindForm())`. Light behavior is unchanged.
- The Models tab's `Areas / scenes...` button opens the area window through
  `DqixModelBrowser.CreateAreaBrowser()`, which forwards the model browser's
  `DarkMode`. The viewer sets `DqixModelBrowser.DarkMode` when it builds the model
  browser and whenever the main theme changes, so both launch paths inherit the
  current theme.

## Verification

- `Test-DqixDarkMode.ps1` → **33 assertions** (was 17): fresh area browser and
  associations form default light; dark window/field/text/label/button/combo/
  list/gallery field colors and fixed viewport canvas; the owner-drawn `DrawItem`
  selection/text path uses the same palette (source review, not a rendered-pixel
  assertion); clean `false` revert to light defaults on both forms; the model
  browser forwards dark mode into a newly created area window; the area window and
  field colors match the main viewer; construction and theming with an empty temp
  workspace writes no files there (the test does not show the forms, so it does not
  exercise data reads); the existing native-PNG byte assertion still passes.
- Independent synthetic visual probe (not owner/manual and not a prepared
  workspace): both forms rendered light, dark and light again with
  `DrawToBitmap`; dark surfaces, buttons, fields, labels and the gallery field are
  coherent, light output is unchanged, and the probe wrote no files. Native
  ListView headers/scrollbars, ComboBox dropdowns, NumericUpDown spinner buttons
  and TextBox scrollbars stayed system-colored.
- `Test-DqixWorkbenchAcceptance.ps1` → **28/28 PASS at this slice** (current gate
  **30/30**, including navigation and dark mode).
- `CompileAll2.ps1` → compile ok.
- `Test-DqixPortableStartup.ps1` → **24 checks without a checkpoint at the current
  gate** (22 at this slice).
- `Test-DqixReleaseSafety.ps1` → **107 checks**.
- `Verify-DqixDependencies.ps1 -SourceOnly` → **91 files**.

## Limits

- The theme is applied when the area window opens. Toggling the main viewer's
  dark mode while an area window is already open does not retro-retheme that open
  window; close and reopen it (or set `DarkMode` again) to pick up a change.
- The 3D canvas stays intentionally dark in both themes, matching the main
  viewer's decision to keep pixel canvases on their own inspection background.
- Windows Forms title bars are not themed; this matches the main viewer.
- Native subparts keep system colors in dark mode: ListView column headers,
  scrollbars and the inactive-selection highlight, ComboBox dropdowns,
  NumericUpDown spinner buttons and TextBox scrollbars. They remain readable but
  are not themed; the synthetic visual probe shows the remaining light islands.
  The spinner is no longer given a dark theme handle at all (2026-12-11): uxtheme
  has no dark spin class, and the handle made `UpDownBase.OnPaint` throw
  `Visual Style handle creation operation did not succeed` on the Models tab.
- Automated and synthetic-visual evidence only (unit assertions plus the
  empty-workspace render probe above); no owner/manual re-verify of the area
  viewer under the OS dark theme has been run yet.
