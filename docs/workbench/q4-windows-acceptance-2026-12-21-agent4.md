# Q4 Part C: Windows release acceptance (partial, not finished)

Agent 4, 2026-12-21. Branch `work/q4-coverage-acceptance` (from `d740c2c`).

**Status: STARTED, NOT FINISHED.** Every check below is headless. No window was opened on
Jay's desktop. No exe was built. Untested items are listed as not run.

## Test build

| Item | Value |
| --- | --- |
| Exe | `C:\ci\artifacts\DQIXAssetExplorer-2e562b04a5c1\DQIXAssetExplorer.exe` |
| Exe size / SHA-256 | 162,816 B / `3fbab1e1acabd10b0d81d645e0cefec964496bca9deae1fb0a19edd2aa2946c6` |
| Version text | `DQIX Asset Explorer 0.8.0+2e562b04a5c19eb2012b43912ffe6b450ad5932f.2e562b04a5c19eb2012b43912ffe6b450ad5932f` |
| Build shape | Framework-dependent build: `DQIXAssetExplorer.exe` (162,816 B) + `DQIXAssetExplorer.dll` (145,853,952 B) + `.deps.json` + `.runtimeconfig.json`, beside loose `.cs` sources, `dotnet\` and `apicula-latest-windows\` |
| Portable single exe? | **No.** This folder is not the ~300 MB single-file portable exe. The single-file bundle path (`IsBundle`, `DqixRuntimeLayout.EnsureBundledTools`, `DqixBundledSources.Materialize` inside `StartupService.Open`) is **not tested**. |

Headless portability check: I copied only the four runtime files (exe, dll, deps.json,
runtimeconfig.json) to `J:\q4-coverage\portable-test\app\` (no sources, no tools). The
headless modes below ran from that folder. This shows the headless modes do not need the
loose sources or tool folders. It does not prove the single-file portable path.

## Test setup

- Accepted workspace `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
  was never passed to the exe and was not written. ROM `...\rom\dqix.nds` was only read.
- Working copy on `J:\q4-coverage\ws-copy\b-0cf8eb52468f` (155,655 files, 1.971 GB,
  robocopy 0 failures). Only the generation folder was copied; the parent `ws-a2`
  files (`rom-identity.json`, `prepared-workspace.json`) were not in the copy.
- Process environment was redirected for every run: `TEMP`, `TMP`, `LOCALAPPDATA`,
  `APPDATA`, `USERPROFILE`, `HOME` to `J:\q4-coverage\sandbox\*`.
- PC load: another `DQIXAssetExplorer.exe` window (PID 24452, started 15:49) was open
  the whole time. Timings are **not** idle-machine measurements and give no speed data.

## Results

| # | Check | Command / condition | Exit | Time (loaded PC) | Result |
| --- | --- | --- | --- | --- | --- |
| 1 | Version | `DQIXAssetExplorer.exe -Version` (from 4-file copy) | 0 | immediate | PASS. Prints the 0.8.0+2e562b04a5c1 text above. |
| 2 | Missing workspace | `-ValidateOnly` with no workspace | 2 | immediate | PASS (clean refusal). Message: "No workspace was chosen. Pass -Workspace <folder>..." |
| 3 | Missing folder | `-ValidateOnly -Workspace C:\Users\johnn\AppData\Local\Temp\nope` | 2 | immediate | PASS. Message: "The workspace folder is not there: C:\Users\johnn\AppData\Local\Temp\nope" |
| 4 | Missing env workspace | `-ValidateOnly`, `DQIX_WORKSPACE=J:\q4-coverage\does-not-exist` | 2 | immediate | PASS. Message: "The workspace folder is not there: J:\q4-coverage\does-not-exist" |
| 5 | Cache ACL refusal | `-ValidateOnly -Workspace J:\q4-coverage\ws-copy\b-0cf8eb52468f` on the first copy (robocopy dropped ACLs) | 2 | immediate | PASS (clean refusal). Message: "Cannot use the cache ...\startup-cache. It is not private or current-user owned. Make the folder private for your user, or choose a workspace folder on a drive that allows folder permissions, then run again." Detail went to `<workspace>\Diagnostics\refusal.txt`. |
| 6 | Workspace validation | Same command after `icacls startup-cache /inheritance:r /grant:r "JAY\johnn:(OI)(CI)F" /grant:r "NT AUTHORITY\SYSTEM:(OI)(CI)F"` | 0 | 74 s (19:00:58-19:02:12; loaded PC, see note) | PASS. `Cache ... state=cold`; `Resolved rows: 268, map rows: 268`; `startup ok (Ready)`. |
| 7 | Section self-check | `-SelfCheck -Workspace J:\q4-coverage\ws-copy\b-0cf8eb52468f` | 0 | 26 s (19:04:06-19:04:32; loaded PC) | PASS. `Cache ... state=warm`. 23 PASS lines: all 12 sections (Textures, Sprites, Maps, Models, Fonts, Symbols, Audio, Player Preview, All Files, Text, Animations, Movies) plus 9 control groups (Models, Audio, All Files page, Dialogue, Gameplay, Font, Textures, Sprite, Map, Movie, Animation controls). `SELF-CHECK: all sections opened`. Run headless; no window displayed. |
| 8 | Temp / app-data writes | `find J:/q4-coverage/sandbox -type f` after all runs | - | - | PASS. 0 files in the redirected TEMP/TMP/APPDATA/LOCALAPPDATA/USERPROFILE/HOME. No workspace selection record was created. |
| 9 | Workspace copy integrity | `sha256sum -c` on `checkpoint/viewer-checkpoint.json`, `stage-checkpoint.json`, `startup-validation.log` | - | - | PASS. All 3 unchanged. |
| 10 | Large inventory (real data) | `Test-DqixAllFilesPage.ps1 -Inventory <inv> -Workspace <copy> -Rom <rom>` (source-compiled harness, not the exe) | 1 | - | **FAIL.** `compile ok`; independently scanned 104,031 entries (unknown 8,574, wrapper-only 504, refused 296, CountOffset 5 with 85 children). Then: `FAIL: Valid workspace keeps the lazy placeholder at startup check` (`Test-DqixAllFilesPage.ps1:61`). Not a pass; cause not yet found. |

Logs for checks 1-10 were kept in `J:\q4-coverage\partc\` (temporary, not in git):
`validate.log`, `selfcheck.log`, `e3.log`, `allfiles-page.log`, `refusal.txt` source text.

## Files written in the workspace copy by the headless runs

Top-level of the copy after the runs (source timestamps in brackets):

- `Diagnostics\refusal.txt` (1015 B, 19:00) - written by the refused run (check 5). Writer:
  `Program.cs:109`. This is intended refusal detail.
- `startup-cache\catalog.bin` (145,972,845 B, 19:01) - startup cache, expected.
- `AREA_MODEL_MANIFEST\*` (4 files, 19:01) - rebuilt. Source files were dated Dec 15.
  `StartupService.Open` calls `DqixAreaModelManifestBuilder.Ensure(dataWorkspace, ...)`
  at `src/DqixDesktop/Workspace/StartupService.cs:138`, so `-ValidateOnly` writes this.
- `catalog-members-2.tsv` (170 B, 19:01) - **source was 12,083,517 B** (header fields: package count 6,880, 86,597 members, 1,288 failures). The new file has the SHA-256 of an empty string as package fingerprint and 0 packages / 0 members / 0 failures. Writer:
  `DqixMemberIndex.Save` (`DqixAllFilesBrowser.cs:1456`, text at 3704).

Meaning: the app is not read-only against a workspace. It writes its cache, the area
model manifest and the member index into the workspace. Test only against copies. The
empty member index rebuild is a concrete defect candidate (D2 below).

## Concrete defects observed (so far)

- **D1. `-ValidateOnly` writes into the workspace.** It rebuilds `AREA_MODEL_MANIFEST`
  (`StartupService.cs:138`) and the startup cache. A refusal writes
  `Diagnostics\refusal.txt`. Not temp/app-data, but a read-only workspace cannot be
  validated. Not a blocker for normal use; document it or add a no-write switch.
- **D2. Member index rebuilt empty on the copy.** `catalog-members-2.tsv` changed from
  12,083,517 B to 170 B with 0 packages and 0 members during the 19:00-19:02 run window.
  The copy held only the generation folder `b-0cf8eb52468f`, not the parent `ws-a2`
  identity files. Not confirmed whether the missing parent files, or a real path in
  `-ValidateOnly`/`-SelfCheck`, caused it. Needs a controlled re-run with the full
  `ws-a2` tree on `J:`.
- **D3. Scripts preview export is not wired.** `DqixTextureViewer.cs:10188` shows:
  "Preview export is not wired for Scripts yet." (code reading only; no click).
- **D4. Cell PNG export button is absent.** Only `CellPlay` ("Play") exists
  (`DqixTextureViewer.cs:2081`); `DqixViewerExports.ExportCellFrame` exists as an API
  (`DqixGameplayData.cs:1227`). No wired button found. Code reading only.
- **D5. Copied workspaces need private ACLs.** A copy made without ACL preservation fails
  startup with exit 2 until `startup-cache` is made private for the user. The message is
  clear; note for users who copy a workspace to another drive or PC.

## Not run (unfinished Part C)

| Area | State | What is needed |
| --- | --- | --- |
| Windowed GUI startup, normal operation | NOT RUN | Jay's approval to open the window on his desktop. |
| Workspace selection and persistence | NOT RUN | Picker dialog needs a window and a click. Source: `WorkspaceLocator` reads `-Workspace`, `DQIX_WORKSPACE`, then the saved record (`dqix-last-workspace`) under `%LOCALAPPDATA%`. Only CLI selection and env selection were checked (checks 2-4). |
| Large inventory navigation | FAILED (check 10) + GUI not run | Diagnose check 10 failure; then run in window or approved harness. |
| Viewer functionality (each family) | NOT RUN | Section open only (check 7). Needs window/click for real views. |
| Export functionality | NOT RUN | Needs window and save dialogs. Code findings D3, D4. |
| Installation and first-run experience | NOT RUN | Needs the single-file portable exe and Jay's screen. |
| Portable packaging | NOT TESTED | The single-file exe was not supplied. CI `package:portable` result for this head is not recorded in the repo. |
| Symbols | PARTIAL | Self-check opens Symbols on the accepted workspace copy (it has `SYMBOL_LIBRARY_ROM`, 53 entries). "Symbols unavailable" when no optional symbol package is configured was not re-checked in a window. |
| Player Preview | NOT RE-CHECKED | Prior record: diagnostic, controlled samples only. |
| CI jobs for packaging | NOT VERIFIED FOR CURRENT HEAD | See below. |

## CI jobs for the portable package

From `.gitlab-ci.yml` and `.github/workflows/`:

| Job | Trigger | What it does | Last recorded result |
| --- | --- | --- | --- |
| `package:portable` (GitLab, Windows runner) | Automatic on tags; **manual optional** on `release/v1.0-integration` and the default branch | One-file publish, takes the pinned FFmpeg, writes `dist/artifact.json` receipt only (exe stays in `C:\ci\artifacts`) | Success in pipeline `3205338495`, job `19020415628`, 92.513 s, commit `6b50b5e5dd60` (2026-12-15). **No result recorded in the repo for `2e562b04a5c1`/`d740c2c`.** |
| `build:linux-portable` (GitLab) | Manual, optional | Compile-only check on Linux; no deliverable | Not started on that pipeline (docs say it stops before publish because it cannot run the Windows exe). No result for current head. |
| `accept:release` (GitLab) | Manual, tags only | Human acceptance gate | Not run. |
| `release.yml` (GitHub Actions) | Tag | Builds the single exe, checks hash, creates a **draft** GitHub release with `gh` | Not checked for current head. |
| `test.yml` (GitHub Actions) | Push/PR | `Test-DqixPublicReadiness.ps1` ROM-free gate | Not checked for current head. |

No GitLab CLI, `gh` CLI or API token was available on this PC, so I could not query
current pipeline status. The latest results above come from `docs/release/BUILD-RECEIPT.md`
and `docs/release/STATUS.md`. The manual package job must be confirmed on GitLab for the
current head before release acceptance.
