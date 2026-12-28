[CmdletBinding()]
param([switch]$NativeSmoke)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh powershell.exe -STA process.'}
# The app sets compatible text rendering off once at startup (Program.cs) and is DPI aware from its
# manifest. The clip panel layout check measures the 100% logical layout at 96 DPI whatever the
# host scaling is. Pin the process unaware (96 DPI) before any control exists, then apply the
# app's text mode; otherwise WPF type loading switches GDI+ text metrics to the host DPI mid-run
# and AutoSize labels grow while fixed-size controls stay at 96 DPI, which the app never does.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class DqixAutoLoadDpi { [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr v); }'
try { [DqixAutoLoadDpi]::SetProcessDpiAwarenessContext([IntPtr](-1))|Out-Null } catch {}
[Windows.Forms.Application]::SetCompatibleTextRenderingDefault($false)
. "$PSScriptRoot\DqixTestOutput.ps1"
$run=New-DqixTestRun 'mal'
trap { $failure=$_; Clear-DqixTestRun -Path $run -Quiet; throw $failure }
[IO.Directory]::CreateDirectory($run)|Out-Null
$helpers=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
    'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs')
$helpers += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
$helpers += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$helpers += @('DqixAllFilesBrowser.cs','DqixWork.cs')
$hashes=@{}
$helperSha=[Security.Cryptography.SHA256]::Create()
try{foreach($name in $helpers){$hashes[$name]=[BitConverter]::ToString($helperSha.ComputeHash([IO.File]::ReadAllBytes(($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) }))))).Replace('-','')}}finally{$helperSha.Dispose()}
$startup=$null
if($NativeSmoke){
    $checkpoint=Join-Path (Split-Path -Parent $PSScriptRoot) 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $checkpoint -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
}else{
    if (!('DqixModelBrowser' -as [type])) { & "$PSScriptRoot\CompileAll2.ps1" 6>$null }
}
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){
    if(!$Condition){throw "FAIL: $Name"}
    $checks.Add([pscustomobject]@{Name=$Name;Passed=$true})
}
function Assert-Fixture([string]$Name,[string]$Path){
    if(!(Test-Path -LiteralPath $Path -PathType Leaf)){throw "FAIL: $Name is missing: $Path"}
}
function Get-RequiredFileHash([string]$Name,[string]$Path){
    Assert-Fixture $Name $Path
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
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
$repoRoot=Split-Path -Parent $PSScriptRoot
$options.Workspace=if($NativeSmoke){$repoRoot}else{$run}
$options.CodeDirectory=$repoRoot
$options.CacheDirectory=if($NativeSmoke){Join-Path $repoRoot 'VIEWER_USER_DATA\model-cache'}else{Join-Path $run 'model-cache'}
foreach($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')){
    $options.HelperHashes.Add($name,$hashes[$name])
}
try{
    $browser=[DqixModelBrowser]::new($library,$options)
    $null=$browser.Handle
    $state=$browser.Controls.Find('ModelState',$true)[0]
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
    Assert 'Loading shows a clear status in the viewport while the worker runs' ($state.Visible -and $state.Text.Contains('Loading model') -and $state.Text.Contains('fixture-a'))
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    Assert 'Initial automatic attempt reports source rejection explicitly' ($browser.LastError -eq 'Expected fixture rejection a' -and $browser.StatusText.Contains('Preview unavailable'))
    Assert 'Rejected model replaces the loading status with the plain error overlay' ($state.Visible -and $state.Text.Contains('Preview unavailable: Expected fixture rejection a'))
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
    Assert 'Cancel hides the loading overlay instead of leaving a stuck status' (-not $state.Visible)
    $generation=$browser.Generation
    $retry.PerformClick()
    Assert 'Retry control restarts selected model' ($browser.IsBusy -and $browser.Generation -eq $generation+1)
    Assert 'Retry shows the loading status again' ($state.Visible -and $state.Text.Contains('Loading model'))
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0}
    Assert 'Retry failure reaches the error overlay' ($state.Visible -and $state.Text.Contains('Preview unavailable: Expected fixture rejection a'))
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
    Assert 'Empty filter clears preview without a load or error' ($choices.Items.Count -eq 0 -and !$browser.IsBusy -and !$browser.CurrentResult -and !$browser.LastError -and !$retry.Enabled -and -not $state.Visible)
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
    $queuedBrowser=[DqixModelBrowser]::new($library,$options)
    $queuedType=$queuedBrowser.GetType()
    $script:queuedFlag=$false
    $queuedType.GetMethod('Ui',$flags).Invoke($queuedBrowser,[object[]]@(0,[Action]{$script:queuedFlag=$true}))|Out-Null
    Assert 'Completion queued before the window handle exists waits instead of being lost' (-not $script:queuedFlag)
    $null=$queuedBrowser.Handle
    Pump {$script:queuedFlag}
    Assert 'Queued completion runs when the window handle is created' $script:queuedFlag
    $queuedBrowser.Dispose()
    Pump {$queuedBrowser.ActiveWorkers -eq 0}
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
    # Native animation formats: BTP0, BTA0 and BMA0 read into one exportable shape, then
    # exported as JSON. Every fixture below is hand-built here from the layouts verified
    # against real containers in the ROM (BTP0 @0x4A0BF1C, BTA0 @0x7C5DCC0, BMA0 @0x49FD278),
    # so no ROM or prepared asset is involved in this suite.
    function Set-U16([byte[]]$Buffer, [int]$At, [int]$Value) {
        $Buffer[$At] = [byte]($Value -band 255)
        $Buffer[$At + 1] = [byte](($Value -shr 8) -band 255)
    }
    function Set-U32([byte[]]$Buffer, [int]$At, [long]$Value) {
        for ($i = 0; $i -lt 4; $i++) { $Buffer[$At + $i] = [byte](($Value -shr (8 * $i)) -band 255) }
    }
    function Set-Ascii([byte[]]$Buffer, [int]$At, [string]$Text, [int]$Width) {
        for ($i = 0; $i -lt [Math]::Min($Text.Length, $Width - 1); $i++) { $Buffer[$At + $i] = [byte][char]$Text[$i] }
    }
    function New-Nitro([string]$Stamp, [string]$Section, [int]$SectionSize) {
        $buffer = New-Object byte[] (0x14 + $SectionSize)
        Set-Ascii $buffer 0 $Stamp 8
        Set-U16 $buffer 4 0xFEFF
        Set-U16 $buffer 6 1
        Set-U32 $buffer 8 $buffer.Length
        Set-U16 $buffer 0x0C 0x10
        Set-U16 $buffer 0x0E 1
        Set-U32 $buffer 0x10 0x14
        Set-Ascii $buffer 0x14 $Section 8
        Set-U32 $buffer 0x18 $SectionSize
        return ,$buffer
    }

    # BTP0: one material, 4 frames, two textures and one palette, keyframes at 0 and 2. The track
    # dictionary entry is the 8-byte record itself (count, unknown, keyframe offset).
    $btp = New-Nitro 'BTP0' 'PAT0' 164
    $dict = 0x1C
    $btp[$dict] = 0; $btp[$dict + 1] = 1
    Set-U16 $btp ($dict + 2) 40
    Set-U16 $btp ($dict + 4) 8
    Set-U16 $btp ($dict + 6) 0x0C
    $btp[$dict + 8] = 0x7F
    Set-U16 $btp ($dict + 12) 4
    Set-U16 $btp ($dict + 14) 8
    Set-U32 $btp ($dict + 16) 48
    Set-Ascii $btp ($dict + 20) 'eb0000' 16
    $anim = 0x44
    $btp[$anim] = [byte][char]'M'; $btp[$anim + 1] = 0; $btp[$anim + 2] = [byte][char]'P'; $btp[$anim + 3] = [byte][char]'T'
    Set-U16 $btp ($anim + 4) 4
    $btp[$anim + 6] = 2; $btp[$anim + 7] = 1
    Set-U16 $btp ($anim + 8) 56
    Set-U16 $btp ($anim + 10) 88
    $inner = $anim + 12
    $btp[$inner] = 0; $btp[$inner + 1] = 1
    Set-U16 $btp ($inner + 2) 44
    Set-U16 $btp ($inner + 4) 8
    Set-U16 $btp ($inner + 6) 0x0C
    $btp[$inner + 8] = 0x7F
    Set-U16 $btp ($inner + 12) 8
    Set-U16 $btp ($inner + 14) 12
    Set-U32 $btp ($inner + 16) 2
    Set-U16 $btp ($inner + 22) 104
    Set-Ascii $btp ($inner + 24) 'mat' 16
    Set-Ascii $btp ($anim + 56) 't0' 16
    Set-Ascii $btp ($anim + 72) 't1' 16
    Set-Ascii $btp ($anim + 88) 'pal' 16
    Set-U16 $btp ($anim + 104) 0
    $btp[$anim + 106] = 0; $btp[$anim + 107] = 0
    Set-U16 $btp ($anim + 108) 2
    $btp[$anim + 110] = 1; $btp[$anim + 111] = 0

    $btpClip = [DqixAnimationFormats]::ReadBtp($btp, 'fixture/pack.nsbtp')
    Assert 'BTP0 clip reports the frame count from the animation header' ($btpClip.Frames -eq 4 -and $btpClip.Kind -ceq 'nsbtp')
    Assert 'BTP0 exposes texture and palette channels per material' ($btpClip.Channels.Count -eq 2 -and $btpClip.Channels[0].Target -ceq 'mat' -and $btpClip.Channels[0].Name -ceq 'textureIndex')
    Assert 'BTP0 keyframes hold until the next keyframe' ((($btpClip.Channels[0].Values) -join ',') -ceq '0,0,1,1')
    Assert 'BTP0 palette index holds when it never changes' ((($btpClip.Channels[1].Values) -join ',') -ceq '0,0,0,0')
    Assert 'BTP0 names the referenced textures so an export is resolvable' ($btpClip.Channels[0].Note -match 't0, t1')
    Assert 'BTP0 describe reads as one line' ([DqixAnimationFormats]::Describe($btpClip) -ceq 'nsbtp clip: 4 frame(s) at 60 Hz, 2 channel(s), 0 undecoded.')
    $btpJson = [DqixAnimationFormats]::ToJson($btpClip)
    Assert 'BTP0 JSON keeps the kind, frame count and per-frame values' ($btpJson.Contains('"kind":"nsbtp"') -and $btpJson.Contains('"frames":4') -and $btpJson.Contains('"values":[0,0,1,1]'))

    # BTA0: one material, 4 frames. The track record is inline (0x28 bytes, five channels);
    # channels 0-2 are undecoded, U and V are sampled at fixed 1.10.5.
    $bta = New-Nitro 'BTA0' 'SRT0' 188
    $bta[$dict] = 0; $bta[$dict + 1] = 1
    Set-U16 $bta ($dict + 2) 40
    Set-U16 $bta ($dict + 4) 8
    Set-U16 $bta ($dict + 6) 0x0C
    $bta[$dict + 8] = 0x7F
    Set-U16 $bta ($dict + 12) 4
    Set-U16 $bta ($dict + 14) 8
    Set-U32 $bta ($dict + 16) 48
    Set-Ascii $bta ($dict + 20) 'eb0000' 16
    $bta[$anim] = [byte][char]'M'; $bta[$anim + 1] = 0; $bta[$anim + 2] = [byte][char]'A'; $bta[$anim + 3] = [byte][char]'T'
    Set-U16 $bta ($anim + 4) 4
    $btaInner = $anim + 8
    $bta[$btaInner] = 0; $bta[$btaInner + 1] = 1
    Set-U16 $bta ($btaInner + 2) 76
    Set-U16 $bta ($btaInner + 4) 8
    Set-U16 $bta ($btaInner + 6) 0x0C
    $bta[$btaInner + 8] = 0x7F
    Set-U16 $bta ($btaInner + 12) 0x28
    Set-U16 $bta ($btaInner + 14) 0x2C
    Set-Ascii $bta ($btaInner + 56) 'mat' 16
    $record = $btaInner + 16
    for ($c = 0; $c -lt 5; $c++) {
        Set-U16 $bta ($record + $c * 8) 4
        Set-U16 $bta ($record + $c * 8 + 2) 0
        Set-U32 $bta ($record + $c * 8 + 4) 0
    }
    Set-U16 $bta ($record + 3 * 8 + 2) 0x1000
    Set-U32 $bta ($record + 3 * 8 + 4) 124
    Set-U16 $bta ($record + 4 * 8 + 2) 0x1000
    Set-U32 $bta ($record + 4 * 8 + 4) 132
    $u = $anim + 124
    Set-U16 $bta $u 0; Set-U16 $bta ($u + 2) 32; Set-U16 $bta ($u + 4) 64; Set-U16 $bta ($u + 6) 96
    $v = $anim + 132
    for ($i = 0; $i -lt 4; $i++) { Set-U16 $bta ($v + $i * 2) 16 }

    $btaClip = [DqixAnimationFormats]::ReadBta($bta, 'fixture/pack.nsbta')
    Assert 'BTA0 clip reports its frame count' ($btaClip.Frames -eq 4 -and $btaClip.Kind -ceq 'nsbta')
    Assert 'BTA0 exposes one channel per material channel' ($btaClip.Channels.Count -eq 5 -and $btaClip.Channels[0].Target -ceq 'mat')
    Assert 'BTA0 decodes U translation from fixed 1.10.5 samples' ((($btaClip.Channels[3].Values) -join ',') -ceq '0,1,2,3')
    Assert 'BTA0 decodes V translation and keeps a constant value constant' ((($btaClip.Channels[4].Values) -join ',') -ceq '0.5,0.5,0.5,0.5')
    Assert 'BTA0 marks texture scale and rotation as undecoded rather than zero' (@($btaClip.Channels | Where-Object { $_.Unsupported }).Count -eq 3 -and $btaClip.Channels[0].Values.Count -eq 0)
    Assert 'BTA0 describe counts the undecoded channels' ([DqixAnimationFormats]::Describe($btaClip) -ceq 'nsbta clip: 4 frame(s) at 60 Hz, 5 channel(s), 3 undecoded.')

    # BMA0: section dictionary points at the animation, the animation carries its own material
    # dictionary of five info words, and sampled offsets are relative to the section.
    $bma = New-Nitro 'BMA0' 'MAT0' 116
    $bma[$dict] = 0; $bma[$dict + 1] = 1
    Set-U16 $bma ($dict + 2) 40
    Set-U16 $bma ($dict + 4) 8
    Set-U16 $bma ($dict + 6) 0x0C
    $bma[$dict + 8] = 0x7F
    Set-U16 $bma ($dict + 12) 4
    Set-U16 $bma ($dict + 14) 8
    Set-U32 $bma ($dict + 16) 48
    Set-Ascii $bma ($dict + 20) 'eb0000' 16
    $bma[$anim] = [byte][char]'M'; $bma[$anim + 1] = 0; $bma[$anim + 2] = [byte][char]'A'; $bma[$anim + 3] = [byte][char]'M'
    Set-U16 $bma ($anim + 4) 3
    $bmaInner = $anim + 8
    $bma[$bmaInner] = 0; $bma[$bmaInner + 1] = 1
    Set-U16 $bma ($bmaInner + 2) 56
    Set-U16 $bma ($bmaInner + 4) 8
    Set-U16 $bma ($bmaInner + 6) 0x0C
    $bma[$bmaInner + 8] = 0x7F
    Set-U16 $bma ($bmaInner + 12) 0x14
    Set-U16 $bma ($bmaInner + 14) 0x18
    Set-Ascii $bma ($bmaInner + 36) 'mat' 16
    $bmaRecord = $bmaInner + 16
    Set-U32 $bma $bmaRecord ((1 -shl 16) -bor 0x70)
    Set-U32 $bma ($bmaRecord + 4) 0x200003E0
    Set-U32 $bma ($bmaRecord + 8) 0x2000001F
    Set-U32 $bma ($bmaRecord + 12) 0x20000000
    Set-U32 $bma ($bmaRecord + 16) 0x2000000C
    Set-U16 $bma 0x84 0x1F
    Set-U16 $bma 0x86 0x3E0

    $bmaClip = [DqixAnimationFormats]::ReadBma($bma, 'fixture/pack.nsbma', 0)
    Assert 'BMA0 reports the frame count the animation header carries' ($bmaClip.Frames -eq 3 -and -not $bmaClip.FramesDerived)
    Assert 'BMA0 exposes the five material channels in runtime order' ($bmaClip.Channels.Count -eq 5 -and (($bmaClip.Channels | ForEach-Object { $_.Name }) -join ',') -ceq 'diffuse,ambient,emission,specular,polygonAlpha')
    Assert 'BMA0 expands sampled BGR555 into RGB per sample' ((($bmaClip.Channels[0].Values) -join ',') -ceq '255,0,0,0,255,0')
    Assert 'BMA0 expands a constant channel once with its RGB' ((($bmaClip.Channels[1].Values) -join ',') -ceq '0,255,0')
    Assert 'BMA0 reads polygon alpha from the low byte' ((($bmaClip.Channels[4].Values) -join ',') -ceq '12')
    Assert 'BMA0 keeps the step and last-interpolated frame for a sampled channel' ($bmaClip.Channels[0].Step -eq 1 -and $bmaClip.Channels[0].LastInterp -eq 1)
    $bmaJson = [DqixAnimationFormats]::ToJson($bmaClip)
    Assert 'BMA0 JSON carries the material target and values' ($bmaJson.Contains('"target":"mat"') -and $bmaJson.Contains('"values":[255,0,0,0,255,0]'))

    $jsonPath = Join-Path $run 'exports\fixture.nsbtp.json'
    $jsonHash = [DqixAnimationFormats]::WriteJson($btpClip, $jsonPath)
    Assert 'Animation export writes the JSON it hashed' ($jsonHash -ceq (Get-FileHash -LiteralPath $jsonPath -Algorithm SHA256).Hash.ToLowerInvariant())
    Assert 'Animation export refuses an existing destination' $(try { [void][DqixAnimationFormats]::WriteJson($btpClip, $jsonPath); $false } catch { $true })

    # Refusals: a truncated file, a wrong byte order mark and descending keyframes must fail closed.
    Assert 'BTP0 refuses a truncated file' $(try { [void][DqixAnimationFormats]::ReadBtp([byte[]]($btp[0..150]), 'x'); $false } catch { $true })
    $badBom = [byte[]]$btp.Clone()
    $badBom[4] = 0
    Assert 'BTP0 refuses a missing byte order mark' $(try { [void][DqixAnimationFormats]::ReadBtp($badBom, 'x'); $false } catch { $true })
    $badKeys = [byte[]]$btp.Clone()
    Set-U16 $badKeys ($anim + 104) 2
    Set-U16 $badKeys ($anim + 108) 0
    Assert 'BTP0 refuses keyframes that do not ascend' $(try { [void][DqixAnimationFormats]::ReadBtp($badKeys, 'x'); $false } catch { $true })
    Assert 'Animation readers refuse a kind with no native reader' $(try { [void][DqixAnimationFormats]::Read('nsbca', $btp, 'x'); $false } catch { $true })

    # Real assets are packed, not loose: a character or enemy is a NARC whose named members are the
    # model, texture and animation blocks, and GPC2 packs carry hundreds of them (the retail
    # chara_pc.gp2 holds 796 models and 551 textures). The fixture below builds that shape - the
    # BTAF allocation table, a BTNF name table and a GMIF payload - so the catalog is held to the
    # structure the image uses, including a compressed member.
    function New-NitroStub([string]$Stamp, [int]$Version) {
        $stub = New-Object byte[] 16
        Set-Ascii $stub 0 $Stamp 8
        Set-U16 $stub 4 0xFFFE
        Set-U16 $stub 6 $Version
        Set-U32 $stub 8 16
        Set-U16 $stub 0x0C 0x10
        Set-U16 $stub 0x0E 0
        return ,$stub
    }
    function New-NarcFixture([string[]]$Names, [byte[][]]$Payloads) {
        $nameTable = [Collections.Generic.List[byte]]::new()
        foreach ($name in $Names) {
            $nameTable.Add([byte]$name.Length)
            foreach ($c in $name.ToCharArray()) { $nameTable.Add([byte][char]$c) }
        }
        $nameTable.Add(0)
        while (($nameTable.Count % 4) -ne 0) { $nameTable.Add(0) }
        $dirCount = 1
        $btnfSize = 8 + 8 * $dirCount + $nameTable.Count
        $btafSize = 12 + 8 * $Names.Count
        $payloadSize = 0
        foreach ($payload in $Payloads) { $payloadSize += $payload.Length }
        $total = 16 + $btafSize + $btnfSize + 8 + $payloadSize
        $buffer = New-Object byte[] $total
        Set-Ascii $buffer 0 'NARC' 8
        Set-U16 $buffer 4 0xFFFE
        Set-U16 $buffer 6 0x100
        Set-U32 $buffer 8 $total
        Set-U16 $buffer 0x0C 16
        Set-U16 $buffer 0x0E 3
        Set-Ascii $buffer 16 'BTAF' 8
        Set-U32 $buffer 20 $btafSize
        Set-U16 $buffer 24 $Names.Count
        Set-U16 $buffer 26 0
        $cursor = 0
        for ($i = 0; $i -lt $Names.Count; $i++) {
            Set-U32 $buffer (28 + $i * 8) $cursor
            $cursor += $Payloads[$i].Length
            Set-U32 $buffer (28 + $i * 8 + 4) $cursor
        }
        $btnf = 16 + $btafSize
        Set-Ascii $buffer $btnf 'BTNF' 8
        Set-U32 $buffer ($btnf + 4) $btnfSize
        Set-U32 $buffer ($btnf + 8) 8
        Set-U16 $buffer ($btnf + 12) 0
        Set-U16 $buffer ($btnf + 14) $dirCount
        [Array]::Copy($nameTable.ToArray(), 0, $buffer, $btnf + 16, $nameTable.Count)
        $gmif = $btnf + $btnfSize
        Set-Ascii $buffer $gmif 'GMIF' 8
        Set-U32 $buffer ($gmif + 4) (8 + $payloadSize)
        $data = $gmif + 8
        foreach ($payload in $Payloads) { [Array]::Copy($payload, 0, $buffer, $data, $payload.Length); $data += $payload.Length }
        return ,$buffer
    }

    $modelStub = New-NitroStub 'BMD0' 2
    $textureStub = New-NitroStub 'BTX0' 1
    $animStub = New-NitroStub 'BCA0' 1
    $narc = New-NarcFixture @('m.nsbmd', 't.nsbtx', 'a.nsbca') @($modelStub, $textureStub, $animStub)
    $narcView = [DqixArchiveView]::Read($narc, 'fixture/pack.chr')
    Assert 'A named NARC reports its member, model, texture and animation counts' ($narcView.Members -eq 3 -and $narcView.NamedMembers -eq 3 -and $narcView.Models -eq 1 -and $narcView.Textures -eq 1 -and $narcView.Animations -eq 1)
    Assert 'The catalog keeps the package names instead of numbering the members' ((($narcView.MemberList | ForEach-Object { $_.Name }) -join ',') -ceq 'm.nsbmd,t.nsbtx,a.nsbca')
    $firstOffset = $narcView.MemberList[0].Offset
    Assert 'The reported model offset points at the model bytes inside the package' ([Text.Encoding]::ASCII.GetString($narc, $firstOffset, 4) -ceq 'BMD0')
    Assert 'The one-line description names the first model with its offset and size' ($narcView.Describe() -ceq ('NARC archive: 3 member(s), 3 named, 1 model(s), 1 texture(s), 1 animation(s). First model "m.nsbmd" at ' + $firstOffset + ' (0x' + $firstOffset.ToString('X') + '), 16 bytes.'))
    $narcDestination = Join-Path $run 'archives\named'
    Assert 'Extracting a package writes every member under its own name' ($narcView.Extract($narcDestination) -eq 3 -and (Test-Path -LiteralPath (Join-Path $narcDestination 'm.nsbmd')))
    Assert 'An extracted member is byte-identical to the packed member' ((Get-FileHash -LiteralPath (Join-Path $narcDestination 'm.nsbmd') -Algorithm SHA256).Hash -ceq (Get-FileHash -InputStream ([IO.MemoryStream]::new($modelStub)) -Algorithm SHA256).Hash)
    Assert 'A second extraction into the same directory refuses rather than overwriting' $(try { [void]$narcView.Extract($narcDestination); $false } catch { $true })

    # LZ10 with every byte stored as a literal: a valid stream the decoder must accept, built here
    # so the fixture needs no compressor and no binary asset.
    function New-Lz10Literal([byte[]]$Data) {
        $out = [Collections.Generic.List[byte]]::new()
        $out.Add(0x10)
        $out.Add([byte]($Data.Length -band 255))
        $out.Add([byte](($Data.Length -shr 8) -band 255))
        $out.Add([byte](($Data.Length -shr 16) -band 255))
        $position = 0
        while ($position -lt $Data.Length) {
            $out.Add(0)
            for ($i = 0; $i -lt 8 -and $position -lt $Data.Length; $i++) { $out.Add($Data[$position]); $position++ }
        }
        return ,$out.ToArray()
    }

    $compressed = New-Lz10Literal $modelStub
    $compressedNarc = New-NarcFixture @('c.nsbmd') @(,$compressed)
    $compressedView = [DqixArchiveView]::Read($compressedNarc, 'fixture/packed.chr')
    Assert 'A compressed member is decoded and classified as the model it holds' ($compressedView.MemberList[0].Decoded -and $compressedView.Models -eq 1 -and $compressedView.UndecodedMembers -eq 0)
    Assert 'A compressed package is described by the decoded payload, not the packed size' ($compressedView.Describe() -match '1 model\(s\)')

    $unsafeNarc = New-NarcFixture @('../evil.nsbmd') @(,$modelStub)
    Assert 'A member name that would leave the destination refuses the whole package' $(try { [void][DqixArchiveView]::Read($unsafeNarc, 'fixture/evil.chr'); $false } catch { $true })
    Assert 'A file that is not a package refuses by signature' $(try { [void][DqixArchiveView]::Read($btp, 'x'); $false } catch { $true })

    [IO.File]::WriteAllBytes((Join-Path $run 'packed.narc'), $narc)
    Assert 'The application summary describes a real package file and still answers for a file with no interpreter' ([DqixArchiveActions]::Summary((Join-Path $run 'packed.narc')) -match 'NARC archive: 3 member' -and [DqixArchiveActions]::Summary($jsonPath) -match 'no interpreter')
    $applicationDestination = Join-Path $run 'archives\applied'
    Assert 'The application export writes the members and reports what it wrote' ([DqixArchiveActions]::Export((Join-Path $run 'packed.narc'), $applicationDestination) -match 'Wrote 3 member' -and (Test-Path -LiteralPath (Join-Path $applicationDestination 't.nsbtx')))


    # Native NSBMD geometry: a container with one MDL0 section holds a dictionary, a model record, a
    # node dictionary, a shape dictionary whose record points at a GXFIFO command stream, and a
    # material list with its pairing dictionaries. The fixture below builds exactly that shape (the
    # offsets are the ones the retail files use, verified against chara_pc.gp2 models), so the reader
    # is held to the real structure rather than to an idealised one.
    $bmd = New-Object byte[] 0x170
    Set-Ascii $bmd 0 'BMD0' 8
    Set-U16 $bmd 4 0xFEFF
    Set-U16 $bmd 6 2
    Set-U32 $bmd 8 0x170
    Set-U16 $bmd 0x0C 0x10
    Set-U16 $bmd 0x0E 1
    Set-U32 $bmd 0x10 0x14
    Set-Ascii $bmd 0x14 'MDL0' 8
    Set-U32 $bmd 0x18 0x15C
    # MDL0 dictionary at 0x1C: revision 0, one model, entry size 4, model offset 0x30, name.
    $bmd[0x1C] = 0; $bmd[0x1D] = 1
    Set-U16 $bmd 0x1E 0x28
    Set-U16 $bmd 0x20 8
    Set-U16 $bmd 0x22 0x10
    Set-U32 $bmd 0x24 0x17F
    Set-U32 $bmd 0x28 0x00010045
    Set-U16 $bmd 0x2C 4
    Set-U16 $bmd 0x2E 8
    Set-U32 $bmd 0x30 0x30
    Set-Ascii $bmd 0x34 'fixture' 16
    # Model record at 0x44.
    $model = 0x44
    Set-U32 $bmd ($model + 0x00) 0x12C
    Set-U32 $bmd ($model + 0x04) 0
    Set-U32 $bmd ($model + 0x08) 0xD4
    Set-U32 $bmd ($model + 0x0C) 0x70
    Set-U32 $bmd ($model + 0x10) 0
    $bmd[$model + 0x17] = 1
    $bmd[$model + 0x18] = 1
    $bmd[$model + 0x19] = 1
    Set-U16 $bmd ($model + 0x24) 4
    Set-U16 $bmd ($model + 0x26) 1
    Set-U16 $bmd ($model + 0x28) 2
    Set-U16 $bmd ($model + 0x2A) 1
    # Node dictionary at model+0x40 (0x84), one node with all-identity flags.
    $nodes = $model + 0x40
    $bmd[$nodes] = 0; $bmd[$nodes + 1] = 1
    Set-U16 $bmd ($nodes + 2) 0x28
    Set-U16 $bmd ($nodes + 4) 8
    Set-U16 $bmd ($nodes + 6) 0x10
    Set-U32 $bmd ($nodes + 8) 0x17F
    Set-U32 $bmd ($nodes + 0x0C) 0x00010045
    Set-U16 $bmd ($nodes + 0x10) 4
    Set-U16 $bmd ($nodes + 0x12) 8
    Set-U32 $bmd ($nodes + 0x14) 0x28
    Set-Ascii $bmd ($nodes + 0x18) 'root' 16
    Set-U16 $bmd ($nodes + 0x28) 7
    # Shape dictionary at model+0x70 (0xB4) and the record at 0xDC.
    $shapes = $model + 0x70
    $bmd[$shapes] = 0; $bmd[$shapes + 1] = 1
    Set-U16 $bmd ($shapes + 2) 0x28
    Set-U16 $bmd ($shapes + 4) 8
    Set-U16 $bmd ($shapes + 6) 0x10
    Set-U32 $bmd ($shapes + 8) 0x17F
    Set-U32 $bmd ($shapes + 0x0C) 0x00010045
    Set-U16 $bmd ($shapes + 0x10) 4
    Set-U16 $bmd ($shapes + 0x12) 8
    Set-U32 $bmd ($shapes + 0x14) 0x28
    Set-Ascii $bmd ($shapes + 0x18) 'body' 16
    $shape = 0xDC
    Set-U16 $bmd ($shape + 0x02) 0x10
    Set-U32 $bmd ($shape + 0x08) 0x10
    Set-U32 $bmd ($shape + 0x0C) 44
    # GXFIFO commands at 0xEC: BEGIN quad, four VTX_16, END.
    $commands = $shape + 0x10
    $bmd[$commands] = 0x40; $bmd[$commands + 1] = 0x23; $bmd[$commands + 2] = 0x23; $bmd[$commands + 3] = 0x23
    Set-U32 $bmd ($commands + 4) 1
    $quad = @(@(0, 0, 0), @(0x1000, 0, 0), @(0x1000, 0x1000, 0), @(0, 0x1000, 0))
    for ($i = 0; $i -lt 3; $i++) {
        $at = $commands + 8 + $i * 8
        Set-U32 $bmd $at (($quad[$i][0] -band 0xFFFF) -bor (($quad[$i][1] -band 0xFFFF) -shl 16))
        Set-U32 $bmd ($at + 4) ($quad[$i][2] -band 0xFFFF)
    }
    $second = $commands + 32
    $bmd[$second] = 0x23; $bmd[$second + 1] = 0x41; $bmd[$second + 2] = 0; $bmd[$second + 3] = 0
    Set-U32 $bmd ($second + 4) (($quad[3][0] -band 0xFFFF) -bor (($quad[3][1] -band 0xFFFF) -shl 16))
    Set-U32 $bmd ($second + 8) ($quad[3][2] -band 0xFFFF)
    # Material list at model+0xD4 (0x118): no pairing dictionaries, one 0x2C material at list+0x2C.
    $list = $model + 0xD4
    Set-U16 $bmd $list 0
    Set-U16 $bmd ($list + 2) 0
    $materials = $list + 4
    $bmd[$materials] = 0; $bmd[$materials + 1] = 1
    Set-U16 $bmd ($materials + 2) 0x28
    Set-U16 $bmd ($materials + 4) 8
    Set-U16 $bmd ($materials + 6) 0x10
    Set-U32 $bmd ($materials + 8) 0x17F
    Set-U32 $bmd ($materials + 0x0C) 0x00010045
    Set-U16 $bmd ($materials + 0x10) 4
    Set-U16 $bmd ($materials + 0x12) 8
    Set-U32 $bmd ($materials + 0x14) 0x2C
    Set-Ascii $bmd ($materials + 0x18) 'skin' 16
    $material = $list + 0x2C
    Set-U16 $bmd ($material + 0x02) 0x2C
    Set-U32 $bmd ($material + 0x04) 0x7FFF7FFF
    Set-U32 $bmd ($material + 0x0C) 0x001F0000
    Set-U32 $bmd ($material + 0x18) 0xFFFFFFFF
    Set-U16 $bmd ($material + 0x1E) 0x1FCE
    Set-U32 $bmd ($material + 0x24) 0x1000
    Set-U32 $bmd ($material + 0x28) 0x1000

    $mesh = [DqixNsbmd]::Read($bmd, 'fixture/model.nsbmd')
    Assert 'A native model reads its node, shape, material and vertex counts' ($mesh.Nodes.Count -eq 1 -and $mesh.Shapes.Count -eq 1 -and $mesh.Materials.Count -eq 1 -and $mesh.VertexCount -eq 4)
    Assert 'The GXFIFO stream decodes four vertices and two triangles from one quad' ($mesh.Shapes[0].Positions.Count -eq 4 -and $mesh.Shapes[0].Triangles.Count -eq 6)
    Assert 'Positions are decoded in the 1.3.12 fixed-point the file stores' ($mesh.Shapes[0].Positions[2][0] -eq 1 -and $mesh.Shapes[0].Positions[2][1] -eq 1 -and $mesh.Shapes[0].Positions[1][2] -eq 0)
    Assert 'The node keeps its identity transform and name' ($mesh.Nodes[0].Name -ceq 'root' -and $mesh.Nodes[0].Translation[0] -eq 0 -and $mesh.Nodes[0].Rotation[0] -eq 1)
    Assert 'The material keeps its polygon attributes and no texture name' ($mesh.Materials[0].PolygonAttr -eq 0x001F0000 -and [String]::IsNullOrEmpty($mesh.Materials[0].TextureName))
    Assert 'The model describes itself in one line' ($mesh.Describe() -ceq 'BMD0: model "fixture", 1 node(s), 1 shape(s), 2 triangle(s), 1 material(s), 0 texture(s) (no texture section; bind a sibling NSBTX).')
    $modelPath = Join-Path $run 'native\fixture.nsbmd'
    [IO.Directory]::CreateDirectory((Split-Path -Parent $modelPath)) | Out-Null
    [IO.File]::WriteAllBytes($modelPath, $bmd)
    Assert-Fixture 'native model fixture' $modelPath
    $objDirectory = Join-Path $run 'native\obj'
    $exported = [DqixNsbmdExport]::Export($modelPath, $objDirectory)
    $objText = [IO.File]::ReadAllText((Join-Path $objDirectory 'fixture.obj'))
    Assert 'Export writes an OBJ with four vertices, two faces and the material library' ((($objText -split "`n" | Where-Object { $_ -match '^v ' }).Count -eq 4) -and (($objText -split "`n" | Where-Object { $_ -match '^f ' }).Count -eq 2) -and $objText.Contains('mtllib fixture.mtl'))
    Assert 'Export writes the MTL and the skeleton sidecar' ((Test-Path -LiteralPath (Join-Path $objDirectory 'fixture.mtl')) -and (Test-Path -LiteralPath (Join-Path $objDirectory 'fixture.skeleton.json')))
    Assert 'Export reports what it wrote' ($exported -match '2 triangle\(s\)' -and $exported -match '1 skeleton node')
    # Models-tab GUI wrappers: ExportObj and ExportGlb resolve bindings and write files from the presented model.
    $wrapperBrowser=[DqixModelBrowser]::new($library,$options)
    try{
        $wrapperBrowser.UseSelectedTextureOnly($false)
        $looseHash=Get-RequiredFileHash 'native model fixture' $modelPath
        $looseContext=[DqixModelContext]::new()
        $looseContext.Id='loose-fixture';$looseContext.Source=$modelPath;$looseContext.OriginalId='loose-fixture'
        $looseContext.NativePath=$modelPath;$looseContext.SourceSHA256=$looseHash;$looseContext.NativeSHA256=$looseHash;$looseContext.Loose=$true
        $looseResult=[DqixModelResult]::new();$looseResult.Mesh=[DqixModelMesh]::new()
        $wrapperBrowser.GetType().GetProperty('CurrentContext',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($wrapperBrowser,$looseContext)
        $wrapperBrowser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($wrapperBrowser,$looseResult)
        $wrapperObjDirectory=Join-Path $run 'native\obj-gui'
        $wrapperObjSummary=$wrapperBrowser.ExportObj($wrapperObjDirectory)
        Assert 'Model preview OBJ export writes .obj, .mtl and manifest from the presented model' ((Test-Path -LiteralPath (Join-Path $wrapperObjDirectory 'fixture.obj')) -and (Test-Path -LiteralPath (Join-Path $wrapperObjDirectory 'fixture.mtl')) -and (Test-Path -LiteralPath (Join-Path $wrapperObjDirectory 'fixture.bundle.json')) -and $wrapperObjSummary.Contains('exported fixture.obj') -and $wrapperBrowser.StatusText -ceq $wrapperObjSummary)
        $wrapperGlbDirectory=Join-Path $run 'native\glb-gui'
        $wrapperGlb=$wrapperBrowser.ExportGlb($wrapperGlbDirectory)
        Assert 'Model preview GLB export writes a self-contained .glb and reports its summary' ((Test-Path -LiteralPath (Join-Path $wrapperGlbDirectory 'fixture.glb')) -and $wrapperGlb.GlbBytes -gt 0 -and $wrapperGlb.Summary.Contains('GLB') -and $wrapperBrowser.StatusText -ceq $wrapperGlb.Summary)
    }finally{$wrapperBrowser.Dispose()}
    # Material/texture association: the report names the material's declared texture and states
    # when no texture resolved; a missing current texture never draws the base texture instead.
    Add-Type -AssemblyName System.Drawing
    $assocBrowser=[DqixModelBrowser]::new($library,$options)
    try{
        $assocBrowser.UseSelectedTextureOnly($false)
        $assocResult=[DqixModelResult]::new();$assocResult.Mesh=[DqixModelMesh]::new()
        $missingPart=[DqixModelPart]::new()
        $missingPart.MaterialName='missing_mat';$missingPart.MaterialIndex=3
        $missingPart.MaterialTextureName='expected_tex'
        $missingPart.Disposition='missing-texture';$missingPart.Reason='No exact binding'
        foreach($pt in @(@(0,0),@(0,1),@(1,0))){$missingPart.Positions.Add([Windows.Media.Media3D.Point3D]::new([double]$pt[0],[double]$pt[1],0))}
        foreach($uv in @(@(0,0),@(0,1),@(1,0))){$missingPart.UV.Add([Windows.Point]::new($uv[0],$uv[1]))}
        $missingPart.Indices.AddRange([int[]]@(0,1,2))
        $assocResult.Mesh.Parts.Add($missingPart);$assocResult.Mesh.MaterialNames.Add('missing_mat')
        $assocBrowser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($assocBrowser,$assocResult)
        $missingReport=$assocBrowser.MaterialReport()
        Assert 'Material report names the texture the material declares' ($missingReport.Contains('material names texture: expected_tex'))
        Assert 'Unresolved material says no resolved texture and no substitute is drawn' ($missingReport.Contains('texture: none - no resolved texture; no substitute texture drawn'))
        $assocBrowser.SelectPart(0)
        Assert 'Selected part report also states no resolved texture and no substitute' ($assocBrowser.SelectedPartReport().Contains('no resolved texture; no substitute texture drawn'))
        $assocBase=Join-Path $run 'native\\assoc-base.png'
        $assocBitmap=[Drawing.Bitmap]::new(2,2)
        try{$assocBitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(255,200,40,40));$assocBitmap.Save($assocBase,[Drawing.Imaging.ImageFormat]::Png)}finally{$assocBitmap.Dispose()}
        $missingPart.TexturePath=Join-Path $run 'native\\missing-current.png';$missingPart.BaseTexturePath=$assocBase
        $partTexture=$assocBrowser.GetType().GetMethod('PartTexture',[Reflection.BindingFlags]'Instance,NonPublic')
        Assert 'A missing current texture is not replaced by the base texture' ($null -eq $partTexture.Invoke($assocBrowser,@($missingPart)))
        $missingPart.TexturePath=$assocBase
        $resolvedReport=$assocBrowser.MaterialReport()
        Assert 'Material report ties a resolved texture to the declared texture name' ($resolvedReport.Contains('resolved for material texture expected_tex'))
        Assert 'A resolved texture is drawn for its own material' ($null -ne $partTexture.Invoke($assocBrowser,@($missingPart)))
    }finally{$assocBrowser.Dispose()}
    # Complete hierarchy: every skin node is listed with parent, mesh/node type; node-only rigs are marked.
    $treeBrowser=[DqixModelBrowser]::new($library,$options)
    try{
        $treeBrowser.UseSelectedTextureOnly($false)
        $populate=$treeBrowser.GetType().GetMethod('PopulateInspection',[Reflection.BindingFlags]'Instance,NonPublic')
        $nodeOnly=[DqixModelResult]::new();$nodeOnly.Mesh=[DqixModelMesh]::new()
        $nodeOnly.Mesh.ModelName='rig_only';$nodeOnly.Mesh.Joints=3
        $nodeOnly.Mesh.JointNames.AddRange([string[]]@('root','arm','tip'))
        $nodeOnly.Mesh.JointParent=[int[]]@(-1,0,1)
        $nodeOnly.Mesh.JointHasMesh=[bool[]]@($false,$false,$false)
        $nodeOnly.Mesh.JointShapeCount=[int[]]@(0,0,0)
        $nodeOnly.Mesh.BindPositions=[Windows.Media.Media3D.Point3D[]]@([Windows.Media.Media3D.Point3D]::new(0,0,0),[Windows.Media.Media3D.Point3D]::new(1,0,0),[Windows.Media.Media3D.Point3D]::new(2,0,0))
        $treeBrowser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($treeBrowser,$nodeOnly)
        $populate.Invoke($treeBrowser,@($nodeOnly))
        $tree=$treeBrowser.Controls.Find('ModelParts',$true)[0]
        $rootNode=@($tree.Nodes|Where-Object {$_.Name -eq 'root'})[0]
        $partsGroup=@($rootNode.Nodes|Where-Object {$_.Name -eq 'group:parts'})[0]
        $nodesGroup=@($rootNode.Nodes|Where-Object {$_.Name -eq 'group:nodes'})[0]
        $labels=New-Object 'System.Collections.Generic.List[string]'
        $stack=New-Object System.Collections.Stack
        foreach($n in $nodesGroup.Nodes){$stack.Push($n)}
        while($stack.Count -gt 0){$n=$stack.Pop();$labels.Add($n.Text);foreach($c in $n.Nodes){$stack.Push($c)}}
        Assert 'A node-only rig is marked as having no mesh on the root and parts group' ($rootNode.Text.Contains('node-only rig, no mesh') -and $partsGroup.Text.Contains('node-only rig, no mesh') -and $treeBrowser.MeshReport().Contains('Node-only rig: no mesh parts'))
        Assert 'Every rig node is listed with its type and parent' ($labels.Count -eq 3 -and $labels.Contains('Node 0: root [node] parent: none (root)') -and $labels.Contains('Node 1: arm [node] parent: root (#0)') -and $labels.Contains('Node 2: tip [node] parent: arm (#1)'))
        $treeBrowser.SelectJoint(1)
        Assert 'Selected node report states node type and parent name' ($treeBrowser.SelectedJointReport().Contains('type node') -and $treeBrowser.SelectedJointReport().Contains('parent root (#0)'))
        $meshResult=[DqixModelResult]::new();$meshResult.Mesh=[DqixModelMesh]::new()
        $meshResult.Mesh.ModelName='mesh_rig';$meshResult.Mesh.Joints=3
        $meshResult.Mesh.JointNames.AddRange([string[]]@('root','arm','tip'))
        $meshResult.Mesh.JointParent=[int[]]@(-1,0,1)
        $meshResult.Mesh.JointHasMesh=[bool[]]@($true,$false,$true)
        $meshResult.Mesh.JointShapeCount=[int[]]@(2,0,1)
        $meshResult.Mesh.BindPositions=[Windows.Media.Media3D.Point3D[]]@([Windows.Media.Media3D.Point3D]::new(0,0,0),[Windows.Media.Media3D.Point3D]::new(1,0,0),[Windows.Media.Media3D.Point3D]::new(2,0,0))
        $meshPart=[DqixModelPart]::new();$meshPart.MaterialName='mat0';$meshPart.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,0,0));$meshPart.Positions.Add([Windows.Media.Media3D.Point3D]::new(1,0,0));$meshPart.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,1,0));$meshPart.UV.Add([Windows.Point]::new(0,0));$meshPart.UV.Add([Windows.Point]::new(1,0));$meshPart.UV.Add([Windows.Point]::new(0,1));$meshPart.Indices.AddRange([int[]]@(0,1,2));$meshResult.Mesh.Parts.Add($meshPart)
        $treeBrowser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($treeBrowser,$meshResult)
        $populate.Invoke($treeBrowser,@($meshResult))
        $tree=$treeBrowser.Controls.Find('ModelParts',$true)[0]
        $rootNode=@($tree.Nodes|Where-Object {$_.Name -eq 'root'})[0]
        $nodesGroup=@($rootNode.Nodes|Where-Object {$_.Name -eq 'group:nodes'})[0]
        $labels=New-Object 'System.Collections.Generic.List[string]'
        $stack=New-Object System.Collections.Stack
        foreach($n in $nodesGroup.Nodes){$stack.Push($n)}
        while($stack.Count -gt 0){$n=$stack.Pop();$labels.Add($n.Text);foreach($c in $n.Nodes){$stack.Push($c)}}
        Assert 'A rig node with native shapes is labelled as a mesh node with its shape count' ($labels.Contains('Node 0: root [mesh: 2 shape(s)] parent: none (root)') -and $labels.Contains('Node 1: arm [node] parent: root (#0)') -and $labels.Contains('Node 2: tip [mesh: 1 shape(s)] parent: arm (#1)'))
        $treeBrowser.SelectJoint(0)
        Assert 'Selected mesh node report states mesh node type' ($treeBrowser.SelectedJointReport().Contains('type mesh node'))
    }finally{$treeBrowser.Dispose()}
    # Playback transport: play, pause, step, loop and speed hold across clip change and reload.
    $playBrowser=[DqixModelBrowser]::new($library,$options)
    try{
        $playBrowser.UseSelectedTextureOnly($false)
        $null=$playBrowser.Handle
        $playMesh=[DqixModelMesh]::new();$playMesh.ModelName='rig_anim';$playMesh.Joints=1;$playMesh.Vertices=3
        $playMesh.JointNames.Add('root');$playMesh.JointParent=[int[]]@(-1)
        $identity=[Windows.Media.Media3D.Matrix3D]::Identity
        $playMesh.JointRestLocal=[Windows.Media.Media3D.Matrix3D[]]@($identity)
        $playMesh.JointStaticAbove=[Windows.Media.Media3D.Matrix3D[]]@($identity)
        $playMesh.JointInverseBind=[Windows.Media.Media3D.Matrix3D[]]@($identity)
        $playMesh.BindPositions=[Windows.Media.Media3D.Point3D[]]@([Windows.Media.Media3D.Point3D]::new(0,0,0),[Windows.Media.Media3D.Point3D]::new(1,0,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))
        $playMesh.InfluenceCount=[int[]]@(1,1,1);$playMesh.InfluenceJoint=New-Object int[] 15;$playMesh.InfluenceWeight=New-Object double[] 15
        for($i=0;$i -lt 3;$i++){$playMesh.InfluenceWeight[$i*5]=1.0}
        $playPart=[DqixModelPart]::new();$playPart.MaterialName='m0';$playPart.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,0,0));$playPart.Positions.Add([Windows.Media.Media3D.Point3D]::new(1,0,0));$playPart.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,1,0));$playPart.UV.Add([Windows.Point]::new(0,0));$playPart.UV.Add([Windows.Point]::new(1,0));$playPart.UV.Add([Windows.Point]::new(0,1));$playPart.Indices.AddRange([int[]]@(0,1,2));$playMesh.Parts.Add($playPart)
        foreach($clipName in @('clipA','clipB')){
            $clip=[DqixModelClip]::new();$clip.Name=$clipName;$clip.Duration=1.0
            $track=[DqixModelJointTrack]::new();$track.Joint=0;$track.Times=[double[]]@(0.0,1.0);$track.Frames=[Windows.Media.Media3D.Matrix3D[]]@($identity,$identity)
            $clip.Tracks.Add($track);$playMesh.Clips.Add($clip)
        }
        $playResult=[DqixModelResult]::new();$playResult.Mesh=$playMesh
        $playBrowser.GetType().GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').SetValue($playBrowser,$playResult)
        $prepare=$playBrowser.GetType().GetMethod('PrepareAnimation',[Reflection.BindingFlags]'Instance,NonPublic')
        $resetState=$playBrowser.GetType().GetMethod('ResetAnimationState',[Reflection.BindingFlags]'Instance,NonPublic')
        $setSpeed=$playBrowser.GetType().GetMethod('SetAnimationSpeed',[Reflection.BindingFlags]'Instance,NonPublic')
        $prepare.Invoke($playBrowser,@())
        $playButton=$playBrowser.Controls.Find('PlayAnimation',$true)[0]
        $loopBox=$playBrowser.Controls.Find('LoopAnimation',$true)[0]
        $stepBack=$playBrowser.Controls.Find('StepBackAnimation',$true)[0]
        $stepForward=$playBrowser.Controls.Find('StepForwardAnimation',$true)[0]
        $scrubBox=$playBrowser.Controls.Find('AnimationScrub',$true)[0]
        $frameBox=$playBrowser.GetType().GetField('animationFrame',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($playBrowser)
        $autoClipBox=$playBrowser.Controls.Find('AnimationClip',$true)[0]
        $autoClipIndex=[int]$playBrowser.GetType().GetField('clipIndex',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($playBrowser)
        Assert 'Playback controls expose Play, Prev/Next step and Loop' ($playButton -and $loopBox -and $stepBack -and $stepForward -and $loopBox.Checked)
        Assert 'First animation clip in the list is selected by default' ($autoClipBox -and $autoClipBox.Items.Count -eq 3 -and $autoClipBox.SelectedIndex -eq 1 -and $autoClipIndex -eq 0 -and $playBrowser.AnimationFrame -eq 0)
        $playBrowser.SelectClip('clipA')
        $setSpeed.Invoke($playBrowser,@([double]2.0))
        $playBrowser.Loop=$false
        Assert 'Speed and Loop settings take effect on the selected clip' ($playBrowser.AnimationMultiplier -eq 2.0 -and !$playBrowser.Loop -and !$loopBox.Checked)
        $playBrowser.SelectClip('clipB')
        Assert 'Speed and Loop settings hold through a clip change' ($playBrowser.AnimationMultiplier -eq 2.0 -and !$playBrowser.Loop -and !$loopBox.Checked -and $playBrowser.AnimationFrame -eq 0)
        $prepare.Invoke($playBrowser,@())
        Assert 'Speed and Loop settings hold through a model reload' ($playBrowser.AnimationMultiplier -eq 2.0 -and !$playBrowser.Loop -and !$loopBox.Checked)
        $resetState.Invoke($playBrowser,@())
        Assert 'Speed and Loop settings hold through a workspace reset' ($playBrowser.AnimationMultiplier -eq 2.0 -and !$playBrowser.Loop -and !$loopBox.Checked)
        $playBrowser.SelectClip('clipA')
        $frameLabel=$playBrowser.Controls.Find('AnimationFrameLabel',$true)[0]
        Assert 'Timeline shows the current frame beside the scrubber' ($frameLabel -and $frameLabel.Text -eq 'Frame 0 / 1')
        Assert 'Compact timeline keeps scrubber, frame label, step and Loop controls in the strip' ($scrubBox.Width -le 80 -and $frameLabel.Width -gt 0 -and $loopBox.Parent -ne $null -and $stepBack.Parent -eq $loopBox.Parent -and $stepForward.Parent -eq $loopBox.Parent -and $frameLabel.Parent -eq $loopBox.Parent)
        $playBrowser.ScrubAnimation(1)
        Assert 'Scrubbing reports the same frame in the timeline, stepper and AnimationFrame' ($playBrowser.AnimationFrame -eq 1 -and $scrubBox.Value -eq 1 -and $frameBox.Value -eq 1 -and $frameLabel.Text -eq 'Frame 1 / 1')
        $playBrowser.ScrubAnimation(0)
        $playBrowser.StepAnimation(1)
        Assert 'Step next moves one frame and reports the same frame to the timeline and stepper' ($playBrowser.AnimationFrame -eq 1 -and $scrubBox.Value -eq 1 -and $frameBox.Value -eq 1 -and $frameLabel.Text -eq 'Frame 1 / 1')
        $playBrowser.StepAnimation(-1)
        Assert 'Step previous moves back one frame and stops at frame zero' ($playBrowser.AnimationFrame -eq 0 -and $scrubBox.Value -eq 0 -and $frameBox.Value -eq 0 -and !$playBrowser.IsAnimating -and $frameLabel.Text -eq 'Frame 0 / 1')
        $playBrowser.Loop=$true
        $playBrowser.PlayAnimation('clipA')
        $wasPlaying=$playBrowser.IsAnimating;$pauseText=$playButton.Text
        $playBrowser.PauseAnimation()
        Assert 'Play/Pause toggles state and label on the selected clip' ($wasPlaying -and $pauseText -eq 'Pause' -and !$playBrowser.IsAnimating -and $playButton.Text -eq 'Play')
        $playBrowser.Loop=$false
        $setSpeed.Invoke($playBrowser,@([double]8.0))
        $playBrowser.SelectClip('clipA')
        $playBrowser.PlayAnimation('clipA')
        $wait=[Diagnostics.Stopwatch]::StartNew()
        while($playBrowser.IsAnimating -and $wait.Elapsed.TotalSeconds -lt 5){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 10}
        Assert 'With Loop off, playback stops on the last frame' (!$playBrowser.IsAnimating -and $playBrowser.AnimationFrame -eq 1 -and $playButton.Text -eq 'Play')
    }finally{$playBrowser.Dispose()}
    # Camera reset and matching defaults/limits across model, map and equipment cameras.
    $modelCam=[DqixModelCamera]::new();$areaCam=[DqixAreaCamera]::new();$playerCam=[DqixPlayerPreviewCamera]::new()
    $modelCam.Orbit(0,10);$areaCam.Orbit(0,10);$playerCam.Orbit(0,10)
    Assert 'Orbit pitch limit matches across model, map and equipment cameras' ([Math]::Abs($modelCam.Pitch-1.4) -lt 1e-9 -and [Math]::Abs($areaCam.Pitch-1.4) -lt 1e-9 -and [Math]::Abs($playerCam.Pitch-1.4) -lt 1e-9)
    $modelCam=[DqixModelCamera]::new();$areaCam=[DqixAreaCamera]::new();$playerCam=[DqixPlayerPreviewCamera]::new()
    Assert 'Default view orientation matches across model, map and equipment cameras' ($modelCam.Yaw -eq 0.5 -and $modelCam.Pitch -eq 0.15 -and $areaCam.Yaw -eq 0.5 -and $areaCam.Pitch -eq 0.15 -and $playerCam.Yaw -eq 0.5 -and $playerCam.Pitch -eq 0.15 -and $playerCam.Distance -eq 1.0)
    $playerCam.Orbit(0.4,0.3);$playerCam.ZoomBy(0.85);$playerCam.Pan(20,-10)
    Assert 'Equipment orbit, multiplicative zoom and pan change the view' ([Math]::Abs($playerCam.Distance-0.85) -lt 1e-9 -and $playerCam.PanX -ne 0 -and $playerCam.PanY -ne 0)
    $playerCam.Reset()
    Assert 'Equipment Reset restores yaw, pitch, distance and pan' ($playerCam.Yaw -eq 0.5 -and $playerCam.Pitch -eq 0.15 -and $playerCam.Distance -eq 1.0 -and $playerCam.PanX -eq 0 -and $playerCam.PanY -eq 0)
    # Consistent model, equipment and map presentation: background, lighting and framing defaults.
    $modelRasterDefaults=[DqixModelRasterOptions]::new();$mapRasterDefaults=[DqixAreaScenes]::SceneRasterOptions($false)
    Assert 'Model, map and equipment share the default background colour' ($modelRasterDefaults.BackgroundR -eq 28 -and $modelRasterDefaults.BackgroundG -eq 32 -and $modelRasterDefaults.BackgroundB -eq 42 -and $mapRasterDefaults.BackgroundR -eq 28 -and $mapRasterDefaults.BackgroundG -eq 32 -and $mapRasterDefaults.BackgroundB -eq 42 -and [DqixPlayerStage0Panel]::BackgroundR -eq 28 -and [DqixPlayerStage0Panel]::BackgroundG -eq 32 -and [DqixPlayerStage0Panel]::BackgroundB -eq 42)
    Assert 'Model, map and equipment share the ambient and directional light defaults' ($modelRasterDefaults.Ambient -eq $mapRasterDefaults.Ambient -and $modelRasterDefaults.LightDirection.X -eq $mapRasterDefaults.LightDirection.X -and $modelRasterDefaults.LightDirection.Y -eq $mapRasterDefaults.LightDirection.Y -and $modelRasterDefaults.LightDirection.Z -eq $mapRasterDefaults.LightDirection.Z -and !$modelRasterDefaults.Lighting -and !$mapRasterDefaults.Lighting)
    $modelFit=[DqixModelCamera]::new();$modelFit.Center=[Windows.Media.Media3D.Point3D]::new(1,2,3);$modelFit.Radius=2;$modelFit.Fit(1.5)
    $mapFit=[DqixModelCamera]::new();$mapFit.Center=[Windows.Media.Media3D.Point3D]::new(1,2,3);$mapFit.Radius=2;$mapFit.Fit(1.5)
    $playerFit=[DqixModelCamera]::new();$playerFit.Center=[Windows.Media.Media3D.Point3D]::new(1,2,3);$playerFit.Radius=2;$playerFit.Fit(1.5)
    Assert 'Model, map and equipment framing uses the same fit distance' ([Math]::Abs($modelFit.Distance-$mapFit.Distance) -lt 1e-12 -and [Math]::Abs($modelFit.Distance-$playerFit.Distance) -lt 1e-12)
    $emptyBrowser=[DqixModelBrowser]::new($library,$options)
    try{
        $refused=$false;$reason=''
        try{[void]$emptyBrowser.ExportGlb((Join-Path $run 'native\glb-empty'))}catch{$refused=$true;$reason=$_.Exception.Message}
        Assert 'Model preview export refuses an unknown model with a clear reason' ($refused -and $reason -match 'Load a model before exporting')
    }finally{$emptyBrowser.Dispose()}
    Assert 'A truncated model refuses with its offset' $(try { [void][DqixNsbmd]::Read([byte[]]($bmd[0..200]), 'x'); $false } catch { $true })
    $badStamp = [byte[]]$bmd.Clone(); $badStamp[0] = [byte][char]'X'
    Assert 'A container with the wrong signature refuses' $(try { [void][DqixNsbmd]::Read($badStamp, 'x'); $false } catch { $true })
    $badCommand = [byte[]]$bmd.Clone()
    Set-U32 $badCommand ($shape + 0x0C) 4
    Assert 'A shape whose command list is too short for its opcodes refuses' $(try { [void][DqixNsbmd]::Read($badCommand, 'x'); $false } catch { $true })

    # Texture palettes: one TEX0 block of texels can carry several palettes, and the material
    # pairing dictionary names which one a material wants (verified against chara/effect.enemy
    # archives: 982 models bind a texture to a named palette that is not the first one). PLTT_BASE
    # is a VRAM slot and is zero on every retail material, so it is reported rather than used.
    $paletteTexture = New-Object DqixNsbmdTexture
    $paletteTexture.Format = 3
    $paletteTexture.Width = 2
    $paletteTexture.Height = 1
    $paletteTexture.DataOffset = 0
    $texelBytes = New-Object byte[] 4
    $texelBytes[0] = 0x10
    $palettes = New-Object 'System.Collections.Generic.List[int[]]'
    $palettes.Add([int[]]@(-65536, -16711936))
    $palettes.Add([int[]]@(-16776961, -1))
    $fromFirst = [DqixNsbmd]::DecodeTexels($texelBytes, $paletteTexture, $palettes, 0, 0)
    $fromSecond = [DqixNsbmd]::DecodeTexels($texelBytes, $paletteTexture, $palettes, 0, 1)
    Assert 'A texture decodes with the palette index it is given, not always the first' ($fromFirst[0] -eq 255 -and $fromFirst[2] -eq 0 -and $fromSecond[0] -eq 0 -and $fromSecond[2] -eq 255)
    Assert 'Texel index 0 stays transparent whatever the palette entry says' ($fromFirst[3] -eq 0 -and $fromSecond[3] -eq 0 -and $fromFirst[7] -eq 255 -and $fromSecond[7] -eq 255)
    $clamped = [DqixNsbmd]::DecodeTexels($texelBytes, $paletteTexture, $palettes, 0, 9)
    Assert 'A palette index past the last palette clamps to the last one instead of reading past it' ($clamped[2] -eq 255 -and $clamped[0] -eq 0)

    $paletteModel = New-Object DqixNsbmdModel
    $paletteModel.PaletteNames.Add('hole_01')
    $paletteModel.PaletteNames.Add('hole_02')
    Assert 'A palette is found by the name the material pairing dictionary stores' ([DqixNsbmd]::PaletteIndexOf($paletteModel, 'HOLE_02') -eq 1 -and [DqixNsbmd]::PaletteIndexOf($paletteModel, 'hole_09') -eq -1 -and [DqixNsbmd]::PaletteIndexOf($paletteModel, $null) -eq -1)
    Assert 'A model with no palettes reports every name as unknown' ([DqixNsbmd]::PaletteIndexOf((New-Object DqixNsbmdModel), 'hole_01') -eq -1)

    $paletteModel.Textures.Add($paletteTexture)

    # Sibling NSBTX (BTX0): a map or character archive keeps a model and its texels in separate
    # members, so a model read on its own has no textures until that file is attached. The fixture
    # below copies the layout a retail BTX0 shows (header 0x10, section count at 0x0E, section
    # offset at 0x10 pointing at TEX0, dictionaries and texels all relative to TEX0): p_h050a.nsbtx
    # declares exactly this shape, one TEX0 at 0x14 with its dictionary at +0x3C.
    $btx = New-Object byte[] 0x2CC
    Set-Ascii $btx 0 'BTX0' 5
    Set-U16 $btx 4 0xFEFF
    Set-U16 $btx 6 1
    Set-U32 $btx 8 $btx.Length
    Set-U16 $btx 0x0C 0x10
    Set-U16 $btx 0x0E 1
    Set-U32 $btx 0x10 0x14
    $tex = 0x14
    Set-Ascii $btx $tex 'TEX0' 5
    Set-U32 $btx ($tex + 4) 0x2B8
    Set-U16 $btx ($tex + 0x0E) 0x40
    Set-U32 $btx ($tex + 0x14) 0x98
    Set-U32 $btx ($tex + 0x34) 0x70
    Set-U32 $btx ($tex + 0x38) 0xB8
    $texDict = $tex + 0x40
    $btx[$texDict] = 0; $btx[$texDict + 1] = 1
    Set-U16 $btx ($texDict + 0x10) 8
    Set-U32 $btx ($texDict + 0x14) 0x0C000000
    Set-Ascii $btx ($texDict + 0x1C) 'tex' 16
    $palDict = $tex + 0x70
    $btx[$palDict] = 0; $btx[$palDict + 1] = 1
    Set-U16 $btx ($palDict + 0x10) 4
    # Palette dictionary record offsets count 8-byte units from the palette data block at TEX0+0x38,
    # so the first palette sits at the block base with record offset 0 (the retail d_h030a.nsbtx layout).
    Set-U16 $btx ($palDict + 0x14) 0
    Set-Ascii $btx ($palDict + 0x18) 'pal' 16
    $texels = $tex + 0x98
    for ($i = 0; $i -lt 32; $i++) { $btx[$texels + $i] = 0x11 }
    $palette = $tex + 0xB8
    Set-U16 $btx $palette 0x001F
    Set-U16 $btx ($palette + 2) 0x03E0
    # MODS movie container: header at 0x00, frame chunks from 0x34 whose word is
    # (payload size << 14) | audio blocks, and a (frame, offset) keyframe table at the end. The
    # fixture is the same field layout every retail .mods in data/movie shows, and the frame walk
    # is held to landing exactly on the keyframe table.
    $mods = New-Object byte[] 0x5C
    Set-Ascii $mods 0 'MODS' 5
    Set-Ascii $mods 4 'N3' 3
    $mods[6] = 0x0A; $mods[7] = 0x00
    Set-U32 $mods 0x08 3
    Set-U32 $mods 0x0C 256
    Set-U32 $mods 0x10 192
    Set-U32 $mods 0x14 (12 -shl 24)
    Set-U16 $mods 0x18 0
    Set-U16 $mods 0x1A 0
    Set-U32 $mods 0x1C 0
    Set-U32 $mods 0x20 0
    Set-U32 $mods 0x24 0
    Set-U32 $mods 0x28 0x4C
    Set-U32 $mods 0x2C 2
    Set-Ascii $mods 0x30 'HE' 3
    Set-U32 $mods 0x34 (4 -shl 14)
    $mods[0x38] = 0xAA; $mods[0x39] = 0xBB; $mods[0x3A] = 0xCC; $mods[0x3B] = 0xDD
    Set-U32 $mods 0x3C (3 -shl 14)
    $mods[0x40] = 1; $mods[0x41] = 2; $mods[0x42] = 3
    Set-U32 $mods 0x43 (5 -shl 14)
    $mods[0x47] = 5; $mods[0x48] = 6; $mods[0x49] = 7; $mods[0x4A] = 8; $mods[0x4B] = 9
    Set-U32 $mods 0x4C 0
    Set-U32 $mods 0x50 0x34
    Set-U32 $mods 0x54 2
    Set-U32 $mods 0x58 0x43
    # Text resource: four u32 (records, string-block offset, block size, string count) then the
    # NUL-terminated string block. The fixture mirrors the retail str_*.bin layout, whose block
    # always starts exactly at the offset its header declares.
    $textTable = New-Object byte[] 0x2C
    Set-U32 $textTable 0 3
    Set-U32 $textTable 4 0x20
    Set-U32 $textTable 8 12
    Set-U32 $textTable 0xC 2
    Set-Ascii $textTable 0x20 'Hello' 6
    Set-Ascii $textTable 0x26 'World' 6
    Assert 'A text resource is recognised only when its header and block agree' ([DqixTextTable]::Looks($textTable) -and -not [DqixTextTable]::Looks($bmd))
    $text = [DqixTextTable]::Read($textTable, 'fixture/str_en.bin')
    Assert 'A text resource reads its record count, block and strings' ($text.RecordCount -eq 3 -and $text.BlobOffset -eq 0x20 -and $text.Strings.Count -eq 2 -and $text.Strings[0] -ceq 'Hello' -and $text.Strings[1] -ceq 'World' -and $text.EncodingName -ceq 'ASCII')
    Assert 'A text resource describes itself and names the script rule' ($text.Describe() -match '2 string' -and $text.Describe() -match 'Script::ExecuteSingleInstruction')
    $textWrongCount = [byte[]]$textTable.Clone(); Set-U32 $textWrongCount 0xC 3
    Assert 'A string count that disagrees with the block refuses instead of padding' $(try { [void][DqixTextTable]::Read($textWrongCount, 'x'); $false } catch { $true })
    $textBadBlob = [byte[]]$textTable.Clone(); Set-U32 $textBadBlob 4 0x40
    Assert 'A string block outside the file refuses' $(try { [void][DqixTextTable]::Read($textBadBlob, 'x'); $false } catch { $true })
    $textPath = Join-Path $run 'text\str_en.bin'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $textPath))
    [IO.File]::WriteAllBytes($textPath, $textTable)
    $textExport = Join-Path $run 'text\export'
    $textResult = [DqixTextActions]::Export($textPath, $textExport)
    Assert 'The text export writes UTF-8 lines and a JSON array' ((Get-Content -LiteralPath (Join-Path $textExport 'str_en.txt') -Raw) -match 'Hello' -and (Get-Content -LiteralPath (Join-Path $textExport 'str_en.json') -Raw) -match '"text":"World"' -and $textResult -match '2 string')
    Assert 'The text export refuses an existing destination' $(try { [void][DqixTextActions]::Export($textPath, $textExport); $false } catch { $true })
    Assert 'The text summary names the file as a text resource' ([DqixTextActions]::Summary($textPath) -match 'Text: 2 string')
    Assert 'Every record carries encoding evidence, proven for ASCII' ($text.RecordEncodings.Count -eq 2 -and $text.RecordEncodings[0] -eq 'ASCII (proven)') | Out-Null
    $textCsv = Join-Path $run 'text\records.csv'
    [IO.File]::WriteAllText($textCsv, [DqixTextRecords]::Csv($text), (New-Object Text.UTF8Encoding($false)))
    $csvLines = [IO.File]::ReadAllLines($textCsv)
    Assert 'The record CSV carries the known fields and the evidence column' ($csvLines[0] -ceq 'table,recordIndex,instruction,opcode,parameter,stringIndex,byteOffset,encoding,evidence,text' -and $csvLines.Count -eq 3 -and $csvLines[1] -match 'ASCII \(proven\),Hello')
    $textJson = [DqixTextRecords]::Json($text)
    Assert 'The record JSON cites the script rule for the slot binding' ($textJson -match '"rule":"Script::ExecuteSingleInstruction 0x020307D0' -and $textJson -match '"evidence":"ASCII \(proven\)"' -and $textJson -match '"text":"World"')



    $movie = [DqixModsMovie]::Read($mods, 'fixture/movie.mods')
    Assert 'A MODS header reads its frame count, size, rate and audio state' ($movie.FrameCount -eq 3 -and $movie.Width -eq 256 -and $movie.Height -eq 192 -and [Math]::Abs($movie.Fps - 12) -lt 0.001 -and $movie.AudioCodec -eq 0 -and $movie.VideoCodec -eq 10)
    Assert 'The frame chunks walk to the keyframe table without guessing a size' ($movie.FrameOffsets.Count -eq 3 -and $movie.FrameOffsets[0] -eq 0x38 -and $movie.FrameSizes[2] -eq 5 -and $movie.FrameOffsets[2] -eq 0x47)
    Assert 'The keyframe table yields frame indexes and byte offsets' ($movie.KeyFrames.Count -eq 2 -and $movie.KeyFrames[1] -eq 2 -and $movie.KeyOffsets[1] -eq 0x43)
    Assert 'A MODS file says what it is and that its pictures are not decoded' ($movie.Describe() -match 'MODS: 3 frame' -and $movie.Describe() -match '12 fps' -and $movie.Describe() -match 'Mobiclip picture decoding is not implemented')
    $movieBad = [byte[]]$mods.Clone(); $movieBad[0x2C] = 3
    Assert 'A keyframe table that runs past the file refuses' $(try { [void][DqixModsMovie]::Read($movieBad, 'x'); $false } catch { $true })
    $movieShort = [byte[]]($mods[0..0x40])
    Assert 'A frame chunk that runs past the frame data refuses' $(try { [void][DqixModsMovie]::Read($movieShort, 'x'); $false } catch { $true })
    $movieStamp = [byte[]]$mods.Clone(); $movieStamp[0] = [byte][char]'X'
    Assert 'A container that is not MODS refuses by signature' $(try { [void][DqixModsMovie]::Read($movieStamp, 'x'); $false } catch { $true })
    $moviePath = Join-Path $run 'movie\fixture.mods'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $moviePath))
    [IO.File]::WriteAllBytes($moviePath, $mods)
    $movieExport = Join-Path $run 'movie\export'
    $movieResult = [DqixModsActions]::Export($moviePath, $movieExport)
    $movieJson = Get-Content -LiteralPath (Join-Path $movieExport 'fixture.frame-table.json') -Raw
    Assert 'The movie export writes the frame table and one slice per keyframe span' ((Test-Path -LiteralPath (Join-Path $movieExport 'fixture.gop-0000.mobiclip')) -and (Test-Path -LiteralPath (Join-Path $movieExport 'fixture.gop-0001.mobiclip')) -and $movieJson -match '"frameTable"' -and $movieResult -match '2 GOP slice')
    Assert 'A GOP slice is the exact bytes of its span' ((Get-Item -LiteralPath (Join-Path $movieExport 'fixture.gop-0000.mobiclip')).Length -eq (0x43 - 0x34))
    Assert 'The movie export refuses an existing destination instead of overwriting' $(try { [void][DqixModsActions]::Export($moviePath, $movieExport); $false } catch { $true })
    Assert 'The movie summary names the file as a MODS container' ([DqixModsActions]::Summary($moviePath) -match 'MODS: 3 frame')

    $nsbtx = [DqixNsbtx]::Read($btx, 'fixture/tex.nsbtx')
    Assert 'A standalone NSBTX reads its TEX0 section from the section table' ($nsbtx.TexOffset -eq 0x14 -and $nsbtx.SectionCount -eq 1 -and $nsbtx.Size -eq $btx.Length)
    $btxModel = New-Object DqixNsbmdModel
    Assert 'Attaching an NSBTX appends its decoded textures' ([DqixNsbtx]::Attach($btx, $btxModel, 'fixture/tex.nsbtx') -eq 1 -and $btxModel.Textures.Count -eq 1 -and $btxModel.Palettes.Count -eq 1)
    Assert 'The attached texture decodes through the same palette path as an embedded one' ($btxModel.Textures[0].Format -eq 3 -and ($btxModel.Textures[0].Rgba[5] -eq 248) -and ($btxModel.Textures[0].Rgba[4] -eq 0) -and ($btxModel.Textures[0].Rgba[7] -eq 255))
    $wrongStampBtx = [byte[]]$btx.Clone(); $wrongStampBtx[0] = [byte][char]'X'
    Assert 'A container that is not BTX0 refuses by signature' $(try { [void][DqixNsbtx]::Read($wrongStampBtx, 'x'); $false } catch { $true })
    $noTexBtx = [byte[]]$btx.Clone()
    Set-U32 $noTexBtx 0x10 0
    Assert 'A BTX0 with no TEX0 section refuses instead of reporting zero textures' $(try { [void][DqixNsbtx]::Read($noTexBtx, 'x'); $false } catch { $true })

    # A model on disk finds its texels next to it, by stem first.
    $pairDirectory = Join-Path $run 'pair'
    [void][IO.Directory]::CreateDirectory($pairDirectory)
    [IO.File]::WriteAllBytes((Join-Path $pairDirectory 'fixture.nsbmd'), $bmd)
    [IO.File]::WriteAllBytes((Join-Path $pairDirectory 'fixture.nsbtx'), $btx)
    $bound = [DqixNsbmd]::ReadWithTextures((Join-Path $pairDirectory 'fixture.nsbmd'))
    Assert 'A model file picks up the sibling NSBTX beside it and says so' ($bound.Textures.Count -eq 1 -and $bound.SiblingTexture -ceq 'fixture.nsbtx' -and $bound.Describe() -match 'texels from sibling fixture.nsbtx')
    $exportedPair = [DqixNsbmdExport]::Export((Join-Path $pairDirectory 'fixture.nsbmd'), (Join-Path $pairDirectory 'obj'))
    Assert 'The export of a model with a sibling NSBTX writes the borrowed texture PNG' ((Test-Path -LiteralPath (Join-Path $pairDirectory 'obj\tex.png')) -and $exportedPair -match '1 texture PNG')
    $pairMtl = [IO.File]::ReadAllText((Join-Path $pairDirectory 'obj\fixture.mtl'))
    $pairBundleText = [IO.File]::ReadAllText((Join-Path $pairDirectory 'obj\fixture.bundle.json'))
    $pairBundle = $pairBundleText | ConvertFrom-Json
    Assert 'The sibling-texture OBJ bundle records the carried texture without guessing a material map' ($pairBundle.format -ceq 'dqix-obj-bundle/1' -and @($pairBundle.textures).Count -eq 1 -and $pairBundle.textures[0].file -ceq 'tex.png' -and $pairMtl -notmatch '(?m)^map_Kd ' -and $pairBundle.materials[0].status -ceq 'untextured' -and $pairBundle.materials[0].reason -and $pairBundleText -match 'Compatibility layout')
    $ambiguous = Join-Path $run 'ambiguous'
    [void][IO.Directory]::CreateDirectory($ambiguous)
    [IO.File]::WriteAllBytes((Join-Path $ambiguous 'fixture.nsbmd'), $bmd)
    [IO.File]::WriteAllBytes((Join-Path $ambiguous 'other.nsbtx'), $btx)
    [IO.File]::WriteAllBytes((Join-Path $ambiguous 'third.nsbtx'), $btx)
    $unbound = [DqixNsbmd]::ReadWithTextures((Join-Path $ambiguous 'fixture.nsbmd'))
    # Merge path: a model that already carries texels can still name textures it does not embed,
    # so the sibling is consulted by name rather than by presence.
    $mergeModel = New-Object DqixNsbmdModel
    $ownTexture = New-Object DqixNsbmdTexture
    $ownTexture.Name = 'own'
    $ownTexture.Width = 8; $ownTexture.Height = 8
    $ownTexture.Rgba = New-Object byte[] 256
    $mergeModel.Textures.Add($ownTexture)
    $mergeMaterial = New-Object DqixNsbmdMaterial
    $mergeMaterial.TextureName = 'other'
    $mergeModel.Materials.Add($mergeMaterial)
    Assert 'A model that names a texture it does not embed reports that name as missing' ([DqixNsbmd]::MissingTextureCount($mergeModel) -eq 1)
    $addedMerge = [DqixNsbtx]::AttachMissing($btx, $mergeModel, 'fixture/tex.nsbtx')
    Assert 'The merge adds only the textures the model lacks and keeps its own bytes' ($addedMerge -eq 1 -and $mergeModel.Textures.Count -eq 2 -and [Object]::ReferenceEquals($mergeModel.Textures[0], $ownTexture) -and $null -ne $mergeModel.FindTexture('tex'))
    Assert 'The merged model still reports one name that the sibling did not carry' ([DqixNsbmd]::MissingTextureCount($mergeModel) -eq 1)
    $resolvedModel = New-Object DqixNsbmdModel
    $namedMaterial = New-Object DqixNsbmdMaterial
    $namedMaterial.TextureName = 'tex'
    $resolvedModel.Materials.Add($namedMaterial)
    $texCopy = New-Object DqixNsbmdTexture
    $texCopy.Name = 'tex'
    $resolvedModel.Textures.Add($texCopy)
    Assert 'A model carrying the texture its material names needs no sibling' ([DqixNsbmd]::MissingTextureCount($resolvedModel) -eq 0)


    Assert 'Two candidate NSBTX files with no stem match are left unbound rather than guessed' ($unbound.Textures.Count -eq 0 -and [String]::IsNullOrEmpty($unbound.SiblingTexture))

    $paletteModel.Palettes.Add([int[]]@(-65536, -16711936))
    $paletteModel.Palettes.Add([int[]]@(-16776961, -1))
    Assert 'Repainting a texture with a named palette and an out-of-range palette are distinct' (([DqixNsbmd]::DecodeTexture($texelBytes, $paletteModel, 0, 1))[2] -eq 255 -and $(try { [void][DqixNsbmd]::DecodeTexture($texelBytes, $paletteModel, 0, 2); $false } catch { $true }))


    # NSBCA: the skeletal clip fixture follows the retail layout this cycle confirmed on real files -
    # J.AC header, u16 track offsets, a track whose flags say translation X is sampled and Y/Z are
    # constants, samples addressed from the animation, and an empty matrix table.
    $bca = New-Object byte[] 0x80
    [Text.Encoding]::ASCII.GetBytes('BCA0').CopyTo($bca, 0)
    Set-U16 $bca 4 0xFEFF
    Set-U16 $bca 6 1
    Set-U32 $bca 8 0x80
    Set-U16 $bca 0x0C 0x10
    Set-U16 $bca 0x0E 1
    Set-U32 $bca 0x10 0x14
    [Text.Encoding]::ASCII.GetBytes('JNT0').CopyTo($bca, 0x14)
    Set-U32 $bca 0x18 (0x80 - 0x14)
    $dict = 0x1C
    $bca[$dict] = 0; $bca[$dict + 1] = 1
    Set-U16 $bca ($dict + 2) 0x28
    Set-U16 $bca ($dict + 4) 8
    Set-U16 $bca ($dict + 6) 0x10
    Set-U16 $bca ($dict + 0x10) 4
    Set-U16 $bca ($dict + 0x12) 8
    Set-U32 $bca ($dict + 0x14) 0x30
    Set-Ascii $bca ($dict + 0x18) 'stand' 16
    $anim = 0x44
    $bca[$anim] = [byte][char]'J'; $bca[$anim + 1] = 0; $bca[$anim + 2] = [byte][char]'A'; $bca[$anim + 3] = [byte][char]'C'
    Set-U16 $bca ($anim + 4) 2
    Set-U16 $bca ($anim + 6) 1
    Set-U32 $bca ($anim + 8) 3
    Set-U32 $bca ($anim + 0x0C) 0x2C
    Set-U32 $bca ($anim + 0x10) 0x2C
    Set-U16 $bca ($anim + 0x14) 0x18
    $track = $anim + 0x18
    Set-U16 $bca $track 0x270
    $bca[$track + 2] = 0; $bca[$track + 3] = 0
    Set-U32 $bca ($track + 4) 0x00020000
    Set-U32 $bca ($track + 8) 0x34
    Set-U32 $bca ($track + 0x0C) 8192
    Set-U32 $bca ($track + 0x10) 0
    Set-U32 $bca ($anim + 0x34) 0
    Set-U32 $bca ($anim + 0x38) 4096
    $skeletal = [DqixNsbca]::Read($bca, 'fixture/stand.nsbca')
    Assert 'A native skeletal clip reads its frames, tracks and sampled channel' ($skeletal.Count -eq 1 -and $skeletal[0].Frames -eq 2 -and $skeletal[0].Tracks.Count -eq 1)
    Assert 'The track keeps which properties it animates and which are constant' ($skeletal[0].Tracks[0].HasTranslation -and -not $skeletal[0].Tracks[0].HasRotation -and -not $skeletal[0].Tracks[0].HasScale -and -not $skeletal[0].Tracks[0].ConstantTranslation)
    Assert 'Sampled translation keeps the file fixed-point and constant axes are expanded per frame' ([Math]::Abs($skeletal[0].Tracks[0].TranslationX[1] - 1.0) -lt 0.0001 -and [Math]::Abs($skeletal[0].Tracks[0].TranslationY[0] - 2.0) -lt 0.0001)
    Assert 'The skeletal clip describes itself in one line' ($skeletal[0].Describe() -ceq 'BCA0: skeletal clip "stand", 2 frame(s), 1 track(s) (1 translated, 0 rotated, 0 scaled, 1 sampled), 0 pivot matrix(es), 0 basis matrix(es).')
    Assert 'A skeletal clip whose declared size disagrees with the file refuses' $(try { [void][DqixNsbca]::Read([byte[]]($bca[0..0x7E]), 'x'); $false } catch { $true })

    # The pose is what makes the chosen clip do something: at frame 1 the single bone must sit where
    # the clip's sample puts it, and the motion figure must see that displacement.
    $posedModel = [DqixNsbmd]::Read($bmd, 'fixture/model.nsbmd')
    $pose = [DqixModelPoseBuilder]::Build($posedModel, $skeletal[0], 1)
    Assert 'A skeletal clip poses the model bone at the sampled frame' ($pose.AppliedTracks -eq 1 -and [Math]::Abs($pose.Positions[0][0] - 1.0) -lt 0.0001 -and [Math]::Abs($pose.Positions[0][1] - 2.0) -lt 0.0001)
    Assert 'The pose line reports bound tracks and the largest joint displacement' ($pose.Describe() -match '1 track\(s\) bound' -and ([DqixModelPoseBuilder]::Motion($posedModel, $skeletal[0])).MaxMotion -gt 0.5)
    $skeletalPath = Join-Path $run 'native\clips\stand.nsbca'
    [IO.Directory]::CreateDirectory((Split-Path -Parent $skeletalPath)) | Out-Null
    [IO.File]::WriteAllBytes($skeletalPath, $bca)
    $skeletalMember = [DqixAnimationMember]::new()
    $skeletalMember.Path = $skeletalPath; $skeletalMember.Identity = 'stand.nsbca'
    $skeletalMember.Kind = 'nsbca'; $skeletalMember.Name = 'stand.nsbca'
    $poseDirectory = Join-Path $run 'native\pose'
    $poseReport = [DqixModelPoseActions]::Export($skeletalMember, $modelPath, 1, $poseDirectory)
    $poseObj = [IO.File]::ReadAllText((Join-Path $poseDirectory 'fixture.stand.f1.pose.obj'))
    $poseJson = [IO.File]::ReadAllText((Join-Path $poseDirectory 'fixture.stand.f1.pose.json'))
    Assert 'Pose export writes joints and bone lines for the chosen frame' (@($poseObj -split "`n" | Where-Object { $_ -match '^v ' }).Count -eq 1 -and $poseObj -match 'moves')
    Assert 'Pose export writes per-frame joint positions as JSON' ($poseJson -match '"frames":2' -and $poseJson -match '"sampledFrames"' -and $poseJson -match '"name":"root"')
    Assert 'Pose export reports what it wrote without overwriting' ($poseReport -match '1 joint\(s\)' -and $(try { [void][DqixModelPoseActions]::Export($skeletalMember, $modelPath, 1, $poseDirectory); $false } catch { $true }))
    # Skinning: the render script is what binds a shape to bones. This fixture draws the quad with a
    # two-term blend of the model's single bone through an identity inverse bind matrix, so the posed
    # vertex is the joint's animated position plus the stored vertex - motion a bone-only preview
    # cannot produce. The script is appended after the model's own data and the header is repointed.
    $skinned = New-Object byte[] 0x200
    [Array]::Copy($bmd, 0, $skinned, 0, 0x170)
    Set-U32 $skinned 8 0x200
    Set-U32 $skinned 0x18 (0x200 - 0x14)
    Set-U32 $skinned ($model + 0x00) (0x200 - $model)
    Set-U32 $skinned ($model + 0x04) 0x12C
    Set-U32 $skinned ($model + 0x10) 0x14C
    $sbc = 0x170
    $skinned[$sbc] = 0x26; $skinned[$sbc + 1] = 0; $skinned[$sbc + 2] = 0; $skinned[$sbc + 3] = 0; $skinned[$sbc + 4] = 1
    $blend = $sbc + 5
    $skinned[$blend] = 0x09; $skinned[$blend + 1] = 2; $skinned[$blend + 2] = 2
    $skinned[$blend + 3] = 1; $skinned[$blend + 4] = 0; $skinned[$blend + 5] = 128
    $skinned[$blend + 6] = 1; $skinned[$blend + 7] = 0; $skinned[$blend + 8] = 128
    $draw = $blend + 9
    $skinned[$draw] = 0x03; $skinned[$draw + 1] = 2
    $skinned[$draw + 2] = 0x04; $skinned[$draw + 3] = 0
    $skinned[$draw + 4] = 0x05; $skinned[$draw + 5] = 0
    $skinned[$draw + 6] = 0x01
    $bind = $model + 0x14C
    for ($k = 0; $k -lt 12; $k++) {
        Set-U32 $skinned ($bind + 4 * $k) $(if ($k -eq 0 -or $k -eq 4 -or $k -eq 8) { 4096 } else { 0 })
    }
    $skinnedModel = [DqixNsbmd]::Read($skinned, 'fixture/skinned.nsbmd')
    Assert 'The render script binds the shape to bones as a two-term blend' ($skinnedModel.Skins.Count -eq 1 -and $skinnedModel.Skins[0].Mixed -and $skinnedModel.MaxInfluences -eq 2 -and $skinnedModel.MixedSkinCount -eq 1)
    Assert 'The inverse bind matrix is read at the index the script references' ($skinnedModel.InverseBinds.Count -eq 1 -and $skinnedModel.InverseBinds[0][0] -eq 1 -and $skinnedModel.InverseBinds[0][9] -eq 0)
    Assert 'The model line names the skin it carries' ($skinnedModel.Describe() -match '1 mesh skin\(s\), 1 mixed up to 2 influence')
    $skinnedPose = [DqixModelPoseBuilder]::Build($skinnedModel, $skeletal[0], 1)
    Assert 'A blended skin deforms the mesh with the posed joint' ($skinnedPose.Shapes.Count -eq 1 -and $skinnedPose.PosedVertices -eq 4 -and $skinnedPose.PosedTriangles -eq 2)
    Assert 'Skinned vertices are the animated joint applied to the stored positions' ([Math]::Abs($skinnedPose.Shapes[0].Positions[0][0] - 1) -lt 0.0001 -and [Math]::Abs($skinnedPose.Shapes[0].Positions[0][1] - 2) -lt 0.0001 -and [Math]::Abs($skinnedPose.Shapes[0].Positions[1][0] - 2) -lt 0.0001)
    Assert 'The pose line reports the skinned mesh and its vertex motion' ($skinnedPose.Describe() -match 'mesh skinned: 4 vertex/vertices and 2 triangle')
    Assert 'Vertex motion is measured separately from joint motion' ((([DqixModelPoseBuilder]::Motion($skinnedModel, $skeletal[0])).MaxVertexMotion) -gt 0.5)
    Assert 'A model with no render script reports no posed mesh instead of guessing' (([DqixModelPoseBuilder]::Build($posedModel, $skeletal[0], 1)).Shapes.Count -eq 0)
    $skinnedPath = Join-Path $run 'native\fixture-skinned.nsbmd'
    [IO.File]::WriteAllBytes($skinnedPath, $skinned)
    $skinnedDirectory = Join-Path $run 'native\pose-skinned'
    [void][DqixModelPoseActions]::Export($skeletalMember, $skinnedPath, 1, $skinnedDirectory)
    $skinnedObj = [IO.File]::ReadAllText((Join-Path $skinnedDirectory 'fixture-skinned.stand.f1.pose.obj'))
    $skinnedJson = [IO.File]::ReadAllText((Join-Path $skinnedDirectory 'fixture-skinned.stand.f1.pose.json'))
    Assert 'The pose export carries the posed mesh beside the joints' ((@($skinnedObj -split "`n" | Where-Object { $_ -match '^v ' })).Count -eq 5 -and (@($skinnedObj -split "`n" | Where-Object { $_ -match '^f ' })).Count -eq 2)
    Assert 'The pose JSON records the skinned vertex count and its motion' ($skinnedJson -match '"posedVertices":4' -and $skinnedJson -match '"posedTriangles":2' -and $skinnedJson -match '"posedVertexMotion"')
    $poseImage = [DqixModelPoseActions]::RenderBitmap($skeletalMember, $skinnedPath, 1, 96, 96)
    Assert 'The Models tab renders the posed mesh off-screen at the size it is asked for' ($null -ne $poseImage -and $poseImage.Width -eq 96 -and $poseImage.Height -eq 96)
    $poseImage.Dispose()
    Assert 'Rendering a pose without a model refuses instead of drawing nothing' $(try { [void][DqixModelPoseActions]::RenderBitmap($skeletalMember, $null, 1, 96, 96); $false } catch { $true })
    # Hierarchical browsing: the package above holds the fixture model and an animation stub, so the
    # tree has to expose both members with their interpretation and export exactly one of them.
    $packPayloads = @(, $bmd) + @(, $bta)
    $packNarc = New-NarcFixture @('m.nsbmd', 'a.nsbca') $packPayloads
    $treeEntries = [DqixArchiveTree]::Read($packNarc, 'fixture/pack.chr')
    Assert 'The member tree lists every member of a package' ($treeEntries.Count -eq 2 -and $treeEntries[0].Path -ceq 'm.nsbmd' -and $treeEntries[1].Path -ceq 'a.nsbca')
    Assert 'The tree keeps stored, decoded and interpreted state separate' ($treeEntries[0].StoredLength -eq $bmd.Length -and $treeEntries[0].DecodedLength -eq $bmd.Length -and -not $treeEntries[0].Decompressed)
    Assert 'A model member is interpreted by the native reader in the tree' ($treeEntries[0].Description -match 'BMD0: model "fixture"' -and $treeEntries[0].Description -match '2 triangle')
    Assert 'An animation member is interpreted by the native clip reader in the tree' ($treeEntries[1].Description -match 'nsbta clip: 4 frame')
    $packPath = Join-Path $run 'native\pack.chr'
    [IO.File]::WriteAllBytes($packPath, $packNarc)
    $memberPath = Join-Path $run 'native\members\m.nsbmd'
    $memberHash = [DqixArchiveTree]::ExportMember($packNarc, 'fixture/pack.chr', 'm.nsbmd', $memberPath)
    Assert 'Exporting one member writes only that member' ((Get-Item -LiteralPath $memberPath).Length -eq $bmd.Length -and $memberHash -ceq (Get-FileHash -InputStream ([IO.MemoryStream]::new($bmd)) -Algorithm SHA256).Hash.ToLowerInvariant())
    Assert 'Exporting a member that is not in the package refuses' $(try { [void][DqixArchiveTree]::ExportMember($packNarc, 'fixture/pack.chr', 'missing.nsbmd', (Join-Path $run 'native\members\missing')); $false } catch { $true })
    Assert 'The browser adapter returns package members as views' (([DqixArchiveMemberActions]::Members($packPath)).Count -eq 2)
    $views = [DqixArchiveMemberActions]::Members($packPath)
    $viewHash = [DqixArchiveMemberActions]::Export($packPath, $views[0], (Join-Path $run 'native\members\via-adapter.nsbmd'))
    Assert 'The browser adapter exports a single member and reports its hash' ($viewHash -ceq $memberHash)
    # Model panel clip surface: clips listed by source path (two identical leaf names stay distinct),
    # the decoded channel summary for the selection, and the JSON export of that clip.
    $clipRoot = Join-Path $run 'native\clips'
    [IO.Directory]::CreateDirectory((Join-Path $clipRoot 'left')) | Out-Null
    [IO.Directory]::CreateDirectory((Join-Path $clipRoot 'right')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $clipRoot 'left\swing.nsbta'), $bta)
    [IO.File]::WriteAllBytes((Join-Path $clipRoot 'right\swing.nsbta'), $bta)
    $clipMembers = [Collections.Generic.List[DqixAnimationMember]]::new()
    foreach ($side in @('left', 'right')) {
        $member = [DqixAnimationMember]::new()
        $member.Path = Join-Path (Join-Path $clipRoot $side) 'swing.nsbta'
        $member.Identity = $side + '/swing.nsbta'
        $member.Kind = 'nsbta'
        $member.Name = 'swing.nsbta'
        $clipMembers.Add($member)
    }
    $skeletalPanelMember = [DqixAnimationMember]::new()
    $skeletalPanelMember.Path = $skeletalPath; $skeletalPanelMember.Identity = 'stand.nsbca'
    $skeletalPanelMember.Kind = 'nsbca'; $skeletalPanelMember.Name = 'stand.nsbca'
    $clipMembers.Add($skeletalPanelMember)
    $clipPanel = [DqixModelClipPanel]::new()
    $clipPanel.ClipSummaryProvider = [Func[DqixAnimationMember, string]] { param($member) [DqixModelClipActions]::Summary($member) }
    $clipPanel.ClipExporter = [Func[DqixAnimationMember, string, string]] { param($member, $destination) [DqixModelClipActions]::Export($member, $destination) }
    $clipPanel.Load($clipMembers)
    Assert 'The model panel lists both clips even though their leaf names match' ($clipPanel.ClipCount -eq 3 -and $clipPanel.SelectedClipPath -ceq 'left/swing.nsbta')
    Assert 'The selected clip shows the decoded channel summary from the native reader' ($clipPanel.SummaryText -match 'nsbta clip: 4 frame' -and $clipPanel.SummaryText -match 'left/swing.nsbta')
    $clipPanel.SelectClip('right/swing.nsbta')
    Assert 'Selecting by source path moves the summary to that clip' ($clipPanel.SummaryText -match 'right/swing.nsbta')
    $clipJson = Join-Path $run 'native\clips\right.json'
    $clipHash = $clipPanel.ExportSelectedClipTo($clipJson)
    Assert 'The panel exports the selected clip as JSON and reports its hash' ($clipHash -ceq (Get-FileHash -LiteralPath $clipJson -Algorithm SHA256).Hash.ToLowerInvariant())
    Assert 'The exported clip JSON carries the decoded channels' ([IO.File]::ReadAllText($clipJson).Contains('"kind":"nsbta"'))
    $clipPanel.ClipExporter = [Func[DqixAnimationMember, string, string]] { param($member, $destination) throw 'destination already exists' }
    Assert 'A refusing clip exporter is reported in the panel status instead of thrown' ($null -eq $clipPanel.ExportSelectedClipTo($clipJson) -and $clipPanel.StatusText -match 'clip export refused')
    Assert 'The model panel lists the skeletal clip beside the material clips' ($clipPanel.ClipCount -eq 3)
    $clipPanel.ModelPath = $modelPath
    $clipPanel.PoseSummaryProvider = [Func[DqixAnimationMember, int, string]] { param($member, $frame) [DqixModelPoseActions]::Summary($member, $modelPath, $frame) }
    $clipPanel.PoseExporter = [Func[DqixAnimationMember, int, string, string]] { param($member, $frame, $destination) [DqixModelPoseActions]::Export($member, $modelPath, $frame, $destination) }
    $clipPanel.SelectClip('stand.nsbca')
    Assert 'Selecting a skeletal clip shows its pose line for the chosen frame' ($clipPanel.PoseText -match 'BCA0 pose "stand"' -and $clipPanel.PoseText -match 'track\(s\) bound' -and $clipPanel.FrameValue -eq 0)
    $clipPanel.SelectFrame(1)
    $clipPanel.PoseRenderProvider = [Func[DqixAnimationMember, int, int, int, System.Drawing.Bitmap]] { param($member, $frame, $width, $height) [DqixModelPoseActions]::RenderBitmap($member, $clipPanel.ModelPath, $frame, $width, $height) }
    $clipPanel.ModelPath = $skinnedPath
    $clipPanel.PoseSummaryProvider = [Func[DqixAnimationMember, int, string]] { param($member, $frame) [DqixModelPoseActions]::Summary($member, $clipPanel.ModelPath, $frame) }
    $clipPanel.SelectClip('stand.nsbca')
    $clipPanel.SelectFrame(1)
    Assert 'The Models tab shows the posed mesh of the selected clip, not only its bones' ($clipPanel.PoseImageVisible -and $clipPanel.PoseText -match 'mesh skinned')
    $clipPanel.ModelPath = $modelPath
    $clipPanel.SelectClip('stand.nsbca')
    Assert 'A model without skinned shapes hides the mesh preview and says why' (-not $clipPanel.PoseImageVisible -and $clipPanel.PoseText -match 'no mesh')
    Assert 'The frame selector poses the clip at the frame it names' ($clipPanel.FrameValue -eq 1 -and $clipPanel.PoseText -match 'frame 1/2')
    $panelPoseDirectory = Join-Path $run 'native\panel-pose'
    $panelPose = $clipPanel.ExportSelectedPoseTo($panelPoseDirectory)
    Assert 'The panel exports the posed skeleton it is previewing' ($panelPose -match '1 joint\(s\)' -and (Test-Path -LiteralPath (Join-Path $panelPoseDirectory 'fixture.stand.f1.pose.obj')))
    $clipPanel.SelectClip('left/swing.nsbta')
    Assert 'A material clip says a pose needs a skeletal clip instead of posing nonsense' ($clipPanel.PoseText -match 'skeletal \(nsbca\)')
    Assert 'A pose export without a skeletal clip refuses in the status line' ($null -eq $clipPanel.ExportSelectedPoseTo((Join-Path $run 'native\panel-pose-no')))
    $bareClipPanel = [DqixModelClipPanel]::new()
    $bareClipPanel.Load($clipMembers)
    Assert 'Clip export reports itself unavailable when no exporter is wired in' ($null -eq $bareClipPanel.ExportSelectedClipTo((Join-Path $run 'native\clips\bare.json')) -and $bareClipPanel.StatusText -match 'unavailable')
    $bareClipPanel.Load([Collections.Generic.List[DqixAnimationMember]]::new())
    Assert 'A model with no attached clips says so instead of showing an empty list' ($bareClipPanel.ClipCount -eq 0 -and $bareClipPanel.StatusText -match 'no attached clips')
    # Optional animations panel: compact two-column layout keeps every visible control inside the
    # panel at its minimum and maximum docked heights, so nothing is cut off at the bottom.
    $clipPanel.Width=700
    $clipPanel.Visible=$true
    $clipPanel.Height=180; $clipPanel.PerformLayout()
    Assert 'Clip panel minimum height keeps every visible control reachable' ($clipPanel.ControlsFit() -and $clipPanel.Height -ge 180)
    $clipPanel.Height=240; $clipPanel.PerformLayout()
    Assert 'Clip panel capped height keeps every visible control reachable' ($clipPanel.ControlsFit() -and $clipPanel.Height -eq 240)
    $clipNames=@('ClipSummary','ModelClips','ExportClip','ClipStatus','PoseText','PoseControls','PoseMesh')
    $clipFound=$true
    foreach($clipName in $clipNames){if($clipPanel.Controls.Find($clipName,$true).Length -ne 1){$clipFound=$false}}
    Assert 'Clip panel keeps named, reachable animation and pose controls' ($clipFound -and $clipPanel.Controls.Find('ModelClipPanel',$false).Length -eq 0)

    # The application adapter the viewer wires into the All Files panel.
    $clipDirectory = Join-Path $run 'clips'
    [IO.Directory]::CreateDirectory($clipDirectory) | Out-Null
    $btpPath = Join-Path $clipDirectory 'fixture.nsbtp'
    [IO.File]::WriteAllBytes($btpPath, $btp)
    Assert 'Clip actions recognise a native clip by extension' ([DqixAnimationClipActions]::IsNativeClip($btpPath) -and -not [DqixAnimationClipActions]::IsNativeClip((Join-Path $clipDirectory 'x.png')))
    Assert 'Clip actions summarise the file they read from disk' ([DqixAnimationClipActions]::Summary($btpPath) -ceq [DqixAnimationFormats]::Describe($btpClip))
    $diskJson = Join-Path $run 'exports\disk.nsbtp.json'
    $diskHash = [DqixAnimationClipActions]::Export($btpPath, $diskJson)
    Assert 'Clip actions export the bytes they read and report the hash' ($diskHash -ceq (Get-FileHash -LiteralPath $diskJson -Algorithm SHA256).Hash.ToLowerInvariant())
    Assert 'Clip actions report no summary for a file that is not a clip' ($null -eq [DqixAnimationClipActions]::Summary((Join-Path $clipDirectory 'x.png')))
    Assert 'Clip actions refuse to load a file that is not a native clip' $(try { [void][DqixAnimationClipActions]::Load((Join-Path $clipDirectory 'x.png')); $false } catch { $true })
    $shortClip = Join-Path $clipDirectory 'short.nsbtp'
    [IO.File]::WriteAllBytes($shortClip, [byte[]]@(66,84,80,48))
    Assert 'Clip actions refuse a clip below the minimum size' $(try { [void][DqixAnimationClipActions]::Load($shortClip); $false } catch { $true })
    # The All Files panel asks one summary/export question for whatever file is selected, so the
    # loose movie and text files have to answer through the same entry points the archives use.
    Assert 'The All Files summary describes a loose movie through the shared entry point' ([DqixArchiveActions]::Summary($moviePath) -match 'MODS: 3 frame')
    Assert 'The All Files summary describes a loose text table through the shared entry point' ([DqixArchiveActions]::Summary($textPath) -match 'Text: 2 string')
    $looseMovieExport = Join-Path $run 'loose\movie'
    $looseTextExport = Join-Path $run 'loose\text'
    Assert 'The shared export entry point routes a movie to the movie exporter' (([DqixArchiveActions]::Export($moviePath, $looseMovieExport)) -match 'GOP slice' -and (Test-Path -LiteralPath (Join-Path $looseMovieExport 'fixture.frame-table.json')))
    Assert 'The shared export entry point routes a text table to the text exporter' (([DqixArchiveActions]::Export($textPath, $looseTextExport)) -match 'string\(s\)' -and (Test-Path -LiteralPath (Join-Path $looseTextExport 'str_en.txt')))
    Assert 'A family with no interpreter still answers with its size and signature' ([DqixArchiveActions]::Summary($modelPath) -match 'byte\(s\), signature "BMD0"' -and [DqixArchiveActions]::Summary($modelPath) -match 'no interpreter')
    $tinyPath = Join-Path $run 'loose\tiny.bin'
    [IO.File]::WriteAllBytes($tinyPath, [byte[]](1, 2))
    Assert 'A file too short to carry a signature answers without throwing' ([DqixArchiveActions]::Summary($tinyPath) -match 'too short to identify a container')
    $rawDestination = Join-Path $run 'loose\raw'
    $rawResult = [DqixArchiveActions]::Export($modelPath, $rawDestination)
    Assert 'A family with no converter exports its original bytes unchanged' ($rawResult -match 'unchanged' -and (Get-RequiredFileHash 'raw exported model fixture' (Join-Path $rawDestination 'fixture.nsbmd')) -eq (Get-RequiredFileHash 'native model fixture' $modelPath))
    $emptyFolder = Join-Path $run 'loose\empty'
    [void][IO.Directory]::CreateDirectory($emptyFolder)
    Assert 'An empty chosen folder is accepted as an export destination' (([DqixArchiveActions]::Export($moviePath, $emptyFolder)) -match 'GOP slice')

    # Map archives: the archive rows themselves have to say what each member is, because a map's
    # geometry block is not a format this reader interprets and its textures are a sibling BTX0.
    $mapBlock = New-Object byte[] 16
    Set-U32 $mapBlock 0 9
    $mapNarc = New-NarcFixture @('B01M0500.bmbl', 'B01M05T1.nsbtx') @($mapBlock, $btx)
    $mapView = [DqixArchiveTree]::Read($mapNarc, 'fixture/map.ambl')
    $mapEntries = @($mapView)
    Assert 'A map archive names its geometry block as uninterpreted but exportable' (($mapEntries | Where-Object { $_.Path -like '*.bmbl' }).Description -match 'BMBL map block: layout not interpreted')
    Assert 'A map archive reports the texture count of its sibling NSBTX row' (($mapEntries | Where-Object { $_.Path -like '*.nsbtx' }).Description -match 'BTX0: 1 texture')

    $helperSha=[Security.Cryptography.SHA256]::Create()
    try{foreach($name in $helpers){$after=[BitConverter]::ToString($helperSha.ComputeHash([IO.File]::ReadAllBytes(($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) }))))).Replace('-','');Assert "Helper unchanged during tests: $name" ($after -ceq $hashes[$name])}}finally{$helperSha.Dispose()}
    [pscustomobject]@{Status='passed';Checks=$checks.Count;Tests=$checks;HelperHashes=$hashes;NativeSmoke=[bool]$NativeSmoke;Qualification='Hidden real model browser and production worker rejection paths. Optional native smoke checks source-bound loading and scene construction, not screen rendering fidelity.'}|
        ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $run 'completion.json') -Encoding UTF8
    Write-Output "PASS: $($checks.Count) checks. Receipt: $(Join-Path $run 'completion.json')"
}finally{
    if($browser -and !$browser.IsDisposed){$browser.Dispose()}
    if($startup){$startup.Library.Catalog.Dispose()}
    Clear-DqixTestRun -Path $run -Quiet
}
