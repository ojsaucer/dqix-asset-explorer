# Agent 4 review recheck at 2680534

[GitLab pipeline 3251079472](https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/pipelines/3251079472)
succeeded at 2680534e046c7d5f2242036ea530d3b0f386eecc.
The headless harness yielded 19 passes, 2 failures and zero skips across the
full run and the focused E.prepare rerun. The full run gave 18/3 before the
E.prepare test pattern was corrected to match the actual awaited helper name.

## Nine review regressions

| Test | Result | Evidence |
| --- | --- | --- |
| A. Equipment stage under a separate runtime root | Pass | The real export entry point writes matching member bytes and a matching manifest into the selected folder with distinct runtime and build roots. [ExtractRowToFile in the set exporter](../../src/DqixDesktop/DqixTextureViewer.cs#L9921) |
| B.single. Same ROM, wrong member hash (single) | Fail | Single accepted a wrong member digest with the same ROM, status=pass, recorded=9227717f043410f49da0a97bf95dd80851ff2bbd406ae5e19d2c5504009789f4. [Digest selection](../../src/DqixDesktop/Export/DqixCovGapExports.cs#L1435) |
| B.batch. Same ROM, wrong member hash (batch) | Fail | Batch accepted a wrong member digest with the same ROM, status=pass, recorded=9227717f043410f49da0a97bf95dd80851ff2bbd406ae5e19d2c5504009789f4. [Digest selection](../../src/DqixDesktop/Export/DqixCovGapExports.cs#L1435) |
| C. Portable semantic producer | Pass | The project includes the generator, and preparation calls the in-process service. The empty-directory reader still honestly reports missing. [Project](../../src/DqixDesktop/DqixDesktop.csproj#L142), [prepare caller](../../src/DqixDesktop/Program.cs#L3947), [generator call](../../src/DqixDesktop/Data/DqixSemanticIndexService.cs#L18) |
| D. Startup waits for package scan | Pass | One synthetic archive yields its one member on the first request and a cache valid for the completed scan. [Defer while scanning](../../src/DqixDesktop/Shell/DqixAllFilesBrowser.cs#L1511), [completed snapshot](../../src/DqixDesktop/Shell/DqixAllFilesBrowser.cs#L1328) |
| E.map. Map export responsiveness | Pass | Both click paths await export, and both host delegates pass the cancellation token to the worker and exporter. Source contract. [Map clicks](../../src/DqixDesktop/Maps/DqixAreaScenes.cs#L4124), [host delegates](../../src/DqixDesktop/DqixTextureViewer.cs#L6835) |
| E.prepare. In-app preparation responsiveness | Pass | The actual argument builder emits -NoOpen. The handler awaits preparation and the child wait runs on a worker. [Arguments](../../src/DqixDesktop/DqixTextureViewer.cs#L9173), [worker wait](../../src/DqixDesktop/DqixTextureViewer.cs#L9193), [handler](../../src/DqixDesktop/DqixTextureViewer.cs#L9217) |
| F.single. Single export destination ownership | Pass | The publish fault left the chosen folder empty and a retry published provenance in that same folder. [Publish ownership branch](../../src/DqixDesktop/Export/DqixCovGapExports.cs#L1493) |
| F.batch. Zero-write batch destination ownership | Pass | One refused row and zero writes preserved the user's existing empty folder. [Ownership guard](../../src/DqixDesktop/Shell/AllFilesPage.cs#L3016) |

The matching member controls in both B tests passed, including parsing provenance.
The A test now calls the production headless export entry point. E.map follows the
task delegates, and F.single uses the publish fault hook because existing directories
are no longer replaced by renaming the staging directory. The older failing paths
remain available for comparison where applicable.

## Existing regressions

| Test | Result | What it checks |
| --- | --- | --- |
| 1.1 ROM handoff and metadata without a source | Pass | Metadata loads without a ROM, bytes require one, and the host hands off the session ROM. [Viewer](../../src/DqixDesktop/DqixTextureViewer.cs#L6974) |
| 1.2 Member index cache validation | Pass | Consistent cache loads, missing member or refusal rows are rejected. [Browser](../../src/DqixDesktop/Shell/DqixAllFilesBrowser.cs#L3777) |
| 1.3 Converted/hex export bound to row hash | Pass | Wrong ROM is refused and the correct ROM yields correct provenance when the member digest is also correct. [ROM verification](../../src/DqixDesktop/Shell/AllFilesPage.cs#L2793) |
| 1.4 Single move failure and batch manifest failure | Pass | Publication failure leaves no unproven partial conversion and manifest failure keeps the completed batch row. [Single rollback](../../src/DqixDesktop/Export/DqixCovGapExports.cs#L1515), [manifest write](../../src/DqixDesktop/Shell/AllFilesPage.cs#L2997) |
| 2.1 OBJ separate vertex/UV indices and opacity key | Pass | OBJ writes separate indices and translucent material keeps its opacity. [OBJ](../../src/DqixDesktop/Maps/DqixMapGeometryExport.cs#L851), [materials](../../src/DqixDesktop/Maps/DqixMapGeometryExport.cs#L990) |
| 2.2 glTF sampler wrap priority | Pass | Material builder preserves wrap-mode priority. [Material builder](../../src/DqixDesktop/Maps/DqixMapGeometryExport.cs#L559) |
| 2.3 Map export uses selected day phase | Pass | Source contract checks that geometry and scene receive the selected phase. [Map export](../../src/DqixDesktop/Maps/DqixAreaScenes.cs#L3984) |
| 3.1 Failed rollback keeps journal | Pass | Source contract checks that failed rollback keeps the journal. [Receipt checks](../../src/DqixDesktop/Preparation/PreparationTransaction.cs#L275) |
| 3.2 Sibling index in preview probe | Pass | Source contract checks that sibling lookup uses the parent index and cache. [Probe](../../tests/coverage/DqixPreviewCompletionProbe.cs#L824) |
| 3.3 Converted batch cap and dispose cancel | Pass | Batch cap refuses 501 rows and disposal cancels work while preserving a result record. [Batch entry](../../src/DqixDesktop/Shell/AllFilesPage.cs#L3036) |
| 4.1 Visible geometry flag in preview proof | Pass | Renderer requires visible geometry and nonzero pixels. [Probe](../../tests/coverage/DqixPreviewCompletionProbe.cs#L70) |
| 4.2 Ledger verifier accepts a fixed row | Pass | Source contract checks the baseline comparison permits failures to be resolved. [Verifier](../../tests/coverage/Verify-DqixCoverageLedger.ps1#L895) |

## Acceptance limits

A, D and F are closed at headless regression scope. The real equipment picker,
large-workspace startup and real export destinations were not exercised. The two E
source regressions are closed. Live responsiveness during real map export and
preparation remains unrun. C is fixed in source. Portable acceptance stays open.
The [clean portable script](../../tests/agent4/Verify-Agent4PortableSemanticIndex.ps1)
could not run at this revision. The local search found no matching portable release,
and the pipeline's package:portable job is manual with no artifact. B remains
open until both same-ROM negatives pass.

The [builder](../../ci/Build-DqixCoverageLedger.ps1#L1776) now separates BCFG
partial reader proof from geometry. The checked-in [ledger](coverage-ledger.csv)
is unchanged since 1c29512 and still counts 126 partial BCFG rows as geometry.
I counted 104,031 rows, 94,690 preview passes and 27,042 geometry flags. Subtracting
the 126 leaves 26,916 flags. This was a read-only count of the committed CSV.
