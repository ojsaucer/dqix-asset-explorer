# Clean-room test procedure (written 2026-12-15, not run)

Agent 4. Status: **prepared, not run**. Jay declined an earlier clean-room run. Nothing in this
document was executed for this pass except the two small artifact checks used to write the steps
(hashes in section 1 come from the accepted-exe verification in
`docs/workbench/phase0-agent4-qa-2026-12-15.md`).

The clean room proves that the **shipped artifact** can take a retail ROM, with no prepared workspace
and no source tree, and produce a valid workspace, pass headless validation, export the movie family,
and pass a short on-screen check. It must run in a new folder. It must never point at the accepted
reference `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`.

## 1. What it needs from Jay

| Need | Detail |
|---|---|
| Explicit approval | The gate was declined before. QA will not run it without a clear yes. |
| ROM | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, read only. Expected SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` (ROM size recorded as 268,435,456 B). |
| Time on the PC | A fresh preparation took 55.36 minutes on the accepted build (recorded). Reserve 60–90 minutes; procedure timeout 120 minutes. The PC should be idle or the numbers only used as pass/fail, not as timings. |
| Disk | About 4 GB free on the target drive: a fresh workspace (~1.8 GB), the app's extraction folder (~300 MB), export outputs (~35 MB) and logs. |
| Fresh folder | A new empty root, for example `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-15` (or under `%LOCALAPPDATA%`). It must not exist with old data. |
| A person at the screen | Step 7 is a visual check. A headless run alone is not an acceptance run (same rule as `movies-acceptance-2026-12-14.md`). Jay or an observer must do it, or Jay must accept the weaker headless result. |
| Choice of path | Path A tests the accepted portable exe `DQIXAssetExplorer-aed6aa4c3d63.exe`. Path B runs the existing repository script `Test-DqixCleanRoom.ps1`, which tests the PowerShell bundle and needs the .NET 10 SDK. This PC has only SDK 5.0.301, so Path B cannot build here until SDK 10 is installed. Path A needs no SDK. QA recommends Path A, optionally followed by Path B. |
| Cleanup decision | The new workspace is evidence and uses ~1.8 GB. QA will keep it until Jay says to delete it. |

## 2. Path A: clean-room check of the accepted portable exe

Run in an elevated-free PowerShell window (`powershell.exe -NoProfile -ExecutionPolicy Bypass`).
Replace `$root` only if Jay picks another fresh folder.

```powershell
$exe = 'C:\ci\artifacts\DQIXAssetExplorer-aed6aa4c3d63.exe'
$rom = 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds'
$root = 'C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-15'
$ws = Join-Path $root 'ws'
$out = Join-Path $root 'out'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $root 'extract'
```

### Step 0. Record the start

Write the date/time, machine name, free space on `C:` and the list of running
`DQIXAssetExplorer*` processes into `$root\evidence\run.txt`. Stop if any DQIX app is already open.
Do not touch the accepted reference folder.

### Step 1. Verify the artifact before use (pass/fail)

```powershell
Get-Item $exe | Select-Object FullName, Length, LastWriteTime
(Get-FileHash $exe -Algorithm SHA256).Hash
& $exe -Version
```

Pass: size 299,668,310 bytes; SHA-256 `15a0fb27174b1e375008c3c59c7ffb878ca622080ca38e6015cb62286648fa6a`;
`-Version` exits 0 and prints:
`DQIX Asset Explorer 1.0.0+aed6aa4c3d63.aed6aa4c3d63d1bd6984f7d83e9875b0c69035ec`,
path `C:\ci\artifacts\DQIXAssetExplorer-aed6aa4c3d63.exe` and the same SHA-256.
Any difference: stop and report FAIL.

### Step 2. Verify the ROM (pass/fail)

```powershell
Get-Item $rom | Select-Object FullName, Length
(Get-FileHash $rom -Algorithm SHA256).Hash
```

Pass: SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.
Do not copy the ROM into the repository. Never write to it.

### Step 3. Make the fresh root (pass/fail)

```powershell
New-Item -ItemType Directory -Path $root, "$root\evidence", $ws, $out, (Join-Path $root 'extract') -ErrorAction Stop
(Get-ChildItem -Force $ws | Measure-Object).Count
```

Pass: `$ws` exists and is empty (count 0); `$root` did not exist before this step.
If any folder already holds data, choose another root.

### Step 4. Fresh preparation from the ROM with the accepted exe

```powershell
$sw = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $exe -ArgumentList @('-Prepare', $rom, '-Workspace', $ws, '-NoOpen') `
    -PassThru -NoNewWindow -RedirectStandardOutput "$root\evidence\prepare.out.txt" `
    -RedirectStandardError "$root\evidence\prepare.err.txt"
$null = $p.Handle
$p.WaitForExit()
$sw.Stop()
Add-Content "$root\evidence\run.txt" ("prepare exit=" + $p.ExitCode + " ms=" + $sw.ElapsedMilliseconds)
Get-Content "$root\evidence\prepare.out.txt" | Select-Object -Last 30
```

`-NoOpen` makes the headless preparation stop after the workspace is complete instead of opening the
window. Wait for the process; allow up to 120 minutes.

Pass criteria:
- Exit code 0 and output line `Complete: True`.
- A build folder exists under `$ws\a5bbe96f69256d97\` named `b-<fingerprint>`.
- `INCOMPLETE.txt` is absent in that build folder.
- 12 `stage-*.json` receipts exist in the build folder. On a fresh folder no stage may be `reused` from
  a donor build: all 12 must be `executed` (the accepted reference had 3 donor stages; a clean room
  cannot have a donor).
- `checkpoint\viewer-checkpoint.json` exists and reads `Status: validated`, `ArtifactValidated: true`,
  assets 16,026 and occurrences 21,042 on this ROM. Record the actual numbers; a different count is a
  finding to report, not silently accepted.
- Output names the build path, data fingerprint and run record path.

Fail: non-zero exit, timeout after 120 minutes, `INCOMPLETE.txt` present, incomplete stage list, or an
unvalidated/empty checkpoint. Stop and keep all logs.

### Step 5. Headless validation on the new workspace

```powershell
& $exe -ValidateOnly -Workspace $ws *> "$root\evidence\validate.out.txt"
"validate exit=$LASTEXITCODE"
& $exe -SelfCheck -Workspace $ws *> "$root\evidence\selfcheck.out.txt"
"selfcheck exit=$LASTEXITCODE"
```

Pass: both exit 0 and their logs report a validated workspace with no failed check. Read the logs for
error text; a zero exit with error text in the log is a FAIL.

### Step 6. Movie family proof on the new build (headless, real data)

```powershell
$build = (Get-ChildItem (Join-Path $ws 'a5bbe96f69256d97') -Directory -Filter 'b-*' | Select-Object -First 1).FullName
& $exe -MovieBatch -Build $build -Out (Join-Path $out 'movies') *> "$root\evidence\movies.out.txt"
"moviebatch exit=$LASTEXITCODE"
& $exe -MoviePlay (Join-Path $build 'UNPACKED\data\data\movie\TD_nouhin_DS_form.mods') -Out (Join-Path $out 'play') *> "$root\evidence\movieplay.out.txt"
"movieplay exit=$LASTEXITCODE"
```

Pass:
- `-MovieBatch`: exit 0; output `movie rows 6`, `mp4 files written: 6 of 6`,
  `movies proved 6; refused or unverified 0; rows 6`, `staging leftovers: 0`. Six MP4 files exist and
  the decoded frame counts are 1,196 / 285 / 285 / 2,310 / 1,960 / 1,960.
  The accepted exe wrote these reference files; record the clean room's sizes and SHA-256 and compare:
  TD 6,219,395 B `07186ADA…5A24E`; A 289,084 B `863C0B2D…1C4307`; B 122,713 B `A29B1525…337ED1`;
  DR 10,363,882 B `98D15BDD…8A57C`; OP_A 7,572,727 B `7C577347…E4595D`; OP_B 6,516,215 B
  `0E59DA78…9C888`.
- `-MoviePlay` on TD: exit 0; `declared frames: 1196`; `declared rate: 12 fps`; `frames shown: 1196`;
  `player rate: 12 fps`; `play seconds` between 99.7 and 104 (real-time pacing; a value near 6 s is a
  FAIL, see the stale `PlaySeconds` defect D1); status `End of movie after 1196 frame(s).`

### Step 7. On-screen check (needs Jay or an observer)

```powershell
Start-Process -FilePath $exe -ArgumentList @('-Workspace', $ws)
```

Record each item as observed or not observed; do not infer from headless output:

1. The window opens on the new workspace with no folder picker and no error dialog.
2. The workspace/asset tree shows the new build; `-ValidateOnly` state looks normal.
3. All Files page: it finishes loading; record the row count the page shows and whether it matches the
   new workspace's file walk (the accepted workspace walk found 154,396 files because three QA probe
   files/folders were added there; the fresh build should be its own count — record it). Select a file;
   check the hex pane shows bytes; use the page's name/family filter or search control and record what
   happens and how long it takes (no headless baseline exists for these).
4. Movies page: lists six rows (ids `a006407`–`a006412`), not a folder walk of every build.
5. Select TD and press Play: it plays for about 100 s in real time (not ~6 s); colours look correct
   (no green tint); pause/stop behaves; the declared frame count is reached.
6. Check Fit / Fill / 1:1, drag the splitter, close and reopen the app to see the stage width is
   remembered, and check the Export selector shows `256x192` and `768x576`.
7. Export one movie with each selector option to a new folder under `$out\ui-export`; open the MP4 in
   Jay's usual player and check colour and smoothness.
8. Close the app normally. Record any error dialog verbatim.

Pass: every item observed with no error. Any item not observed is recorded as not tested, not as a pass.

### Step 8. Isolation and integrity checks (pass/fail)

- Re-run `Get-FileHash $exe -Algorithm SHA256`: unchanged from step 1.
- `C:\ci\artifacts` still holds only the published exes; no `UNPACKED`, `TEXTURE_EXPORT`,
  `VIEWER_USER_DATA`, `Diagnostics` or `Staging` folder was created beside the exe.
- The ROM hash is unchanged; the accepted reference checkpoint
  (`checkpoint\viewer-checkpoint.json`, 4,465 B) still has SHA-256
  `2DE507798C25C1546BEE28D3951E73DB5A3A891522A09ED14053FE29EF2F3483` and no file was added to the
  accepted reference folder by this procedure.
- The new root holds all outputs (`ws`, `out`, `extract`, `evidence`). No writes outside `$root` are
  expected. The app extracts its bundled tools into the workspace `Runtime\tools` and (for movie
  commands) into the staging folder under `$out`; this is normal.

### Step 9. Record the result

Write `$root\evidence\result.md` with one row per step: step, command, start/end time, exit code,
expected, observed, verdict (`PASS`, `FAIL`, `BLOCKED`, `NOT TESTED`). Keep the logs from all steps.
The clean room is passed only when steps 1–6 and 8 pass and step 7 is observed and passed. Otherwise
report the failed step and stop; do not retry silently.

## 3. Path B: the existing repository gate (optional)

`Test-DqixCleanRoom.ps1` in the repository root does this, from the script itself:

1. Requires `-RomPath`; uses `-Workspace` or a new folder under
   `%LOCALAPPDATA%\DqixViewerValidation\dc-<8 hex>`; refuses a workspace that is not fresh.
2. Builds the release bundle with `Build-DqixRelease.ps1 -OutputPath <run>\app` (this is the step that
   needs the .NET 10 SDK; this PC has only SDK 5.0.301).
3. Runs the bundle's `Prepare-DqixWorkspace.ps1 -RomPath <rom> -Workspace <run>\data -NoGui`.
4. Checks the prepared checkpoint: `Status validated`, `ArtifactValidated`, at least one asset and one
   occurrence, and `ResourcePackages` present; calls `Confirm-DqixResourcePackages`.
5. Runs the bundle's `Start-DqixTextureViewer.ps1 -CheckpointPath <checkpoint> -RomPath <rom> -ValidateOnly`.
6. Fails if the bundle contains any of `UNPACKED`, `FONT_MASK_LIBRARY`, `SYMBOL_LIBRARY`,
   `VIEWER_USER_DATA`, `TEXTURE_EXPORT`.
7. Prints a JSON object with `Status='passed'`, the run folder, asset/occurrence counts and
   `GameAssetsPublished=false`.

Command (when Jay approves and a .NET 10 SDK is present):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\Users\johnn\Desktop\dqix-wt-qa\Test-DqixCleanRoom.ps1 `
    -RomPath C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds `
    -Workspace C:\Users\johnn\Desktop\v1-acceptance\cleanroom-gate-2026-12-15 `
    -TimeoutMinutes 120
```

Expected: exit 0, JSON `Status: passed`, in about 20–40 minutes (the receipt's figure; default timeout
120 minutes). This path tests the PowerShell launcher bundle, not the accepted portable exe. It also
needs a candidate tree that holds `Prepare-DqixWorkspace.ps1` and `Test-DqixCleanRoom.ps1`; QA's
worktree branch `qa/phase0-agent4-2026-12-15` is at canonical `ae9f4a8` and has them.

## 4. What would make the clean room fail

- Wrong exe hash or size, or `-Version` names a different commit/hash.
- ROM hash differs.
- Preparation exits non-zero, is incomplete, times out, reuses a donor stage in a fresh folder, or its
  checkpoint is not validated.
- Any headless validation or self-check exits non-zero or reports an error in its log.
- Movie batch is not 6 of 6, leaves staging files, or decodes to fewer frames than declared.
- `-MoviePlay` returns near 6 s for TD (stale pre-pacing behaviour) or shows fewer than 1,196 frames.
- The windowed check finds a fault, or a window check is missing (then record NOT TESTED, not pass).
- The exe or the accepted reference folder is changed, or the app writes outside the new root.
