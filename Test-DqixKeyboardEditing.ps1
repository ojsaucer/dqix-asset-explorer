<#
.SYNOPSIS
Exercises Ctrl+Backspace text editing and the Ctrl+1..6 navigation error boundary.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 -STA process. Uses a tiny generated PNG fixture and
an owned window; no checkpoint, ROM, font package, symbol package or user project is read
or changed. Key messages carry the focused control's real window handle, so the test enters
the same form ProcessCmdKey route the message loop uses. No OS-wide keys are sent.
The Ctrl+5 check asserts that an optional-category failure cannot escape the message loop;
it does not assert that a font package is available.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run this test with Windows PowerShell -STA.'}
if(!$TestRoot){$TestRoot=Join-Path $env:LOCALAPPDATA ('Temp\opencode\kd-'+[Guid]::NewGuid().ToString('N').Substring(0,6))}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$paths=@('DqixMovieTools.cs','DqixMobiclip.cs','DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs',
    'DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs','DqixTextureEvidence.cs',
    'DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs',
    'DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs',
    'DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$paths += @('DqixAllFilesBrowser.cs','DqixWork.cs')
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$paths += @('DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs','DqixDiagnostics.cs','DqixDecompReference.cs','DqixMonsterRelationshipProvider.cs','DqixPreparationCache.cs','DqixPreparationFiles.cs','DqixAudioInventory.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs','DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs','DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs','DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs','DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs','DqixAudioBrowser.cs','DqixResearchWindow.cs')
$refs=@('System.Drawing','System.Windows.Forms','System.Core',
    'System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $framework 'WPF\WindowsBase.dll'),(Join-Path $framework 'WPF\PresentationCore.dll'),
    (Join-Path $framework 'WPF\PresentationFramework.dll'),(Join-Path $framework 'WPF\WindowsFormsIntegration.dll'),
    [Management.Automation.PSObject].Assembly.Location)
$cacheDirectory=$env:DQIX_COMPILE_CACHE
if(![String]::IsNullOrWhiteSpace($cacheDirectory)){
    $fingerprint=(@($paths|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash}) -join ':')
    $sha=[Security.Cryptography.SHA256]::Create()
    $key=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($fingerprint+"`n"+($refs -join "`n"))))).Replace('-','').ToLowerInvariant()
    $sha.Dispose()
    [void][IO.Directory]::CreateDirectory($cacheDirectory)
    $dll=Join-Path $cacheDirectory ('dqix-paths-'+$key+'.dll')
    if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
        $mutex=New-Object Threading.Mutex($false, ('Local\DqixCompilePaths_'+$key.Substring(0,24)))
        $owned=$false
        try{
            try{$owned=$mutex.WaitOne(180000)}catch [Threading.AbandonedMutexException]{$owned=$true}
            if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
                $tempDll=Join-Path $cacheDirectory ('dqix-paths-'+$key+'.'+$PID+'.'+[guid]::NewGuid().ToString('N')+'.tmp.dll')
                try{
                    Add-Type -Path $paths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -ErrorAction Stop
                    [IO.File]::Move($tempDll,$dll)
                }finally{
                    if(Test-Path -LiteralPath $tempDll){Remove-Item -LiteralPath $tempDll -Force -ErrorAction SilentlyContinue}
                }
            }
        }finally{
            if($owned){try{$mutex.ReleaseMutex()}catch{}}
            $mutex.Dispose()
        }
    }
    foreach($ref in $refs){ if(![IO.Path]::IsPathRooted($ref)){ Add-Type -AssemblyName $ref -ErrorAction SilentlyContinue } }
    Add-Type -Path $dll -ErrorAction Stop
}else{
    Add-Type -Path $paths -ReferencedAssemblies $refs
}
$run=Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\fixture")
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
function Pump([scriptblock]$Ready){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{[Windows.Forms.Application]::DoEvents();if(& $Ready){return};if($clock.Elapsed.TotalSeconds -gt 20){throw 'Owned UI readiness timed out.'};Start-Sleep -Milliseconds 15}while($true)
}
function Control([string]$Name){return $viewer.Controls.Find($Name,$true)[0]}
function Field($Object,[string]$Name){return ,$Object.GetType().GetField($Name,[Reflection.BindingFlags]'Instance,NonPublic').GetValue($Object)}
function SendKey([Windows.Forms.Control]$Target,[Windows.Forms.Keys]$Keys){
    $message=[Windows.Forms.Message]::Create($Target.Handle,0x100,[IntPtr]::Zero,[IntPtr]::Zero)
    $arguments=[object[]]@($message,$Keys)
    return [bool]$viewer.GetType().GetMethod('ProcessCmdKey',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($viewer,$arguments)
}
function Edit([Windows.Forms.TextBoxBase]$Editor,[string]$Text,[int]$Caret,[int]$Length=0){
    $Editor.Text=$Text
    $Editor.Select($Caret,$Length)
    [Windows.Forms.Application]::DoEvents()
}
$viewer=$null
$library=$null
$primary=$null
try{
    $image=[Drawing.Bitmap]::new(3,1,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $image.SetPixel(0,0,[Drawing.Color]::FromArgb(0,0,0,0))
    $image.SetPixel(1,0,[Drawing.Color]::FromArgb(255,17,99,231))
    $image.SetPixel(2,0,[Drawing.Color]::FromArgb(255,1,2,3))
    try{$image.Save("$run\fixture\native.png",[Drawing.Imaging.ImageFormat]::Png)}finally{$image.Dispose()}
    $pixel=[DqixTextureCatalog]::Read("$run\fixture\native.png")
    $asset=[pscustomobject]@{AssetId='keyboard-fixture';Path='native.png';ThumbnailPath='native.png';SourceTexture='keyboard-fixture';Width='3';Height='1';Category='UI';PixelHash=$pixel.Hash;OccurrenceCount='1'}
    $occurrence=[pscustomobject]@{AssetId='keyboard-fixture';CanonicalPath='native.png';Source='fixture';SourcePath='native.png';SourceSHA256=$pixel.Hash;Kind='tile';SourceTexture='keyboard-fixture';Width='3';Height='1';PixelHash=$pixel.Hash}
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($asset),[Management.Automation.PSObject[]]@($occurrence),"$run\fixture",[string[]]@())
    $viewer=[DqixTextureViewer]::new($library,"$run\selections")
    $viewer.SuppressErrorDialogs=$true
    $viewer.Show();[Windows.Forms.Application]::DoEvents()
    # All Files is the default section and hides the shared filters; the shared Search editor is tested on Textures.
    $viewer.NavigateTo('Textures');Pump {$viewer.PageReady}
    $search=Control 'Search'
    $provenance=Field $viewer 'provenance'
    Assert 'The owned viewer exposes the shared search editor and a read-only details editor' ($search -is [Windows.Forms.TextBoxBase] -and $provenance -is [Windows.Forms.TextBoxBase] -and $provenance.ReadOnly)
    $null=$search.Focus();Pump {$search.Focused}
    Assert 'The search editor owns focus before key routing' ($search.Focused -and $viewer.ActiveControl -eq $search)

    Edit $search 'alpha beta gamma' 16
    $handled=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'Ctrl+Backspace deletes the previous word and is consumed' ($handled -and $search.Text -ceq 'alpha beta ' -and $search.SelectionStart -eq 11 -and $search.SelectionLength -eq 0)
    Assert 'Ctrl+Backspace leaves no DEL (U+007F) character in the editor' (!$search.Text.Contains([string][char]0x7f))

    Edit $search 'alpha beta' 6 4
    $handled=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'Ctrl+Backspace deletes a non-empty selection before looking for a word' ($handled -and $search.Text -ceq 'alpha ' -and $search.SelectionStart -eq 6 -and $search.SelectionLength -eq 0)
    $search.SelectedText='!'
    Assert 'The caret after selection deletion accepts normal text insertion' ($search.Text -ceq 'alpha !' -and $search.SelectionStart -eq 7 -and !$search.Text.Contains([string][char]0x7f))

    Edit $search 'alpha beta' 0
    $handled=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'Ctrl+Backspace at the beginning is a consumed no-op' ($handled -and $search.Text -ceq 'alpha beta' -and $search.SelectionStart -eq 0)

    Edit $search 'alpha beta gamma' 16
    $null=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    $first=$search.Text
    $null=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    $second=$search.Text
    $null=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    $third=$search.Text
    $handled=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'Repeated Ctrl+Backspace removes one word at a time and stops cleanly at the start' ($first -ceq 'alpha beta ' -and $second -ceq 'alpha ' -and $third -ceq '' -and $handled -and $search.Text -ceq '' -and $search.SelectionStart -eq 0)

    Edit $search 'alpha  beta' 11
    $null=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    $codes=(($search.Text.ToCharArray()|ForEach-Object{[int]$_})-join ',')
    Assert ("Interior whitespace before the deleted word is preserved [codes=$codes caret="+$search.SelectionStart+"]") ($search.Text -ceq 'alpha  ' -and $search.SelectionStart -eq 7)

    Edit $search 'alpha, beta, gamma' 18
    $step1=$(SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)|Out-Null;$search.Text)
    $step2=$(SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)|Out-Null;$search.Text)
    $step3=$(SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)|Out-Null;$search.Text)
    Assert 'Ctrl+Backspace treats trailing punctuation as its own segment, then continues with words' ($step1 -ceq 'alpha, beta, ' -and $step2 -ceq 'alpha, beta' -and $step3 -ceq 'alpha, ')

    Edit $search 'foo/bar' 7
    $null=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'Punctuation inside a token is a word boundary, not part of the deleted word' ($search.Text -ceq 'foo/' -and $search.SelectionStart -eq 4)

    $accented='caf'+[char]0x00E9
    $unicodeText=$accented+' '+[char]0x65E5+[char]0x672C+[char]0x8A9E
    Edit $search $unicodeText 8
    $null=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    $unicodeFirst=$search.Text
    $null=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'Ctrl+Backspace handles accented Latin and CJK letters as Unicode words' ($unicodeFirst -ceq ($accented+' ') -and $search.Text -ceq '' -and $search.SelectionStart -eq 0)

    $combining='cafe'+[char]0x0301
    Edit $search $combining 5
    $null=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'A combining mark stays with the word it modifies' ($search.Text -ceq '' -and $search.SelectionStart -eq 0)

    Edit $search 'alpha beta' 5
    $plain=SendKey $search ([Windows.Forms.Keys]::Back)
    $shift=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Shift -bor [Windows.Forms.Keys]::Back)
    $alt=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Alt -bor [Windows.Forms.Keys]::Back)
    Assert 'Plain Backspace and unrelated Ctrl/Shift/Alt combinations keep native routing' (!$plain -and !$shift -and !$alt -and $search.Text -ceq 'alpha beta')

    Edit $provenance 'alpha beta' 10
    $readOnly=SendKey $provenance ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'A read-only TextBoxBase is not edited by Ctrl+Backspace' (!$readOnly -and $provenance.Text -ceq 'alpha beta' -and !$provenance.Text.Contains([string][char]0x7f))

    $sectionButton=Control 'SectionModels'
    $nonText=SendKey $sectionButton ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Back)
    Assert 'Ctrl+Backspace outside a text editor falls through to the existing command routing' (!$nonText)

    $handled=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::F)
    Assert 'Ctrl+F still focuses and selects the shared search' ($handled -and $search.Focused -and $search.SelectionLength -eq $search.Text.Length)

    $before=$viewer.LastError
    $threw=$false
    $handled=$false
    try{$handled=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::D5)}catch{$threw=$true}
    Assert 'Ctrl+5 cannot throw an optional-category failure out of the message loop' (!$threw -and $handled)
    Assert 'Ctrl+5 opens a settled unavailable Fonts section when its optional package is absent' ($viewer.ActiveSection -eq 'Fonts' -and $null -ne $viewer.FontBrowser -and !$viewer.FontBrowser.FontsAvailable -and $viewer.PageReady -and $viewer.VisibleResultCount -eq 0)
    $fontStatus=Field $viewer 'status'
    Assert 'The main status retains the unavailable explanation rather than the normal font success text' ($fontStatus.Text -match 'Fonts unavailable' -and !$viewer.FontBrowser.CanExport)
    $viewer.GetType().GetMethod('RunExportPreview',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($viewer,[object[]]@()) | Out-Null
    Assert 'Unavailable Fonts preview export refuses before opening a destination picker' ($fontStatus.Text -match 'Fonts unavailable')
    $fontError=$viewer.LastError
    if($fontError -and $fontError -ne $before){
        $status=Field $viewer 'status'
        Assert 'A real Ctrl+5 failure is reported through the existing status/error surface' ($status.Text.StartsWith('ERROR:') -and $fontError.Length -gt 0)
    }
    $handled=SendKey $search ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::D1)
    Assert 'The message loop remains usable after the contained Ctrl+5 route' ($handled -and $viewer.ActiveSection -eq 'Textures' -and !$threw)

    [ordered]@{Status='passed';Assertions=$checks.Count;ArtifactDirectory=$run;
        Scope='Owned WinForms window with a generated 3x1 PNG fixture; ProcessCmdKey invoked with the focused control HWND; no OS keyboard injection, real font package, ROM or user project';
        SourceSHA256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'DqixTextureViewer.cs') -Algorithm SHA256).Hash;
        TestSHA256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash;
        Checks=$checks.ToArray()}|ConvertTo-Json -Depth 8|Set-Content (Join-Path $run 'summary.json') -Encoding UTF8
    Write-Output "$($checks.Count) keyboard-editing assertions passed: $run"
}catch{
    $primary=$_
    throw
}finally{
    if($primary){
        try{[ordered]@{Status='failed';Assertions=$checks.Count;Checks=$checks.ToArray();Error=$primary.Exception.ToString()}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $run 'failure.json') -Encoding UTF8}catch{Write-Warning "Could not write keyboard failure evidence: $($_.Exception.Message)"}
    }
    try{if($viewer -and !$viewer.IsDisposed){$viewer.Dispose()};if($library -and $library.Catalog){$library.Catalog.Dispose()}}catch{if($null -eq $primary){throw};Write-Warning "Cleanup after keyboard-test failure: $($_.Exception.Message)"}
}
