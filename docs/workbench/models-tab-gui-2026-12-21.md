# Models tab GUI work (`work/agent1-models-gui`, `c009dd3`): merge, gate, visual acceptance and test build (2026-12-21)

## Branch and merge

- Branch `work/agent1-models-gui` at `c009dd38d115d25d2af92996eaa6d45eb6bd1041` (`c009dd3`), one commit based on `a40158a4fadf612b2c2fa5657564a7aba4c53744`; pushed to both `gitlab-dqix` and `origin`.
- Branch diff (`git diff a40158a c009dd3`): 8 files, 780 insertions, 111 deletions: `DqixModelPreview.cs`, `src/DqixDesktop/DqixModelResources.cs`, `src/DqixDesktop/DqixTextureCatalog.cs`, `src/DqixDesktop/DqixTextureViewer.cs`, `Test-DqixModelAutoLoad.ps1`, `Test-DqixModelThumbnails.ps1`, `Test-DqixModelViewportResize.ps1`, `tests/workbench/helper-port-drift.json`.
- What it changes: a Models tab "Filter by" group selector (All, Effects, Characters, Monsters, Event, Maps / environments, UI, Items & equipment, Unclassified; from catalog Categories and existing catalog source rules, nothing guessed); a background thumbnail prewarm worker (current page first, then remaining filtered rows, then all other indexed models; skips rejected, ready, pending and failed rows; cancels on filter, page, layout, suspend and shutdown); a mesh part selector that defaults to "No selection" so no part outline or wireframes show until switched on; an animations panel hidden by default behind an "Animations panel" checkbox with a two-column layout that fits at 180 and 240 height; and compacted preview controls that fit without a vertical scrollbar at 900 x 567.
- Review: full diff read. No guard or comparison was weakened; added tests assert the new behavior more strongly; `helper-port-drift.json` was regenerated with the new source hashes and line counts. `git merge-tree --write-tree release/v1.0-integration work/agent1-models-gui` exited 0 with no conflicts.
- Release head when fetched: `bf3be8c8d59a56334a3f1e4abb7505ea0d9b0c62`, the docs commit after `18e4785` (`18e4785` is an ancestor), while the branch was `c009dd3`. Merged with `git merge --no-ff work/agent1-models-gui`; merge commit `40a480b8a6dc47dcec87904de7d1d43b4f8fda1f` (tree `0059a0f8fc158bd96322767b61105489686bf70c`), pushed to `gitlab-dqix` then `origin`.
- While this job waited for Agent 3's preparation, another chat committed docs-only `2e562b04a5c19eb2012b43912ffe6b450ad5932f` on top of `40a480b` and pushed it. `40a480b` is its ancestor. The gate and the test build below are at head `2e562b0`.

## Test results reported by the branch

Branch run (not repeated in this job):

| Suite | Result |
|---|---|
| `Test-DqixModelViewportResize.ps1` | PASS, 56 assertions |
| `Test-DqixModelThumbnails.ps1` | PASS, 164 assertions |
| `Test-DqixModelAutoLoad.ps1` | PASS, 262 assertions |
| `Test-DqixThumbnailShutdown.ps1` | PASS, 63 assertions |
| `Test-DqixExportSafety.ps1` | PASS, 22 assertions |
| `Test-DqixDarkMode.ps1` | PASS, 33 assertions |
| `Test-DqixHelperDrift.ps1` | PASS, 65 assertions (after regenerating `tests/workbench/helper-port-drift.json`) |
| `Test-DqixModelPreview.ps1` | **NOT RUN**. The branch report says the prepared checkpoint path is missing in that worktree. It is classified `real-checkpoint` (`Gate: false`), is not in the 145-suite ROM-free gate, and is not a pass. |

## ROM-free gate on the merged head

- Before head: `2e562b04a5c19eb2012b43912ffe6b450ad5932f`, tree `964a32eee7fcb9c8942676e69f34a2eae39b1e9b`, clean `git status` (0 tracked changes). Worktree: `C:\Users\johnn\Desktop\dqix-wt\master`.
- The gate started only after Agent 3's timed preparation ended: `C:\Users\johnn\Desktop\v1-acceptance\agent3-real-rom-2026-12-21\logs\interrupt2-resume.exit` says `exit=0` (15:34 local). The preparation was not touched. The runner's CI `test:rom-free-gate` job on `40a480b` had already finished too.
- Command: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1`.
- Result: **PASS**, exit 0: `PASS: all 145 ROM-free readiness suites with 14 skip report(s). Local-ROM clean-room validation remains a separate mandatory binary release gate.`
  - Suites: **145 total: 136 ran, 9 skipped, 0 failed**. Gate total **483,416 ms** (wall 22:34:49Z to 22:42:52Z).
  - Registry suite: `PASS: 3175 test registry checks (278 scripts, 14 drivers, 145 gate suites, 5 unverified).`
  - Log: `C:\Users\johnn\Desktop\v1-acceptance\gate-models-2e562b0-2026-12-21\gate-romfree.log`.
- Model-related suites that ran in the gate and passed: `Test-DqixModelViewportResize.ps1` (42,278 ms), `Test-DqixModelAutoLoad.ps1` (31,689 ms), `Test-DqixModelThumbnails.ps1` (23,852 ms), `Test-DqixDarkMode.ps1` (27,168 ms), `Test-DqixHelperDrift.ps1` (8,880 ms). `Test-DqixExportSafety.ps1` and `Test-DqixThumbnailShutdown.ps1` are not gate suites (`Gate: false`); they did not run in this gate and are only reported by the branch. `Test-DqixModelPreview.ps1` did not run and is not a pass.
- Skipped 9 suites (not passes; same fixture-dependent suites as the previous 145-suite gate): `Test-DqixPreviewBackground.ps1`, `Test-DqixOptionalFonts.ps1`, `Test-DqixFontSealedExport.ps1`, `Test-DqixGpcVerifier.ps1`, `Test-DqixOverlayEvidence.ps1`, `Test-DqixPlayerPreviewRealSample.ps1`, `Test-DqixPlayerPreviewWorkspaceInventory.ps1`, `Test-DqixTextureCoverage.ps1`, `Test-DqixTextureEvidence.ps1`.
- After head: `2e562b04a5c19eb2012b43912ffe6b450ad5932f`, clean `git status` (0 tracked changes). Every check was kept: 145 total, 136 ran, 9 skipped, 0 failed.

## Manual visual acceptance: `273cf23` only, not `c009dd3`

- Jay's word: "passes" for the Models tab at **1350 x 850 at 150% scaling** on his screen.
- The window he looked at was `C:\ci\artifacts\DQIXAssetExplorer-273cf233f129\DQIXAssetExplorer.exe`, the test build from `273cf233f1291660a45aa430e189640302f37331` (`273cf23`, 2026-12-20; exe 162,816 bytes, SHA-256 `2c09b231aef3923125a0a4df98315cfe8fec6a36391845110127eeb894afc2c1`).
- That build contains none of the `c009dd3` Models tab changes. Its DLL does not contain `DqixModelCatalogGroups`, `Animations panel`, `ModelAnimationsPanel`, `Prewarm` or `CatalogGroup` (checked by string search). It predates `c009dd3`.
- Therefore the 1350 x 850 at 150% scaling pass applies to the `273cf23` build only. The `c009dd3` Models tab changes are **NOT visually checked yet**. No exe from `c009dd3` existed before this job.
- The test build below is for that visual check. A visual pass must name the build Jay actually looked at.

## Test build for Jay (merged head `2e562b0`)

- Source tree: `C:\Users\johnn\Desktop\dqix-wt\master` at `2e562b04a5c19eb2012b43912ffe6b450ad5932f`, clean tracked tree at build time. This head contains the `c009dd3` Models tab changes (merge `40a480b`).
- Build command: `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64 -p:SourceCommit=2e562b04a5c19eb2012b43912ffe6b450ad5932f --nologo`.
- Build result: exit 0, 0 errors, 12 warnings, 34.95 s; build log `C:\Users\johnn\Desktop\v1-acceptance\build-models-2e562b0-2026-12-21\build.log`. Manifest beside exe: 13 stages.
- Folder for Jay: `C:\ci\artifacts\DQIXAssetExplorer-2e562b04a5c1` (full Release app folder copied from `src\DqixDesktop\bin\Release\net10.0-windows\win-x64`; 25 files; 148,571,360 bytes total).
- Exe: `DQIXAssetExplorer.exe`, **162,816 bytes**, SHA-256 `3fbab1e1acabd10b0d81d645e0cefec964496bca9deae1fb0a19edd2aa2946c6` (matches the built file).
- App DLL: `DQIXAssetExplorer.dll`, 145,853,952 bytes, SHA-256 `0a88b60520b9cea0a6497d4e4ad72ec0c3b0db05b8680d7bd3cabad2ad61ece0`. It is larger than the `273cf23` DLL (6,561,280 bytes) because this worktree has `tools\ffmpeg\ffmpeg.exe` and the project embeds it. The new Models tab strings (`DqixModelCatalogGroups`, `CatalogGroup`, `Animations panel`, `ModelAnimationsPanel`, `Prewarm`) are present in this DLL.
- Version report from the copied exe: `DQIX Asset Explorer 0.8.0+2e562b04a5c19eb2012b43912ffe6b450ad5932f.2e562b04a5c19eb2012b43912ffe6b450ad5932f`.
- No single-file portable package was produced. No release tag was created or changed. No version text changed (product version stays `0.8.0`).

## CI observed in the runner log

- The runner picked up the push of `40a480b`: `smoke:runner` (job 19198080798), `validate:repository` (19198080799), `build:desktop` (19198080800) and `test:rom-free-gate` (19198080801) all succeeded. The `test:rom-free-gate` summary reads `gate 145 suites, 0 failure(s), 15 skip report(s), exit 0`, commit `40a480b8a6dc47dcec87904de7d1d43b4f8fda1f` (`C:\ci\builds\fRxsGaO6U\0\ojsauce-group2\dqix-asset-explorer\dist\gate-summary.txt`). CI reports 15 skip reports because that checkout has no Release DLL, so one extra suite skips there. Full GitLab pipeline status was not checked from this PC (private project, no API token or `glab` client here).
- The docs-only head `2e562b0` was pushed by another chat; the local gate above is the gate recorded for `2e562b0`.
