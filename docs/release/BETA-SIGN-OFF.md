# Beta sign-off: DQIX Asset Explorer 1.0.0

**GATE: RED — 2 of 9 conditions passed.** Updated 2026-12-12.

Artifact under test: `93bd5d8a4db82d6017d391b810cbce7225edd4afe12eaa950cd4ae60481745e0`,
136,742,912 bytes, version `1.0.0+c81f81a4`, source `d170b84`. Folder builds in the receipts are
named; a folder build does not prove the artifact.

| # | Condition | State | Command that proves it | Receipt |
|---|-----------|-------|------------------------|---------|
| 1 | No open P0 | **fail** 2026-12-12 | `powershell -NoProfile -File tests\qa\Compare-DqixStartPaths.ps1 -Exe <artifact> -Workspace <prepared ws>` — passes when the viewer window opens and no dialog appears | `start-paths-artifact-2026-12-12.txt` (dialog), `start-paths-head-2026-12-12.txt` (F-09 dialog) |
| 2 | No open P1 | **fail** 2026-12-12 | `powershell -NoProfile -File tests\qa\Check-DqixRefusalWording.ps1 -Exe <build>\DQIXAssetExplorer.exe -Workspace <prepared ws>` — passes at `5 of 5`; `tests\qa\Check-DqixKnownDefects.ps1` — passes when D-2 to D-5 and D-9 are `ABSENT` | `refusal-wording-head-2026-12-12.txt` (1 of 5), `known-defects-437244b-2026-12-12.txt` |
| 3 | Fresh-user workflow passes | **blocked** 2026-12-12 | `powershell -NoProfile -File tests\qa\Run-DqixFreshUser.ps1 -Artifact <exe> -Rom <rom> -Root <new folder> -Receipt <file>` — passes at exit 0 with 9 pass | `freshuser-head-2026-12-12.txt` (2 pass, 7 blocked, exit 2) |
| 4 | One verified exe | **fail** 2026-12-12 | `Get-FileHash <exe> -Algorithm SHA256` and `(Get-Item <exe>).VersionInfo`, then row 1 on that same hash | `start-paths-artifact-2026-12-12.txt` (hash, size, dialog) |
| 5 | App works offline | **blocked** 2026-12-12 | None yet. Needs one run with the network adapter disabled, recording every connection attempt | none |
| 6 | Workspace confinement holds | **pass** 2026-12-12 | `powershell -NoProfile -File Test-DqixReleaseSafety.ps1` — rejects a junction and a non-empty output, refuses a code folder inside the data folder | `public-gate-2026-12-12.txt` (119 suites), `start-paths-artifact-2026-12-12.txt` (refusal) |
| 7 | Previews and exports work | **fail** 2026-12-12 | `powershell -NoProfile -File tests\qa\Run-DqixSyntheticAcceptance.ps1`, then `Measure-DqixExportChecks.ps1 -Exe <artifact> -Workspace <ws> -Seconds 900` — passes when the run finishes and the save folder holds one file of each kind | `synthetic-acceptance-2026-12-12.txt` (14 of 16), `exportchecks-437244b-900s.txt` (no completion), `export-sweep-2026-12-12.txt` (folder build) |
| 8 | Limits documented | **pass** 2026-12-12 | Read `docs\release\RELEASE_READINESS.md`, section `Limits of this statement` | `docs\release\RELEASE_READINESS.md` (in repo) |
| 9 | QA approval | **blocked** 2026-12-12 | Signature below, only when rows 1 to 8 are pass | none |

## Signature

```
QA (Agent 4, independent): ______________________   Date: __________
Owner approval to publish:  ______________________   Date: __________
Artifact SHA-256 approved:  ________________________________________
```

Rules for this page: a row says `pass` only with a receipt named in the row; a folder build is named
`(folder build)`; the gate line and the count change with the rows; this page is updated every turn.
