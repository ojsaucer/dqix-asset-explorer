# Research guidance / review-discoverability fix — 2026-10-21

**Owner recheck follow-up:** the owner reports the original guidance is functional
but still too verbose, and review history is still difficult to locate. A separate
respectful **Explain it simply** mode was added, along with two **Show review history**
actions: one before the long selected-asset label in the main bar, and one beside the
local Review action. Both focus the selected proposal's detail history. After this follow-up:
`CompileAll2.ps1`, `Test-DqixResearchGuidance.ps1` (**75 checks**),
`Test-DqixResearchWindow.ps1`, `Test-DqixResearchReviewCorrections.ps1` (**44**), and
`Test-DqixEndToEndWorkflow.ps1` (**45**) all exited 0. This remains synthetic evidence;
the owner has not yet retested the new wording/navigation on a newly identified bundle.

## Owner request and disposition

Owner review H5 passed the proposal workflow but found the terminology difficult and
requested a plain-language explanation toggle or a thorough guided tutorial. H7
reported that `Reviewed` survived reopening but the reviewer could not tell whether
review text persisted; the read-only follow-up confirmed review records with
reviewer/rationale/timestamp existed on disk but UI discoverability was unclear.

This change implements the H5 usability request and the H7 display/discoverability
gap. It does **not** change research persistence, review meaning, schemas, import
semantics, citation matching or proposal approval. No owner project was opened or
mutated; all tests use synthetic metadata-only fixtures.

## Changed files

- `DqixResearchPanel.cs`
- `Test-DqixResearchGuidance.ps1` (new)
- `docs/workbench/RESEARCH-BEGINNER-GUIDE.md` (new)
- `docs/workbench/execution-2026-10-20/research-guidance-fix.md` (new, this record)

No other source, persistence, test-runner, packaging or compile list was edited.

## What changed

- **`DqixResearchPanel.cs`**
  - Added an optional, discoverable **Guided help** action on **Proposals and local
    review** (`ToggleResearchGuide`, `ResearchGuidePanel`, `ResearchGuideText`,
    `ToggleResearchGuideDetail`, `HideResearchGuide`).
  - Help starts hidden, uses concise numbered steps with progressive disclosure
    (**Show concepts and limits** / **Show concise steps**), and explains:
    observation vs hypothesis; citation vs proof of a semantic name; region/revision
    pin; evidence limitations and uncertainty; create vs save vs export; local
    `Reviewed` vs upstream acceptance/build validation; safe metadata export/import
    and explicit conflict choices; the fixed numeric monster record 2 pilot (not an
    arbitrary selected asset); and the offline/no-ROM standalone reviewer distinction.
  - Help text points to actual visible labels/actions and tells the user what to do
    next. It states that the flat public bundle does not include the default nested
    citation index.
  - Opening/expanding/hiding help deliberately does not call `Guard`, `RefreshState`,
    a session/store mutator, citation selection or asset/review selection. It only
    changes visibility/text and focus.
  - Help/label controls have accessible names and tab stops; the help panel lives in
    the existing auto-scrolling editor column so the minimum-size layout does not
    collapse required actions.
  - Added `SelectedReviewSummary` (`Selected proposal local review history`) and
    relabelled selected-proposal evidence output as **Evidence and local review
    history** with `When:`, `Reviewer:`, `Action:` and `Rationale:` lines. This
    displays existing persisted review data after reopen; it does not alter the
    store or review logic.
  - Preserved existing save/discard/cancel close handling, recovery, import/export,
    citation and investigation behavior, and investigation preview disposal.
- **`Test-DqixResearchGuidance.ps1`** (new)
  - Synthetic metadata-only regression for help discoverability, accessible names,
    keyboard focus/tab stops, concise/detail explanations, and no mutation of store,
    draft, pin, manual acknowledgement or selection while opening/expanding/hiding.
  - Saves a proposal plus linked local review through actual controls, closes/reopens
    the project, selects the stored row, and asserts the reviewer, rationale and
    timestamp are visible with labels, not only the `Reviewed` state.
  - Repeats the help checks at the 370x560 supported panel minimum and verifies
    required actions remain reachable through the scrolling editor column.
- **`docs/workbench/RESEARCH-BEGINNER-GUIDE.md`** (new)
  - Standalone beginner tutorial following the actual controls, including the
    prepared-viewer path and the offline/no-ROM standalone reviewer path, safe
    export/import/conflict handling, the numeric record 2 pilot scope, and explicit
    limits. It does not promise a default nested citation index.
- **`docs/workbench/execution-2026-10-20/research-guidance-fix.md`** (this record).

Not changed: research session/store/workflow, `DqixTextureViewer.cs`, master test
runner, compile/packaging lists, schemas, persistence semantics, citation logic.

## Commands run and observed exits

All commands were run from the repository root. No ROM preparation, clean-room run,
private cache access, broad cleanup, commit or repeated full acceptance was performed.
The only failure was an intermediate compile while the new `RefreshState` brace was
being corrected; it was fixed before the final run.

| Command | Exit | Result |
| --- | --- | --- |
| `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\CompileAll2.ps1` | 1 | Intermediate compile error at the new `RefreshState` brace; corrected. |
| `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\CompileAll2.ps1` | 0 | `compile ok` |
| `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResearchGuidance.ps1` | 0 | PASS: 69 synthetic research guidance checks. Evidence: `C:\Users\johnn\AppData\Local\Temp\opencode\rg-c015c4` |
| `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResearchWindow.ps1` | 0 | PASS: research host actual New / dirty-editor Cancel / Discard close releases lease |
| `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResearchReviewCorrections.ps1` | 0 | PASS: 44 synthetic research review correction checks. Evidence: `C:\Users\johnn\AppData\Local\Temp\opencode\research-review-db4d58169454` |
| `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixEndToEndWorkflow.ps1` | 0 | PASS: 45 actual research control workflow checks. Evidence: `C:\Users\johnn\AppData\Local\Temp\opencode\research-controls-9cfb099d9cc1` |
| `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResearchNavigationAcceptance.ps1` | 0 | PASS: 69 U1 research navigation checks; findings=0. Evidence: `C:\Users\johnn\AppData\Local\Temp\opencode\researchnav-a7240d5b29fb` |
| `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixResearchWorkflow.ps1` | 0 | PASS: 18 research workflow checks |

The navigation acceptance run reports the research panel has 53 named interactive
controls and no duplicate mnemonics (one mnemonic, the new Guided help action). It also
reports no residual automated UX findings; this is not human acceptance.

## Minimum integration instructions

1. No compile/release list change is required for the panel itself: `DqixResearchPanel.cs`
   is already compiled and packaged, and no new source file or assembly dependency was
   added. Do not add a helper/source entry for this change.
2. Add `Test-DqixResearchGuidance.ps1` to the workbench/master test runner if the
   integrator wants it in the regular gate. It is a standalone STA PowerShell test and
   uses only synthetic metadata. It is not currently wired into any master runner.
3. Publish or link `docs/workbench/RESEARCH-BEGINNER-GUIDE.md` from the user-facing
   workbench documentation index if one is maintained. This record is integration
   evidence, not user documentation.
4. Keep `DqixTextureViewer.cs` and `DqixResearchWindow.cs` wiring unchanged. The new
   controls live inside the existing panel; no host event or startup hash entry is
   needed.
5. Preserve existing save/discard/cancel, recovery, citation, investigation and
   thumbnail-shutdown hooks during any later merge; this change did not modify them.

## Limits and open items

- H5 is addressed by an optional help surface and a full tutorial, but no owner
  re-review or independent human acceptance was performed. The owner still needs to
  confirm that the wording is understandable in their environment.
- H7 display is improved: existing persisted reviewer/rationale/timestamp are shown
  after reopen when the proposal row is selected, and a summary names the latest
  reviewer/time. No persistence change was made; a human should still confirm the
  display in their saved project.
- All runs are synthetic WinForms/control tests. No real ROM, prepared workspace,
  clean-room, physical per-monitor DPI, high-contrast or screen-reader session was
  exercised. Simulated layout checks do not replace owner DPI results.
- The help text explicitly states that the flat public bundle does not ship the
  standalone window's default nested reference index. No change was made to
  packaging, citation coverage or the reviewed index.
- The fixed source pilot remains numeric monster record 2 only. The help does not make
  the standalone window able to run it and does not treat an arbitrary selected asset
  as the pilot record.
- H1/H2/H3/H4/H8 and the remaining owner findings are outside this change.
