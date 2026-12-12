# Status, V1.0 integration

Date: 2026-12-12.
Branch: `release/v1.0-integration`.
Base commit: `d7acc36` (`csharp-migration`, gate green).
Integration commit: `7625390` (newest head; the gate ran on it). Earlier green: `d170b84`, `8afbd4c`.
Owner: not yet accepted. Nothing is published.

## Acceptance workspace

Both Agent 4 and the owner use this one folder; nobody runs a second preparation:

- Root: `C:\Users\johnn\Desktop\v1-acceptance\ws-clean`
- ROM SHA-256 prefix: `a5bbe96f69256d97`
- Build: `b-251d452f2153`
- ROM file: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`
- Sound archives: `<build>\UNPACKED\data\data\sound\se_norm.sdat`, `se_btl.sdat`

## Artifact

- Name: `DQIXAssetExplorer.exe` (single-file publish of the desktop app).
- Built: `Publish-DqixSingleFile.ps1` on 2026-12-12, from head `8afbd4c` plus the working tree.
- Size: 158,995,346 bytes (151.6 MiB).
- SHA-256: `77692386d4c0bb93620bd393ce9ea067357377a1b58771ce28eb8022136d500f`.
- Contents audit: **not a single file yet.** The publish folder holds 18 files: the exe, `apicula-latest-windows\apicula.exe`, `tools\ffmpeg\ffmpeg.exe`, three JSON rule files, two licence texts, and nine `.cs` helper copies that the build copies but the app does not read at run time.

## Build

| Check | Result |
|---|---|
| `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release` | 0 errors |
| `CompileAll2.ps1` | 0 errors |
| `-SelfCheck -Workspace <accepted workspace>` | all sections opened |

## Automated results

| Run | Result |
|---|---|
| ROM-free gate at `7625390` | 131 suites, 629 PASS, 0 fail, 1 skip report, exit 0 |
| Skip report | `Test-DqixObg.ps1`: research CSV not accessible. A skip is not a pass. |
| Workspace contract | 73 checks, pass |
| Audio browser | 38 checks, pass |
| Splitter guard | 13 checks, pass, no window |
| Performance probe | 8 rows written, 5 measured, 3 need a window |

The gate ran on the head `7625390` and stayed green. A green gate on an older commit is not used as the head's result.

## Real-ROM results

| Area | Result |
|---|---|
| Preparation | owner's ROM prepared, accepted workspace `a5bbe96f69256d97/b-251d452f2153` |
| Catalog | 9,416 asset rows |
| Audio | 1,900 used SSEQ records, 14,329 notes, 0 refusals |
| Map geometry | C01M14: 9 parts, 1,536 vertices, 512 triangles, collision from `.col2` |
| Model to glTF | one model exported, 140 ms |

## GUI acceptance

`-SelfCheck` opens every section without a window. No windowed acceptance run has been made on this
branch. The owner's test batch holds it, with the three window performance rows.

## Coverage by type

| Type | State |
|---|---|
| Textures | integrated, exported on the owner's ROM |
| Sprites | integrated, export families pass |
| Maps and collision | integrated; scene placement is open |
| Models and animations | integrated; newer animation work is open on `v1/02` |
| Fonts and Symbols | integrated, suites pass |
| Audio | integrated, measured |
| Movies | built, not run here |

## Open tasks

1. Re-run the gate on this branch after the `-StartupProbe` removal.
2. Merge the newer `v1/01`, `v1/02` and `v1/03` commits, one branch at a time, gate each time.
3. Build the single-file artifact and audit its contents, dependencies and notices.
4. Prove workspace confinement by path audit.
5. Triage the CI workflows.
6. Tag `v1.0.0-alpha.1` only when its gate passes.

## Issues

**P0** — none known.

**P1**
- The single-file artifact is not built, so no dependency, licence or asset-exclusion claim is proved.
- `v1/01` (`a8eeb82`), `v1/02` (`e0b97aa`) and `v1/03` (`b86e698`) each hold unmerged commits.

**P2**
- `-StartupProbe` retired; the hang cause was not found and is not pursued.
- Three performance rows need a window.
- The `dotnet10-compat` suppression is unreviewed.

**P3**
- The research branch's `.col2` notes disagree with the census reader; the reader wins.

## Known limits

- Windowed acceptance is not run by any agent.
- No branch was merged without a gate run after it.
- A skipped suite is never counted as a pass.

## Blocked

- Publishing and any GitHub release wait for the owner's word.
- CI account-level failures are recorded once as an environment limit, not chased.

## Next gate

The ROM-free gate on this branch after the retirement commit, then `v1/01` integration.
