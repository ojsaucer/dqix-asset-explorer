<#
.SYNOPSIS
Guards the Zone/overlay object resource filename builder and animation slot table.
.DESCRIPTION
Light check only: compiles the verified viewer helpers (same file list as
Initialize-DqixViewerStartup.ps1) and asserts the NewDevelopmentLeads #2-3 table
mapping without any checkpoint, ROM, inventory or output directories. Run in a
fresh Windows PowerShell 5.1 process. Full model validation
(Test-DqixModelPreview.ps1 / Test-DqixModelValidation.ps1 /
Test-DqixStaticMaterialBindings.ps1) stays deferred to the final phase.
Source: dqix-decomp commit bde5d45becd39067f75b57466d9560b5826e0769,
src/Combat/Main/FormatFilenameAndSetExtension02014d18.cpp 8-17,
src/World/LoadZoneObjectResource.cpp 14-70,
include/World/ZoneObjectResourceLoading.h 9-29; USA ROM rodata 0x020ef1de
("ARC:/%s"), 0x020ef1e6 ("."), 0x020ef1e8 ("nsbmd"), 0x020ef1ee ("col2") and ROM
table data_020e6f48 at 0x020e6f48.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if('DqixModelResources' -as [type]){throw 'Run in a fresh PowerShell process.'}
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){
    $checks.Add([pscustomobject]@{Test=$Name;Passed=$Value})
    if(!$Value){throw "FAIL: $Name"}
}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $errorText=''
    try{& $Action|Out-Null}catch{$errorText=$_.Exception.ToString()}
    $passed=($errorText -match $Pattern)
    $checks.Add([pscustomobject]@{Test=$Name;Passed=$passed})
    if(!$passed){throw "FAIL: $Name ($errorText)"}
}
try{
    $helpers=@('DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
        'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs','DqixPaletteContexts.cs')
    $helpers += 'DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs'
    $helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
    # The viewer file in this list owns the Models and Player Preview tabs, so their helpers are
    # bound here too; a short list fails Add-Type on the first type it cannot see.
    $helpers += @('DqixMovieTools.cs','DqixMobiclip.cs','DqixNarc.cs',
        'DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs',
        'DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs',
        'DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs',
        'DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs',
        'DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs',
        'DqixAudioBrowser.cs','DqixAudioInventory.cs','DqixPlayerPreview.cs','DqixPlayerAssemblyEvidence.cs',
        'DqixAssetCoverage.cs','DqixAllFilesBrowser.cs','DqixWork.cs')
    $framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
    $wpf=Join-Path $framework 'WPF'
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostAppTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @($helpers|ForEach-Object {$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) })}) -References @((Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll'))
    $zone=[DqixModelResources+DqixZoneObjectResources]
    # Exact ROM table order (data_020e6f48), terminator included: 0x1->slot0 nsbca,
    # 0x2->slot1 nsbma, 0x4->slot3 nsbta, 0x8->slot2 nsbtp, 0x10->slot-1 bcfg.
    $entries=$zone::Entries()
    Assert 'Table has five live entries plus the mask==0 terminator' ($entries.Count -eq 6 -and $entries[5].Mask -eq 0)
    $masks=@($entries|ForEach-Object {$_.Mask})
    $slots=@($entries|ForEach-Object {$_.Slot})
    $exts=@($entries|ForEach-Object {$_.Extension})
    Assert 'Table masks in ROM order' (($masks -join ',') -ceq '1,2,4,8,16,0')
    Assert 'Table slots preserve the 0,1,3,2,-1 quirk' (($slots -join ',') -ceq '0,1,3,2,-1,0')
    Assert 'Table extensions in ROM order' (($exts -join ',') -ceq 'nsbca,nsbma,nsbta,nsbtp,bcfg,')
    Assert 'Virtual prefix is ARC:/' ($zone::VirtualPrefix -ceq 'ARC:/')
    # Filename builder mirrors FormatFilenameAndSetExtension02014d18.
    Assert 'Bare name takes dotted extension' ($zone::ResourceFilename('Kaza','nsbmd') -ceq 'ARC:/Kaza.nsbmd')
    Assert 'Collision extension' ($zone::ResourceFilename('Kaza','col2') -ceq 'ARC:/Kaza.col2')
    Assert 'Existing extension is replaced after the last dot' ($zone::ResourceFilename('Kaza.nsbmd','col2') -ceq 'ARC:/Kaza.col2')
    Assert 'Only the last dot is replaced' ($zone::ResourceFilename('A.B','nsbmd') -ceq 'ARC:/A.nsbmd')
    Reject 'Empty name rejects' {$zone::ResourceFilename('','nsbmd')} 'name is required'
    Reject 'Separators reject' {$zone::ResourceFilename('A/B','nsbmd')} 'bare resource name'
    Reject 'Traversal rejects' {$zone::ResourceFilename('A..B','nsbmd')} 'bare resource name'
    Reject 'Dotted extension rejects' {$zone::ResourceFilename('Kaza','a.b')} 'must be bare'
    # Flag loop mirrors func_020151cc: table order, per-entry mask test, slot -1 is BCFG.
    $all=$zone::FilenamesForFlags('Kaza',0x1F)
    Assert 'All flags select five resources' ($all.Count -eq 5)
    Assert 'All-flags slot order is 0,1,3,2,-1' ((@($all|ForEach-Object {$_.Slot}) -join ',') -ceq '0,1,3,2,-1')
    Assert 'All-flags filenames' ((@($all|ForEach-Object {$_.Filename}) -join '|') -ceq 'ARC:/Kaza.nsbca|ARC:/Kaza.nsbma|ARC:/Kaza.nsbta|ARC:/Kaza.nsbtp|ARC:/Kaza.bcfg')
    $single=$zone::FilenamesForFlags('Kaza',0x1)
    Assert 'Single flag selects one slot-0 nsbca resource' ($single.Count -eq 1 -and $single[0].Slot -eq 0 -and $single[0].Filename -ceq 'ARC:/Kaza.nsbca')
    $pair=$zone::FilenamesForFlags('Kaza',(0x2 -bor 0x8))
    Assert 'Mask pair keeps table order (slot 1 then 2)' ($pair.Count -eq 2 -and $pair[0].Slot -eq 1 -and $pair[1].Slot -eq 2)
    $bcfg=$zone::FilenamesForFlags('Kaza',0x10)
    Assert 'BCFG flag selects the slot -1 package path' ($bcfg.Count -eq 1 -and $bcfg[0].Slot -eq -1 -and $bcfg[0].Filename -ceq 'ARC:/Kaza.bcfg')
    Assert 'No flags select nothing' (($zone::FilenamesForFlags('Kaza',0)).Count -eq 0)
    # Extension lookup is game-exact ordinal (no text normalization).
    $mask=0;$slot=0
    Assert 'nsbca describes mask 0x1 slot 0' ($zone::TryDescribeExtension('nsbca',[ref]$mask,[ref]$slot) -and $mask -eq 1 -and $slot -eq 0)
    Assert 'nsbtp describes mask 0x8 slot 2' ($zone::TryDescribeExtension('nsbtp',[ref]$mask,[ref]$slot) -and $mask -eq 8 -and $slot -eq 2)
    Assert 'bcfg describes mask 0x10 slot -1' ($zone::TryDescribeExtension('bcfg',[ref]$mask,[ref]$slot) -and $mask -eq 16 -and $slot -eq -1)
    Assert 'Uppercase extension is not normalized' (!$zone::TryDescribeExtension('NSBCA',[ref]$mask,[ref]$slot))
    Assert 'Unknown extension reports mask 0 slot -2' (!$zone::TryDescribeExtension('zzz',[ref]$mask,[ref]$slot) -and $mask -eq 0 -and $slot -eq -2)
    Write-Host ("PASS: {0}/{0} Zone object resource checks" -f $checks.Count)
}
catch{
    foreach($c in $checks){Write-Host ("[{0}] {1}" -f $(if($c.Passed){'PASS'}else{'FAIL'}),$c.Test)}
    throw
}
