# Models page: diagnosis, 2026-12-12 — P1 in the product

The Models page opens with no models on a fully prepared workspace that holds the game's whole model
tree. That is a P1 for a public beta: the Models page is unreachable, and a user has no way to reach a
single model.

## What was measured

| | acceptance `b-251d452f2153` | second workspace `b-7cba6c682658` |
|---|---|---|
| `chara`, `enemy`, `effect`, `map` under `UNPACKED` | present | present |
| checkpoint `CanonicalAssets` / `Occurrences` | 9,416 / 11,709 | present |
| `TEXTURE_LIBRARY\assets.csv` rows | 15,680 | 15,680 |
| `TEXTURE_LIBRARY\occurrences.csv` rows | 11,709 | 20,578 |
| rows that name a `.nsbmd` file | **0** | **9,221** |
| app line "Resolved rows" | **268** | **268** |
| model contexts after the index pass | **0** | **0** |

Both workspaces give "Resolved rows: 268" although the catalog files hold 15,680 assets. A fresh
startup cache (`-CacheDirectory` pointed at an empty folder) gives the same 268, so the startup cache
is not the cause.

## What the index pass reads

`DqixModelBrowser.StartIndex` calls `DqixModelResources.BuildIndex`, which walks
`library.OccurrenceRecords`, groups them by source, and keeps only groups whose
`ReplacementMetadata` decodes to a path ending `.nsbmd`. A workspace whose occurrences carry no such
metadata produces zero contexts, and the page then shows an empty list.

## Two separate faults

1. **Preparation did not record replacement metadata in the acceptance build.**
   `b-251d452f2153` has zero `.nsbmd` rows in its catalogs, although `TEXTURE_METADATA\candidates.csv`
   has the `ReplacementMetadata` column. The stage `metadata` runs
   `Add-DqixReplacementMetadata.ps1`, and the stage `library` builds the catalogs from its output, so
   the chain is `TEXTURE_CONTEXT` -> `TEXTURE_METADATA` -> `TEXTURE_LIBRARY`. Somewhere in that chain
   no decoded model path is written. `TEXTURE_METADATA` in that build holds only `candidates.csv`,
   `review.csv` and `summary.json`; the script's own recovery input
   (`-AdditionalResourcesPaths`, a `resources.csv`) is passed only by `Invoke-DqixLibraryPipeline.ps1`,
   not by `Invoke-DqixRomPreparation.ps1`.
2. **The viewer resolves only 268 rows out of 15,680 even where the metadata is present.**
   `b-7cba6c682658` has 9,221 occurrence rows naming a `.nsbmd`, and still yields zero model contexts.
   Its checkpoint reports 9,416 canonical assets, the catalog files hold 15,680 assets, and the app
   prints "Resolved rows: 268". The model index therefore starts from a nearly empty row set. This is
   the product fault: it does not depend on the workspace.

## What is not yet known

Why the startup resolution keeps 268 rows. The next step is to instrument the resolution in
`Workspace/StartupService.cs`: count rows read from each manifest, rows dropped for a missing image, a
path outside the workspace, or a hash mismatch, and print the reasons. That count decides whether the
loss is one filter or a broken catalog read.

## What was added this turn

- The model check now **fails** when the workspace holds `UNPACKED\chara` or `UNPACKED\enemy` and the
  index finds no model, and prints the finding as P1. It is compiled; it has not been run since the
  change, because each run spends ten minutes in the index pass.
- Nothing was changed to make the check pass.

## Not done

The fix in the index or the resolution code, and the proof of the seven controls on a real model. The
six remaining control sets are not started.
