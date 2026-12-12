# Branch reconciliation, Phase 0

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
