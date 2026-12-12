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
| Build and launch artifact | 1 | 1 | 0 | 0 |
| Artifact runtime findings | 0 | 2 | 1 | 0 |
| Fresh-user flow | 0 | 0 | 4 | 0 |
| Failure and recovery | 2 | 2 | 0 | 1 (1 partial) |
| JSON text rule | 0 | 1 | 0 | 0 |
| Export in other software | 3 | 0 | 1 | 0 |
| Visual acceptance | 0 | 0 | 1 | 0 |
| Public testing pack | 1 | 0 | 0 | 0 |

Totals: **10 pass, 6 fail, 6 blocked, 2 deferred and 2 partial** (26 rows). Findings:
**P0** (QA-03 the artifact's workspace guard; F-09 the next start's exception mode), **P1** (F-03
unreadable workspace file, F-05 export destination, F-08 refusals that name the wrong thing),
**P2** (F-01 launcher payload on a Desktop workspace, F-02 non-private cache, F-06 restart, F-07
damaged model) and **P3** (F-04, a JSON BOM). P0 and P1 block a public beta.

The counts are updated at the end of every QA run. The detail rows below are the record.

A row whose input is the synthetic dataset says `(synthetic)` and is counted in its own table, not
in the 26 real-input rows. Synthetic evidence never turns a real-ROM, artifact or GUI row into a
pass. See **QA-05 synthetic acceptance dataset** below.

Probe status (2026-12-12): `-ScaleProbe` from `v1/04-shell` @ `e8d56d5` ran on the clean workspace
and printed 45 page lines with `SCALE CHECKS: 0 finding(s)`. `-ExportChecks` from the same build
**did not finish**: three runs (600 s, 420 s and 240 s caps) printed nothing and made no
`v1-04-export-check-*` folder, so the mode cannot serve as QA evidence yet. Its waits are not
changed. The export evidence in QA-30 to QA-33 stays the folder-build checks with ImageMagick,
Excel, ffmpeg and VLC. On folder build `292fc04e…` (source `437244b`) the mode is **no longer
silent**: it printed five lines (444 characters) and then stopped producing output. A 900 s run was
killed at the budget; the last line is `Resolved rows: 268, map rows: 268`, no `GAMEPLAY rows` line
appeared, and no save folder was made. The mode is therefore not evidence, and the first long
operation after the row count has no progress line.

## Artifact identity (Master Directive QA-01)

| Item | Value |
|------|-------|
| Product version | `1.0.0+c81f81a4` |
| Size | 136,742,912 bytes |
| SHA-256 | `93bd5d8a4db82d6017d391b810cbce7225edd4afe12eaa950cd4ae60481745e0` |
| Source commit | `d170b84` (integration branch at publication) |
| Build environment | Windows x64, .NET single-file publish, by Agent 1 |
| Test environment | Windows, 1920x1080 at 100 percent, 6.4 GB free, owner's machine |
| Workspace | `%LOCALAPPDATA%\v1-acceptance\ws-clean` (build `a5bbe96f69256d97/b-251d452f2153`) |

Rule: evidence from one executable never counts for another. Every row that came from the folder
build says `(folder build)` in its evidence cell. The folder build is
`v1-acceptance\app\DQIXAssetExplorer.exe`, 162,816 bytes, SHA-256
`78340cd3dde15af2ee4d0b93cf6be17caae5c8592cf51598dcc92d0c354f56cf`.

## Newest folder build: integration 437244b

Built here from the integration worktree (`release/v1.0-integration` @ `437244b`) with
`Build-DqixBundle.ps1`, so the newest code could be retested while the artifact is pending.

| Item | Value |
|------|-------|
| Path | `C:\Users\johnn\Desktop\v1-acceptance\builds\DQIXAssetExplorer-437244b-437244b\DQIXAssetExplorer.exe` |
| Size | 162,816 bytes |
| SHA-256 | `292fc04eabb1f9a86759a17da76cbfec7d0b0bbdbe7d9919965096ac2079dcb8` |
| Source | `437244b`, `net10.0-windows`, 355 files, 295 MB |
| Receipt | `known-defects-437244b-2026-12-12.txt` |

Defect retest with the committed synthetic model (`tests\qa\Check-DqixKnownDefects.ps1`):

| Defect | State | Fact |
|--------|-------|------|
| D-2 unreadable workspace metadata | **MISNAMED** | exit 2, one sentence, no stack: `Cannot write to ...prepared-workspace.json. That folder is read-only or another program holds it.` A denied read is reported as a write. The crash (F-03) is gone. |
| D-3 read-only export destination | **ABSENT** | exit 2, one sentence: `Cannot write to ...\readonly. That folder is read-only or another program holds it. Choose an empty folder you can write to, then run again.` F-05(a) is fixed on this build. |
| D-4 used export destination | **MISNAMED** | exit 2: `Cannot use ...\used. Its contents are not readable as a prepared workspace or checkpoint.` The real sentence, `already holds files`, is dropped. F-08. |
| D-5 corrupt model | **MISNAMED** | exit 2, destination absent, `Cannot use the path in the message below...`. The cause is dropped. F-08. |
| D-6 self-test stops with no diagnostics | **REPRODUCED** | 60 s: no stdout, no stderr, no `SELFTEST.txt`, no report; killed. This is a fault, not an unknown: the run stops before it prints its first stage line. What Agent 1 must add: one flushed line before each wait, the wait's condition and budget at the start, and the elapsed time on timeout. |
| D-7 export checks | **FAIL (no completion)** | 900 s budget: killed at the budget. 5 lines, 444 characters; last line `Resolved rows: 268, map rows: 268`; no `GAMEPLAY rows` line and no save folder. The mode resolves the rows and then prints nothing for 15 minutes. |
| D-9 refusal wording (F-08) | **REPRODUCED** | Exact sentence check, five cases, every build: **1 of 5 matches the expected text**. F-05a matches to the character. F-05b, F-07, F-03 and F-02 differ; `SEEN:` and `EXPECTED:` print for each. `Test-DqixReleaseSafety.ps1 -Release -Build … -Workspace …` exits 1 on the first difference, so 1 of 5 cannot sign off. |

This build is **not** the artifact. Nothing in this table changes an artifact row, and the artifact
rows stay blocked until a new hash lands.

The wording rule is now a number per build, not a reading: `Check-DqixKnownDefects.ps1` prints one
`WORDING` line per case (path, attempt, reason) and `WORDING: n of 5 refusals meet the rule`, then
`DEFECT D-9 ... => REPRODUCED` while any case fails. `Check-DqixRefusalWording.ps1` runs the same
five cases from the same file, `DqixRefusalCases.ps1`, and writes a receipt.

### The fresh-user path, as one script

`Run-DqixFreshUser.ps1` makes a new empty workspace and a new ROM copy (SHA-256 checked), starts the
build on a private desktop, and prints one line per first-user step with a budget. On `437244b` and
on `d8624d7` alike: **2 pass, 0 fail, 7 blocked**, exit 2. The first window a new user gets is
`DQIX Asset Explorer - prepare a workspace`, and it needs a click, so the run stops there.

A step that prints nothing inside its budget fails with its own name. Proof, with an exe that never
opens a window: `[FAIL] 3 window start: no window with text within 12 s (process alive)`, exit 1
(receipt `freshuser-silence-2026-12-12.txt`). Exit 0 means all nine steps passed, 1 means a failure,
2 means a step was blocked, so a blocked run cannot read as a pass.

### What changed between the two folder builds

- A read-only export destination is now refused in one sentence instead of a stack trace (F-05a).
- An unreadable workspace pointer now gives one sentence instead of a crash (F-03).
- The glTF writer now binds the texture of the synthetic model: the Dec 10 build wrote `0 image(s)
  and 0 material(s)`, this build writes `1 image(s) and 1 material(s), 1 of 1 mesh(es) textured`.
  Both runs used the same committed dataset, so the difference is in the build. No retail asset was
  re-exported, so this is a build-to-build observation, not a withdrawn pass.
- Both new sentences in the export path are wrong for their case. See F-08.

### Integration head d8624d7: the guard is fixed, a new start failure replaces it

I also built the integration head here: 356 files, exe 162,816 bytes, SHA-256
`b3dc1a348f2f5d33f181a2088d62604d6c7d516f006695032889a08894c321ef`. The same two start calls, on
the same workspace, on a private desktop (`Compare-DqixStartPaths.ps1`; receipt
`start-paths-head-2026-12-12.txt`):

- The normal start **opens the workspace**: the viewer window `DQIX private library - original images
  and previews` is created. The guard accepts `<ws>\Runtime\app\<hash>` as app-managed data.
- A dialog still blocks the start: `DQIX Asset Explorer could not start.` then `Thread exception mode
  cannot be changed once any Controls are created on the thread.` That is
  `Application.SetUnhandledExceptionMode` called after a control exists. **F-09, P0.**
- `-SelfTest` opens the workspace and fails only at the 120 s map wait, exit 1.

Full comparison and the code path: `docs\release\P0-COMPARISON.md`.

## QA-05 synthetic acceptance dataset

A dataset of my own making, with no game content, committed with its generator and a manifest:
`tests\qa\synthetic\` (5 files, 2,868 bytes). It goes through the real readers and writers, so the
checks run with no ROM and no prepared workspace and finish in seconds. It supplements real-ROM
acceptance and never replaces it.

One line:

```
powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests\qa\Run-DqixSyntheticAcceptance.ps1 -Exe <build>\DQIXAssetExplorer.exe
```

Result on the newest folder build (`292fc04e…`): **14 of 16 checks pass**. The two failures are one
cause, F-08 (a damaged model and a used folder both get the workspace sentence). Receipt:
`synthetic-acceptance-2026-12-12.txt`.

| ID | Requirement | Test | Actual | Status |
|----|-------------|------|--------|--------|
| SYN-1 | The committed bytes decode through the real readers: model, sibling bank, clip. | `Run-DqixSyntheticAcceptance.ps1` | 1 node, 1 shape, 4 vertices, 6 indices; texture `unit` 8x8 bound; clip 4 frames, 1 track. | pass (synthetic) |
| SYN-2 | The real writers produce files another program can read: glTF, PNG, OBJ, text. | same | glTF 2.0: 2 nodes, 1 mesh, 2 triangles, 1 image, 1 material, 1 animation with 3 channels; PNG 8x8 decodes to 128,128,128 with 2 transparent texels; OBJ 4 `v` and 2 `f` lines plus MTL and skeleton; text 2 rows in TXT, JSON and CSV. | pass (synthetic) |
| SYN-3 | The package reader lists named members and extracts one byte for byte. | same | NARC: 4 members, 4 named; member 0 equals `unit.nsbmd` (SHA-256 `a0c69c03…`). | pass (synthetic) |
| SYN-4 | A damaged model and a used destination are refused by name, with no destination written. | same | Both refused, exit 2, no destination; both sentences name a workspace, not the cause. | fail (F-08) |

Synthetic rows: **3 pass, 1 fail**.

What the dataset can and cannot support is listed in `tests\qa\synthetic\README.md`. In short: it
supports the export and refusal rows above; it cannot support a GUI preview, a map, a sequence, a
movie, the fresh-user flow or the artifact.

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

### The -SelfTest 120-second wait

The wait is `PumpUntil(picker.Items.Count > 0, 120000)` in `DqixTextureViewer.RunSelfTest`
(the map picker). It is a deliberate two-minute limit, not a deadlock: the pictures up to
`05-all-files.png` were written at the same minute, and the map panel was still showing
`Preparing a map view`. The self-test reports the limit as FAIL, which is the documented rule
("a failure to report, not a wait to extend"). On this workspace copy the map picker did not fill
in two minutes; whether it fills in five is unknown and is not claimed.

### What the folder build proved with the clean workspace

The folder build (`v1-acceptance\app`, same 1.0.0 line) opened the clean workspace copy and drew
Textures (real `jr_sub_chara_en` 256x96 preview), Maps (C01M0001 and its tile list), Audio and All
files. Its `-SelfTest` walk wrote pictures and then failed with `A wait of 120000 ms ended before
its condition arrived.` That is a headless self-test limit; it is **not** a release-artifact pass.

The same build exported, and other software read the files: a textured glTF (2 meshes), two PNGs,
a 15-second mono 32 kHz WAV, a 19-second 256x192 MP4 at 15 fps, and a 79,366-row CSV opened in
Excel. See QA-30 to QA-33.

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
| QA-04 | One-file launch reports one clear reason and exits non-zero when it cannot write its workspace. | `tests/v1-01/Test-DqixSingleFileLaunch.ps1` | Run the suite against the artifact. | All checks pass. | **Pass:** the artifact was copied to `v1-04\artifacts` and the suite printed `checks 20 failed 0` in 7,416 ms (the row expected 22 checks; the suite has 20). | pass |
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
| QA-20 | Invalid ROM and unsupported revision are refused by name. | Folder build `-Prepare`, `Test-DqixRomCheckpoint.ps1` | Point `-Prepare` at a text file named `bad.nds`. | One clear refusal; no workspace written. | **Pass (folder-build evidence):** exit 1, `DQIX Asset Explorer could not start.` then `ROM is too small to be a valid NDS image.`; no `bad-ws` folder was made. Wrong-region ROM is not tested. | pass (folder build) |
| QA-21 | Corrupt input is refused without a partial export. | Folder build `-Gltf` with 16 damaged bytes | Overwrite bytes 32 to 47 of `T00GDS01.nsbmd` and export. | A named error; destination absent. | **Fail (F-07, P2):** the destination was **not** made (good), but the app printed `Unhandled exception. System.IO.InvalidDataException: MDL0 dictionary at 32 declares 0-byte entries.` with a stack trace and exited 127. The sentence names the fault; the delivery is a crash. | fail |
| QA-22 | No disk space stops preparation and leaves the old workspace. | Manual | Fill a small volume, prepare into it. | One clear error; old workspace unchanged. | deferred: needs a controlled volume that this session must not fill. |
| QA-23 | Read-only destination and existing export files are refused. | Folder build `-Gltf` into a denied folder, then into a used one | Deny write to the `-Out` folder, then export twice into one folder. | One clear refusal; no partial files. | **Fail (same cause):** (a) `Unhandled exception. System.UnauthorizedAccessException: Access to the path '...\ro' is denied.` with a stack trace, exit 127; (b) a second export into a used folder gives the right sentence `Export refused: "..." already holds files; choose an empty folder.` but it also arrives as an unhandled exception with a stack trace, exit 127. Both are F-05 (P1). | fail |
| QA-24 | A cancelled preparation and a cancelled export leave no half-written state; an interrupted app recovers on the next start. | `Test-DqixCancelSweep.ps1`, manual | Cancel each stage; kill the app during an export; restart. | No half-written workspace or export; the next start explains and recovers. | **Export cancellation (pass):** a kill at 1 s during a movie export left the destination **empty**, with no partial `.mp4`; the follow-up export then wrote the file. **Damaged cache (pass for the export path):** `startup-cache\catalog.bin` was truncated from 72,295,467 to 1,000 bytes; `-Gltf` still exited 0 with the same glTF SHA-256 and the app rebuilt `catalog.bin` to 72,295,467 bytes. **Not tested:** the Cancel button, a cancelled preparation, and the next start after an interrupted preparation. **Self-test attempts, all on the folder build:** (1) `-Workspace %LOCALAPPDATA%\v1-acceptance\ws-clean -SelfTest` after the cache rebuild: silent, no report, killed at 8 min; (2) the same on the healthy cache with my instances closed: silent, no report; (3) a second copy `robocopy` made at `%LOCALAPPDATA%\v1-acceptance\ws-selftest` (robocopy exit 1, copied): `-SelfTest` printed `Unhandled exception. System.IO.InvalidDataException: Cache is not private/current-user owned.` and exited 127, because a copy carries the ACL; (4) after `icacls ... /inheritance:r /grant:r "JAY\johnn:(OI)(CI)F" "SYSTEM:(OI)(CI)F"` on `ws-selftest\startup-cache`: `-SelfTest` exited **1** with no output, no `SELFTEST.txt` in either workspace `Diagnostics` folder and no new pictures. A separate workspace therefore did **not** settle it. (5) The same run with **no other instance of the app** alive (only Agent 3's probe, on a different workspace) still produced no output, no report and no pictures for 300 s, and the cap killed it. **The one-instance lock is not the cause.** (6) **Bisect attempt:** I built `b29cadf` (before `711abf6` added `AutoFlush = true` to `Main`) from a `git archive` and ran the same `-SelfTest` against both workspaces. Both runs answered `SELFTEST FAIL: no prepared workspace`, exit 2: that build does not recognise this workspace layout, so it cannot compare the self-test path. The bisect stops there, as agreed. (7) **The `AutoFlush` line is excluded:** I built the current shell head twice from the live worktree, one with `AutoFlush = true` and one with `AutoFlush = false`; both answered `SELFTEST FAIL: no prepared workspace`, exit 2, on `ws-clean` even with `-CheckpointPath`. More decisive: `grep AutoFlush` finds **no** such line in the integration tree at `437244b`, and the build that **is** silent is the folder build from that tree. A build without the line is silent, so the line cannot be the cause. Both test builds were made in `/tmp` and are not committed. The silence is reproducible on two workspaces and unexplained; the 02:23 run finished in about two minutes with a `SELFTEST.txt`. | partial (folder build) |
| QA-25 | Unicode and long paths, a moved workspace, and two operations at once behave. | Folder build, manual | Export into `...\ドラゴンクエスト_長い名前_0123...`; open a workspace copy at a new path. | Paths work or are refused by name; a moved workspace opens. | **Pass (folder-build evidence):** the Unicode long-path export wrote `T00GDS01.gltf` with the same SHA-256 as the plain path (`fb928a42...`); the workspace copy at `%LOCALAPPDATA%` opened and drew its library; **two exports at the same time** into two empty folders both exited 0 and wrote the same `.gltf` SHA-256. | pass (folder build) |

## Export in other software

| ID | Requirement | Test | Steps | Expected | Status |
|----|-------------|------|-------|----------|--------|
| QA-30 | glTF opens in Blender. | Folder build `-Gltf` + Blender | Export `T00GDS01.nsbmd` with `-Gltf -Out <new folder>`; import in Blender and render. | Mesh, material and textures are visible and named. | **Export pass (folder build):** 3 nodes, 2 meshes, 1 skin, 20 vertices, 2 images, 2 materials, both meshes textured; SHA-256 lines printed for the `.bin` and `.gltf`; `images\T00GDS01.png` 32x32 and `T00GDS01.png` 32x16. The glTF parses as 2.0 with 2 meshes and 2 materials. **Blender step blocked:** this machine has a Blender settings folder but no Blender executable, and the portable zip download is refused (403/404). | blocked |
| QA-31 | PNG opens in an image viewer. | Folder build glTF export + ImageMagick 7.1.0 | Export `T00GDS01` with the folder build; decode both PNGs with ImageMagick. | Both images decode with a real size and colours. | **Pass (folder-build evidence):** `images\T00GDS01.png` 32x32 sRGB, 480 B; `images\T00GDS03.png` 32x16 sRGB, 224 B. | pass (folder build, not artifact) |
| QA-32 | WAV and MP4 play in a player. | Folder build `-SequenceWav` / `-MovieProbe` + VLC 3.0.12 | Render one sequence WAV and one movie MP4; play both in VLC. | Audible sound, correct duration. | **Pass (folder-build evidence).** WAV: `bgm.sdat` sequence 1 → 983,084 bytes, ffmpeg reads `pcm_s16le, 32768 Hz, mono, 15.00 s`; VLC exit 0. MP4: `to_be_conteinued_B.mods` → 133,143 bytes, 256x192 at 15 fps, 19.00 s; decoder exit 0, 45 frames painted in the in-app player; VLC exit 0. **Correction:** sequence 0 of `bgm.sdat` is an unused slot; its refusal `Sequence 0 is an unused list entry.` is correct. Indices 1 to 5 render with distinct hashes. | pass (folder build) |
| QA-33 | CSV opens in a spreadsheet; JSON and text are valid UTF-8. | Folder build + Excel + PowerShell JSON | Open `TEXTURE_2D\files.csv` in Excel; parse the checkpoint JSON and the glTF JSON. | Columns and rows match; JSON parses; no mojibake. | **CSV pass:** Excel read 79,366 rows x 14 columns; A1 `Id`, B1 `OriginalId`, A2 `d0000001`. **JSON pass with a finding:** glTF has no BOM and parses; `checkpoint\viewer-checkpoint.json` starts with UTF-8 BOM `EF BB BF` and parses to 16 properties. **Reader test for the BOM:** PowerShell `ConvertFrom-Json` accepts it; .NET `System.Text.Json.JsonDocument.Parse(bytes)` **rejects** it: `JsonReaderException: '0xEF' is an invalid start of a value. LineNumber: 0`. The checkpoint is app-internal and the app reads it itself, so the impact is small: **P3**, not higher. | pass (folder build) |

## Visual acceptance

| ID | Requirement | Test | Steps | Expected | Status |
|----|-------------|------|-------|----------|--------|
| QA-40 | The window is usable at 1280x720, 1920x1080 and a high-resolution size, at 100, 125 and 150 percent scaling. | Folder build, `capture.ps1`, pictures | Start the folder build with the clean workspace; set the window to each size; capture each with `PrintWindow`. | No clipped control, no overlap, readable text. | **100% pass:** 1280x720 (library list, texture preview, status `9416 / 9416 unique PNGs`) and 1920x1080 (full list, preview, no clipping). The screen is 1920x1080; a 2560x1440 window was clamped by Windows to 1940x1100. **125% and 150% blocked:** a display-scale change needs a sign-out, which this session must not do. The artifact has no probe switch, so the probe cannot be pointed at it. **QA ran it on a build of `v1/04-shell` @ `e8d56d5`** (rebuilt here, 162,816 bytes) against the same clean workspace: 45 page-by-page lines at 100, 125 and 150 percent, `SCALE CHECKS: 0 finding(s)`, no clipped, outside or overlap line. That is supporting evidence for the shell code, **not** a pass for the release artifact, which stays blocked. | partial: 2 of 6 sizes pass; artifact scaling and 2560x1440 are blocked |

## Findings from the first artifact run (severity per the classes below)

| ID | Finding | Steps | Actual | Status |
|----|---------|-------|--------|--------|

| ID | Finding | Steps | Actual | Status |
|----|---------|-------|--------|--------|
| F-01 | The launcher cannot materialise its payload into a workspace that sits on the Desktop. | Start the artifact with `-Workspace C:\Users\johnn\Desktop\v1-acceptance\ws-clean`. | Repeated at two runs: `launcher: The application could not start: Access to the path '...\ws-clean\Runtime\app\.incoming-<hash>' is denied.` Exit 1, one clear line. A workspace under `%LOCALAPPDATA%` starts. The refusal is clear, but the wizard offers the Desktop as a normal place. **P2** (workaround: choose another folder) until the cause is proven on a normal machine. | fail (P2) |
| F-02 | A workspace whose cache carries an inherited access rule for another local group is refused: `Cache is not private/current-user owned.` | Enable inheritance on `startup-cache`, then `-SelfTest`; put the rule back after. | Reproduced on `d8624d7` without any sandbox: the check is `AreAccessRulesProtected` and the owner. The sentence no longer names the cache at all — it reads `Cannot use the path in the message below …` (F-08). The cache rule was restored (`protected=True`). **P2.** | fail (P2) |
| F-03 | An unreadable workspace pointer file crashes the app instead of a clear refusal. | Damage the access rule of `a5bbe96f69256d97\prepared-workspace.json`, then start with `-SelfTest`. | `Unhandled exception. System.UnauthorizedAccessException ... prepared-workspace.json is denied`, and the same for `checkpoint\viewer-checkpoint.json`; exit 127. The recovery rule says a damaged or unreadable workspace must be explained. **P1** by the class definition; sent to Agent 1 with the P0. | fail (P1) |
| F-04 | A product JSON file starts with a UTF-8 BOM. | Read the first bytes of `checkpoint\viewer-checkpoint.json`. | `EF BB BF` before `{`. The glTF exporter writes no BOM, so the rule is not consistent. **P3.** | fail (P3) |
| F-08 | A refusal replaces the real cause with a workspace sentence. | Five cases: read-only destination, used destination, damaged model, unreadable pointer, non-private cache. | On `d8624d7`, **1 of 5 meets the rule** (read-only). The used folder, damaged model and cache all read `Cannot use … not readable as a prepared workspace or checkpoint`; the unreadable pointer reads `Cannot write to …`. The writer's own sentences (`already holds files`, `MDL0 dictionary at 32 declares 0-byte entries`, `Cache is not private/current-user owned`) are dropped. Cause: `Program.Refuse` prints a fixed sentence per exception type and discards `error.Message`. Rule and all five sentences: `docs\release\REFUSAL_RULE.md`. **P1**: the user is sent to repair a workspace that is fine. | fail (P1) |
| F-09 | The normal start throws after the viewer exists, so a dialog still blocks the first start. | Build `d8624d7`, normal start on the clean workspace, private desktop. | Viewer window created, then dialog `DQIX Asset Explorer could not start.` / `Thread exception mode cannot be changed once any Controls are created on the thread.` `Application.SetUnhandledExceptionMode` runs after a control exists. The artifact never reached this line: the guard refused first. **P0** (a crash at first start). | fail (P0) |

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

P0 and P1 block a public beta. Open: the P0 that the one-file artifact cannot open a prepared
workspace (QA-03); the P1 that an unreadable workspace pointer crashes the app (F-03); the P1 that
an export into a read-only folder crashes with a stack trace (F-05 / QA-23); the P2 launcher
payload refusal on a Desktop workspace (F-01); and the P3 JSON BOM (F-04).

## Blocking finding

The artifact at `1.0.0+c81f81a4` is the newest published file and it still cannot open a workspace,
so the artifact rows stay blocked. Agent 1 has the P0 and the P1 (see `TO-AGENT1.md`).

## Open defects

| ID | Severity | Where | One line |
|----|----------|-------|----------|
| QA-03 | P0 | artifact start | The launcher puts the app inside the workspace, then the workspace guard refuses it. Fixed in source at `1a40b28`; no artifact has it. |
| F-09 | P0 | normal start, `d8624d7` | The viewer window opens, then `Thread exception mode cannot be changed once any Controls are created on the thread.` blocks the start. |
| F-03 | P1 | artifact start | An unreadable `prepared-workspace.json` or checkpoint throws `UnauthorizedAccessException`, exit 127. On `437244b` it is one sentence, but the sentence says `Cannot write to …` for a denied read (F-08). |
| F-05 / QA-23 | P1 | export | `-Gltf -Out <read-only folder>` throws `UnauthorizedAccessException` with a stack trace, exit 127. |
| F-01 | P2 | launcher | A workspace on the Desktop cannot receive the payload. |
| F-02 | P2 | workspace guard | An inherited ACL for another local group is refused as not private. |
| F-04 | P3 | checkpoint JSON | The file starts with a UTF-8 BOM; `System.Text.Json` rejects it, PowerShell accepts it. |
| F-06 | P2 | first run | After preparation the window says `Prepared the workspace. Close and start the viewer again to open it.` A first-time user must restart to see the result. Sent to Agent 3. |
| F-07 | P2 | damaged model | `-Gltf` on a model with 16 damaged bytes prints an unhandled `InvalidDataException` and exits 127; no partial export is written. On `437244b` it exits 2 with the F-08 sentence. |
| F-08 | P1 | refusals | Four of five user-caused refusals name the wrong action or reason, or name no path. Rule, cases and sentences: `REFUSAL_RULE.md`. |
