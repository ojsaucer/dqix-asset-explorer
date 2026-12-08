[CmdletBinding()]
param([switch]$NativeSmoke)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh powershell.exe -STA process.'}
$run=Join-Path $PSScriptRoot ('TEXTURE_LIBRARY_V2.work\model-auto-load\run_'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run)|Out-Null
$helpers=@('DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
    'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaScenes.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$helpers += @('DqixAllFilesBrowser.cs')
$hashes=@{}
foreach($name in $helpers){$hashes[$name]=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $name)).Hash}
$wpf=Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
$startup=$null
if($NativeSmoke){
    $checkpoint=Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $checkpoint -CacheDirectory (Join-Path $PSScriptRoot 'VIEWER_USER_DATA\startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
}else{
    Add-Type -Path @($helpers|ForEach-Object {Join-Path $PSScriptRoot $_}) -ReferencedAssemblies @('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
}
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){
    if(!$Condition){throw "FAIL: $Name"}
    $checks.Add([pscustomobject]@{Name=$Name;Passed=$true})
}
function Pump([scriptblock]$Ready){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if(& $Ready){return}
        if($clock.Elapsed.TotalSeconds -gt 30){throw 'Automatic-preview test timed out.'}
        Start-Sleep -Milliseconds 10
    }while($true)
}
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$browser=$null
$library=if($startup){$startup.Library}else{[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(),[Management.Automation.PSObject[]]@(),$run,[string[]]@())}
$options=[DqixModelOptions]::new()
$options.Workspace=$PSScriptRoot;$options.CacheDirectory=Join-Path $run 'model-cache'
foreach($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')){
    $options.HelperHashes.Add($name,$hashes[$name])
}
try{
    $browser=[DqixModelBrowser]::new($library,$options)
    $null=$browser.Handle
    $browser.UseSelectedTextureOnly($false)
    $index=[DqixModelIndex]::new()
    foreach($id in @('a','b')){
        $context=[DqixModelContext]::new()
        $context.Id=$id;$context.Source="fixture-$id";$context.OriginalId="fixture-$id"
        $context.IndexError="Expected fixture rejection $id"
        $index.Contexts.Add($context)
    }
    $type=$browser.GetType()
    $type.GetField('index',$flags).SetValue($browser,$index)
    $filter=$type.GetMethod('Filter',$flags)
    $null=$filter.Invoke($browser,[object[]]@($null))
    $choices=$type.GetField('choices',$flags).GetValue($browser)
    $retry=$type.GetField('load',$flags).GetValue($browser)
    Assert 'Inactive filtering selects first row without loading' ($choices.SelectedIndex -eq 0 -and !$browser.IsBusy -and $browser.ActiveWorkers -eq 0)
    $browser.Activate($null)
    Assert 'Activation immediately attempts first selected row without button click' $browser.IsBusy
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    Assert 'Initial automatic attempt reports source rejection explicitly' ($browser.LastError -eq 'Expected fixture rejection a' -and $browser.StatusText.Contains('Preview unavailable'))
    $generation=$browser.Generation
    $choices.SelectedIndex=1
    Assert 'User row selection immediately starts exactly one request' ($browser.IsBusy -and $browser.Generation -eq $generation+1)
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    Assert 'Selected row owns final error and provenance' ($browser.LastError -eq 'Expected fixture rejection b' -and $browser.ProvenanceText.Contains('fixture-b'))
    $browser.SelectContext('a')
    $stale=$browser.Generation
    $choices.SelectedIndex=1
    $newest=$browser.Generation
    $script:staleRan=$false
    $type.GetMethod('Ui',$flags).Invoke($browser,[object[]]@($stale,[Action]{$script:staleRan=$true}))|Out-Null
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    Assert 'Rapid replacement invalidates previous generation' ($newest -gt $stale)
    Assert 'Stale completion callback is suppressed' (!$script:staleRan)
    Assert 'Only newest selection result is reported' ($browser.LastError -eq 'Expected fixture rejection b')
    $browser.SelectContext('a');$generation=$browser.Generation
    $browser.CancelPending()
    Pump {$browser.ActiveWorkers -eq 0}
    Assert 'Cancel stops without automatic retry or stale scene' (!$browser.IsBusy -and !$browser.CurrentResult -and !$browser.ProvenanceText -and $browser.Generation -gt $generation)
    Assert 'Cancel restores explicit retry and rebuild controls' ($retry.Enabled -and $type.GetField('rebuild',$flags).GetValue($browser).Enabled)
    $generation=$browser.Generation
    $retry.PerformClick()
    Assert 'Retry control restarts selected model' ($browser.IsBusy -and $browser.Generation -eq $generation+1)
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    $browser.SetSharedQuery('fixture-b')
    Assert 'Filtering immediately loads its first selected match' ($browser.IsBusy -and $choices.Items.Count -eq 1 -and $choices.SelectedItem.Id -eq 'b')
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    $generation=$browser.Generation
    $browser.SelectContext('b')
    Assert 'Programmatic selection avoids intermediate first-row requests' ($browser.Generation -eq $generation+1 -and $choices.SelectedItem.Id -eq 'b')
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    $generation=$browser.Generation
    $browser.PreviewOriginalId('fixture-a')
    Assert 'Original-ID helper starts one automatic request, not two' ($browser.Generation -eq $generation+1)
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    $browser.SetSharedQuery('no-matching-model')
    Pump {$browser.ActiveWorkers -eq 0}
    Assert 'Empty filter clears preview without a load or error' ($choices.Items.Count -eq 0 -and !$browser.IsBusy -and !$browser.CurrentResult -and !$browser.LastError -and !$retry.Enabled)
    $browser.SetSharedQuery('fixture-a')
    $browser.Suspend()
    Pump {$browser.ActiveWorkers -eq 0}
    Assert 'Section exit cancels active attempt' (!$browser.IsBusy -and !$browser.CurrentResult)
    $browser.SetSharedQuery('fixture-b')
    Assert 'Hidden section filtering does not start workers' (!$browser.IsBusy -and $browser.ActiveWorkers -eq 0)
    $browser.Activate($null)
    Assert 'Returning to section resumes selected attempt' $browser.IsBusy
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    Assert 'Returned selection owns final disposition' ($browser.LastError -eq 'Expected fixture rejection b')
    $browser.SelectContext('a')
    $browser.Dispose()
    Pump {$browser.ActiveWorkers -eq 0}
    Assert 'Disposal cancels and drains pending work' (!$browser.IsBusy -and $browser.ActiveWorkers -eq 0)
    if($NativeSmoke){
        $resources=[DqixModelResources]::new($library,$options)
        $nativeIndex=$resources.BuildIndex([Threading.CancellationToken]::None,$null)
        $samples=[DqixModelIndex]::new()
        foreach($pattern in @('np028a\.nsbmd$','ms_ookami_01\.chr > s108\.nsbmd$')){
            $matches=@($nativeIndex.Contexts|Where-Object {$_.Source -match $pattern -and $_.AssetIds.Count -gt 0})
            Assert "Native smoke has one exact source: $pattern" ($matches.Count -eq 1)
            $samples.Contexts.Add($matches[0])
        }
        $browser=[DqixModelBrowser]::new($library,$options)
        $null=$browser.Handle
        $browser.UseSelectedTextureOnly($false)
        $type.GetField('index',$flags).SetValue($browser,$samples)
        $null=$filter.Invoke($browser,[object[]]@($null))
        $browser.Activate($null)
        Assert 'Native initial selection starts automatically' $browser.IsBusy
        Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
        if($browser.LastError){throw "Native smoke: $($browser.LastError)"}
        Assert 'Native initial automatic preview presents actual geometry' ($browser.CurrentContext.Id -eq $samples.Contexts[0].Id -and $browser.CurrentResult.Mesh.Triangles -gt 0)
        $browser.SelectContext($samples.Contexts[1].Id)
        Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
        if($browser.LastError){throw "Native smoke: $($browser.LastError)"}
        Assert 'Native programmatic selection automatically presents next model' ($browser.CurrentContext.Id -eq $samples.Contexts[1].Id -and $browser.CurrentResult.TexturedMaterials -eq $browser.CurrentResult.Mesh.Parts.Count)
        $generation=$browser.Generation
        $browser.Suspend();$browser.Activate($null)
        Assert 'Returning to completed model preserves scene without another request' ($browser.Generation -eq $generation -and !$browser.IsBusy -and $browser.CurrentResult)
        Assert 'Actual renderer contains selected model geometry' ($browser.SceneMaterialCount -eq $browser.CurrentResult.Mesh.Parts.Count -and $browser.SceneTriangleCount -eq $browser.CurrentResult.Mesh.Triangles)
        $indexedImages=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach($context in $nativeIndex.Contexts){foreach($id in $context.AssetIds){$null=$indexedImages.Add($id)}}
        $excludedImages=$library.DeriveModelAssetIds([Threading.CancellationToken]::None,$null)
        Assert 'On-demand 3D-model image set equals the admitted model-index images' ($excludedImages.SetEquals($indexedImages))
    }
    # Animation identity is the source path, never the leaf file name (cycle 2).
    $identityWorkspace=Join-Path $run 'identity-ws'
    $clipA=[DqixAnimationIdentity]::Create($identityWorkspace,(Join-Path $identityWorkspace 'models\a\clip.nsbca'),(Join-Path $identityWorkspace 'models\a\clip.nsbca'),'nsbca','aa',16,[uint32]1,0)
    $clipB=[DqixAnimationIdentity]::Create($identityWorkspace,(Join-Path $identityWorkspace 'models\b\clip.nsbca'),(Join-Path $identityWorkspace 'models\b\clip.nsbca'),'nsbca','bb',16,[uint32]1,0)
    Assert 'Animation identity is the workspace-relative source path' ($clipA.Identity -ceq 'models\a\clip.nsbca')
    Assert 'Animation ancestry records the container chain' ($clipA.Ancestry -ceq 'models\a')
    Assert 'Animation leaf name stays a display label' ($clipA.Name -ceq 'clip.nsbca')
    Assert 'Animation native id is the clip kind' ($clipA.NativeId -ceq 'nsbca')
    Assert 'Two clips with the same file name are two identities' ($clipA.Identity -cne $clipB.Identity -and $clipA.Name -ceq $clipB.Name)
    Assert 'The duplicated clip file name is counted, not merged' ([DqixAnimationIdentity]::DuplicateLeafCount([DqixAnimationMember[]]@($clipA,$clipB)) -eq 1)
    Assert 'Ordering uses the identity so same-leaf clips keep a stable order' ([DqixAnimationIdentity]::SortKey($clipA) -clt [DqixAnimationIdentity]::SortKey($clipB))
    Assert 'List summary names the duplicated file name count' ([DqixAnimationIdentity]::DescribeList([DqixAnimationMember[]]@($clipA,$clipB)) -ceq '2 animation member(s); 1 duplicated file name(s).')
    Assert 'An inventory path outside the workspace is recorded, not silently rewritten' ([DqixAnimationIdentity]::Relative('C:\ws',(Join-Path $run 'elsewhere\clip.nsbca')) -ceq (Join-Path $run 'elsewhere\clip.nsbca'))
    Assert 'A clip with no native kind reads as unknown rather than a zero id' ([DqixAnimationIdentity]::Create($identityWorkspace,'clip.nsbta','x',$null,'cc',1,[uint32]4,-2).NativeId -ceq '(none)')
    foreach($name in $helpers){Assert "Helper unchanged during tests: $name" ((Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $name)).Hash -eq $hashes[$name])}
    [pscustomobject]@{Status='passed';Checks=$checks.Count;Tests=$checks;HelperHashes=$hashes;NativeSmoke=[bool]$NativeSmoke;Qualification='Hidden real model browser and production worker rejection paths. Optional native smoke checks source-bound loading and scene construction, not screen rendering fidelity.'}|
        ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $run 'completion.json') -Encoding UTF8
    Write-Output "PASS: $($checks.Count) checks. Receipt: $(Join-Path $run 'completion.json')"
}finally{
    if($browser -and !$browser.IsDisposed){$browser.Dispose()}
    if($startup){$startup.Library.Catalog.Dispose()}
}
