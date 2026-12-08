# Keyboard editing and navigation DPI correction handback

Date: 2026-10-21. Owner findings: H2 Ctrl+Backspace inserts DEL (U+007F); real
150%/200% display scaling clips the far-left section labels. Also contains the
requested containment for the Ctrl+1..6 route (owner H4 Ctrl+5 optional-font crash).

## Scope and exact files

Owned and changed:

- `DqixTextureViewer.cs`
  - editable `TextBoxBase` Ctrl+Backspace routing and word deletion;
  - `ProcessCmdKey` Ctrl+1..6 error containment;
  - measured section-navigation sizing and its font/DPI lifecycle.
- `Test-DqixKeyboardEditing.ps1` (new)
- `Test-DqixNavigationDpi.ps1` (new)
- this report.

Read-only regressions run without edits: `Test-DqixNavigation.ps1`,
`Test-DqixDarkMode.ps1`. No master-runner registration was made; the integrator
must register the two new scripts. No fonts, startup, model preview, area scenes or
research-panel source was changed.

## Ctrl+Backspace

### Behavior

`ProcessCmdKey` handles exactly `Keys.Control | Keys.Back`. It resolves the focused
control from the message HWND (with the form's active-control chain as a no-HWND
fallback) and only acts when that control is an editable `TextBoxBase`. Read-only
details views, lists, section navigation and unrelated modifiers fall through to the
existing routing. The command is consumed even when it cannot delete anything (caret
at index 0, empty text), which prevents the native Edit control from producing DEL.

Deletion semantics:

- non-empty selection is replaced first;
- otherwise contiguous Unicode whitespace immediately before the caret is removed
  together with the preceding word;
- letters, digits, combining marks, connector punctuation (`_`), Unicode format
  characters and CJK letters count as word content;
- if no word precedes the whitespace, a punctuation/symbol run is removed on its own;
- surrogate pairs are stepped as code points, never split;
- caret is placed at the deletion start and typing continues normally.

No global `SendKeys`, keyboard hook or OS input injection is used.

### Evidence

`Test-DqixKeyboardEditing.ps1` — **20/20 PASS**. It builds a 3x1 PNG fixture, opens an
owned viewer, focuses the real shared search editor, and calls the form's
`ProcessCmdKey` with a `WM_KEYDOWN` message whose `HWND` is the actual focused
control handle. Cases cover previous-word deletion, selection deletion, caret 0,
three repeated deletions plus a fourth no-op, interior double whitespace,
punctuation runs and inline punctuation, accented Latin/CJK, a combining mark,
plain Backspace / Ctrl+Shift / Ctrl+Alt fall-through, read-only details fall-through,
non-text fall-through, Ctrl+F, normal insertion after deletion, and the absence of
U+007F. Every editor assertion checks both text and caret; the test never sends keys
to the OS.

## Ctrl+1..6 error containment

`ProcessCmdKey` now calls the existing `Guard(...)` boundary around the same
`NavigateTo(...)` call used by section-button clicks. `Guard` catches, pauses
playback and reports through `ShowError` (status line, shell error state, trace;
dialog unless suppressed). It does not swallow silently and does not bypass
`EnsureFonts` or integrity checks.

`Test-DqixKeyboardEditing.ps1` exercises the actual Ctrl+5 route on a fixture whose
font workspace is absent. It asserts the key is consumed and no exception escapes;
the fixture's real failure was reported through the normal `ERROR:` status surface,
and Ctrl+1 still worked immediately afterwards. This is containment only: optional
font-package availability/graceful UI remains the font worker's ownership. Their
future `EnsureFonts`/package change will be entered through this guarded route.

## Section navigation / DPI

### Root cause

Source-proven in the reviewed code: the two-line section labels were measured once in
the form constructor using the construction-time `Font`; the absolute
`TableLayoutPanel` column width and button `Width`/`Height` were then fixed. There was
no `OnDpiChanged`, `OnFontChanged` or post-show re-measure path. A later runtime font
or DPI change could therefore grow the rendered text without growing the fixed
column/button bounds, producing clipped label boxes. `AutoScaleMode.Font` with the
existing manual absolute sizing does not supply that missing re-measure.

This is consistent with the owner report; it does not yet prove why the owner saw the
refresh only after opening Models. That exact trigger requires a real 150%/200%
monitor retest. No display setting was changed here.

### Correction

- `ApplySectionNavigationMetrics()` measures each label/description with
  `TextRenderer.MeasureText` using the current `Font` and sets the navigation column,
  button bounds and hint maximum width from those measurements.
- It is called at construction, after `Shown` (real handle DPI/font), on
  `OnFontChanged`, and on `OnDpiChanged`.
- `navigation` is scroll-capable. When measured rows exceed the viewport, the column
  reserves the vertical scrollbar width and the buttons shed that width so a
  competing horizontal scrollbar cannot clip them. Padding/margins are kept
  deterministic across autoscaling, and a stale horizontal offset is reset.
- Default 100% geometry is unchanged: 150 px column, 132x56 buttons. Only larger
  measured text expands the column/rows.

No framework rewrite, blanket font override or oversized fixed constant was added.

### Evidence

`Test-DqixNavigationDpi.ps1` — **17/17 PASS**. It checks:

- default 100% column/button geometry and measured text fit;
- accessible names/tab positions for all six section buttons;
- minimum 980x650 window fit and ability to scroll the last section into view;
- a changed 1.5x font grows the column, still fits every measured line and the hint,
  and section switching still works;
- dark and light themes at the changed font;
- synthetic `Form.Scale(1.25)`;
- synthetic 2x font at minimum size, including last-section reachability;
- an initial display with a pre-set 1.5x font (post-construction, pre-show);
- declared `OnDpiChanged`, `OnFontChanged` and `OnShown` overrides.

These are **font-size and `Form.Scale` simulations**, not physical per-monitor DPI
events, screenshots or owner acceptance. The actual `OnDpiChanged` event path is wired
but was not raised by a real monitor transition here.

## Tests run with final source

Fresh Windows PowerShell 5.1, `-NoProfile -STA -ExecutionPolicy Bypass`:

| Test | Result | Evidence |
| --- | --- | --- |
| `CompileAll2.ps1` | compile ok | final source hash below |
| `Test-DqixKeyboardEditing.ps1` | 20 assertions PASS | `%LOCALAPPDATA%\Temp\opencode\kd-42f08d\run_b692086f23d142d99b47e6f9475ea622` |
| `Test-DqixNavigationDpi.ps1` | 17 assertions PASS | `%LOCALAPPDATA%\Temp\opencode\kd-7e4952\run_2baebcc67dae4c92857a2ff52ce969b1` |
| `Test-DqixNavigation.ps1` | 42 assertions PASS | `TEXTURE_LIBRARY_V2.work\viewer-redesign-20261013\attempt-v2\navigation-dd67b1fcdfeb49ebba04253b549b3cef` |
| `Test-DqixDarkMode.ps1 -TestRoot <temp>` | 33 assertions PASS | `%LOCALAPPDATA%\Temp\opencode\kd-3c2880\run_183bf65642d64704bd74c9e35780a57f` |

Final source/test hashes at those runs:

- `DqixTextureViewer.cs`:
  `D10AEBDEC8BE3793A4C22ED031AB600074DA5E54EDC3C15B06BD3B1C51015221`
- `Test-DqixKeyboardEditing.ps1`:
  `650280C0A580C419D08F0E8DD810C667DF3B626288ABEE7870BB04D678E1EF51`
- `Test-DqixNavigationDpi.ps1`:
  `42575E86BCC6A65A2F53A57231AAE3ED462836B66E90A71DE8D4383D349C3E7A`

During concurrent work one compile attempt failed on an unrelated transient
`DqixModelPreview.cs` warning-as-error (unused `lastFitAspect`). Another worker
completed that edit; all final runs above compiled with no warnings. These results
are for the hashed source above, not a mixed-source stable acceptance.

## Integration instructions

1. Register `Test-DqixKeyboardEditing.ps1` and `Test-DqixNavigationDpi.ps1` in the
   master runner. Each takes an optional `-TestRoot`; otherwise it creates a unique
   short `%LOCALAPPDATA%\Temp\opencode\kd-<6>` root.
2. Keep `Test-DqixNavigation.ps1` and `Test-DqixDarkMode.ps1` registration as-is.
3. Do not add compiler-option suppression: the new tests compile the normal helper set
   and should fail honestly if an unrelated source warning-as-error appears.
4. The Ctrl+5 test intentionally uses an absent font workspace. If the font worker
   makes that state fully graceful, the test still asserts no unhandled escape; only
   its conditional "real failure reported" assertion depends on the current fixture
   failure.

## Remaining limits

- No physical 150%/200% display transition, no monitor setting change, no screenshots
  or screen-reader session. Owner retest is required to close the DPI finding.
- No full master/final acceptance gate was run (integrator only).
- No font package was added or changed; Ctrl+5 optional-category UX remains the font
  worker's task.
- Ctrl+Backspace semantics are covered by routed `ProcessCmdKey` calls with real
  control HWNDs, not OS-level keystroke injection. IME composition was not specially
  simulated; the handler only claims exact Ctrl+Backspace and leaves other modifiers
  and non-text controls alone.
- No commit, publication, ROM preparation, cache reset or user project write was made.
