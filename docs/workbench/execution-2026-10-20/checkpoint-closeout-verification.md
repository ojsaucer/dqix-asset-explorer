# Checkpoint closeout verification

Execution work item: 2026-10-20. Actual final process timestamps: 2026-10-21 05:44:13–05:44:51 UTC.

## Result and scope

All three independent targeted suites passed in fresh Windows PowerShell 5.1 STA processes: **56 viewer + 53 ROM + 67 map-source checks = 176**, exit codes **0/0/0**, empty stderr. These suites are not master-runner registered; this report does not substitute for the concurrently owned master acceptance run.

Only this document was written in the repository by this assignment. No source edits, ROM preparation, clean-room work, commits, or subagents. Tests used synthetic fixtures and isolated TEMP/TMP. Map-source tests delete their own fixture tree in `finally`; their stdout/stderr remain retained. Viewer/ROM fixtures remain under the isolated temp tree.

## Exact commands and retained evidence

Working directory: `C:\Users\johnn\Desktop\dqix modding`.

Evidence root (`$R` below):

```text
C:\Users\johnn\AppData\Local\Temp\opencode\checkpoint-closeout-e8d06a29a74c4f1bb77b690660374b43
```

Final child-process commands, with each child's environment set independently:

```powershell
# TEMP = TMP = "$R\r0"
C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "C:\Users\johnn\Desktop\dqix modding\Test-DqixViewerCheckpoint.ps1"
# TEMP = TMP = "$R\r1"
C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "C:\Users\johnn\Desktop\dqix modding\Test-DqixRomCheckpoint.ps1"
# TEMP = TMP = "$R\r2"
C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "C:\Users\johnn\Desktop\dqix modding\Test-DqixMapSources.ps1"
```

The launcher used `System.Diagnostics.ProcessStartInfo` with `UseShellExecute=false`, redirected stdout/stderr, separate `EnvironmentVariables['TEMP']`/`['TMP']`, asynchronous stream reads, then `WaitForExit()` and immediate `ExitCode` capture. No profile or previously loaded application types were shared between children.

| Suite | Exit | Count | Retained logs relative to evidence root |
|---|---:|---:|---|
| Viewer checkpoint | 0 | 56 assertions; Status=passed | `r0\stdout.log`, `r0\stderr.log` |
| ROM checkpoint | 0 | 53 integrity checks; PASS | `r1\stdout.log`, `r1\stderr.log` |
| Map sources | 0 | 67 checks; passed | `r2\stdout.log`, `r2\stderr.log` |

`results-final.json` records exact executable paths, arguments, UTC timestamps, exit codes and full streams. All three final stderr files are zero bytes.

### Earlier attempts, transparently retained

No failure was silently retried or discarded:

1. Initial fresh runs used the same flags/script paths, TEMP=TMP=`$R\Test-DqixViewerCheckpoint`, `$R\Test-DqixRomCheckpoint`, and `$R\Test-DqixMapSources`, respectively. All reported 56/53/67 passing checks and empty stderr. The `Start-Process` launcher returned null exit-code values after its wait/refresh sequence, so these are **not claimed as captured exit-0 evidence**. Logs are `stdout.log`/`stderr.log` inside those directories; metadata is `results.json`.
2. A deliberate exit-capture correction used the .NET launcher and new, longer temp directory names. All three exited **1**, with no completion counts. Viewer failed in `New-DqixViewerCheckpoint.ps1` `CreateDirectory`; ROM failed in `Build-DqixTextureLibrary.ps1` `CreateDirectory`; map sources failed at `Test-DqixMapSources.ps1:180` `Copy-Item`. Each reported a missing part of a long nested fixture path. Logs and exact commands/environment are retained in `results-exitcapture.json` and these directories:
   - `Test-DqixViewerCheckpoint-exitcapture-54ef45c9f3a2423bb3032baee00183a4`
   - `Test-DqixRomCheckpoint-exitcapture-c5d85dbb56f84e20894df845376f7a13`
   - `Test-DqixMapSources-exitcapture-4462aa11080c4f5c94372d234341036d`
3. The final run changed only TEMP/TMP to short `r0`/`r1`/`r2` directories, retaining fresh processes and the corrected launcher. All passed. This isolates the failed attempt to the long-path fixture configuration, consistent with Windows PowerShell/.NET path-length limits; it does not establish arbitrary-long-path support. No source workaround was made.

## Review of current fixes and remaining low findings

Read `checkpoint-rereview.md`, including its **section 7 post-review correction**; earlier R1–R3 descriptions are historical and are not repeated here as current defects. Current code removes early additive dispatch, performs map validation before delegation, binds the expected map hash and checks delegation results (`New-DqixViewerCheckpoint.ps1:43–124`); the cohort resolves relative source paths against explicit `SourceRoot` and checks legacy containment (`New-DqixObgCohort.ps1:41–52`). ROM/additive frozen-set deletion rejection remains present. The passing suites exercise their existing negative fixtures, including captured-manifest deletion and additive map-index deletion. This assignment did not add independent race probes or run cohort integration, and does not claim exhaustive closure of every timing window.

The two documented **low-severity residuals remain applicable by current-code inspection**, not newly reproduced probes:

- **R4, viewer image read containment:** `New-DqixViewerCheckpoint.ps1:158–162` still uses `GetFullPath` plus a lexical source-root prefix before reading occurrence `ImagePath`; unlike the ROM catalog path helper it does not reject reparse-point ancestors. Pixel/dimension identity is still checked at lines 165–172. This is a read-containment inconsistency, not evidence of admitted mismatched pixels. The suite's map-source junction rejection does not cover occurrence-image junctions.
- **R5, additive failure artifact:** `New-DqixAdditiveCheckpoint.ps1:54–64` still creates output and writes `Status=validated` before the viewer's post-delegation checks at lines 113–120. A subsequent failure can leave that file behind; no cleanup is present in this path. Existing startup manifest verification limits the consequence described in the rereview to artifact litter; this assignment did not independently test startup or trigger that post-write failure.

No new checkpoint-integrity failure occurred in the final short-temp run. The long-temp failures above remain explicit environmental/test-portability findings, not hidden by the final pass. Source-label provenance against an independent authoritative extraction inventory remains unverified by design. Synthetic suite success does not certify corpus completeness, release readiness, GUI/DPI behavior, or master acceptance.

## Current SHA-256 file identities

Hashes below identify current working-tree bytes, not a commit. For the ten files marked `stable`, before/after suite snapshots and a final comparison matched exactly (`hashes-before.json`, `hashes-after.json` in the evidence root). Other files were hashed during closeout review only. These hashes cover the principal tests/producers/helpers reviewed, not every transitively loaded additive helper.

| File | SHA-256 | Observation |
|---|---|---|
| `Test-DqixViewerCheckpoint.ps1` | `98CB2B28A5BBB2F59142347E4B1A6522F64C111D81725EE48AB4DEFD43424439` | stable |
| `Test-DqixRomCheckpoint.ps1` | `1EB6EAD92C4157FB20876B97051939EA9A7F9DE6EA843F4A17CCE85158ACD8F4` | stable |
| `Test-DqixMapSources.ps1` | `51DB3CB559226972C734E4093D4440DF6A592C112FA166E2D2261EABDA965546` | stable |
| `New-DqixViewerCheckpoint.ps1` | `984FED36852DB856E3B3E922543A7F337CDEF565871B632EAFDC62CD58A2715F` | stable |
| `New-DqixRomCheckpoint.ps1` | `CFB18C381DE366D85F42D692AA3C1777F668B2D1EACDDBAE81B50D840BA09522` | stable |
| `New-DqixAdditiveCheckpoint.ps1` | `3BA338C8C51E8B9D331EA58D937F761C143D8FFD065024D55FF47C71002ADA3E` | stable |
| `Export-DqixMapSources.ps1` | `B88247F810CAF34984BD4333776387D6CBA6245C7F8D96AE0EBAD61E1CFC0C26` | stable |
| `Repair-DqixPreparedWorkspace.ps1` | `D832893A764C111826FF3A5EC683F3BCD80A71E554DE42201CBF7DB0E8E181CC` | stable |
| `DqixTextureCatalog.cs` | `93226C1628DFD763A5ED8C08DC838338584D96E130F4E842DD356545F39AE5C1` | stable |
| `Build-DqixTextureLibrary.ps1` | `705D9127CC383BCE5EDACA3C601122702F2985ACAC52019E10BD146CA1931962` | stable |
| `DqixWorkspace.ps1` | `9CC3B4082C6D5053A984E3B41D9AE7CF58337C95A9D7F96B600797B6B675BA20` | review snapshot |
| `DqixGraphics.cs` | `1FE85EBAD78343CC640AB781CA6C36CB4272CCE7C1DBAC46DA64F61825D19BA7` | review snapshot |
| `DqixFileSafety.ps1` | `82C87EB84E53D51A02428B70B675ADC69CC894B2207C600DBCC99F8BAB127FC3` | review snapshot |
| `DqixCatalogIntegrity.ps1` | `F57DAC77E834E1EFA7E3A07213F0A35D2E8FF4EE3A91563783E0EEDFF997D854` | review snapshot |
| `New-DqixObgCohort.ps1` | `E79E9830D660E7B877301F18EFBC7F224E60A352C4DF12A0636791FE491570CE` | review snapshot |
| `docs/workbench/execution-2026-10-20/checkpoint-rereview.md` | `36FBA56F5801FA63839F07B37A3076C00E72751BEDF42221F078E79FE2993E01` | review snapshot |
