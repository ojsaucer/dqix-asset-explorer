# Ownership map

Published 2026-12-29 from the active-branch audit at `6b423dc` (release `ba18be7`) plus Agent 4 items `fa1a38d`. Jay's rulings on disputed paths are applied as written. `docs/workbench/integration-audit-baseline-2026-12-29.md` is unchanged.

## Rules

- One owner per shared path. Only the owner changes that path.
- An agent that needs another agent's file sends the change to the owner. Do not edit the file directly.
- No owner changes silently. Change this map in the same commit as any ownership change.
- Check this map against the active branches at each merge. The master resolves conflicts before merge.
- `docs/workbench/<name>-*.md` belongs to the agent that wrote the report.
- `artifacts/` belongs to the agent whose evidence it is. No shared writes.

## Ownership table

| Path or pattern | Owner | Note |
| --- | --- | --- |
| `.gitignore` | Agent 3 | Jay ruling. Shared with release; master applies release-side dashboard rules during merge. |
| `artifacts/` | Evidence owner | Jay ruling: the agent whose evidence it is owns it. No shared writes. |
| `artifacts/apicula-independence-2026-12-29/*.json` | Agent 1 | Agent 1 evidence: `candidate-contexts-200.json`, `candidate-paired-summary.json`, `candidate-stage-contexts-all.json`, `candidate-stage-paired-summary.json`. |
| `data/apicula-dependency-audit-2026-12-29.json` | Agent 4 | Agent 1 dependency-audit evidence JSON; canonical `data/**/*.json` owner is Agent 4, so Agent 1 sends changes to Agent 4. |
| `data/character-assembly-index.json` | Agent 4 | Shared with Agent 3 and release. Agent 4 owns canonical data; Agent 3 reads it and drops its copy. |
| `data/dqix-file-owners.json` | Agent 4 | Jay ruling. Gate data; Agent 4 owns the harnesses and the data files. |
| `data/dqix-preparation-stages.json` | Agent 1 | Preparation-stage metadata; Agent 1 native decode/preparation ownership. |
| `data/items-recipes/item-recipes-index.json` | Agent 4 | Jay ruling. Canonical item index; Agent 3 reads it per `docs/workbench/item-index-contract-2026-12-29.md` and drops its copy. |
| `dashboard/*.json` | Agent 4 | Canonical dashboard JSON; includes `dashboard/agent-3.json`. Agent 3 sends dashboard edits to Agent 4. |
| `docs/specs/item-prices.md` | Agent 4 | Shared spec; item price rule and proofs. |
| `docs/specs/item-recipes-verified-2026-12-29.md` | Agent 4 | Shared spec; verified item, recipe, shop and alchemy tables. |
| `docs/specs/items-table.md` | Agent 4 | Shared spec; item table layout. |
| `docs/workbench/README.md` | Agent 4 | Jay ruling. Shared workbench index; Agent 3 sends note-link changes to Agent 4. |
| `docs/workbench/agent4-items-merge-note-2026-12-29.md` | Agent 4 | Report written by Agent 4. |
| `docs/workbench/apicula-dependency-audit-2026-12-29.md` | Agent 1 | Report written by Agent 1. |
| `docs/workbench/apicula-independence-2026-12-29.md` | Agent 1 | Report written by Agent 1. |
| `docs/workbench/avalon-ia-parity-matrix-2026-12-29.md` | Agent 4 | Report written by Agent 4. |
| `docs/workbench/avalonia-shell-2026-12-29.md` | Agent 3 | Report written by Agent 3. |
| `docs/workbench/integration-audit-baseline-2026-12-29.md` | Agent 4 | Report written by Agent 4; do not rewrite for this map. |
| `docs/workbench/item-index-contract-2026-12-29.md` | Agent 4 | Report written by Agent 4; canonical item index contract for Agent 3. |
| `docs/workbench/rendering-gpu-slice3-2026-12-29.md` | Agent 2 | Report written by Agent 2. |
| `docs/workbench/routed-gpu-evidence-2026-12-29.md` | Agent 2 | Report written by Agent 2. |
| `docs/workbench/shell-acceptance-2026-12-29.md` | Agent 4 | Report written by Agent 4. |
| `scripts/Compare-DqixNativeTextureBanks.ps1` | Agent 1 | Agent 1 native decode measurement script. |
| `scripts/DqixCandidateBatchSelection.ps1` | Agent 1 | Agent 1 candidate selection helper. |
| `scripts/Export-DqixTextures.ps1` | Agent 1 | Agent 1 native texture export work. |
| `scripts/Inspect-DqixAreaParity.ps1` | Agent 1 | Agent 1 area parity probe. |
| `scripts/Inspect-DqixCandidateBatchEvidence.ps1` | Agent 1 | Agent 1 candidate evidence probe. |
| `scripts/Inspect-DqixTextureBankComparison.ps1` | Agent 1 | Agent 1 texture bank comparison probe. |
| `scripts/Measure-DqixFullCandidateStage.ps1` | Agent 1 | Agent 1 full candidate-stage measurement. |
| `scripts/Measure-DqixNativeCandidateBatch.ps1` | Agent 1 | Agent 1 native candidate-batch measurement. |
| `scripts/Measure-DqixNativeModelThumbnailBatch.ps1` | Agent 1 | Agent 1 native thumbnail-batch measurement. |
| `scripts/Measure-DqixNativeModelThumbnailStage.ps1` | Agent 1 | Agent 1 native thumbnail-stage measurement. |
| `scripts/Measure-DqixMapFirstFrame.ps1` | Agent 2 | Agent 2 GPU/map first-frame measurement. |
| `scripts/Measure-DqixPlayback.ps1` | Agent 2 | Agent 2 GPU playback measurement. |
| `scripts/Publish-DqixAvaloniaPortable.ps1` | Agent 3 | Agent 3 launcher/Avalonia publish script. |
| `scripts/Test-DqixApiculaAuditJson.ps1` | Agent 1 | Agent 1 Apicula audit verification. |
| `scripts/Test-DqixAreaScenes.ps1` | Agent 2 | Agent 2 map/area-scene test. |
| `scripts/Test-DqixClipPartAlphaFallback.ps1` | Agent 2 | Tests Agent 2-owned `DqixModelBrowser` and `DqixModelRasterizer`; added on Agent 3 branch. |
| `scripts/Test-DqixNativeCandidateBindings.ps1` | Agent 1 | Agent 1 native candidate binding test. |
| `scripts/Test-DqixRoutedGpuParity.ps1` | Agent 2 | Agent 2 routed GPU parity test. |
| `scripts/Test-DqixSemanticIndex.ps1` | Agent 4 | Shared semantic index test; Agent 4 owns semantic data and index code. |
| `scripts/Test-DqixStageWiringCandidates.ps1` | Agent 1 | Agent 1 preparation-stage candidate wiring test. |
| `src/DqixAvalonia/**` | Agent 3 | All 33 Avalonia shell files listed in the audit. |
| `src/DqixDesktop/Data/DqixSemanticIndex*.cs` | Agent 4 | Semantic index reader and service C# files; includes `DqixSemanticIndex.cs`. |
| `src/DqixDesktop/Graphics/DqixTextureEvidence.cs` | Agent 1 | Native texture evidence decoder. |
| `src/DqixDesktop/Maps/DqixAreaScenes.cs` | Agent 2 | GPU map/area scene routing. |
| `src/DqixDesktop/Models/DqixModelPreview.cs` | Agent 2 | Jay ruling. Shared with Agent 3 and release; Agent 3 sends edits through Agent 2. |
| `src/DqixDesktop/Models/DqixModelRaster.cs` | Agent 2 | Jay ruling. Shared with Agent 3 and release; Agent 3 sends edits through Agent 2. |
| `src/DqixDesktop/Preparation/CandidateNitro.cs` | Agent 1 | Native candidate Nitro reader. |
| `src/DqixDesktop/Preparation/DqixNativeNitroPatternReader.cs` | Agent 1 | Native Nitro pattern reader. |
| `src/DqixDesktop/Render/*` | Agent 2 | Jay ruling. Renderer source pattern; current files include `src/DqixRendering*/**`. |
| `src/DqixDesktop/Semantic/**` | Agent 4 | Semantic C# files; includes `DqixSemanticEquipmentItems.cs` and the semantic index generator. |
| `src/DqixDesktop/Shell/DqixEquipmentItemPage.cs` | Agent 4 | Legacy item detail page for semantic item data and sell-price display; changed on Agent 4 items branch. |
| `src/DqixLauncher/**` | Agent 3 | Launcher project and program: `DqixLauncher.csproj`, `Program.cs`. |
| `src/DqixRendering.OpenGL/OpenGLRenderBackend.cs` | Agent 2 | OpenGL render backend. |
| `src/DqixRendering.OpenGL/WglContext.cs` | Agent 2 | Windows OpenGL context backend. |
| `src/DqixRendering/RenderContract.cs` | Agent 2 | Shared render contract. |
| `tests/agent1/**` | Agent 4 | Jay ruling: all files under `tests/agent1/`, including `Test-DqixCandidateBatchSelector.ps1` and `Verify-DqixEquipmentItemSemanticIndex.ps1`. |
| `tests/qa/**` | Agent 4 | Shared QA harnesses; includes `Invoke-DqixAvaloniaShellUiProof.ps1`. |
| `tests/registry.json` | Agent 4 | Shared gate registry; Agent 1 registration additions go through Agent 4. |
| `tests/tables/**` | Agent 4 | Jay ruling: all files under `tests/tables/`, including item price and item/recipe index tests. |
