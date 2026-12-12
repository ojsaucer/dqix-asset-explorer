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

**Artifact of record** (the owner confirmed this file; QA re-tests this hash):

| Field | Value |
|---|---|
| Path | `C:\Users\johnn\Desktop\dqix modding\src\DqixDesktop\bin\Release\net10.0-windows\win-x64\publish\DQIXAssetExplorer.exe` |
| Size | 158,999,442 bytes |
| SHA-256 | `c733619f3f77a26c43080cfeae3105f684fb9868a6ee36b0108740a1ff3bf42b` |
| Version | pre-release, gate `d8624d7`, no tag |
| Built by | `Publish-DqixSingleFile.ps1` on 2026-12-12 |

**D-1 witness on that artifact, 2026-12-12.** The packaged exe was started from its publish folder,
because the app reads its own `.cs` copies from beside the exe:

```
cd <publish folder>
.\DQIXAssetExplorer.exe -Workspace "C:\Users\johnn\Desktop\v1-acceptance\ws-clean" -SelfCheck
SELF-CHECK: all sections opened      exit=0
```

It passed the workspace guard with `Program.cs:716` on the normal start path, so **D-1 is ABSENT** for this
build. No window was opened: `-SelfCheck` reaches the same guard and every section without one. The
windowed start is still unmeasured here.

**Second finding from the same run.** The exe alone, copied to an empty folder, stops with
`The application build output is incomplete: the model code identity needs four files.` The artifact is
not one file: it needs its `.cs` copies beside it. That is the embedding item, still open.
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
| ROM-free gate at `d8624d7` | 131 suites, 629 PASS, 0 fail, 1 skip report, exit 0 |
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

## Model count units

Two numbers describe models, and they count different things. Both are recorded so no page claims the
other's quantity:

| Number | Unit | Meaning |
|---:|---|---|
| 8,806 | model files | what the Models page lists: 8,789 distinct paths, 17 files that two paths use, 19 entries that come through `.svn\text-base` copies |
| 13,114 | model occurrences | the older count: one row per place a model appears inside a container, so one file that two archives hold counts twice |

## Issues

**P0** — the single-file artifact could not open a prepared workspace.
- Cause: the launcher unpacks itself to `<workspace>\Runtime\app\<hash>`, which lies inside the chosen
  workspace, and `WorkspaceLocator.AssertPreparationWorkspace` refused any code directory inside the data
  root. Fixed: that layout is accepted as app-managed data under `<workspace>\Runtime`, and a workspace
  that is the app's own program folder is still refused. The artifact was rebuilt on this fix; QA can
  re-test. Not yet re-tested by an agent: the artifact has not been started against a prepared workspace.

**P1**
- The resolver returns 268 rows of a 15,680-row catalog, so the model index starts nearly empty.
  Owner: Agent 3. Not fixed here.
- `SCRIPT_STRINGS` is not offered by the Text page or the export yet (Agent 2's `strings` stage writes
  `cells.csv` and `joined-lines.csv`).
- `v1/01` replay and cancel sweep are not done.
- The embedding (one file with no tools beside it) is designed in the ledger §9 and not implemented.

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
