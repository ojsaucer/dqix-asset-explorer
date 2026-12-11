# Phase D artifact pointer

Text for the master's ledger. Adds one row group so Phase D points at one place: the four release
artifacts, their hashes, and the checklist that the guarded run follows.

```
release command   powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Release-DqixSingleFile.ps1
release folder    artifacts\            (gitignored; never committed)
artifact 1        artifacts\DQIXAssetExplorer.exe          136,619,008 B (this build)
artifact 2        artifacts\FFmpeg-LICENSE.txt             7,652 B   sha256 e3a994d82e644b03a792a930f574002658412f62407f5fee083f2555c5f23118
artifact 3        artifacts\FFmpeg-NOTICE.txt              811 B     sha256 8b7e0dd6a8f8ba6a0efdc9feee36d1e7560727a216bb62d39ac4157c0f5e13b1
artifact 4        artifacts\release.txt                    size, sha256, build date, the three names, guard workspace
receipt of truth  artifacts\release.txt                    (the build is not byte-reproducible; the receipt is)
guard checklist   docs\workbench\release-checklist.md
guard proof log   artifacts\release.txt line "guard start: 15 checks, 0 failed, ..."
```

Notes for the ledger row:

- The download hash changes between builds, so the ledger must cite `release.txt`, not a fixed hash.
- The guarded run copies nothing into `TEMP` or `LOCALAPPDATA`; the 15 checks in `Release-DqixSingleFile.ps1`
  inspect those folders, the folder beside the exe, and the profile, and compare the workspace before
  and after.
- Phase D uses the command above with no flags. Add `-SkipBuild` only to repeat the guard on the same
  binary.
