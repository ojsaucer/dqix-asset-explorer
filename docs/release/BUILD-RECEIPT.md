# Build receipt, canonical head

One file per canonical head. Older figures below keep their own commit.

| Field | Value |
|---|---|
| Date | 2026-12-14 |
| Branch | `release/v1.0-integration` (canonical) |
| Source commit | `a22e3f2` (the merges `f0fd54b` and `42d163c`, the corrections `3a92370`, `4b0c9c1`, `2b556fd`, then the record `a22e3f2`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-a22e3f25ad0f.exe` |
| Size | 299,647,830 bytes |
| SHA-256 | `ae5dba0efb16ec353513962a5d05bdf0485dde14e48107e178879a616fff01b1` |
| Built by | job `package:portable`, pipeline `3196533308`, on the Windows runner `dqix-windows-jay-pc` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |

## Verification that exists for this file

| Check | Result | Where it is written |
|---|---|---|
| `smoke:runner` | success | runner log, pipeline `3196533308` |
| `validate:repository` | success | runner log, pipeline `3196533308` |
| `build:desktop` (`dotnet build`, 0 errors) | success | runner log, pipeline `3196533308` |
| `test:rom-free-gate` | success | runner log, pipeline `3196533308` |
| `package:portable`, with its eight disk checks after the publish | success | runner log, pipeline `3196533308` |
| ROM-free gate on this PC | **PASS, all 134 suites, 12 skip reports, exit 0** | `%TEMP%\gate-2b556fd.log`, run on `2b556fd`; `a22e3f2` adds documents only |
| Helper compile (`CompileAll2.ps1`) | compile ok | run on this PC |
| Helper pair drift (`Test-DqixHelperDrift.ps1`) | PASS, 18 checks, record refreshed | run on this PC |

The job text of the CI jobs is not readable without an API token, which this project does not use.
The runner log records each job as success; the gate's own PASS line was read from the local run.

## What this head carries and what it does not

- Merged: `fix/p0-selftest-map-wait` (`f242782`) and `feat/movies-a2` (`fb16c06`).
- Carried gap, not a pass: `Test-DqixLibraryStage.ps1` is not reported, because the library has the
  same pixels at a different stored resolution.
- The movie census is corrected to Agent 4's independent verification. Agent 2's export and play runs
  are recorded, not re-run by Agent 1.

## What is not verified on this file

- A window has not been opened from this file, so no movie preview is proved. Agent 4's record says
  meaningful preview is not tested.
- One movie export is confirmed by Agent 4 (TD); the other five are read from a record.
- The clean-room gate needs a ROM and explicit approval, and did not run.
- Byte-for-byte reproducibility was not measured: no commit has been built twice.

The receipt commit itself moves the branch by one document commit and is pushed with `-o ci.skip`.
The build it names is the pipeline above, and no code differs.

## History

| Source commit | Path | Size | SHA-256 |
|---|---|---:|---|
| `6cdd062` | `C:\ci\artifacts\DQIXAssetExplorer-6cdd062a65e5.exe` | 299,623,254 | `e5de11d1d18b7f37c59efec799ea1f38b5012c38623c4250b67edb4b54b2ece8` |
| `5a76262` | `C:\ci\artifacts\DQIXAssetExplorer-5a762620d2aa.exe` | 299,623,254 | `d848568b31237d5bbb4d95bbc9e09a9c29ebfde306b3f416a35970243d3ed05e` |
| `156d26d` | `C:\ci\artifacts\DQIXAssetExplorer-156d26d4b4d5.exe` | 299,623,254 | `6f9d2957fafd317b48f2dff73e0b5178b8022702d28508b531ab69e22f069d8c` |
