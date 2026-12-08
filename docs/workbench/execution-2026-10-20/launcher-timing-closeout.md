# Packaged script GUI timing closeout

Executed 2026-10-21, one fresh application-cache launch followed by one warm launch. No production edits. Diagnostic: `Test-DqixLauncherTimingProbe.ps1`.

## Observed results

All timings start immediately before `Start-Process` invokes Windows PowerShell with `-NoProfile -STA -ExecutionPolicy Bypass -File Start-DqixTextureViewer.ps1`. The actual GUI script ran, not an initializer-only benchmark or `-ValidateOnly`. Window style was **Normal**, not Hidden. Detection used `EnumWindows`, `GetWindowThreadProcessId`, and `IsWindowVisible`, polling at approximately 100 ms; it did not use `Process.MainWindowTitle`.

| Run | Owned PID | Loading visible | Main visible | Actual cache receipt |
| --- | ---: | ---: | ---: | --- |
| Cold app cache | 31880 | 2.963 s | 16.912 s | verified / cold |
| Warm app cache | 18076 | 2.890 s | 12.921 s | verified / warm |

Main-window handles were 5769496 and 5966822. Both lifecycle logs independently record `form-shown` with `Visible=True`, followed by `form-closing`, `form-closed`, and `message-loop-exit`. The probe posted `WM_CLOSE` only to DQIX windows whose native owner PID matched its own launched process. Both processes exited; no kill was used. The process API returned null exit codes, so no exit-code success claim is made. WinForms recorded `TaskManagerClosing`, consistent with externally posted `WM_CLOSE`.

## Readiness evidence and its boundary

PID-checked UI Automation snapshots completed in bounded background jobs (12-second timeout), capturing all 61 reported descendants per run. Both exposed:

- `Ready - jr_sub_chara_en | 256 x 96 original pixels. Select this image to export its PNG.`
- `15961 / 15961 unique PNGs | page 1 of 160 | private, no uploads`
- `Open original PNG` and search/section controls.

Snapshot completion timestamps were `2026-10-21T06:17:22.4395445Z` cold and `2026-10-21T06:17:36.5796474Z` warm. These are **post-main-window samples**, not first-ready timestamps. UIA exposed mostly generic `ControlType.Pane` elements and numeric IDs. Its readable ready/status text is evidence of the application's reported initial state, but is insufficient to verify rendered thumbnail pixels, interaction correctness, or earliest useful result. Therefore **first-useful-result timing remains unclaimed/null**. Startup receipts report `FullRowsResolved=268` before GUI construction; that is not a measurement of later GUI readiness or total post-launch resolution.

## Inputs and isolation

- Bundle: `C:\Users\johnn\AppData\Local\Temp\opencode\parallel-closeout-package-676158b86130\app`
- Packaged launcher SHA-256: `77706D47BC7BC188DCA99C2EBFABA3018FDACC473CFD05AEEB374A008DC527FE`
- Existing R3 pointer: `C:\Users\johnn\AppData\Local\Temp\opencode\dqix-r3-fresh-20261020-073746\DQIX_DATA\a5bbe96f69256d97\prepared-workspace.json`
- Checkpoint was taken directly from that pointer's `.Checkpoint`, with pointer hash verification before launch. Checkpoint SHA-256 remained `DDBE2F3BF07E16DB608F74025E2EAE219681E1BF2B5FC995C1201FA3EEF98062` afterward.
- Explicit writable workspace, cache, and selection directories were respectively `workspace`, `app-cache`, and `selections` under the new task root below. Source review established explicit checkpoint bypasses discovery/preparation and explicit workspace isolates lifecycle diagnostics. No `RomPath`, preparation, force, deletion, source repair, or OS/display changes were requested or performed. Existing prepared sources/cache were not targeted for writes; only checkpoint bytes were independently hash-checked, not a full source-tree mutation audit.

## Retained evidence

Root: `C:\Users\johnn\AppData\Local\Temp\opencode\launcher-timing-closeout-20261021-a`

- `summary.json`: invocation arguments, origin UTC, window handles/titles, timings, launcher/checkpoint hashes, closure observations.
- `cold-app-cache\` and `warm-app-cache\`: `timing.json`, `uia.json`, `stdout.txt`, `stderr.txt`.
- `workspace\diagnostics\viewer-31880-bfaf16406b054eb9a522b3ac5f07920b.jsonl`
- `workspace\diagnostics\viewer-18076-a4b642b8e585487e9d6f05c0318ee046.jsonl`
- `app-cache\startup-31880.json` and `startup-18076.json`: verified cold/warm receipts with matching fingerprint `1F3E86E2C83090B8DD53FFE4264A21933199CC0227314CF677D4288048F95425`.

Limitations: single samples; app cache only is cold (OS/disk/JIT caches uncontrolled); visibility means native visibility state, not unobscured screen pixels; 100 ms polling plus scheduling overhead; no screenshot/pixel validation or interaction test. This measures direct **PS1** launch only, not CMD/VBS entry points, and establishes no mandatory performance-budget acceptance.
