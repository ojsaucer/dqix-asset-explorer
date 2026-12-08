# Owner font crash and relaunch-cancellation follow-up - 2026-10-21

## Disposition

- **Optional Fonts crash: corrected and synthetically verified.** A public bundle that
  lacks `FONT_MASK_LIBRARY` now opens Fonts as an explicit unavailable section. The
  sealed private package retains its exact-copy/evidence verification; a corrupt or
  incomplete installed package still fails closed at `DqixFontLibrary` and is only
  represented as unavailable in the UI.
- **Relaunch cancellation: root cause diagnosed and the launcher's cancellation
  outcome corrected.** The recorded `OperationCanceledException` was a user
  cancellation request during non-cancellable `Add-Type` helper compilation,
  misreported by `PowerShell.EndInvoke` as a startup failure. The launcher now exits
  quietly with a `startup-cancelled` lifecycle record, no failure diagnostic and no
  failure form. Ordinary non-cancellation failures still exit 1 and write a
  diagnostic.
- **Main-form integration is still required.** `DqixTextureViewer.cs` is
  integrator-owned and was not edited. The required main-status/empty-workspace/
  export-preview changes and the actual OS-keyboard regression are specified below.
- These are synthetic/local and source-diagnostic results. They are **not** native
  manual acceptance, human/DPI acceptance, release approval, or proof of cache/repair
  recovery. No commit, publication, ROM preparation, cache deletion or project
  mutation occurred.

## Reviewed identities

| File | Before | After | Role |
| --- | --- | --- | --- |
| `DqixFonts.cs` | `DA96A0D6837ADA0C11794A736FBBEFC889EBEF0BA6917E600B86435402CDFCDA` | `C3D650B9920ACF3BFC73592E0FF662441835D140D30FCDEB8EEDB2C86C4FE761` | Owned: implementation |
| `Test-DqixFonts.ps1` | `64FBD6FDBBAAAC1BF1D060C83CC42FA98204BECA08E77480111BC5E9EC404D04` | unchanged | Owned: existing font regression |
| `Test-DqixOptionalFonts.ps1` | new | `CFBCC92A4FA18BDE995A45A65E41428EE0D765A97737454C7E07E8F008FEB32D` | Owned: new focused regression |
| `Start-DqixTextureViewer.ps1` | `77706D47BC7BC188DCA99C2EBFABA3018FDACC473CFD05AEEB374A008DC527FE` | `18AB11B26C9ECD9CD2A89EB49E1614B626DF36D5BEE6CE0975AA93E51AB742C0` | Owned: cancellation classification |
| `Initialize-DqixViewerStartup.ps1` | `4DFD927846E7C848CE337AEFF9F5F66A855FF8F8FB24376FD36710C25FC7E282` | unchanged | Read-only: worker semantics unchanged |
| `DqixTextureViewer.cs` | read-only | not edited | Integrator-owned |

`DqixTextureViewer.cs` was being actively edited by another agent during this task.
Observed hashes/times included `42DA970E...` at 14:18, `1E72635C...` at 14:19,
`FF625A5F...` at 14:25, `CF940CC7...` at 14:27 and `D10AEBDE...` at 14:30. The final
font and keyboard runs below held `D10AEBDE...`/`CF940CC7...` source sets unchanged
during the run. A later 14:33 edit to `DqixAreaScenes.cs` interrupted a post-run
success replay with the expected `AUTHORITATIVE HASH MISMATCH`; that is the startup
safety check working, not a font/launcher defect. No edit or format operation was
performed on the integrator file.

## Defect 1 - optional font package escaped navigation

### Confirmed path

Owner diagnostic `diagnostic-0efdb3a6-8ca2-4d7c-a1d6-d4ee3f7e48da.json`:

```
DirectoryNotFoundException: ...\FONT_MASK_LIBRARY\manifest.json
DqixFontLibrary.Hash -> Verify -> .ctor -> DqixFontBrowser..ctor
-> DqixTextureViewer.EnsureFonts -> NavigateSection -> NavigateTo -> ProcessCmdKey
```

The public bundle legitimately has no optional font package. `DqixFontLibrary` was
correct to reject the missing sealed input, but `DqixFontBrowser` let that constructor
exception escape `Ctrl+5`. `EnsureFonts` also threw for an empty `FontWorkspace`.

### Implementation

`DqixFonts.cs` only:

1. `DqixFontLibrary` verification is unchanged. The sealed manifest SHA256, entry
   contract, 539 identities, 537 PNGs, two metadata-only entries, 127 spacing records,
   5 sources and 4 evidence records are still checked before any identity is exposed.
   `ReadNative`, `Export` and the background reads still re-verify bytes. No new hash,
   fallback, package or schema was introduced.
2. `DqixFontBrowser` contains the constructor failure, sets `Library = null`, and
   exposes:
   - `bool FontsAvailable`
   - `string UnavailableReason`
   - `bool CanExport`
3. Unavailable UI:
   - `FontStatus` and a new `FontUnavailable` pane explain that the optional package is
     not installed or could not be verified; other library sections remain available.
   - Bank, zoom, export, clear, preview-export, list and grid are disabled.
   - `PreviewReady = true` so `PageReady` and navigation settle; `VisibleEntryCount = 0`,
     `SelectionCount = 0`, no image.
   - `SetSharedQuery`, `ShowDetails` and `SetGridLayout` remain safe integration calls.
   - `SelectEntry`, `SetSelected`, `ExportSelected` and `ExportFontPreview` throw an
     explicit `InvalidOperationException` containing "Fonts unavailable" and create no
     output.
4. Available behavior is unchanged; the private package still browses 539 identities
   and exports exact native PNG bytes.

Why this is fail-closed: a package that exists but is incomplete or tampered never
produces a `DqixFontLibrary` instance in the browser. The UI does not accept hashes,
does not expose partial entries, and cannot export. The error text says the package
"could not be verified and was not loaded ... No hashes were accepted."

The change is local to the Fonts section. It does not add a global error mode, change
startup, disable other sections, or alter the Battle UI/Symbols package rules.

## Defect 2 - relaunch cancellation during catalog initialization

### Evidence and root cause

Owner diagnostic `diagnostic-04055206-3e59-4f7d-aeb1-e98d0ed00d2f.json` and lifecycle
`viewer-29880-2054f25e0f9949518e86571c8ecd912e.jsonl`:

- Launch at 19:27:12.0; phases reach `Compiling verified viewer helpers` at 12.651.
- Failure recorded at 14.236, with no later phase.
- Error is `OperationCanceledException` wrapped by
  `PowerShell.EndInvoke` -> `CmdletInvocationException` -> `MethodInvocationException`.
- `startup-29880.json` records `Status: failed-or-cancelled` and only three phase
  events, ending at compilation.

The only cancellation sources in `Start-DqixTextureViewer.ps1` are the loading form's
Cancel button and its FormClosing handler. There is no automatic/cache path that
cancels this token. The token was therefore canceled by the user (Cancel or window
close) while the worker was inside `Add-Type`, which cannot be interrupted. The first
cancellation checkpoint after compilation is
`Initialize-DqixViewerStartup.ps1` line 55
`$CancellationToken.ThrowIfCancellationRequested()`, matching the missing later phases.

`EndInvoke` wraps the worker's terminating `OperationCanceledException`, so the outer
catch wrote a startup-failure diagnostic and showed the failure form. Cancellation was
only checked after `EndInvoke`, so a cancellation-specific outcome was unreachable.

This is not evidence of damaged cache or project data. The next launch at 19:27:44
completed catalog verification and opened the viewer; a later 19:54 launch also
succeeded. The canceled run never reached cache read/publish.

### Correction

`Start-DqixTextureViewer.ps1` only:

- `EndInvoke` is wrapped. If `$cancellation.IsCancellationRequested`, write a
  `startup-cancelled` lifecycle record, hide the loading form and exit 0.
- The outer catch classifies an explicitly requested cancellation the same way before
  writing any failure diagnostic. It does not retry, swallow a non-cancellation
  failure, write a failure summary, or claim recovery.
- FormClosing now also honors a close before `$worker`/`$async` exist, so closing the
  loading window during checkpoint reading cancels cleanly instead of disposing the
  shell under the script. This removed a separate `Cannot convert null to type
  System.IntPtr` failure that was reproduced when closing too early.
- Normal success and normal failure paths are otherwise unchanged.

Effect on the user cache: `Start-DqixTextureViewer.ps1` is one of the startup cache
binding inputs. The next launch from an unmodified cache will perform the normal
verified rebuild because the launcher hash changed. No cache was deleted by this task;
the existing cache-replacement path is the established hash-bound rebuild, not a repair
or reset. All evidence runs used task-local caches.

## Tests and exact evidence

Unless noted, each command was a fresh Windows PowerShell 5.1 STA process. Paths are
task-local under `%LOCALAPPDATA%\Temp\opencode`.

| Test | Result | Exit | Evidence |
| --- | --- | --- | --- |
| `Test-DqixOptionalFonts.ps1` | **29 PASS, 0 fail, 0 skip** | **0** | `fs-5daf13\summary.json`; log `fs-a1b2c3\optional-fonts.log` |
| `Test-DqixFonts.ps1` | **566 assertions PASS** | **0** | `TEST_FONTS\test-61f4841049044dddb47c74e1cf1762d1`; log `fs-a1b2c3\fonts-regression.log` |
| Actual `ProcessCmdKey` Ctrl+5 probe, empty FontWorkspace | **PASS** | **0** | `fs-f44c8e\result.json`; log `fs-a1b2c3\keyboard-probe.log` |
| Launcher cancellation before correction | reproduced owner signature: child exit **1**, 1 failure diagnostic, error form | probe 0 | `fs-77f2a6\result.json`; log `fs-a1b2c3\startup-cancel-before4.log` |
| Launcher cancellation after correction | child exit **0**, `startup-cancelled`, no diagnostic, no error window | probe 0 | `fs-2f32fc\result.json`; log `fs-a1b2c3\startup-cancel-after.log` |
| Early loading-window close after correction | child exit **0**, `startup-cancelled`, no diagnostic | probe 0 | `fs-fb674c\result.json`; log `fs-a1b2c3\startup-cancel-early-after.log` |
| Non-cancellation failure still fails | **exit 1**, `failure` stage, 1 diagnostic | 1 | `fs-a1b2c3\noncancel-validate\workspace\diagnostics` |
| Success validation with corrected launcher (task-local source snapshot) | catalog validated, **exit 0** | **0** | `fs-a1b2c3\snap-success2` |

### Optional Fonts checks (29)

The test uses the real `DqixFontBrowser` and covers:

- missing package: no throw, `FontsAvailable` false, `Library` null, explicit
  unavailable text, `PreviewReady`, all seven tools disabled, no rows/selection/image,
  safe shared-query/details/grid calls;
- missing/incomplete package: unavailable, nothing written;
- tampered manifest: `DqixFontLibrary` still throws "hash changed"; browser refuses,
  exposes no library, cannot export;
- sealed manifest copied without masks/sources/evidence: unavailable, no partial load;
- complete private package: 539 identities, tools enabled, inspection caveat retained,
  browser export writes verified metadata plus one exact-byte PNG, production manifest
  hash unchanged.

This is synthetic/local package evidence, not a human or native run.

### Actual keyboard-route probe

With a verified startup library and `FontWorkspace` pointing at a new empty directory,
the probe invoked the real protected `DqixTextureViewer.ProcessCmdKey` with Ctrl+5,
then Ctrl+1 (Textures), Ctrl+2 (Sprites), Ctrl+5 again. All calls were handled; Fonts
remained unavailable and settled, Textures/Sprites remained navigable, and the browser
instance remained stable. This is the actual shortcut routing code, though not a live
OS keystroke or a human observation.

### Launcher cancellation probe

The probe starts `Start-DqixTextureViewer.ps1` as its own process against the existing
validated checkpoint, with a task-local workspace/cache/selections. It waits for the
lifecycle to report `Compiling verified viewer helpers`, then posts WM_CLOSE to that
process's own loading window. Before correction this produced exactly the owner's
diagnostic:

```
CmdletInvocationException: Exception calling "ThrowIfCancellationRequested" ...
---> MethodInvocationException ... ---> OperationCanceledException
at System.Management.Automation.Runspaces.AsyncResult.EndInvoke()
at System.Management.Automation.PowerShell.EndInvoke(...)
```

After correction the same probe exits 0, the lifecycle contains `startup-cancelled`,
and the diagnostics folder contains no `diagnostic-*.json`. The early-close variant
also exits 0 with no diagnostic. A deliberately bad `ManifestDirectory` still exits 1
with a `failure` stage and one diagnostic, so cancellation has not become a blanket
success path.

The correction's normal success path was validated with a task-local source snapshot
captured at 14:19 local; its `Start-DqixTextureViewer.ps1` and `DqixFonts.cs` hashes
equal the final files above (the other snapshot files reflect the 14:19 integrator
state). The snapshot used a copied checkpoint with `DataWorkspace` pointing at the
read-only prepared root and a task-local cache; `-ValidateOnly` returned 113340
canonical assets and 139170 occurrences with exit 0. This is a synthetic launcher
regression, not a native launch claim. The cancellation probe is synthetic too: it
posts WM_CLOSE to its own loading window rather than a human pressing Cancel.

### Concurrent-edit limitation

After 14:25 the integrator's in-progress edits to `DqixTextureViewer.cs`,
`DqixModelPreview.cs` and `DqixAreaScenes.cs` transiently failed compilation (missing
`System.Globalization`, then a warning-as-error, then a changed `MakeThumbnail`
signature). The font and cancellation runs above predate or use a snapshot of those
edits; the final workspace must be recompiled by the integrator. No test result here
is presented as a pass against those later, unfinished files.

## Required main-form integration patch (`DqixTextureViewer.cs`, integrator-owned)

The browser-side correction is sufficient to stop the original Ctrl+5 exception. These
main-form changes are still required for honest presentation and complete keyboard
safety. Apply them to the integrator's current file; line numbers may differ.

1. `EnsureFonts` - do not throw for a missing workspace; let the browser render its
   explicit unavailable state (it already handles empty input):

```csharp
private void EnsureFonts()
{
    if (FontBrowser != null) return;
    DqixFontBrowser browser = new DqixFontBrowser(FontWorkspace ?? String.Empty, library);
    browser.Canvas.Appearance = previewAppearance;
    FontBrowser = browser;
    TabPage tab = new TabPage("Fonts") { Name = "FontTab" };
    tab.Controls.Add(browser); inspectorTabs.TabPages.Add(tab);
    theme.Apply(tab);
}
```

2. Fonts branch in `NavigateSection` - do not overwrite the unavailable explanation
   with the normal success sentence:

```csharp
else if (index == 4)
{
    EnsureFonts();
    inspectorTabs.SelectedTab = inspectorTabs.TabPages["FontTab"];
    FontBrowser.SetSharedQuery(state.Query);
    FontBrowser.ShowDetails(state.Details);
    status.Text = FontBrowser.FontsAvailable
        ? "Fonts have separate picks and export. White / transparent inspection masks are not game colors."
        : FontBrowser.UnavailableReason;
}
```

3. `RunExportPreview` - refuse before the folder dialog when Fonts cannot export:

```csharp
if (activeSection == 4 && (FontBrowser == null || !FontBrowser.CanExport))
{
    status.Text = FontBrowser == null ? "Fonts unavailable." : FontBrowser.UnavailableReason;
    return;
}
```

4. Optional keyboard hardening. The constructor correction is sufficient for the
   owner's missing-package Ctrl+5 case, but `ProcessCmdKey` still calls `NavigateTo`
   without the main form's `Guard`. Recommended:

```csharp
if (keyData >= (Keys.Control | Keys.D1) && keyData <= (Keys.Control | Keys.D6))
{
    string target = new string[] { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols" }
        [(int)keyData - (int)(Keys.Control | Keys.D1)];
    Guard(delegate { NavigateTo(target); });
    return true;
}
```

If `Guard` is used, restoring the previous section on a failed navigation is advisable:

```csharp
int previousSection = activeSection;
try { NavigateSection(index, section); }
catch { activeSection = previousSection; throw; }
```

5. Actual keyboard regression for the integrator (not run here as an OS-key send):

- Start `Test-DqixFonts.ps1 -HiddenControls` or the packaged UI with a verified startup
  library, set `$viewer.FontWorkspace` to a fresh empty directory, and send real
  Ctrl+5, Ctrl+1, Ctrl+2, Ctrl+3, Ctrl+4, Ctrl+6, Ctrl+5 through the live message
  loop (`SendKeys`/`WM_KEYDOWN`). Do not use only `NavigateTo`.
- Assert no unhandled exception, `ActiveSection` changes each time, Fonts reports
  explicit unavailable text with zero rows, and every previously available category
  remains usable. Repeat with the complete private package and assert 539 Fonts rows
  and exact export. This closes the H4 keyboard row; it is not DPI or human acceptance.

## Remaining defects and handoff

1. **Battle UI/Symbols has the same optional-package constructor shape.**
   `DqixSymbols.cs` reads `manifest.json` in `DqixSymbolLibrary` and
   `DqixSymbolBrowser` constructs it directly; a missing symbol package can still
   throw from `EnsureSymbols`/Ctrl+6. That file is outside this task's ownership. The
   font change does not disable or alter Battle UI, but Ctrl+6 with an absent package
   remains an integrator/owner decision and needs its own explicit unavailable state.
2. **Main status/export preview** must use the new `FontsAvailable`,
   `UnavailableReason` and `CanExport` as shown above; otherwise the Fonts tab is
   explicit but the main status line still claims normal export behavior.
3. **Cancellation trigger identity** cannot be distinguished from the logs between
   the Cancel button and closing the loading window. Both now produce the corrected
   cancellation outcome. This is not proof that the owner's specific action was one
   or the other.
4. **No fresh native/manual run** was performed. The next real launch after
   integration will rebuild the startup cache once because the launcher hash changed;
   observe that as a normal verified rebuild, not recovery.
5. **Final recompile after concurrent edits** remains with the integrator. The current
   workspace contains in-progress edits that temporarily do not compile; do not treat
   that as a font or launcher regression.

## Owner recheck request (after integration)

- Public/default bundle: Ctrl+5 opens Fonts with "Fonts unavailable: the optional font
  mask package is not installed ..." and no crash; Ctrl+1/2/3/4/6 still work; Ctrl+5
  again still shows the same explicit state.
- Private package: Fonts still lists 539 identities and exports exact masks.
- Launch, click Cancel (or close the loading window) during loading, then relaunch:
  the canceled attempt should close quietly, and the next launch should verify
  normally without resetting data.
- Record only observed results; this report is not manual acceptance.
