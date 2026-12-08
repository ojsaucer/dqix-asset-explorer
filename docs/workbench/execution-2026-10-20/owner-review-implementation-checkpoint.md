# Low-credit owner-review implementation checkpoint — 2026-10-21

Paused at owner's request. No new workers, tests, packaging, preparation, commits
or publication should be launched merely to reconstruct this session. Preserve all
uncommitted work and `DebugCleanRoom.ps1`. The existing full regression may finish;
retain its actual result, not an assumed pass.

## Free-worker assignments and retained work

Used catalog-verified `opencode/deepseek-v4.1-flash-free`, listed zero token cost.
Research worker completed; fonts/startup, model/scene and keyboard/DPI workers later
returned rate-limit errors after writing useful implementation/tests. No paid-worker
fallback or repeated rate-limit retry was used. Their incomplete final responses are
not complete integration sign-off.

- **Research guidance:** `DqixResearchPanel.cs`, new
  `Test-DqixResearchGuidance.ps1`, `docs/workbench/RESEARCH-BEGINNER-GUIDE.md`.
  Guided help, concise/detailed explanations, and labelled saved review history.
  Author reports 69 new checks plus affected research suites passing. Report:
  `research-guidance-fix.md`. Registered by integrator; README linked the source guide.
- **Fonts/startup:** `DqixFonts.cs`, `Test-DqixOptionalFonts.ps1`,
  `Start-DqixTextureViewer.ps1`; report `owner-font-startup-fix.md`.
  Optional missing/unverified fonts become unavailable without exposing a partial
  library. Requested loading-window cancellation is classified as cancellation
  rather than an error. Worker reports synthetic cancellation probes and ordinary
  failure/success checks; current manual recheck is still needed.
- **Keyboard/DPI:** main form text editing/navigation metrics, new
  `Test-DqixKeyboardEditing.ps1` and `Test-DqixNavigationDpi.ps1`;
  report `keyboard-dpi-fix.md`. Ctrl+Backspace editing, guarded Ctrl section
  navigation, measured nav sizing after font/show/DPI events. Simulations do not
  close the owner's real 150%/200% findings.
- **Model/area partial handback:** `DqixModelPreview.cs`, `DqixAreaScenes.cs`, new
  `Test-DqixModelViewportResize.ps1`. Resize camera fitting preserves relative zoom;
  scene-thumbnail cache uses a shorter temp name and reports cache-write cause
  without discarding otherwise valid scene geometry. Worker was rate-limited before
  its final report; review this diff before claiming actual owner GDI+ failure fixed.
  Playback baseline/multipliers were not recalibrated.

## Integrator salvage and host wiring

All five focused executions exited 0 on the stable interrupted-worker tree:
`%LOCALAPPDATA%\Temp\opencode\lf-9d507d\results.json`.

| Check | Result |
| --- | --- |
| CompileAll2 | compile ok |
| Optional Fonts | 29 assertions, no skips |
| Keyboard editing | 20 assertions before host completion |
| Navigation DPI | 17 simulated-layout assertions |
| Model viewport/scene cache | 26 assertions |

Integrator completed the font host wiring in `DqixTextureViewer.cs`: empty font
workspace reaches unavailable browser, main status preserves its explanation, and
preview export refuses before opening a folder picker. Extended actual Ctrl+5-route
regressions; **22 keyboard checks PASS**, exit 0. Log:
`%LOCALAPPDATA%\Temp\opencode\owner-keyboard-font-integration.log`.

Registered the five new owner-finding suites (guidance, optional fonts, keyboard,
DPI and viewport) in the master runner. No new compile/release helper dependencies.

### Path-budget defect found by the first full gate (integrator)

The first post-owner-findings full run failed `Test-DqixWorkspaceRelocation.ps1` with
`DirectoryNotFoundException` from `WriteResearchJson`. Diagnosis:

- The durable writer's longest artifact beside a target is the resolved journal:
  target + `.dqix-journal.json` (19) + `.resolved-` (10) + a 32-hex transaction id
  (32) = **61** characters. The research-session guard reserved only **60**, so a
  199-character target passed the check and then failed opaquely while writing the
  retained journal.
- The failing test called the low-level writer directly on a path longer than the
  product's own supported budget, so the product never produced its friendly message.

Corrections (integrator):

- `DqixDurableJson.cs` exposes `JournalSuffixReserve = 64` and refuses an
  over-budget target **before creating any file**, with one actionable reason
  ("Path is too long for retained transaction journals on this host ... no
  transaction was started"). The low-level writer no longer fails with an opaque
  missing-path error.
- `DqixResearchSession.cs` uses that same constant for its session budget.
- `Test-DqixWorkspaceRelocation.ps1` now uses a short self-contained root so it no
  longer depends on the caller's ambient TEMP depth. Path-length coverage stays in
  the dedicated boundary suites.
- New `Test-DqixTransactionPathBudget.ps1` (registered) is a behavioral boundary
  regression: supported lengths write and retain data, over-budget targets are
  refused with the actionable reason before any artifact exists, and no transient
  stage/previous artifact survives. **5 checks PASS**, exit 0.

Affected suites re-run after the correction, all exit 0:
`Test-DqixWorkspaceRelocation.ps1` **90**, `Test-DqixDurableJson.ps1` **177**,
`Test-DqixPortableProject.ps1` **209**, `Test-DqixResearchStore.ps1` **136**.
Evidence: `%LOCALAPPDATA%\Temp\opencode\pf-88af6a\results.json` and
`%LOCALAPPDATA%\Temp\opencode\pb-c02e65`.

Remaining limitation, stated honestly: a direct low-level writer call on an
over-budget path is now refused with a clear reason, but the underlying Windows
path-length limit is not removed. The friendly message replaces an opaque failure.


## Final gate result

**45 registered, 45/45 PASS, exit 0, zero changed source files during the run.**
Evidence: `%LOCALAPPDATA%\Temp\opencode\fin-3e2f51\acceptance.log`, with sibling
`result.json` and `source-before.json` (nine changed production/runner files
snapshotted). The new `Test-DqixTransactionPathBudget.ps1` is included.

This is the registered synthetic gate for the corrected tree. It is not candidate
freeze, fresh-ROM preparation, native-model performance, human/DPI acceptance, or
external-device acceptance.

### Current rerun after the second owner feedback

After moving **Show review history** ahead of the long asset label and adding the
pre-click viewport-visibility assertion, the full runner passed again at
`C:\Users\johnn\AppData\Local\Temp\opencode\x`: **45 registered / 45 PASS / 0
failed / exit 0**, zero changed files among the 11-file source snapshot. Evidence:
`x\acceptance.log`, `x\result.json`, `x\source-before.json`. The nested
`ownfinal-a26772` attempt's two failures (43/45) were path-sensitive; both implicated
suites passed at the single-character root. This compact-root rerun is the
authoritative integrated synthetic gate for these bytes.

## Owner recheck bundle (ready)

- Build ID: `recheck-20261021-145744`.
- Folder: `%LOCALAPPDATA%\Temp\opencode\recheck-20261021-145744`.
- Entry point: `Open-recheck.cmd`; `START-HERE.txt` and `HUMAN-RECHECK.md` (the
  failed-rows-only list) are beside it.
- Fresh manual state root: `...\recheck-20261021-145744\state\human`.
- Manifest: **93 entries, zero mismatches**, SHA256
  `BE0602EEFF6589B04AFB84C57FCA57C3B829F59297A5CEEABDCC0BCBF0FD03BC`.
  Archive SHA256
  `922E19EF1DF7EC87345F8618EDE0056B401D105A935378AD3B6D5155130E8632`.
- All packaged files matched the current source at build verification.
- Packaged dependency verification: **92 files verified**, exit 0.
- Packaged research workflow on this bundle: **45 checks PASS**, exit 0, using the
  existing R3 checkpoint. Evidence in the bundle's `packaged-research.log` and
  `automated-research\`.

This bundle contains the owner-finding fixes and the path-budget correction. It is a
development build on existing prepared data, not a frozen candidate and not release
approval. The earlier reviewed bundle `human-review-20261021-123246` remains
attached to its own results and does not contain these changes.

## Second recheck results and immediate follow-up

Attachment `C:\Users\johnn\Downloads\HUMAN-RECHECK.md`, SHA256
`06B405BE7F0C3841DA089B16E106024C7B7217EA6DD55209F614DE87C0DDD53E`, omits its
build ID. The owner reports H4a Fonts, H2a Ctrl+Backspace and actual 150/200% DPI
pass; H4b skipped. H2b sprite playback remains too slow (owner wants old 4x as
normal, controls up to 8x); the owner says model animation now looks good. H3a
model viewport still crops / loses centering on shrink and splitters. H3b marked pass,
though the report does not separately say whether geometry appeared or quote a
message. H5 functions, but the text is still too verbose for a novice. H7 was
attempted but the owner could not locate its details. H8, screen reader, strip
artifact and independent review remain untested.

Integrator has since added (a) a distinct **Explain it simply** help mode and
(b) **Show review history** navigation before the long selected-asset label and beside
the local Review action. Both focus the selected proposal evidence area and do not
change persistence or review meaning. Focused regression: CompileAll2, ResearchGuidance
**75**, ResearchWindow, ResearchReview **44**, EndToEndWorkflow **45**, all exit 0;
logs in `%LOCALAPPDATA%\Temp\opencode\h7-bbc48e`.

The newest owner recheck bundle is `owner-current-20261021-180739`, manifest SHA256
`BE1A00142645D5BC6B51C322F8DD715A8082003557B101AE75B355684F0738F6`, 93 entries,
source/package matched, packaged research 45 checks PASS. The attached human results
still omit build ID; do not assert that the owner exercised this exact package.

**Historical at recheck intake:** H3a remained reported failed and H2b was pending.
The source diagnosis and requested profile behavior below supersede the previous
"not fixed" snapshots.

### Owner-requested H2b/H3a source correction (verification pending)

- Sprite inspection profile is now `inspect-v2`: Normal **60 approximate inspection
  ticks/s** (previous v1 was 15/s), explicit sprite maximum **8x / 480 ticks/s**.
  Models keep their existing 0.5x inspection scale and 4x limit. Legacy migration
  distinguishes v0 (original 30/s UI), v1 (15/s with 4x cap) and v2. Timing remains
  explicitly approximate and is not native-rate proof.
- Default DS-screen model preview now nearest-neighbor downscales the 256x192 frame
  to fit when the viewport is smaller than native size; it retains centered integer
  nearest-neighbor enlargement at >=1x. New marker regression exercises 180x150,
  below the former 256x192 test floor.
- Targeted: `Test-DqixPreviewTiming.ps1` **93 PASS**, `Test-DqixModelViewportResize.ps1`
  **29 PASS**, `Test-DqixNavigation.ps1` **42 PASS** (now uses task-owned temp startup
  cache and a unique task-owned model-cache subtree inside the legacy checkpoint's
  required workspace; that subtree is cleaned up), plus `CompileAll2.ps1` `compile ok`.
- Final registered gate after these source changes: **46 distinct suites PASS**, exit
  0, zero changed files during execution. Evidence:
  `%LOCALAPPDATA%\Temp\opencode\u3dc3c\acceptance.log` and sibling `result.json`.
- Owner still needs to confirm sprite rates and DS-screen viewport in the identified
  package. The owner attachment omitted build ID; latest package is listed in
  `owner-review-results-2026-10-21.md`.
- The first owner-requested timing+viewport full run counted the timing suite twice
  (47 rows / 46 distinct); that duplicate was removed and the final distinct rerun
  above is authoritative.

## Next work after pause

1. Record the returned gate result. Diagnose any concrete failure; do not discard
   rate-limited worker changes or trust old build hashes for the new tree.
2. Review fonts/startup and viewport/area changes independently; finish the missing
   model/scene implementation report. Retest real Ctrl+5, startup cancellation and
   the owner's actual area/context using bounded existing data, not new preparation.
3. Measure and fix sprite-only timing against the clarified 4x-to-Normal/8x request;
   do not change model timing based on the new positive owner report. Owner visual
   comparisons are not native timing proof.
4. Build a new identified development bundle only after stable checks; the existing
   `human-review-20261021-123246` bundle does NOT contain these owner-feedback fixes.
5. Request focused owner rechecks of Ctrl+5/relaunch, input, Guided help/review history,
   viewport/scene and actual DPI. H8 and independent second-person review remain open.

The owner's original research project and attached review were not modified.
No ROM preparation, cache clearing, broad file moves, commit or release occurred.
