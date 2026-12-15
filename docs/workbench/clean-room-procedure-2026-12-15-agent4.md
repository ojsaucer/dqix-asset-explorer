# Clean-room procedure for the V1.0 C# portable executable, 2026-12-15

Agent 4. Status: **Planned, not run.** Jay must authorize this procedure explicitly.
Nothing in this document was executed for this pass. The earlier
`clean-room-procedure-2026-12-15.md` targets `aed6aa4c3d63` and is kept as history.
`Test-DqixCleanRoom.ps1` is **not** a valid current acceptance test: it targets the
retired PowerShell allowlist, builds a bundle with `Build-DqixRelease.ps1` and needs the
.NET 10 SDK. This procedure tests the shipped C# portable exe instead.

## 1. What this proves

A retail USA `YDQE` ROM, with no prepared workspace and no source tree, can be prepared
by the shipped portable executable into a fresh workspace; the workspace passes headless
validation and self-check; the inventory and All Files data are present; the movie family
exports and decodes; and an observer can use the window without an error. It also proves
the accepted reference workspace and the ROM were not changed.

## 2. Inputs and prerequisites

| Need | Value |
|---|---|
| Explicit approval | Jay's clear yes. Do not run this procedure without it. |
| Executable | `C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe`, 299,823,958 B, SHA-256 `d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279` |
| Expected version | `DQIX Asset Explorer 1.0.0+915b7ac8ee0d.915b7ac8ee0d8f56a199c2769e6a277c8decb413` |
| ROM | `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, 268,435,456 B, SHA-256 `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`; read only |
| Fresh root | A new empty folder, for example `C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-15-agent4`; it must not exist with old data |
| Time | Reserve 60–90 minutes; prior fresh preparation was 55.36 minutes; timeout 120 minutes |
| Disk | About 4 GB free for the workspace, tools, exports and logs |
| Person at the screen | Step 8 is a visual check; a headless run alone is not manual acceptance |
| Software | Windows PowerShell 5.1; no .NET SDK needed; no network needed |
| Isolation | No DQIX app already open; do not point at the accepted workspace `ws-a2\...\b-0cf8eb52468f`; do not write to the ROM or the exe |

## 3. Procedure

Run in a normal PowerShell window. Replace `$root` only if Jay chooses another fresh
folder. Keep every log under `$root\evidence`.

```powershell
$exe  = 'C:\ci\artifacts\DQIXAssetExplorer-915b7ac8ee0d.exe'
$rom  = 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds'
$root = 'C:\Users\johnn\Desktop\v1-acceptance\cleanroom-2026-12-15-agent4'
$ws   = Join-Path $root 'ws'
$out  = Join-Path $root 'out'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $root 'extract'
```

### Step 0. Record the start

Write the date/time, computer name, free space on `C:`, and the output of
`Get-Process DQIXAssetExplorer* -ErrorAction SilentlyContinue` to
`$root\evidence\run.txt`. Stop if a DQIX app is already open. Do not touch the accepted
reference folder.

### Step 1. Verify the executable (pass/fail)

```powershell
Get-Item $exe | Select-Object FullName, Length, LastWriteTime
(Get-FileHash $exe -Algorithm SHA256).Hash
& $exe -Version
```

Pass: size 299,823,958 B; SHA-256
`d1d283336197f04846e22e940e3c1ccec7507f3365a0cc488f564f066641f279`; `-Version`
exits 0 and prints the expected version, path and hash above. Any difference: stop and
record FAIL.

### Step 2. Verify the ROM (pass/fail)

```powershell
Get-Item $rom | Select-Object FullName, Length
(Get-FileHash $rom -Algorithm SHA256).Hash
```

Pass: 268,435,456 B and SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`. Never write to
the ROM and never copy it into the repository.

### Step 3. Make the fresh root (pass/fail)

```powershell
New-Item -ItemType Directory -Path $root, "$root\evidence", $ws, $out, (Join-Path $root 'extract') -ErrorAction Stop
(Get-ChildItem -Force $ws | Measure-Object).Count
```

Pass: `$root` did not exist before this step; `$ws` exists and is empty (count 0). If
any folder already holds data, choose another root.

### Step 4. Fresh preparation from the ROM (pass/fail)

```powershell
$sw = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $exe -ArgumentList @('-Prepare', $rom, '-Workspace', $ws, '-NoOpen') `
    -PassThru -NoNewWindow -RedirectStandardOutput "$root\evidence\prepare.out.txt" `
    -RedirectStandardError "$root\evidence\prepare.err.txt"
$p.WaitForExit()
$sw.Stop()
Add-Content "$root\evidence\run.txt" ("prepare exit=" + $p.ExitCode + " ms=" + $sw.ElapsedMilliseconds)
Get-Content "$root\evidence\prepare.out.txt" | Select-Object -Last 40
```

Wait for the process; allow up to 120 minutes. `-NoOpen` stops after preparation.

Pass criteria:

- Exit code 0 and the output line `Complete: True`.
- A build folder exists under `$ws\a5bbe96f69256d97\` named `b-<fingerprint>`.
- `INCOMPLETE.txt` is absent from that build folder.
- **12** `stage-*.json` receipts exist. On a fresh root every stage must be `executed`;
  no stage may be `reused` from a donor. The current stage set includes
  `stage-inventory.json`. A `stage-recovery.json` is not expected on a clean run; if a
  recovery event occurs, record it and keep the `recovery-<id>.json` file.
- `UNIVERSAL_INVENTORY\universal-inventory.json` and
  `UNIVERSAL_INVENTORY\universal-inventory-summary.json` exist.
- `checkpoint\viewer-checkpoint.json` reads `Status: validated`,
  `ArtifactValidated: true`, `CanonicalAssets: 16026`, `Occurrences: 21042`. Record the
  actual numbers; a different count is a finding, not silently accepted.
- Inventory counts: `TotalEntries: 104031`; layers 7,516 ROM + 89,044 members + 8
  regions + 7,463 gaps; unknown 8,574; refused 309; containers 8,193 discovered and
  opened, 0 refused; CountOffset 5 with 85 children; byte partition matches with
  overlap 0 and unexplored 0. Record the actual numbers.
- The five `tdata` rows `fat:7514!0..4` are expected to be `CountOffset`, parsed, with
  17 children each and 85 child rows. The shared contract at `5f382d8` still says they
  are refused with 85 unlisted children; that text is stale. If the fresh run shows
  refused/0, stop and report the discrepancy.

The `915b7ac8` exe predates the `6ed0f54` receipt fields. Its `stage-inventory.json`
will not contain `PreparationVersion`, `InventorySHA256`, `InventorySchemaVersion`,
`InventoryEntryCount`, `InventoryGenerationMilliseconds`, `InventorySummaryPath` or
`InventorySummarySHA256`. Do not fail the clean room for those absent fields; they are
expected for this baseline exe.

### Step 5. Headless validation and self-check (pass/fail)

```powershell
& $exe -ValidateOnly -Workspace $ws *> "$root\evidence\validate.out.txt"
"validate exit=$LASTEXITCODE"
& $exe -SelfCheck -Workspace $ws *> "$root\evidence\selfcheck.out.txt"
"selfcheck exit=$LASTEXITCODE"
```

Pass: both exit 0; `validate.out.txt` contains `startup ok (Ready)`;
`selfcheck.out.txt` contains `SELF-CHECK: all sections opened` and no `FAIL` line. A
zero exit with error text in the log is a FAIL.

### Step 6. Fixed-name performance probe (optional, pass/fail)

Use the inventory just written; do not rebuild it. Keep the output folder empty.

```powershell
$build = (Get-ChildItem (Join-Path $ws 'a5bbe96f69256d97') -Directory -Filter 'b-*' | Select-Object -First 1).FullName
$inventory = Join-Path $build 'UNIVERSAL_INVENTORY\universal-inventory.json'
& $exe -PerformanceProbe -Workspace $ws -Inventory $inventory -Out (Join-Path $out 'probe') *> "$root\evidence\probe.out.txt"
"probe exit=$LASTEXITCODE"
Select-String -Path "$root\evidence\probe.out.txt" -Pattern '^PERF\|'
```

Pass: exit 0; `load.workspace_open`, `load.inventory_load`,
`load.all_files_first_page`, `load.all_files_page_change`, `load.area_3d`,
`load.export` and `load.export_verify` have numeric values. The three window metrics
(`load.window_cold_start`, `load.model_preview_first_frame`, `load.texture_page`) will
print `not measured: needs window`; record that, do not treat it as a pass. Record the
values; compare with `v1-performance-baseline-2026-12-15.md` but do not fail on timing
alone.

### Step 7. Movie family (pass/fail)

The output folder must be empty, and the log must be outside it; otherwise the export
guard refuses the folder.

```powershell
$movies = Join-Path $out 'movies'
New-Item -ItemType Directory -Path $movies -ErrorAction Stop
& $exe -MovieBatch -Build $build -Out $movies -RomPath $rom *> "$root\evidence\movies.out.txt"
"moviebatch exit=$LASTEXITCODE"
```

Pass: exit 0; `movie rows 6`; `mp4 files written: 6 of 6`; `movies proved 6; refused or
unverified 0; rows 6`; `staging leftovers: 0`. Six MP4 files exist with these sizes and
SHA-256 values (the same reference values as the prior accepted exe):

| File | Bytes | SHA-256 |
|---|---:|---|
| `TD_nouhin_DS_form.mp4` | 6,219,395 | `07186ADACFA06E90C54B57D4B8B112DA1E62C11088E5E4323B1F39485DB5A24E` |
| `to_be_conteinued_A.mp4` | 289,084 | `863C0B2DC9AAE0B1F96AB1A933503DAE8017FA0294FB4CEA529D000A191C4307` |
| `to_be_conteinued_B.mp4` | 122,713 | `A29B152543F83F1017BD75213F9A024F7AA14C05137DCC8FD51C938B87337ED1` |
| `xenlon_DR_henshu_DS.mp4` | 10,363,882 | `98D15BDDE1210A25535B55E22513901DAB06A49A55C72BE9E106776DF068A57C` |
| `xenlon_OP_A.mp4` | 7,572,727 | `7C57734762FBE5ED1CCEC454FECD918F1691E85CDFEBE66D9A750B8439E4595D` |
| `xenlon_OP_B.mp4` | 6,516,215 | `0E59DA78E191FFD0689EF5FBFA2FDEA283EE197E5984D390492208178DC9C888` |

Optional playback check (prior accepted evidence; re-observe, do not infer):

```powershell
& $exe -MoviePlay (Join-Path $build 'UNPACKED\data\data\movie\TD_nouhin_DS_form.mods') -Out (Join-Path $out 'play') *> "$root\evidence\movieplay.out.txt"
"movieplay exit=$LASTEXITCODE"
```

Expected from prior accepted evidence: exit 0; `declared frames: 1196`; `frames shown:
1196`; `declared rate: 12 fps`; play time about 99.7–104 s. A play time near 6 s is a
FAIL. This step was not run in the QA pass that wrote this procedure.

### Step 8. On-screen check (manual; needs Jay or an observer)

```powershell
Start-Process -FilePath $exe -ArgumentList @('-Workspace', $ws)
```

Record each item as observed or not observed; do not infer from headless output:

1. The window opens on the new workspace with no folder picker and no error dialog.
2. All Files finishes loading; record the row count and page count. Expected: 104,031
   rows and 209 pages at 500 rows per page. Select a file and check the hex pane shows
   bytes.
3. Use the name/family filter or search; record what happens and how long it takes.
   There is no fixed-name baseline for search/filter.
4. Unknown and refused rows are visible with their status/reason; open one and check the
   details pane does not pretend it decoded.
5. Extract one file to a new folder under `$out\ui-export`; re-read and hash it; compare
   with the row hash.
6. Movies lists six rows (`a006407`–`a006412`); select TD and press Play; it plays for
   about 100 s, not ~6 s; colours look correct; pause/stop behaves; the declared frame
   count is reached.
7. Check Fit/Fill/1:1, drag the splitter, close and reopen to see the width is
   remembered, and check the export selector shows `256x192` and `768x576`.
8. Close the app normally. Record any error dialog verbatim.

Pass: every item observed with no error. Any item not observed is `NOT TESTED`, not a
pass. Do not leave the window open.

### Step 9. Isolation and integrity (pass/fail)

- Re-hash the exe and ROM; both must equal step 1 and step 2.
- The accepted reference checkpoint
  `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json`
  must still be 4,465 B and SHA-256
  `2DE507798C25C1546BEE28D3951E73DB5A3A891522A09ED14053FE29EF2F3483`; no file was
  added to that folder by this procedure.
- No `UNPACKED`, `TEXTURE_EXPORT`, `VIEWER_USER_DATA`, `Diagnostics` or `Staging`
  folder was created beside the exe in `C:\ci\artifacts`.
- All outputs are under `$root`. The app extracts bundled tools into the workspace
  `Runtime	ools`, or into the output/staging folder it is given (the movie batch wrote
  `Runtime	ools` under `$out` in the QA check); that is normal.
- No `DQIXAssetExplorer` process remains.

### Step 10. Record the result

Write `$root\evidence\result.md` with one row per step: step, command, start/end time,
exit code, expected, observed, verdict (`PASS`, `FAIL`, `BLOCKED`, `NOT TESTED`). Keep
all logs. The clean room passes only when steps 1–7 and 9 pass and step 8 is observed and
passes. Otherwise report the failed step and stop; do not retry silently.

## 4. Expected results summary

| Step | Expected | Status if observed |
|---|---|---|
| 1 | Exe size/hash/version match | Real-data Verified |
| 2 | ROM size/hash match | Real-data Verified |
| 3 | Fresh root and empty workspace | Real-data Verified |
| 4 | `Complete: True`; 12 executed stages; inventory and checkpoint counts match | Real-data Verified |
| 5 | `startup ok (Ready)`; all sections opened | Real-data Verified |
| 6 | Fixed-name metrics numeric; three window metrics unmeasured | Real-data Verified (partial) |
| 7 | 6 of 6 MP4, 0 leftovers, hashes match | Real-data Verified |
| 8 | Window, All Files, hex, search, extraction, movies observed | Manually Accepted |
| 9 | Exe/ROM/accepted workspace unchanged; no writes outside root | Real-data Verified |

## 5. Rollback and cleanup

- Stop the app or preparation process before changing anything.
- Keep `$root` and all logs if any step fails; the `INCOMPLETE.txt` marker and the
  `recovery-<id>.json` file are evidence. Do not retry silently.
- Delete only `$root` after Jay approves. Never delete or modify the accepted workspace,
  the ROM, the exe or `C:\ci\artifacts`.
- If the app wrote outside `$root`, record the paths and stop; do not clean them up
  without Jay's approval.
- The fresh workspace is evidence and uses about 1.8 GB; keep it until Jay says to
  delete it.

## 6. What makes the clean room fail

- Wrong exe size/hash/version, or wrong ROM hash.
- Preparation exits non-zero, times out, leaves `INCOMPLETE.txt`, reuses a donor stage,
  or produces an unvalidated/empty checkpoint.
- Fewer than 12 stage receipts, or no `stage-inventory.json` / `UNIVERSAL_INVENTORY`.
- Inventory counts differ from the expected set without a recorded explanation; the
  `tdata` rows are refused/0 instead of parsed/17 children each.
- `-ValidateOnly` or `-SelfCheck` exits non-zero or logs an error.
- Movie batch is not 6 of 6, leaves staging files, or hashes/frames differ.
- The window check finds a fault, or any window item is missing (record `NOT TESTED`).
- The exe, ROM or accepted reference folder changed, or the app wrote outside `$root`.
