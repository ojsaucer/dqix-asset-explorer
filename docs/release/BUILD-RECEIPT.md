# Build receipt, canonical head

One file per canonical head. The older figures below are history and keep their own commit.

| Field | Value |
|---|---|
| Date | 2026-12-14 |
| Branch | `release/v1.0-integration` (canonical) |
| Source commit | `6cdd062` (the four replay commits `19bc144`, `a0dd8d5`, `b131606`, `f040bd3`, then the record `6cdd062`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-6cdd062a65e5.exe` |
| Size | 299,623,254 bytes |
| SHA-256 | `e5de11d1d18b7f37c59efec799ea1f38b5012c38623c4250b67edb4b54b2ece8` |
| Built by | job `package:portable`, pipeline `3195892608`, on the Windows runner `dqix-windows-jay-pc` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |

## Verification that exists for this file

| Check | Result | Where it is written |
|---|---|---|
| `smoke:runner` | success | runner log, pipeline `3195892608` |
| `validate:repository` | success | runner log, pipeline `3195892608` |
| `build:desktop` (`dotnet build`, 0 errors) | success | runner log, pipeline `3195892608` |
| `test:rom-free-gate` | success | runner log, pipeline `3195892608` |
| `package:portable`, with its eight disk checks after the publish | success | runner log, pipeline `3195892608` |
| ROM-free gate, run on this PC on the same head | **PASS, all 134 suites, 12 skip reports, exit 0** | `%TEMP%\gate-6cdd062.log`, this run, 2026-12-14 |
| Compile of the root C# tree (`CompileAll2.ps1`) | compile ok | run on this PC before the gate |

The job text of the five CI jobs is not readable without an API token, which this project does not
use. The runner log records each job as success; the gate's own PASS line was read from the local
run on the same commit.

One earlier pipeline on this branch, `3195861435` at `ca4985a` (documents and CI only), recorded
`test:rom-free-gate` as **failed**. The gate passed on `6cdd062` in CI and locally, so the failure did
not repeat. Its job text is not readable, so the cause is not known.

## What is not verified on this file

- A window has not been opened from this file.
- A movie has not been converted from this file, and no movie cancel was measured end to end. The
  stop path changed in `19bc144`; the staging checks pass, but the branch's cancel sweep needs a CLI
  switch this head does not have.
- The clean-room gate needs a ROM and explicit approval, and did not run.
- Byte-for-byte reproducibility was not measured: no commit has been built twice.

## History

| Source commit | Path | Size | SHA-256 |
|---|---|---:|---|
| `5a76262` | `C:\ci\artifacts\DQIXAssetExplorer-5a762620d2aa.exe` | 299,623,254 | `d848568b31237d5bbb4d95bbc9e09a9c29ebfde306b3f416a35970243d3ed05e` |
| `156d26d` | `C:\ci\artifacts\DQIXAssetExplorer-156d26d4b4d5.exe` | 299,623,254 | `6f9d2957fafd317b48f2dff73e0b5178b8022702d28508b531ab69e22f069d8c` |
