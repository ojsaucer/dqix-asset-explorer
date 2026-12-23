# Phase D artifact pointer

Text for the master's ledger. Adds one row group so Phase D points at one place: the release
artifacts, their hashes, and the checklist that the guarded run follows.

```
release command   powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Release-DqixSingleFile.ps1
release folder    artifacts\            (gitignored; never committed)
artifact 1        artifacts\DQIXAssetExplorer.exe          136,647,680 B (this build)
artifact 2        artifacts\FFmpeg-LICENSE.txt             7,652 B   sha256 e3a994d82e644b03a792a930f574002658412f62407f5fee083f2555c5f23118
artifact 3        artifacts\FFmpeg-NOTICE.txt              811 B     sha256 8b7e0dd6a8f8ba6a0efdc9feee36d1e7560727a216bb62d39ac4157c0f5e13b1
artifact 4        artifacts\Apicula-LICENSE.txt            627 B     sha256 e4d136f5aaed06b5ba7c0300e2febd2f77ec0cc03d6fa0ff0093e22c43da073f
artifact 5        artifacts\Apicula-SOURCE.txt             622 B     sha256 ae220a675aa0c968efedcd7d87d425a98d389ca9cedc5798e4263463bfa22662
artifact 6        artifacts\release.txt                    size, sha256, build date, the notices, guard workspace
artifact 7        artifacts\DotNet-LICENSE.txt             9,519 B   sha256 7f6839a61ce892b79c6549e2dc5a81fdbd240a0b260f8881216b45b7fda8b45d
artifact 8        artifacts\DotNet-THIRD-PARTY-NOTICES.txt 94,576 B  sha256 387f2a4d457d0885d65589c117dab1bb9f36f2b8e0dfdcf807855078b05f5450
receipt of truth  artifacts\release.txt                    (the build is not byte-reproducible; the receipt is)
guard checklist   docs\workbench\release-checklist.md
guard proof log   artifacts\release.txt line "guard start: 23 checks, 0 failed, ..."
```

Notes for the ledger row:

- The download hash changes between builds, so the ledger must cite `release.txt`, not a fixed hash.
- The guarded run copies nothing into `TEMP` or `LOCALAPPDATA`; the 23 checks in `Release-DqixSingleFile.ps1`
  inspect those folders, the folder beside the exe, and the profile, and compare the workspace before
  and after.
- Phase D uses the command above with no flags. Add `-SkipBuild` only to repeat the guard on the same
  binary.
