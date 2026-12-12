# DQIX Asset Explorer 1.0: acceptance matrix

Owner: Agent 4, independent QA. Branch `v1/04-qa`, base commit `d170b84`.
Date: 2026-12-12. Environment: Windows (win32), Windows PowerShell 5.1, no ROM, no prepared
workspace, no `FONT_MASK_LIBRARY`, no `UNPACKED`, no `DQIX_DATA`, no release artifact in this
worktree. A skipped or deferred row is **not** a pass. A headless suite is **not** GUI proof.

Status words: `pass` (the named test ran here and met the expected result), `fail` (ran and did
not), `blocked` (cannot run here for an environmental reason, with the reason), `deferred` (a
later run or another agent must supply the input).

## Summary

| Area | Pass | Fail | Blocked | Deferred |
|------|------|------|---------|----------|
| Automated gates | 3 | 0 | 0 | 0 |
| Converter-bound suites | 1 | 0 | 0 | 0 |
| Build and launch artifact | 0 | 0 | 1 | 1 |
| Artifact runtime findings | 0 | 3 | 1 | 0 |
| Fresh-user flow | 0 | 0 | 4 | 0 |
| Failure and recovery | 0 | 0 | 0 | 6 |
| Export in other software | 0 | 0 | 4 | 0 |
| Visual acceptance | 0 | 0 | 1 | 0 |
| Public testing pack | 1 | 0 | 0 | 0 |

Totals: **4 pass, 3 fail, 9 blocked, 8 deferred** (24 rows). One **P0** is open (QA-03/F-00),
one **P1** candidate (F-03), and one **P2** (F-01). P0 and P1 block a public beta.

The counts are updated at the end of every QA run. The detail rows below are the record.

## Environment and tools

- Artifact tested: 136,742,912 bytes, SHA-256 `93bd5d8a…`, product version `1.0.0+c81f81a4`.
- Clean workspace: a copy of `C:\Users\johnn\Desktop\v1-acceptance\ws-clean` at
  `%LOCALAPPDATA%\v1-acceptance\ws-clean` (build `a5bbe96f69256d97/b-251d452f2153`). The copy was
  needed because a workspace on the Desktop cannot receive the launcher payload and its inherited
  ACL for another local group is refused as "not private".
- Blender 3.3, VLC 3.0.12, Microsoft Office (Excel), ImageMagick 7.1.0. All were already installed
  on this machine; nothing was installed system-wide.
- Evidence: `v1-acceptance\evidence\1280x720.png` (artifact refusal) and
  `%LOCALAPPDATA%\v1-acceptance\ws-clean\Diagnostics\selftest-pictures\` (folder build: library,
  texture at 1x and 2x, cell view, maps, audio, all files).

### What the folder build proved with the clean workspace

The folder build (`v1-acceptance\app`, same 1.0.0 line) opened the clean workspace copy and drew
Textures (real `jr_sub_chara_en` 256x96 preview), Maps (C01M0001 and its tile list), Audio and All
files. Its `-SelfTest` walk wrote pictures and then failed with `A wait of 120000 ms ended before
its condition arrived.` That is a headless self-test limit; it is **not** a release-artifact pass.

## Automated gates

| ID | Requirement | Test | Steps | Expected | Actual | Status |
|----|-------------|------|-------|----------|--------|--------|
| QA-01 | The registry agrees with both gates: every suite classified once, no doubled entry, no unregistered suite. | `tests\registry.json`, `Test-DqixTestRegistry.ps1` | `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixTestRegistry.ps1` | PASS: 240 scripts, 119 ROM-free suites, 12 data-bound suites, 5 unverified. | PASS: 2756 checks, 240 scripts, 119 ROM-free, 12 data-bound, 5 unverified. | pass |
| QA-02 | A suite that needs ROM-derived input never runs in the ROM-free gate, and a missing input is named, not counted as a pass. | `Test-DqixPublicReadiness.ps1`, `Test-DqixDataBoundReadiness.ps1` | Run both gates. | ROM-free gate lists its deferred suites by name and never counts them. Data-bound gate prints `DEFERRED: <suite>: missing <file>` and exits 0 only when all pass or defer. | After the converter was added to the test image: **12 suites, 4 passed, 8 deferred, 0 failed, exit 0**. The passes are `Test-DqixDarkMode.ps1`, `Test-DqixModelViewportResize.ps1`, `Test-DqixModelAutoLoad.ps1`, `Test-DqixModelThumbnails.ps1` (147 checks). | pass |
| QA-06 | No suite in the ROM-free gate needs an external tool that a clean checkout does not contain. | `Test-DqixPublicReadiness.ps1 -KeepGoing` | Run the gate on a clean checkout with no Apicula and no ROM data. | 119 suites pass; no suite fails for a missing input. | First run at `d170b84`: 122 suites, 119 passed, 3 failed: `Test-DqixModelViewportResize.ps1`, `Test-DqixModelAutoLoad.ps1`, `Test-DqixModelThumbnails.ps1`, all with `The verified Apicula converter is not beside the application`. Moved to the data-bound gate with `apicula-latest-windows\apicula.exe` as their named input, then the converter was copied from the repository into the QA worktree, as the owner directed. Rerun: **119 suites, 119 passed, 0 failed, 4 skip reports, exit 0**; the gate printed the 12 deferred names. | pass |

## Build and launch artifact

| ID | Requirement | Test | Steps | Expected | Actual | Status |
|----|-------------|------|-------|----------|--------|--------|
| QA-03 | The release artifact comes from Agent 1 and opens a prepared workspace from a clean folder. | Artifact from `C:\Users\johnn\Desktop\dqix modding\artifacts\DQIXAssetExplorer.exe` | Copy the exe to its own folder, run `-Workspace <clean copy>`, then the GUI. | The workspace opens and every section is usable. | Artifact **136,742,912 bytes**, SHA-256 `93bd5d8a4db82d6017d391b810cbce7225edd4afe12eaa950cd4ae60481745e0`, product version `1.0.0+c81f81a4`. It extracts its runtime under `<workspace>\Runtime\app\<hash>` and then refuses the workspace: `Use a dedicated data workspace: DQIX_DATA under a flat app, or data beside a marked app directory.` Refused twice on a writable `%LOCALAPPDATA%` workspace; screenshot `v1-acceptance\evidence\1280x720.png`. **P0.** | fail |
| QA-04 | One-file launch reports one clear reason and exits non-zero when it cannot write its workspace. | `tests/v1-01/Test-DqixSingleFileLaunch.ps1` | Run the suite against the artifact. | 22 checks, 0 failed. | Needs the artifact from QA-03. | deferred |
| QA-05 | Cancel of every export leaves no asset file and keeps its report. | `tests/v1-01/Test-DqixCancelSweep.ps1` | Run the sweep clean and under load with a prepared build. | 75 checks, 0 failed; acknowledged cancellations per family. | Needs a prepared build and the artifact. | deferred |

## Fresh-user flow

| ID | Requirement | Test | Steps | Expected | Actual | Status |
|----|-------------|------|-------|----------|--------|--------|
| QA-10 | A new user starts the artifact in a clean folder with no developer tools, picks the ROM, picks an empty workspace, and prepares it. | Manual | 1. Copy only the exe to `%TEMP%\dqix-qa\fresh`. 2. Clear `TEMP`-based caches. 3. Start it. 4. Pick the ROM. 5. Pick an empty folder. 6. Wait for preparation. | The window explains each step; preparation ends with a workspace it can open; no console window. | No artifact; no ROM data is available to this sandbox. | blocked: no artifact and no prepared input. |
| QA-11 | Every section opens and previews: Textures, Sprites, Maps, Models, Fonts, Symbols, Audio, Player Preview. | Manual | For each section, open it, select one item, look at the preview. | A picture or a stated metadata-only reason; no crash; no blank window. | Needs QA-10. | blocked: no workspace. |
| QA-12 | Close and reopen reuses the prepared workspace, including offline. | Manual | Close the tool. Disconnect the network. Start it again and open the same workspace. | It opens in seconds and shows the same assets. | Needs QA-10. | blocked |
| QA-13 | Every export produces a file that other software opens. | Manual | Export PNG, GIF, WAV, MP4, glTF, OBJ, CSV, JSON; open each in its reader. | Each file opens and shows the expected content. | Needs QA-10 and the readers. | blocked |

## Failure and recovery

| ID | Requirement | Test | Steps | Expected | Status |
|----|-------------|------|-------|----------|--------|
| QA-20 | Invalid ROM and unsupported revision are refused by name. | `Test-DqixRomCheckpoint.ps1`, manual | Pick a non-ROM file, then a ROM of the wrong region. | One clear refusal each; no workspace written. | deferred: suite needs no ROM but the GUI refusal is manual with the artifact. |
| QA-21 | Corrupt input is refused without a partial export. | Export suites | Corrupt a member and export. | A named error; destination absent. | deferred |
| QA-22 | No disk space stops preparation and leaves the old workspace. | Manual | Fill a small volume, prepare into it. | One clear error; old workspace unchanged. | deferred: needs a controlled volume. |
| QA-23 | Read-only destination and existing export files are refused. | `Test-DqixExportDestination.ps1` | Run the suite; also try a read-only folder. | 24 checks pass; a second export into the same folder throws. | deferred |
| QA-24 | A cancelled preparation and a cancelled export leave no half-written state; an interrupted app recovers on the next start. | `Test-DqixCancelSweep.ps1`, manual | Cancel each stage; kill the app during an export; restart. | No half-written workspace or export; the next start explains and recovers. | deferred |
| QA-25 | Unicode and long paths, a moved workspace, and two operations at once behave. | `Test-DqixRelocationSimulation.ps1`, `Test-DqixLockConcurrency.ps1`, manual | Use a 180-character path with non-ASCII letters; move the workspace; start two exports. | Paths work or are refused by name; a moved workspace is found or re-picked; the second operation is refused clearly. | deferred |

## Export in other software

| ID | Requirement | Test | Steps | Expected | Status |
|----|-------------|------|-------|----------|--------|
| QA-30 | glTF and animation open in Blender. | Manual | Export a model and a clip; import into Blender. | Mesh, material and clip are visible and named. | blocked: no workspace and Blender is not installed here. |
| QA-31 | PNG and GIF open in an image viewer. | Manual | Export one of each; open them. | Correct size and colours. | blocked |
| QA-32 | WAV and MP4 play in a player. | Manual | Export one of each; play them. | Audible sound, correct duration. | blocked |
| QA-33 | CSV opens in a spreadsheet; JSON and text are valid UTF-8. | Manual | Export, open in a spreadsheet and an editor. | Columns and rows match; no mojibake. | blocked |

## Visual acceptance

| ID | Requirement | Test | Steps | Expected | Status |
|----|-------------|------|-------|----------|--------|
| QA-40 | The window is usable at 1280x720, 1920x1080 and a high-resolution size, at 100, 125 and 150 percent scaling. | Manual, screenshots | For each size and scale, open every section and take a screenshot. | No clipped control, no overlap, readable text. | blocked: no artifact, no workspace, and this sandbox cannot show a window on the owner's desktop. |

## Findings from the first artifact run (severity per the classes below)

| ID | Finding | Steps | Actual | Status |
|----|---------|-------|--------|--------|
| F-00 | **P0: the one-file release artifact cannot open any prepared workspace.** | Run the artifact from its own folder with `-Workspace <workspace>`; the launcher extracts the app to `<workspace>\Runtime\app\<hash>`, then starts it with `DQIX_WORKSPACE`. | The child refuses with `Use a dedicated data workspace: DQIX_DATA under a flat app, or data beside a marked app directory.` Cause: `WorkspaceLocator.AssertPreparationWorkspace` rejects a workspace that contains the code directory, and the launcher always puts the code inside the workspace. Reproduced twice. The folder build (code beside the workspace) opens the same workspace and draws the panels, so the workspace and data are good. A public beta cannot ship with this. | fail (P0) |

| ID | Finding | Steps | Actual | Status |
|----|---------|-------|--------|--------|
| F-01 | The launcher cannot materialise its payload into a workspace that sits on the Desktop. | Start the artifact with `-Workspace C:\Users\johnn\Desktop\v1-acceptance\ws-clean`. | Repeated at two runs: `launcher: The application could not start: Access to the path '...\ws-clean\Runtime\app\.incoming-<hash>' is denied.` Exit 1, one clear line. A workspace under `%LOCALAPPDATA%` starts. The refusal is clear, but the wizard offers the Desktop as a normal place. **P2** (workaround: choose another folder) until the cause is proven on a normal machine. | fail (P2) |
| F-02 | A workspace whose cache carries an inherited access rule for another local group is refused: `Cache is not private/current-user owned.` | Copy the clean workspace to a normal folder and start. | The clean workspace on this Desktop inherits a `CodexSandboxUsers` read rule. The app refuses it by name. On a normal user Desktop the rule does not exist, so this may be sandbox-only. **P3** until reproduced on a normal machine. | blocked: sandbox ACL, not proven a product defect. |
| F-03 | An unreadable workspace pointer file crashes the app instead of a clear refusal. | Damage the access rule of `a5bbe96f69256d97\prepared-workspace.json`, then start with `-SelfTest`. | `Unhandled exception. System.UnauthorizedAccessException ... prepared-workspace.json is denied`, and the same for `checkpoint\viewer-checkpoint.json`; exit 127. The recovery rule says a damaged or unreadable workspace must be explained. **P1** if a normal user can reach it through a partial copy or a permission fault; no ordinary user path is proved yet. | fail (P1 candidate, needs a product fix or a proof that it is unreachable) |

## Public testing pack

| ID | Requirement | Test | Steps | Expected | Actual | Status |
|----|-------------|------|-------|----------|--------|--------|
| QA-50 | A nontechnical tester can start, test and report without building anything. | `docs/release/PUBLIC_TESTING_PACK.md` | Read the pack against the checklist. | Getting started, requirements, known issues, checklist, bug template, changelog and safe diagnostics are present and accurate for 1.0. | The pack is written with 22 checklist steps, a bug template and a diagnostics rule that excludes the ROM. | pass |

## Severity classes

- **P0 critical:** data loss, a corrupt or overwritten file, the tool writes outside its workspace,
  or a crash at first start.
- **P1 major:** a named feature cannot be used (a section does not open, an export is wrong or
  unreadable, preparation fails on a supported ROM).
- **P2 moderate:** a workaround exists; a wrong label, a slow step, a refusal that is too broad.
- **P3 minor:** cosmetic text, spacing, a missing tooltip.

P0 and P1 block a public beta. One P0 is open: the one-file artifact cannot open a prepared
workspace (F-00). One P1 candidate is open: an unreadable workspace pointer crashes the app
(F-03).

## Blocking finding

There is no release artifact from Agent 1 in the integration branch at `d170b84`, and no prepared
workspace or ROM-derived data on this sandbox. Fresh-user acceptance, export checks in other
software and visual evidence cannot start until Agent 1 publishes the artifact. This is a
dependency, not a product defect.
