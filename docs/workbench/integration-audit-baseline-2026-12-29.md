# Integration audit and baseline — 2026-12-29

Snapshot: `release/v1.0-integration` = `ba18be7801030f853e958998413672c67ff787cc` (2026-12-29 10:14:36 -0700). Remote `gitlab-dqix` refs fetched at the start of this audit. No merge, cherry-pick, full gate or release change was made.

Scratch folder: `J:\dqix-agent4-audit-2026-12-29` (`audit.py`, `audit.json`, `audit-summary.txt`; 112 KB). No scratch was written on C:.

The file `directives/master-directive-2026-12-29-integration.md` was not present on any fetched `gitlab-dqix` or `origin` ref at audit time. This report uses the task text.

## 1. Branch inventory

I see **23** unmerged `gitlab-dqix/work/*` branches, not 22. A branch is counted when it is not an ancestor of `release/v1.0-integration`. The extra branch may have been pushed after the user's check; the list below is the remote state at this audit.

| Branch | Head commit | Last date (-0700) | What it holds | Stale / superseded | Also touched by an active branch |
| --- | --- | --- | --- | --- | --- |
| `work/agent1` | `16e723966452f2ccf3f7e1ed8d3034491606adf2` | 2026-12-18 04:44:23 | 2 commits: portable textured OBJ bundles, glTF material/fidelity fixes, tests and evidence note | Stale; fully superseded (all commits patch-equivalent to release) | None |
| `work/agent1-gltf-geometry` | `b1b7decfd1c37a7bef5ff8da73b215f1cfb2a990` | 2026-12-18 05:18:42 | 1 commit: preview-space geometry and per-vertex GPU transforms in glTF exports | Stale; fully superseded | None |
| `work/agent1-native-decode-2026-12-29` | `0edee4860a2e92879706833cdd7e2b778aa292c6` | 2026-12-29 14:28:18 | Active A1: 15 commits; native candidate/decoder/NSBTX export, area parity, thumbnail split, measurements, scripts and audit JSON | Active; not stale | See section 2 (release-side `tests/registry.json`) |
| `work/agent2-gpu-playback-2026-12-29` | `e7916e7f47b1ac6083ab80f3c0c25a3a28d7ce36` | 2026-12-29 14:23:11 | Active A2: 9 commits; GPU routing for maps and static previews, profiling, parity probe, timing and incomplete-gate evidence | Active; not stale | `src/DqixDesktop/Models/DqixModelPreview.cs` (A3) |
| `work/agent2-incremental` | `67e1a0703a26cd737a959a329473270d8569140e` | 2026-12-18 09:34:35 | 1 commit: resource-level incremental processing and preparation cache model | Stale; fully superseded | `tests/registry.json` (A1) |
| `work/agent2-index-consistency` | `b51a6488dd23a77f83ebd18929eb989976e337fa` | 2026-12-18 10:40:56 | 1 commit: bind resource index to manifest hash and commit manifest last | Stale; fully superseded | None |
| `work/agent2-research-env-2026-12-29` | `bc5b4bd3f6a5534330222efee1337d8ca86dfcac` | 2026-12-29 08:25:02 | 2 commits: melonDS headless research harness note plus two Python trace scripts | Current docs/tooling; unmerged; not superseded | None |
| `work/agent2-wire-stages` | `6fbad384147fba98e41885b69642634e4431ba46` | 2026-12-18 12:31:22 | 1 commit: wire resource store into ROM preparation stages | Stale; fully superseded | `tests/registry.json` (A1) |
| `work/agent3` | `823522f0853ff304d47a21c207ba9638dc6bb442` | 2026-12-17 21:11:41 | 4 commits: canonical coverage ledger and old desktop viewer animation/layout/All Files fixes | Stale; 1 commit equivalent, 2 old commits unique (mostly superseded by later release/UI work) | `tests/registry.json` (A1); `docs/workbench/README.md` (A3) |
| `work/agent3-avalonia-ui-2026-12-29` | `55a5f93a230e32cc309f1d635e48498de3e5a875` | 2026-12-29 13:52:03 | Active A3: 32 commits; Avalonia shell, catalog/thumbnail services, launcher changes, UI proof and docs | Active; not stale | `DqixModelPreview.cs` (A2); `data/items-recipes/item-recipes-index.json` (A4) |
| `work/agent3-maps-render-2026-12-29` | `045aaf9e7981ab5814a84920325d96acd7b57789` | 2026-12-29 05:03:48 | 1 commit: map counts, link/render baseline scripts and baseline JSON/docs | Current measurement baseline; unmerged; not superseded | None |
| `work/agent3-real-viewer-checks` | `7c7cfd605ceb48dca4ce9d4f0ad9c48e2833e6ac` | 2026-12-18 09:02:56 | 1 commit: movie playback state and viewer lookup/nested/search fixes | Stale; fully superseded | `tests/registry.json` (A1) |
| `work/agent3-thumbnail-scheduler-2026-12-28` | `89ffe709245346783cb606d3d3361534fdd68f58` | 2026-12-28 14:11:49 | 1 commit: thumbnail derivative resize framing/count fix, test and phase-4 note | Unmerged unique fix from yesterday; not superseded by patch equivalence | None |
| `work/agent3-thumbnails` | `af3cb9d86fc4fbd46ad1d010015c00e693183439` | 2026-12-18 03:02:29 | 1 commit: memoize file hashes and cache-hit atlas work for 3D thumbnails | Stale; fully superseded | None |
| `work/agent4-coverage-modding-2026-12-29` | `3b04bfa99fa2a738f10abc11548251bd81722f9b` | 2026-12-29 05:42:26 | 5 commits: coverage ledger rebuild, All Files acceptance receipt, modification-workspace PoC, dashboard and `.gitignore` | Stale relative to the later release ledger; unique mod-workspace PoC remains unmerged | `.gitignore` (A3) |
| `work/agent4-gui-fixes` | `11cae5e4d105633282259b50500d6de4fe2d6ac2` | 2026-12-18 05:09:44 | 1 commit: GUI defects D-01, D-03 and D-04 from the 9e7e095 register | Stale; fully superseded | `tests/registry.json` (A1) |
| `work/agent4-items-2026-12-29` | `4423cb92a8b758a733e3a1427c9bfc837a9355ab` | 2026-12-29 11:35:59 | Active A4 (held): 10 commits; verified USA item/recipe/shop/alchemy data, equipment/tool roles and icons, tests and notes | Active; merge held for Jay's sell-price answer | `data/items-recipes/item-recipes-index.json` (A3) |
| `work/agent4-review-qa-2026-12-26` | `c128009a045f9992f1e7f13ccad31091b82c6873` | 2026-12-28 11:08:35 | 6 commits (3 unique): thumbnail QA baseline notes and old gate-audit pins 154 suites / 142 passed | Stale; gate-pin change superseded by current 156/144 pins; two QA notes unique/historical | None |
| `work/prep-pipeline-fixes` | `31b736f26d80ecedd36a7ce5e4d8888f74bb0838` | 2026-12-18 11:43:53 | 1 commit: refuse repair on stale stage keys and name missing inputs | Stale; fully superseded | None |
| `work/q3c-unsupported-rundown` | `f2846268e5af84a03af8a0ece4df1c66e6041a97` | 2026-12-22 11:50:20 | 1 commit: unsupported files and members rundown document | Stale docs-only; unique; not superseded | None |
| `work/q4-coverage-acceptance` | `f8bb94df61756c48aa626c9c8c82105e200b67ed` | 2026-12-21 19:21:57 | 3 commits: Q4 coverage baseline, gap tables and partial Windows acceptance notes | Stale docs-only; unique; not superseded | None |
| `work/q4-stabilization-qa` | `457250a215d912c91cc3477c9544c9775e7686c4` | 2026-12-24 22:06:46 | 3 commits: Phase 4 WAC stabilization QA reports and text evidence | Stale docs-only; unique; not superseded | None |
| `work/v1-unreferenced-research` | `561e52adad851dc884555ab595824188f5704099` | 2026-12-23 21:37:56 | 1 commit: unreferenced-gap proof TSV/docs and Python checker | Stale docs/research-only; unique; not superseded | None |

Fully superseded means `git cherry release branch` reports every commit as patch-equivalent (`-`). Nine branches meet that test: `work/agent1`, `work/agent1-gltf-geometry`, `work/agent2-incremental`, `work/agent2-index-consistency`, `work/agent2-wire-stages`, `work/agent3-real-viewer-checks`, `work/agent3-thumbnails`, `work/agent4-gui-fixes`, `work/prep-pipeline-fixes`.

## 2. Overlap list

### Active branch to active branch: 2 files

Only two files are changed by two or more active branches, when each branch is compared with its merge base to release.

| File | Branches | Conflicting interface |
| --- | --- | --- |
| `src/DqixDesktop/Models/DqixModelPreview.cs` | A2 (`work/agent2-gpu-playback-2026-12-29`), A3 (`work/agent3-avalonia-ui-2026-12-29`) | Real conflict. A2 adds GPU routing inside `DqixModelBrowser.RenderSoftwareFrame`, `DqixGpuViewport`, `GpuStatus`, backend metrics and a GPU bridge class (875 insertions). A3 changes `RenderCurrent` clip alpha fallback and adds `FitVisibleRasterContent`, which calls `RenderSoftwareFrame` and `BuildCamera` (154 insertions). The merge must keep A2's GPU route/fallback and A3's camera fit and clip-alpha path in one render flow. A3 is also behind release, which already changed this file in GPU slices 2-3. |
| `data/items-recipes/item-recipes-index.json` | A3, A4 (`work/agent4-items-2026-12-29`) | Real conflict. Both branches add the same path with different bytes. A3 has 755,780 bytes and 152 assertions; A4 has 1,377,715 bytes and 165 assertions. A4 adds top-level `equipment_style`, `equipment_visual_effect`, `equipment_asset_roles` and `tools_asset_roles`, plus per-item `asset_evidence`, `asset_role`, `asset_role_status`, `style`, `style_status`, `tool_icon` and `visual_effect`. A3's copy lacks those fields and has different counts. Resolution: use A4's index as canonical and make A3's consumer tolerate the added fields; do not let A3 overwrite A4's file. |

### Files named in the request: actual status

| File | Actual status |
| --- | --- |
| `data/character-assembly-index.json` | Not an active-branch overlap. Only A3 changes it relative its base (adds it); release already has it from merged Agent 2 character work. A3's blob is `a140e07a3cba8d0f6f1dcc4d88032c1cc8f3a2f4`, identical to release's blob, so no content conflict is expected. |
| `.gitignore` | Not an active-branch overlap. Only A3 changes it relative its base; release also changed it since A3's base. A3 adds dashboard includes near the data rules; release added a dashboard include and `DqixRenderBench` includes near the tools rules. A merge should remove the duplicate dashboard rule and keep both `DqixRenderBench` and `/dashboard/**`. The stale branch `work/agent4-coverage-modding-2026-12-29` also edits `.gitignore`. |
| `src/DqixDesktop/Models/DqixModelPreview.cs` | Real active overlap A2 + A3; see table above. |
| `src/DqixDesktop/Models/DqixModelRaster.cs` | Not an active-branch overlap. Only A3 changes it (camera bounds skip hidden or degenerate triangles). Release changed this file through GPU slice 2 (`de52540`), and Agent 2 owns the rasterizer in the proposed map. A3's edit is a release-side and ownership conflict risk. |
| `src/DqixDesktop/DqixModelResources.cs` | Not an active-branch overlap. No active branch changes it. Release changed it through GPU slices 2-3 (`de52540`, `3306eda`); A1/A3/A4 are behind that release point but do not touch the file. Stale branches `work/agent1` and `work/agent1-gltf-geometry` touch an older copy. |
| `data/items-recipes/item-recipes-index.json` | New active overlap A3 + A4; see table above. |

### Active branch to release changed-file overlap

A1, A3 and A4 are based on `b244752` and are behind release by 26 commits. A2 is based on `ba18be7` and is current.

| Active branch | Base | Behind release | Files changed by both branch and release since base |
| --- | --- | ---: | --- |
| A1 | `b244752` | 26 | `tests/registry.json` |
| A2 | `ba18be7` | 0 | none |
| A3 | `b244752` | 26 | `.gitignore`, `data/character-assembly-index.json`, `src/DqixDesktop/Models/DqixModelPreview.cs`, `src/DqixDesktop/Models/DqixModelRaster.cs` |
| A4 | `b244752` | 26 | none |

## 3. Ownership map check

Checked all 94 changed-file entries across the four active branches (92 unique paths, because two files are shared). Under the literal proposed map, 46 entries do not fit. The map has no owner for `docs/` or `artifacts/`.

### Agent 1 outliers (23 files)

- Generated measurement JSON with no map owner: `artifacts/apicula-independence-2026-12-29/candidate-contexts-200.json`, `.../candidate-paired-summary.json`, `.../candidate-stage-contexts-all.json`, `.../candidate-stage-paired-summary.json`.
- `data/*.json` assigned to Agent 4 by the map: `data/apicula-dependency-audit-2026-12-29.json`, `data/dqix-preparation-stages.json`.
- Docs with no map owner: `docs/workbench/apicula-dependency-audit-2026-12-29.md`, `docs/workbench/apicula-independence-2026-12-29.md`.
- Scripts/tests assigned to Agent 4 by the map: `scripts/Compare-DqixNativeTextureBanks.ps1`, `scripts/DqixCandidateBatchSelection.ps1`, `scripts/Export-DqixTextures.ps1`, `scripts/Inspect-DqixAreaParity.ps1`, `scripts/Inspect-DqixCandidateBatchEvidence.ps1`, `scripts/Inspect-DqixTextureBankComparison.ps1`, `scripts/Measure-DqixFullCandidateStage.ps1`, `scripts/Measure-DqixNativeCandidateBatch.ps1`, `scripts/Measure-DqixNativeModelThumbnailBatch.ps1`, `scripts/Measure-DqixNativeModelThumbnailStage.ps1`, `scripts/Test-DqixApiculaAuditJson.ps1`, `scripts/Test-DqixNativeCandidateBindings.ps1`, `scripts/Test-DqixStageWiringCandidates.ps1`, `tests/agent1/Test-DqixCandidateBatchSelector.ps1`, `tests/registry.json`.

Agent 1 fits the map for 3 files: `src/DqixDesktop/Graphics/DqixTextureEvidence.cs`, `src/DqixDesktop/Preparation/CandidateNitro.cs`, `src/DqixDesktop/Preparation/DqixNativeNitroPatternReader.cs`.

### Agent 2 outliers (6 files)

- Docs with no map owner: `docs/workbench/rendering-gpu-slice3-2026-12-29.md`, `docs/workbench/routed-gpu-evidence-2026-12-29.md`.
- Scripts/tests assigned to Agent 4 by the map: `scripts/Measure-DqixMapFirstFrame.ps1`, `scripts/Measure-DqixPlayback.ps1`, `scripts/Test-DqixAreaScenes.ps1`, `scripts/Test-DqixRoutedGpuParity.ps1`.

Agent 2 fits the map for 5 files: `src/DqixRendering.OpenGL/OpenGLRenderBackend.cs`, `src/DqixRendering.OpenGL/WglContext.cs`, `src/DqixRendering/RenderContract.cs`, `src/DqixDesktop/Models/DqixModelPreview.cs` and `src/DqixDesktop/Maps/DqixAreaScenes.cs` (GPU routing).

### Agent 3 outliers (11 files)

- Root/ignore file with no map owner: `.gitignore`.
- Dashboard/data files assigned to Agent 4 by the map: `dashboard/agent-3.json`, `data/character-assembly-index.json`, `data/items-recipes/item-recipes-index.json`.
- Docs with no map owner: `docs/workbench/README.md`, `docs/workbench/avalonia-shell-2026-12-29.md`.
- Scripts/tests assigned to Agent 4 by the map: `scripts/Publish-DqixAvaloniaPortable.ps1` (launcher-adjacent; map needs to say whether publish scripts belong to Agent 3 or Agent 4), `scripts/Test-DqixClipPartAlphaFallback.ps1`, `tests/qa/Invoke-DqixAvaloniaShellUiProof.ps1`.
- Renderer/rasterizer source assigned to Agent 2 by the map: `src/DqixDesktop/Models/DqixModelPreview.cs`, `src/DqixDesktop/Models/DqixModelRaster.cs`.

Agent 3 fits the map for 35 files: `src/DqixAvalonia/**` (33 files) and `src/DqixLauncher/DqixLauncher.csproj`, `src/DqixLauncher/Program.cs`.

### Agent 4 outliers (6 files)

- App source not named in the map: `src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs` (semantic data code; should be explicitly assigned to Agent 4 if semantic data stays in its scope).
- Docs/specs and workbench notes with no map owner: `docs/specs/item-prices.md`, `docs/specs/items-table.md`, `docs/specs/item-recipes-verified-2026-12-29.md`, `docs/workbench/agent4-items-merge-note-2026-12-29.md`, `docs/workbench/shell-acceptance-2026-12-29.md`.

Agent 4 fits the map for 5 files: `data/items-recipes/item-recipes-index.json` and the four `tests/tables/...` files.

### Corrected ownership proposal

- **Agent 1:** native decode/preparation source, `data/dqix-preparation-stages.json` (prep-stage metadata, not generic Agent 4 data), and its feature-specific decode measurement scripts/tests under `scripts/` and `tests/agent1/` if the map allows feature owners to own their probes. Move or explicitly own the `artifacts/apicula-independence-2026-12-29/*.json` measurement files; they should not stay as unowned committed artifacts.
- **Agent 2:** all renderer/rasterizer/GPU code, including `DqixModelPreview.cs`, `DqixModelRaster.cs`, `DqixAreaScenes.cs`, `src/DqixRendering*`. A3's edits to `DqixModelPreview.cs` and `DqixModelRaster.cs` must be handed to Agent 2 or split into non-conflicting hooks; A2 should own the combined GPU/camera flow.
- **Agent 3:** `src/DqixAvalonia/**`, `src/DqixLauncher/**`, and `scripts/Publish-DqixAvaloniaPortable.ps1`. A3 must drop its copies of `data/character-assembly-index.json` and `data/items-recipes/item-recipes-index.json`; release/A4 owns them and the blobs are already on release/A4.
- **Agent 4:** canonical `data/**/*.json`, including both item/character index files; shared tests, gate registry and QA harnesses; semantic data/code (`src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs`); `dashboard/*.json` and `.gitignore` dashboard allowlist; and the QA/data reports in `docs/specs/` and `docs/workbench/`. Feature owners may write their own workbench evidence notes, but shared index files and `.gitignore` should have one owner.
- **Docs:** assign every active agent its own workbench note; assign shared specs to Agent 4. The literal map should name `docs/` and `artifacts/` so files are not unowned.

## 4. CI and runner

`dqix-windows-jay-pc` (GitLab runner id `61380268`, project `90268046`, tag `windows`, executor `shell`, concurrency 1, folder `C:\Users\johnn\Desktop\dqix-runner`) is offline. Jobs queue and report `stuck_pending_no_matching_runners` because no online runner has the required `windows` tag. The runner prerequisites are PowerShell 5.1, git 2.30 or newer, .NET SDK `10.0.405` at `%LOCALAPPDATA%\dotnet10\dotnet.exe`, at least 2 GB free on C:, and the pinned Apicula/FFmpeg inputs.

### Local validation while the runner is down

| CI job | Local replacement | Notes |
| --- | --- | --- |
| `smoke:runner` | `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Show-RunnerFacts.ps1` | Read-only facts check. Ran at `4423cb9`: PASS (PowerShell 5.1.26100.10248, git 2.56.0.windows.2, SDK 10.0.405, 4.27 GB free, commit `4423cb9`). |
| `docs:check` | `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Run-DqixPipeline.ps1 -Stage docs` | Same docs stage as CI. |
| `validate:repository` | `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Get-DqixToolchain.ps1` then `.\ci\Run-DqixPipeline.ps1 -Stage validate` | Toolchain check may read/download pinned tools; do not run in a shared workspace without approval. |
| `build:desktop` | `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Run-DqixPipeline.ps1 -Stage build` | Builds win-x64 desktop project; no release packaging. |
| `test:rom-free-gate` | `.\ci\Invoke-DqixGateJob.ps1` (scoped) or `.\scripts\Test-DqixPublicReadiness.ps1` (full gate) | **Not run in this piece.** Agent 3 is running a gate; two gates break each other. Run only one gate at a time, after Agent 3 finishes. |
| `package:portable` | `.\ci\Run-DqixPipeline.ps1 -Stage package` then `.\ci\Save-DqixArtifact.ps1` | Writes `C:\ci\artifacts` and builds a 300 MB exe; requires explicit approval. Not run. |
| `accept:release` | `.\ci\Run-DqixPipeline.ps1 -Stage accept -ConfirmAcceptance` | Manual human gate only; not run. |
| Coverage ledger phase of the gate | `tests/coverage/Verify-DqixCoverageLedger.ps1` or `ci/Invoke-DqixGateJob.ps1` when coverage/manifest paths change | Same ledger verifier the CI script invokes. |

Local runs replace the commands but not GitLab pipeline state, job isolation, artifact retention, JUnit reporting or runner identity. CI stays unverified until the runner returns. Do not run package/accept or two full gates at once.

### Steps for Jay to bring the runner back on his PC

1. Sign in as `johnn` on the PC and open Windows PowerShell 5.1 (`powershell.exe`).
2. Go to the runner folder: `cd C:\Users\johnn\Desktop\dqix-runner`. Check its status with `.\gitlab-runner.exe status` (or `.\gitlab-runner.exe list`). Do not delete `config.toml`.
3. If the runner is installed as a Windows service, check `Get-Service gitlab-runner`; start it with `Start-Service gitlab-runner` if stopped. If it runs interactively, start it in a persistent PowerShell window with `.\gitlab-runner.exe run` and leave the window open.
4. Open the GitLab project `ojsauce-group2/dqix-asset-explorer` (project id `90268046`) at Settings > CI/CD > Runners. Confirm runner `61380268` is online, active, project-scoped, tagged `windows`, executor `shell`. Un-pause it if paused.
5. If the runner is unregistered or its token is invalid, use the current project runner authentication token from GitLab to register it again with tag `windows`, executor `shell`, and concurrency 1. Keep the token out of commits and chat. Run it under the `johnn` account so it sees `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe`.
6. Check host prerequisites: PowerShell 5.1, git 2.30 or newer, .NET SDK `10.0.405`, at least 2 GB free on C:, pinned `apicula-latest-windows\apicula.exe`, and pinned `tools\ffmpeg\ffmpeg.exe` or tool cache `C:\ci\toolcache`. Run `ci\Show-RunnerFacts.ps1`; expect `RUNNER FACTS: PASS`.
7. Push a test commit or start a small pipeline and confirm `smoke:runner` runs and passes. Check the runner console/service log for the cause if a job stays pending or fails. Do not start `package:portable` or `accept:release` while another gate is running.
