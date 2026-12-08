# Owner human review results — 2026-10-21

## Recheck update received and follow-through

Second owner recheck is preserved as `C:\Users\johnn\Downloads\HUMAN-RECHECK.md`
(SHA256 `06B405BE7F0C3841DA089B16E106024C7B7217EA6DD55209F614DE87C0DDD53E`).
Build ID is **not provided**; do not attribute this report to a particular packaged
manifest hash. Owner reports H4a Fonts, H2a Ctrl+Backspace and DPI at actual 150%/200%
now pass; H3b scene/area reports pass but actual geometry/message specifics are not
recorded; H4b startup-cancel is skipped. H2b still fails for **Sprites** (4x should
be normal; up to 8x requested), while the owner says model animation now looks good.
H3a model viewport still crops on shrinking/splitter resize and is not centered.
H5 guidance functions, but the wording remains too long; owner wants teen-level
English steps. H7 was opened and the proposal selected, but history remained hard to
find; reviewer/rationale/timestamp were not rechecked. H8 import, screen reader, old
strip artifact and second-person review are still untested.

For traceability, the integrator-prepared recheck bundle is a different artifact
`owner-final-20261021-174124` (manifest SHA256
`604F65F782AC4F4239181AC2B7707834AB4FA329468020D7AA7F83E8A00B1CCF`). Its packaged
workflow has 45 automated checks and all packaged files match source. The owner
attachment omits a build ID, so its human results cannot yet be attributed to this
bundle even though it was prepared for the recheck.

Follow-up implemented after receipt: Guided help now has a separate **Explain it
simply** view; the advanced concise/detailed views remain. A **Show review history**
button was moved before the long selected-asset label in the main research bar; another
is beside the local Review action. Both navigate to the selected proposal's evidence/
review details. Beginner guide and owner recheck instructions were updated. Validation
after these edits: CompileAll2 + ResearchGuidance (**75 checks**) + ResearchWindow +
ResearchReview (44 checks) + EndToEndWorkflow (45 checks), all exit 0. Guidance log:
`%LOCALAPPDATA%\Temp\opencode\h7-bbc48e\guidance.log`. These are synthetic focused regressions.
The owner has not yet human-rechecked these latest changes.

First identified recheck build: `owner-final-20261021-174124`, manifest SHA256
`604F65F782AC4F4239181AC2B7707834AB4FA329468020D7AA7F83E8A00B1CCF`; it contains
Explain it simply and the initial history action. It passed packaged research, but
was not the latest history-button placement after the owner reported trouble finding
it.

Latest failed-rows-only build: `owner-recheck-20261021-180054`, manifest SHA256
`BE1A00142645D5BC6B51C322F8DD715A8082003557B101AE75B355684F0738F6`; it includes
the history button before the long asset label. It has 93 manifest entries, zero
manifest/source differences, dependency verification 92 files and packaged research
45 checks pass. Launcher and `HUMAN-RECHECK.md` are in its build directory; no ROM
was prepared. The owner's submitted results still omit their exact build ID, so do
not bind those results to either artifact. A compact-root full registered run of
the post-change source is in progress; record its result before claiming integration.

For a convenient current handoff, the same source/manifest was re-zipped as
`owner-current-20261021-180739` (manifest SHA256 unchanged;
archive SHA256 `59B1BBD56AE01086EEBFF776000BFABC3FF77F129C1D8B29E441BB186681AD7C`).
Its `Open-recheck.cmd`, `START-HERE.txt` and `HUMAN-RECHECK.md` are ready. Packaged
research reran: **45 PASS**, exit 0.

This `owner-current` build also passed the final stable-source synthetic gate:
**45/45 PASS**, exit 0, at `%LOCALAPPDATA%\Temp\opencode\x`, with no tracked
source changes during execution. Package/source spot checks cover the named main
viewer, Research, Fonts, Models and Areas files. The owner's attachment still omits
the build ID; ask them to use this named folder for the next focused recheck.

Read-only spot checks confirm byte identity between this packaged manifest and current
source for `DqixResearchPanel.cs`, `DqixTextureViewer.cs`, `DqixFonts.cs`,
`DqixModelPreview.cs`, `DqixAreaScenes.cs`, and `Start-DqixTextureViewer.ps1`. This
binds the manual build to those fixes, not to any later source changes.

Final registered synthetic gate after the H7 button placement and simple-help changes:
**45/45 PASS**, exit 0, zero changes in the tracked source snapshot. Evidence:
`%LOCALAPPDATA%\Temp\opencode\x\acceptance.log`, `result.json` and
`source-before.json`. The compact single-character TEMP root avoids the known
Windows transaction-path ceiling in nested synthetic project tests.

H3a remains a reported failure even though the synthetic viewport test passed; no
claim of resolution. Need a focused model-viewport investigation on the owner's
reported DS-screen/default mode and reproduction dimensions. H2b is narrowed to
sprite timing; keep it separate from the owner's positive second model-timing
observation and design a measured sprite-only experiment before changing playback.

Source-level narrowing that led to the H3a correction: the default model preview mode is
DS-screen, and `Upscale()` uses `scale = max(1, min(viewport/nativeScreen))`. If the
visible viewport becomes narrower than 256 pixels or shorter than 192, integer scale
is forced to 1 and the 256x192 source rectangle can exceed the destination bitmap;
`Graphics.DrawImage` then clips it. The current viewport synthetic test checks
320x240 as its smallest DS viewport and does not exercise this below-native boundary.
A safe follow-up is nearest-neighbor downscale-to-fit below 1x, retaining integer
nearest-neighbor scale above 1x, plus tests at <256x192. Owner recheck included both
shrink and splitters, so centering is still part of the human retest.

After this source analysis, a targeted viewport correction was implemented: DS-screen
mode now keeps integer nearest-neighbor enlargement at >=1x but uses nearest-neighbor
fit below native size, with a synthetic perimeter-marker regression at 180x150. The
timing profile was also updated per the owner's sprite request: sprite Normal 60
inspection ticks/s (the previous 4x rate), max 8x; models remain at prior settings.
`inspect-v2` is marked approximate and has separate migration handling for prior
sprite profiles and unchanged model timing. Preview-timing tests pass 93 checks and
viewport tests pass 29 checks. The corrected, distinct registered gate passed
**46/46**, exit 0, with zero changed files across its tracked-source snapshot.
Evidence: `%LOCALAPPDATA%\Temp\opencode\u3dc3c\acceptance.log`, `result.json` and
`source-before.json`. The earlier 47-row run counted the timing suite twice and is
superseded. New packaged recheck build:
`owner-ready-20261021-191155`, manifest SHA256
`B1A3CD7D2F7F37D5D67D307E145906FC417F67E7FA1ACD418C5815F71C7BC7F3`; 93 entries,
zero package/source mismatches, packaged Research **45 PASS**. `Open-recheck.cmd` and
`HUMAN-RECHECK.md` are in that bundle folder. These source changes still await owner
confirmation; do not claim H2b/H3a human Pass from synthetic tests.

### Owner launch incident and final handoff

The owner's manual recheck could not start. Two packaging/hand-off defects, not
application defects: (1) the generated `Open-recheck.cmd` contained literal
`` `r`n `` escapes instead of real line breaks, so `cmd.exe` failed the single
malformed command line; (2) the bundle's `app` folder had lost 11 allowlisted
runtime files (including `DqixGraphics.cs`), so startup correctly refused with
"Required viewer startup dependency is missing". The same 11 files were missing from
all four bundles built in this session while each archive still held all 93; the
deleter is **not yet identified**, and the previous verifications missed it because
they compared only files that were present.

Repair and mitigation: the bundle was rebuilt from its intact archive, all 93
entries were verified present **and** hash-matched, and the bundle was moved out of
the shared temporary scratch area to
`C:\Users\johnn\Desktop\dqix-owner-recheck-20261021`. The exact launcher validates
from there (exit 0; 15,961 assets; 268 map sources). Full record:
`execution-2026-10-20/owner-recheck-bundle-incident.md`.

## Provenance and disposition

Received the owner's `HUMAN-REVIEW-UPDATED.md` attachment. Original file remains
unchanged in Downloads; SHA256:
`7AF737C105EDA104FAE1BD8B4FE895EDF9883A75D36CEC7DE560D868E7284A1F`.
This record summarizes the submitted observations and separately labels subsequent
read-only checks. Do not overwrite the original manual procedure or mark automated
results as human acceptance.

- Build: `human-review-20261021-123246`, manifest SHA256
  `BED7C210DE68748EC568C0F4B32645CF44EDD696933111323CD10015278EAD21`.
- Environment reported: Windows 11; 1920x1080; 100% baseline display scale; one
  monitor; internal drive. Reviewer label was not supplied; attribution is owner-reported.
- Result: **4 sections Pass, 4 Fail, 1 Skipped**. This is **not manual acceptance**,
  release approval, or independent second-person research review.

## Owner observations

| Check | Result | Evidence / limitation |
| --- | --- | --- |
| H1 Startup | Pass | Both launches described as quick; no numerical timings. |
| H2 Browsing | Fail | Ctrl+Backspace inserts U+007F instead of deleting a word. Sprites look too slow (4x appears roughly normal); models look too fast (0.5x appears roughly normal). Playback comparisons are subjective, not measured native rates. |
| H3 Layout/theme | Fail | Model viewport crops instead of rescaling during resize/splitter changes. Scene/area preview shows no models and reports a generic GDI+ error. No explicit result for the earlier preview/library-strip artifact. |
| H4 Keyboard | Fail | Ctrl+5 crashes on missing optional font-mask manifest. A later relaunch fails with cancellation during catalog initialization. Other Ctrl section shortcuts reportedly work. |
| H5 Research proposal | Pass with major usability request | Proposal workflow/local owner review appears functional. Concepts and terminology are difficult; owner requests a plain-language explanation toggle or thorough guided tutorial. This is the highest-priority requested improvement. |
| H6 Cancel close during thumbnails | Pass | All actions completed, no issues reported. Owner usability evidence for this build's cancellation flow, not crash/forced-exit certification. |
| H7 Save/reopen/export | Pass with uncertainty | Main workflow completed; Reviewed state seen after reopen, but reviewer could not tell whether detailed review text persisted. See read-only check below. |
| H8 Import round trip | Skipped | Not exercised. |
| Display scaling | Fail | At 150%/200%, scale seems to update after opening Models and then clips far-left section labels. Baseline restored; separate scale-specific results not recorded. Screen-reader testing not explicitly confirmed, so remains untested. |

## Read-only follow-up, not new human results

### Optional font crash: diagnostic/source-confirmed

Diagnostic `0efdb3a6-8ca2-4d7c-a1d6-d4ee3f7e48da`, stage `form-shown`, records
`DirectoryNotFoundException` for `FONT_MASK_LIBRARY/manifest.json`. Its stack is
`DqixFontLibrary.Verify -> DqixFontLibrary constructor -> DqixFontBrowser ->
EnsureFonts -> NavigateSection -> NavigateTo -> ProcessCmdKey`.

Source inspection confirms Ctrl+1..6 calls `NavigateTo` directly in `ProcessCmdKey`;
the optional font package constructor can throw. This establishes the escaped
exception path on the reviewed build. No new GUI reproduction or correction has
yet been performed for this owner finding.

### Relaunch cancellation: recorded, cause unresolved

Diagnostic `04055206-3e59-4f7d-aeb1-e98d0ed00d2f`, stage
`catalog-initialization`, records `OperationCanceledException` through
`PowerShell.EndInvoke`. This is not proof of damaged cache/project data or a direct
causal link to the font exception. Preserve the two incidents separately; do not
delete caches, rebuild a ROM, or claim crash recovery fixed without reproduction.

The original diagnostics remain under the manual state root's `viewer/diagnostics`
folder; no diagnostic or project file was modified.

### H7 review details exist in the durable file

Read the owner's recorded project `research/research.json` without acquiring a
writer lease or changing bytes. It contains two proposals and one review. The
Reviewed proposal has a linked review ID, nonempty reviewer, nonempty rationale
and timestamp; the other proposal is Hypothesis without a review. File SHA256
before/after read matched:
`5A5E6EDDD5081AA9C2C3E456FF538B0B8676B0D1FBC4D2400A2773B515D38F34`.

Thus **on-disk review-detail persistence is confirmed** for this saved project.
UI discoverability/display after reopening remains uncertain and needs a regression
plus owner confirmation. No review authorship/rationale was printed into this report.

## Follow-through order and acceptance

1. **Crash/recovery:** make missing optional fonts an explicit usable unavailable
   state for click and Ctrl+5 paths; regress actual shortcut routing. Separately
   diagnose canceled startup and prove a subsequent launch without resetting data.
2. **Owner's priority — understandable Research:** add a beginner-oriented guide
   and/or explanation mode covering observation, hypothesis, citation, uncertainty,
   local review, save, export and import. Keep expert controls accessible and
   evidence statuses unchanged. Make saved review details discoverable.
3. **Preview correctness:** reproduce scene GDI+ failure with retained stack/cause,
   and verify resize fits/rerenders rather than unintentionally cropping. Test a
   real selected context without rewriting parsers or certifying in-game rendering.
4. **Input / real DPI:** Ctrl+Backspace should delete a word with normal selection
   semantics and never inject DEL. Correct measured section-label layout at actual
   scale transitions; simulations do not close the owner DPI findings.
5. **Animation:** measure sprite and model wall-clock progression independently,
   including timer/render workload, authored tick durations, inspection baseline,
   multipliers and pause/resume. Do not blindly multiply both rates or promote
   the subjective comparisons into verified native game timing.
6. Repackage only after targeted/integration gates, then request a focused owner
   recheck of failed rows. H8, old strip artifact, screen reader and independent
   second-person review remain explicitly open/unreported.

No fresh ROM preparation, release approval, new support scope, author-name changes
or changes to the owner's project are authorized by recording these results.
