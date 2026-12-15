# Branch reconciliation, Phase 0

> Historical record from 2026-12-12. Branch heads and decisions below keep their
> date; current release state is in `docs/release/STATUS.md` and `BACKLOG.md`.

Written by A1 on 2026-12-12 from `release/v1.0-integration` at `fe160fa`. Counts are
`git rev-list --count release/v1.0-integration..<branch>`.

The rule for this pass: no branch is merged whole. Each take is a small commit on the integration head,
reviewed owner by owner, and a branch is closed as a source only when it holds no commit that is missing.

| Branch | Tip | Ahead | Take | Drop | Why |
|---|---|---:|---|---|---|
| `master` | `715a28a` | 0 | nothing | the branch | No commit here is missing from the integration tree. Public base only. |
| `csharp-migration` | `d7acc36` | 0 | nothing | the branch | The chosen base. Already the tree. |
| `v1/02-catalog` | `e0b97aa` | 0 | nothing | the branch as a source | Every commit is already inside the integration tree. |
| `v1/06-desktop` | `cee818a` | 0 | nothing | the branch as a source | Every commit is already inside. |
| `gui-consolidation` | `cf1c59d` | 0 | nothing | the branch | Fully inside. |
| `v1/05-audio-port` | `a832ea0` | 0 | nothing | the branch | Fully inside. |
| `v1/05-multimedia` | `96d5bb6` | 0 | nothing | the branch | Fully inside. |
| `v1/07-multimedia` | `716938d` | 0 | nothing | the branch | Fully inside. |
| `dotnet10-compat` | `24484d1` | 1 | nothing | the commit | It records that .NET 10 compiles with `WFO1000` suppressed. The tree already builds on .NET 10 without that suppression, and an unreviewed suppression is not a feature. |
| `research/unidentified` | `7f0c996` | 6 | the `.col2` notes as documentation | the code and spec changes | The notes describe sections 2 to 4 and the BMBL wording. They are research, not product code. |
| `v1/01-infrastructure` | `734ff45` | 8 | containment proof `2398cc7`, cancel `af4eaf7` and `c47e517`, shipped-copy dispatch `e5a4b17` and `a8eeb82`, compile fix `c106855`, divergence naming `e4cc838`, checkpoint line endings `734ff45` | nothing | These are Phase 0 items 4 and 5: bounded cancel, texture writes staying inside the workspace, and the launcher failing cleanly. They touch files owned by A1 and A3, so each lands as its own commit with both owners. |
| `v1/03-census` | `58d0250` | 39 | the census and reader fixes, and the text-page contract as a document | the text page as a feature | The page is a resource category. Categories wait for Phase 0 to close. |
| `v1/04-shell` | `16b9d64` | 46 | `97325a9` (every row bound to the member it came from) and `600f4c1` (build locator with its four rules) | the export volumes (`da71d81`, `b32245d`, `cc6a180`, `16b9d64`) | Row ownership and build location are Phase 0 item 4. The export volumes are feature work and wait. |
| `v1/04-qa` | `76cc35b` | 32 | the refusal-sentence comparison `783818d`, the F-09 call-site record `18bf7ea`, the synthetic acceptance dataset `30a77ac`, the defect driver `bd3f07c` | the beta sign-off pages | These are the QA evidence Phase 0 items 4 and 7 need. They add tests and notes, not product code. |

## What this means for "one authoritative implementation"

1. The integration tree is the authority. Seven branches hold no commit that is missing, so they stop
   being sources: `master`, `csharp-migration`, `v1/02`, `v1/05-audio-port`, `v1/05-multimedia`,
   `v1/06`, `v1/07`, `gui-consolidation`.
2. Four branches still hold work to replay, one commit group at a time: `v1/01` (8), `v1/03` (39),
   `v1/04-shell` (46), `v1/04-qa` (32).
3. Two branches are closed without code: `dotnet10-compat` (1 commit, a suppression the tree does not
   need) and `research/unidentified` (notes only).
4. No replay has run yet. Until it does, a behaviour that exists only on one of those four branches is
   **not** in the product, and no report may claim it.

---

# Refresh, 2026-12-14, from `5a76262`

Counts are `git rev-list --count 5a76262..<branch>`. "Equivalent" is `git cherry` (a commit whose patch
is already in the head, shown as `-`). Archive branches are left out. The earlier report of about 125
branch-ahead commits is out of date: the real figure is **169** across eleven branches.

| Branch | Ahead | Equivalent | Class | Reason |
|---|---:|---:|---|---|
| `v1/04-shell` | 46 | 0 | deferred, plus reference only | Most commits are probes, receipts and page notes. The export volumes, the model and audio page work and the movie pacing are feature work and wait for Phase 0. Row binding `97325a9` is a conflict to settle: the tree has its own row-ownership check (`Test-DqixRowOwnership.ps1`, `1546b53`), and A3's catalog binding is not in the tree. |
| `v1/04-qa` | 41 | 0 | applies to the active category, and deferred for the sign-off pages | The refusal-sentence comparison, the F-09 call-site record, the synthetic dataset and the defect driver are the QA evidence Phase 0 items need. The beta sign-off pages wait. |
| `v1/03-census` | 39 | 0 | applies to the active category, plus deferred | Census commits are A2 evidence. `67d68d0` and `2a6cf16` report the build-identity defect; the text page contract waits for Phase 0. |
| `phase0/a2-model-line` | 13 | 3 | already integrated (3), reference only (10) | The parity part came in through `a7ab29e`. The rest is model coverage specification. |
| `v1/01-infrastructure` | 8 | 0 | applies to the active category | Bounded cancel, the containment note and the shipped-copy dispatch. The tree has cancel in the texture selection path from the first import and holds `WORKSPACE-CONTAINMENT.md`, but the branch's own commits are not in it. |
| `checkpoint/root-uncommitted-2026-12-13` | 7 | 1 | reference only | An unreviewed snapshot, captured as-is. |
| `research/unidentified` | 6 | 0 | reference only | Research notes on `.col2` and BMBL. The reader in the tree wins. |
| `fix/p0-selftest-map-wait` | 6 | 0 | **immediately required** | The only branch whose work blocks a fresh start: the one-file build cannot find the map converter and waits blind (`4b45ead`), the `DQIX_DATA` link comes before the candidates stage (`ba280f2`), the identity files are classified (`239ec5b`), and both parity suites get a real source tree and build folder (`2fabb19`). A3 finishes it; A1 integrates it. |
| `phase0/a2-evidence` | 1 | 1 | already integrated | Patch-equivalent in the head. |
| `dotnet10-compat` | 1 | 0 | superseded | A `WFO1000` suppression the tree does not need. |
| `checkpoint/v1-07-audio-2026-12-13` | 1 | 0 | reference only | An unreviewed snapshot of audio work. |

No branch is merged whole. A take is one commit on the integration head with its own check.

## The nine areas named by the directive

| Area | State on `5a76262` | Class |
|---|---|---|
| Resource row ownership | The contract and `Test-DqixRowOwnership.ps1` are in the tree. A3's catalog row binding `97325a9` is not. | conflicting, one decision needed |
| Preparation identity | `Test-DqixBuildIdentity.ps1` (`fe1e24c`) and `Test-DqixPreparationIncremental.ps1` are in the tree. The receipt-against-current-key check is open, and the classification of the files identity needs sits on `fix/p0-selftest-map-wait`. | applies to the active category |
| Portable map conversion | Not in the tree: `Program.cs` and `ApplicationFiles.cs` on `fix/p0-selftest-map-wait` are the fix. | immediately required |
| Cancellation | Present for texture selection from the first import. The branch cancel points (FFmpeg, map writer, Apicula wait) are not in the tree. | applies to the active category |
| Batch export infrastructure | `-ExportAll` exists only on `v1/04-shell` (`265d8ac`). Nothing in the tree. | deferred |
| Resource readers | Readers are in the tree. `v1/03-census` adds evidence and specs around them. | reference only |
| Script and text extraction | The stage and `Export-DqixScriptStrings.ps1` are in the tree. Offering it in the page and the export is open. | deferred |
| Sprite export coverage | The volume run `16b9d64` (1,381 rows, 1,369 exported, 4,411 PNGs) is branch-only. | deferred |
| Audio export coverage | `-ExportMusic` and `-ExportVolume` are branch-only; the audio checkpoints are unreviewed. | deferred |
| Viewer corrections | The 150% scale fix `37b179a` is merged. Model controls and movie pacing are branch-only. | deferred |
