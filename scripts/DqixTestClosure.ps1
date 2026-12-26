<#
.SYNOPSIS
Names the runtime helper files that harnesses compiling the viewer form or the
container decoders must include, in one place.

.DESCRIPTION
The product closure grows as the viewer gains browsers and adapters, while each
Test-Dqix*.ps1 keeps a frozen copy of the list it compiled the day it was
written. When the product adds a helper the viewer references, every frozen copy
fails to compile with a missing type, which reads like the product broke.

These lists are the delta between the frozen copies and the closure
CompileAll2.ps1 compiles. A new runtime helper belongs here as well as in
CompileAll2.ps1, so the next harness repair is one edit instead of one per
suite. Harnesses that compile a different subset only take what they lack:
duplicate paths in a single Add-Type call re-declare types and fail.

This file is test infrastructure. It is not shipped, not registered in the
release allowlist, and compiles nothing on its own.
#>
function Get-DqixViewerClosureSupplement {
    @(
        'DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs',
        'DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixDatabaseSchema.cs','DqixPreparationFiles.cs',
        'DqixAudioInventory.cs','DqixExportRules.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs',
        'DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs',
        'DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs',
        'DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs',
        'DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs',
        'DqixPlayerStage0.cs','DqixPlayerStage0Panel.cs','DqixPlayerStage1.cs',
        'DqixAudioBrowser.cs','DqixResearchWindow.cs','DqixAllFilesBrowser.cs','DqixResourceAccess.cs','DqixWork.cs',
        'DqixSemanticIndex.cs','DqixMonsterPage.cs','DqixEquipmentItemPage.cs'
    )
}
function Get-DqixContainerClosureSupplement {
    # DqixAssetContainers.cs calls DqixGp2Extractor, which calls DqixGpcVerifier over DqixLzDecompressor.
    @('DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixGpcVerifier.cs')
}
