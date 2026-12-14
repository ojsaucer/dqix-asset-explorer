# Build receipt, canonical head

One receipt per canonical head. Older figures keep their own commit.

| Field | Value |
|---|---|
| Date | 2026-12-14 |
| Branch | `release/v1.0-integration` (canonical) |
| Source commit | `3887f5d` (A3's second merge `af88521`, the registry record `4d99660`, the helper drift fix `2adcdba`, the area-scene split `c156ab6`, the checkpoint-fixture fix `3887f5d`) |
| Build path | `C:\ci\artifacts\DQIXAssetExplorer-3887f5d88064.exe` |
| Size | 299,656,022 bytes |
| SHA-256 | `02752c7e7b34af2f1abd06b693f5cca88353a16cb86984a4e665588b863422af` |
| Built by | job `package:portable`, pipeline `3197270832`, on the Windows runner `dqix-windows-jay-pc` |
| Build command | `Publish-DqixSingleFile.ps1 -Output dist`, one self-contained file with FFmpeg inside |

## Verification that exists for this file

| Check | Result | Where it is written |
|---|---|---|
| `smoke:runner` | success | runner log, pipeline `3197270832` |
| `validate:repository` | success | runner log, pipeline `3197270832` |
| `build:desktop` (`dotnet build`, 0 errors) | success | runner log, pipeline `3197270832` |
| `test:rom-free-gate` | success | runner log, pipeline `3197270832` |
| `package:portable`, with its disk checks after the publish | success | runner log, pipeline `3197270832` |
| ROM-free gate on this PC | **PASS, all 134 suites, 12 skip reports, exit 0** | `%TEMP%\gate-3887f5d.log`, on this exact commit |
| Test registry | PASS, 2836 checks, 243 scripts, 134 gate suites | run on this PC |
| Area scenes, real checks | PASS, 56 checks, exit 0, workspace `b-251d452f2153`, not clean | `tests/registry.json`, run on this PC |
| Helper pair drift (`Test-DqixHelperDrift.ps1`) | PASS, 18 checks, record refreshed in `2adcdba` | run on this PC |

The job text of the CI jobs is not readable without an API token, which this project does not use.
The runner log records each job as success, with no failure in pipeline `3197058463`.

## What this head carries and what it does not

- Merged: `fix/p0-selftest-map-wait` twice (`f242782`, then `42fb649`) and `feat/movies-a2` (`fb16c06`).
- Carried gap, not a pass: `Test-DqixLibraryStage.ps1` is not reported, because the library has the
  same pixels at a different stored resolution.
- The movie census is corrected to Agent 4's independent verification. Meaningful preview and the full
  intersection are "not tested"; one movie export is confirmed (TD) and five are read from a record.
- The area-scenes suite is split, not dropped: `Test-DqixAreaScenes.ps1` keeps its synthetic checks in the
  gate, and `Test-DqixAreaScenesReal.ps1` holds the real checks as `real-checkpoint`. The gate runs 134
  suites, and `ci/Run-DqixPipeline.ps1` pins that number on purpose.
- The accepted language set names `de`, `es`, `fr`, `it` and `Unknown` beside `English` and `Neutral`, in
  `DqixCatalogIntegrity.ps1`, `New-DqixViewerCheckpoint.ps1` and `Test-CuratedDqixLibrary.ps1`.

## What is not verified on this file

- The clean-room gate did not run. It needs a ROM and the owner's approval.
- Byte-for-byte reproducibility was not measured: this commit has not been built twice.
- Meaningful movie preview was not tested. A window was not opened.
- The full movie intersection was not tested.
- No fresh ROM preparation was run by Agent 1. A fresh prepare in the standalone app stays unproved.
- A window was not opened from this file.

The receipt commit itself moves the branch by one document commit and is pushed with `-o ci.skip`.
The build it names is the pipeline above, and no code differs.

## History

| Source commit | Path | Size | SHA-256 |
|---|---|---:|---|
| `7b884f1` | `C:\ci\artifacts\DQIXAssetExplorer-7b884f16cf10.exe` | 299,656,022 | `8b12dde5e2884d7caf74e6feeef4ef154fc3b5288cb6154b0b7d56688d13ebcc` |
| `a22e3f2` | `C:\ci\artifacts\DQIXAssetExplorer-a22e3f25ad0f.exe` | 299,647,830 | `ae5dba0efb16ec353513962a5d05bdf0485dde14e48107e178879a616fff01b1` |
| `6cdd062` | `C:\ci\artifacts\DQIXAssetExplorer-6cdd062a65e5.exe` | 299,623,254 | `e5de11d1d18b7f37c59efec799ea1f38b5012c38623c4250b67edb4b54b2ece8` |
| `5a76262` | `C:\ci\artifacts\DQIXAssetExplorer-5a762620d2aa.exe` | 299,623,254 | `d848568b31237d5bbb4d95bbc9e09a9c29ebfde306b3f416a35970243d3ed05e` |
| `156d26d` | `C:\ci\artifacts\DQIXAssetExplorer-156d26d4b4d5.exe` | 299,623,254 | `6f9d2957fafd317b48f2dff73e0b5178b8022702d28508b531ab69e22f069d8c` |
