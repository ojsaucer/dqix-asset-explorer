# Build receipt, canonical head

One file per canonical head. This is the only build receipt; the older figures in `STATUS.md` are
history and keep their own dates.

| Field | Value |
|---|---|
| Date | 2026-12-14 |
| Branch | `release/v1.0-integration` (canonical) |
| Source commit | `5a76262` |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-5a762620d2aa.exe` |
| Size | 299,623,254 bytes |
| SHA-256 | `d848568b31237d5bbb4d95bbc9e09a9c29ebfde306b3f416a35970243d3ed05e` |
| Built by | job `package:portable`, pipeline `3195608896`, on the Windows runner `dqix-windows-jay-pc` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |

## Verification that exists for this file

| Check | Result | Where it is written |
|---|---|---|
| `smoke:runner` | success | runner log, job `18946891458` |
| `validate:repository` | success | runner log, job `18946891459` |
| `build:desktop` (`dotnet build`, 0 errors) | success | runner log, job `18946891460` |
| `test:rom-free-gate` (ROM-free regression) | success | runner log, job `18946891461` |
| `package:portable`, with its eight disk checks after the publish | success | runner log, job `18946891462` |
| Artifact name matches the commit | `5a762620d2aa` is the short head | `ci/Save-DqixArtifact.ps1` |

The job text of those five jobs is not readable without an API token, which this project does not
use. The runner log records each job as success. That is the evidence used here; the counts of
suites and PASS lines on `5a76262` were not read.

## What is not verified on this file

- A window has not been opened from this file. The window proof of record is on an older file
  (`e02bb04a…`), dated 2026-12-13.
- A movie has not been converted from this file.
- The clean-room gate needs a ROM and explicit approval, and did not run.
- Byte-for-byte reproducibility was not measured: no commit has been built twice. Two commits with
  the same app code (`156d26d`, `5a76262`) give the same size and different hashes, because the
  product version carries the commit id.

## Previous build, same app code

| Field | Value |
|---|---|
| Source commit | `156d26d` |
| Path | `C:\ci\artifacts\DQIXAssetExplorer-156d26d4b4d5.exe` |
| Size | 299,623,254 bytes |
| SHA-256 | `6f9d2957fafd317b48f2dff73e0b5178b8022702d28508b531ab69e22f069d8c` |

`git diff --stat 156d26d..5a76262` changes only `.gitlab-ci.yml` and `ci/*.ps1`. No file under
`src/` changed, so the app code in both files is the same. The hashes differ because the version
string names the commit.
