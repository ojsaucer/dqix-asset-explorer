<#
.SYNOPSIS
Focused hidden current-PNG exports for the approved Symbols package and real SPR frames.
.DESCRIPTION
No owner window, palette trace, asset admission or animation export. Invokes the
actual button handlers with an explicit destination, never a visible folder dialog.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$SymbolPackageRelative,
    [Parameter(Mandatory=$true)][string]$SymbolManifestSHA256,
    [Parameter(Mandatory=$true)][string]$CheckpointPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Use fresh Windows PowerShell -STA.'}
$root=[IO.Path]::GetFullPath($Workspace)
. "$PSScriptRoot\DqixProtectedInputs.ps1"
$run=Join-Path $root ('TEST_SYMBOLS\current-assembled-png-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\exports")
[void][IO.Directory]::CreateDirectory("$run\compiler-work")
$env:TEMP="$run\compiler-work";$env:TMP=$env:TEMP
$checks=[Collections.Generic.List[object]]::new();$exports=[Collections.Generic.List[object]]::new()
function Check([string]$Name,[bool]$Value){if(!$Value){throw $Name};$checks.Add(@{Test=$Name;Passed=$true})}
function Reject([string]$Name,[scriptblock]$Action){$failed=$false;try{& $Action|Out-Null}catch{$failed=$true};Check $Name $failed}
function Click($Button){
    [void]$Button.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($Button,[object[]]@([EventArgs]::Empty))
}
function Pump([scriptblock]$Condition){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while(!(& $Condition)){
        [Windows.Forms.Application]::DoEvents()
        if($viewer.LastError){throw $viewer.LastError}
        if($clock.Elapsed.TotalSeconds -gt 45){throw 'Hidden preview timeout.'}
        Start-Sleep -Milliseconds 20
    }
}
$protected=@{}
foreach($folder in @($SymbolPackageRelative,'VIEWER_USER_DATA','FONT_MASK_LIBRARY')){
    foreach($file in Get-ChildItem -LiteralPath (Join-Path $root $folder) -File -Recurse){$protected[$file.FullName]=(Get-FileHash -LiteralPath $file.FullName).Hash}
}
foreach($file in @('Open-DqixTextureViewer.cmd','Start-DqixTextureViewer.ps1')){$protected[($(if (Test-Path -LiteralPath (Join-Path $root $file) -PathType Leaf) { Join-Path $root $file } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $file -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $file -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $file) } ) }))]=(Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $root $file) -PathType Leaf) { Join-Path $root $file } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $file -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $file -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $file) } ) }))).Hash}
$viewer=$null;$textures=$null;$copyBrowser=$null;$symbolPixels=0;$spritePixels=0;$transparent=0
try {
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory "$run\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
    $textures=$startup.Library;$textures.ModelOptions.CacheDirectory="$run\model-cache"
    $viewer=[DqixTextureViewer]::new($textures,"$run\selections")
    $viewer.FontWorkspace=$root;$viewer.SymbolWorkspace=$root;$viewer.SymbolPackageRelative=$SymbolPackageRelative;$viewer.SymbolManifestSHA256=$SymbolManifestSHA256;$viewer.SuppressErrorDialogs=$true
    $null=$viewer.Handle
    if($startup.Maps.Count){$viewer.AttachMaps($startup.Maps)}
    $viewer.NavigateTo('Symbols');$browser=$viewer.SymbolBrowser
    $button=$browser.Controls.Find('ExportCurrentSymbolPng',$true)[0]
    $browser.CurrentPngExportParent="$run\exports"
    Check 'Actual hidden Symbols first-result auto-preview and current-export button are ready without picks' ($browser.CurrentContextId -eq 'main-topmenu-vocation-cursor42-loaded' -and $browser.SelectionCount -eq 0 -and $button.Enabled -and !$viewer.Visible)
    $browser.SetSelected('obj-bt3-en-cell025',[DqixSymbolLibrary]::UnresolvedMetadataContext,$true)
    foreach($file in @($browser.Library.Manifest.Sources)+@($browser.Library.Manifest.Evidence)){
        $path=[DqixSymbolLibrary]::RelativeFile($root,$file.Path);$protected[$path]=$file.SHA256
    }
    foreach($entry in $browser.Library.Manifest.Entries){foreach($context in $entry.Contexts){$protected[(Join-Path $root $context.ProofPath)]=$context.ProofSHA256}}
    foreach($entry in $browser.Library.Manifest.Entries|Where-Object {$_.Contexts.Length -eq 1 -and $_.Contexts[0].Status -eq 'proven-game-colors'}){
        $context=$entry.Contexts[0];$browser.SetSharedQuery($entry.Id)
        $browser.Controls.Find('SymbolZoom',$true)[0].SelectedItem=8
        $browser.Canvas.Appearance.Background=[DqixPreviewBackground]::Black
        Click $button
        Check "$($entry.Id) actual no-pick current-PNG handler succeeds with custom batch picks intact" ($null -eq $browser.LastError -and $null -ne $browser.LastExportDirectory -and $browser.SelectionCount -eq 1)
        $out=$browser.LastExportDirectory;$metadata=Get-Content -LiteralPath "$out\symbol-export.json" -Raw|ConvertFrom-Json
        $item=$metadata.Entries[0];$png=Join-Path $out $item.OutputPng
        Check "$($entry.Id) exports only current native identity and byte-exact approved PNG" ($metadata.Entries.Count -eq 1 -and $item.SelectedContext -eq $context.Id -and (Get-FileHash -LiteralPath $png).Hash -ieq $context.SHA256 -and !$item.MetadataOnly)
        $image=[Drawing.Bitmap]::new($png);$original=[Drawing.Bitmap]::new((Join-Path $root "$SymbolPackageRelative\$($context.Png)"))
        try {
            for($y=0;$y -lt $image.Height;$y++){for($x=0;$x -lt $image.Width;$x++){
                if($image.GetPixel($x,$y).ToArgb() -ne $original.GetPixel($x,$y).ToArgb()){throw 'Current Symbols export changed native RGBA/alpha.'}
                $symbolPixels++;if($image.GetPixel($x,$y).A -eq 0){$transparent++}
            }}
            Check "$($entry.Id) native16x16 bounds no background/zoom and source origin explicit" ($image.Width -eq 16 -and $image.Height -eq 16 -and !$item.Composition.DisplayBackgroundIncluded -and !$item.Composition.DisplayZoomIncluded -and $item.Composition.RasterBounds.Width -eq 16 -and $item.Composition.SourceOrigin.X -eq $(if($entry.Family -eq 'obj_bt3-en'){-8}else{0}) -and $item.Composition.SourceOrigin.Y -eq 0)
        }finally{$image.Dispose();$original.Dispose()}
        $exports.Add(@{Kind='Symbols';Id=$entry.Id;Directory=$out.Substring($root.Length+1);PngSHA256=(Get-FileHash $png).Hash})
    }
    Check 'All21 current Symbols exports preserve every5376 native RGBA pixels including transparency' ($symbolPixels -eq 5376 -and $transparent -gt 0)
    $browser.SetSharedQuery('obj-bt3-en-cell025')
    Check 'Unresolved current Symbols export disabled and image clear' (!$button.Enabled -and $null -eq $browser.Canvas.Image)
    Reject 'Unresolved source cannot direct-export a fake PNG' {$browser.ExportCurrentPng("$run\exports")}
    $browser.SetSharedQuery('no such current symbol')
    Reject 'Empty filter cannot export stale Symbols PNG' {$browser.ExportCurrentPng("$run\exports")}
    $browser.SetSharedQuery('obj-bt3-en-cell021')
    $source=$browser.Library.Manifest.Sources[0];$pin=$source.SHA256
    try {
        $source.SHA256='0'*64
        Reject 'Wrong current Symbols source fingerprint blocks direct export' {$browser.ExportCurrentPng("$run\exports")}
        Check 'Failed current Symbols export clears stale image/button/result' ($null -eq $browser.Canvas.Image -and !$button.Enabled -and $null -eq $browser.LastExportDirectory)
    }finally{$source.SHA256=$pin}
    $browser.SelectEntry('obj-bt3-en-cell021')
    $copyRelative=$run.Substring($root.Length+1)+'\corrupt-symbols'
    Copy-Item -LiteralPath (Join-Path $root $SymbolPackageRelative) -Destination (Join-Path $root $copyRelative) -Recurse
    $copyBrowser=[DqixSymbolBrowser]::new($root,$copyRelative,$SymbolManifestSHA256,$null)
    $copyBrowser.SetSharedQuery('obj-bt3-en-cell021')
    $context=$copyBrowser.Library.ById['obj-bt3-en-cell021'].Contexts[0]
    [IO.File]::WriteAllBytes((Join-Path $root "$copyRelative\$($context.Png)"),[byte[]]@(0,1,2))
    Reject 'Corrupt current Symbols PNG cannot reuse visible preview for export' {$copyBrowser.ExportCurrentPng("$run\exports")}
    Check 'Corrupt current Symbols direct export clears stale preview' ($null -eq $copyBrowser.Canvas.Image -and $null -eq $copyBrowser.LastExportDirectory)
    $copyBrowser.Dispose();$copyBrowser=$null;Remove-Item -LiteralPath (Join-Path $root $copyRelative) -Recurse -Force
    $browser.SetSharedQuery('windata3-v000')
    $viewer.NavigateTo('Sprites')
    $spriteButton=$viewer.Controls.Find('ExportCurrentSpritePng',$true)[0]
    $viewer.CurrentPngExportParent="$run\exports"
    $reps=@(@{Query='field_satori';Frames=@(0,1)},@{Query='n303.spr';Frames=@(0)})
    foreach($rep in $reps){
        $sources=$textures.FilterSprites($rep.Query,'','','')
        Check "$($rep.Query) actual source-bound SPR representative exists without guesses" ($sources.Count -ge 1)
        $source=$sources[0]
        $bytes=[IO.File]::ReadAllBytes($source.Path);$native=[DqixGraphics]::ReadSprite($bytes)
        $protected[$source.Path]=$source.SHA256
        $viewer.Inspect($textures.ById[@($source.AssetIds)[0]])
        $viewer.Controls.Find('SpriteSource',$true)[0].SelectedItem=$source
        Pump {$viewer.SpriteReady -and $viewer.CurrentSpriteSource -eq $source.Source -and $null -ne $viewer.Controls.Find('AssembledSpritePreview',$true)[0].Image}
        foreach($index in $rep.Frames){
            $viewer.InspectFrame($index);$canvas=$viewer.Controls.Find('AssembledSpritePreview',$true)[0]
            $canvas.Zoom=8;$canvas.Appearance.Background=[DqixPreviewBackground]::White
            $frame=$native.Frames[$index];$canvas.FixedCanvasSize=[Drawing.Size]::new($frame.Width+30,$frame.Height+30)
            Click $spriteButton
            Check "$($rep.Query) frame$index actual current-SPR button succeeds without changing basket" ($null -eq $viewer.LastError -and $null -ne $viewer.LastExportDirectory -and $viewer.Selection.Count -eq 0)
            $out=$viewer.LastExportDirectory;$metadata=Get-Content -LiteralPath "$out\assembled-export.json" -Raw|ConvertFrom-Json
            $image=[Drawing.Bitmap]::new("$out\current.png")
            try {
                Check 'SPR export uses current native header bounds, not enlarged stable display canvas' ($image.Width -eq $frame.Width -and $image.Height -eq $frame.Height -and $metadata.Composition.SourceFrame -eq $index -and $metadata.Composition.TrimRule -match '^None' -and !$metadata.DisplayBackgroundIncluded -and !$metadata.DisplayZoomIncluded)
                for($y=0;$y -lt $frame.Height;$y++){for($x=0;$x -lt $frame.Width;$x++){
                    $argb=0
                    foreach($part in $frame.Parts){
                        $dx=$x-$part.X;$dy=$y-$part.Y
                        if($dx -lt 0 -or $dy -lt 0 -or $dx -ge $part.Width -or $dy -ge $part.Height){continue}
                        $p=$dy*$part.Width+$dx
                        if($native.Bits -eq 8){$colorIndex=[int]$bytes[$part.PixelOffset+$p]}
                        else{$packed=[int]$bytes[$part.PixelOffset+[int][Math]::Floor($p/2)];$colorIndex=($packed -shr (4*($p%2))) -band 15}
                        if($colorIndex -eq 0 -or $colorIndex -ge $native.Palette.Length){continue}
                        $word=[BitConverter]::ToUInt16($bytes,$native.PaletteOffset+4+2*$colorIndex)
                        $r=$word -band 31;$g=($word -shr 5) -band 31;$b=($word -shr 10) -band 31
                        $argb=[Drawing.Color]::FromArgb(255,(($r -shl 3) -bor ($r -shr 2)),(($g -shl 3) -bor ($g -shr 2)),(($b -shl 3) -bor ($b -shr 2))).ToArgb()
                    }
                    if($image.GetPixel($x,$y).ToArgb() -ne $argb){throw 'SPR export differs from original raw indexed pieces/palette/native placement/alpha.'}
                    $spritePixels++
                }}
                Check 'SPR metadata keeps signed part placement, embedded palette boundary and no effective-runtime palette claim' ($metadata.Composition.SignedNativePartsInDrawOrder.Count -eq $frame.Parts.Count -and $metadata.Composition.PaletteOffset -eq $native.PaletteOffset+4 -and !$metadata.Composition.RuntimeEffectivePaletteCertified -and !$metadata.Composition.DiagnosticPaletteSubstitution -and !$metadata.NativeReplacementReady)
            }finally{$image.Dispose()}
            $exports.Add(@{Kind='SPR';Source=$source.Source;SourceFrame=$index;Directory=$out.Substring($root.Length+1);PngSHA256=(Get-FileHash "$out\current.png").Hash})
        }
    }
    $source=$textures.FilterSprites('field_satori','','','')[0]
    $viewer.Inspect($textures.ById[@($source.AssetIds)[0]]);$viewer.Controls.Find('SpriteSource',$true)[0].SelectedItem=$source
    Pump {$viewer.SpriteReady -and $viewer.CurrentSpriteSource -eq $source.Source -and $null -ne $viewer.Controls.Find('AssembledSpritePreview',$true)[0].Image}
    $viewer.InspectFrame(0);$canvas=$viewer.Controls.Find('AssembledSpritePreview',$true)[0]
    Reject 'Stale or substituted assembled RGBA cannot direct-export as the selected SPR frame' {$textures.ExportSpriteFrame($source,0,"$run\exports",$root,('0'*64))}
    Reject 'Invalid current SPR frame cannot export blank fallback' {$textures.ExportSpriteFrame($source,-1,"$run\exports",$root,('0'*64))}
    Reject 'Current SPR export cannot target source directory' {$viewer.ExportCurrentSpritePng((Split-Path $source.Path -Parent))}
    Check 'Rejected source-directory export leaves no stale ready PNG' ($null -eq $canvas.Image -and !$spriteButton.Enabled)
    $viewer.InspectFrame(0)
    $fixture="$run\source-fixture";[void][IO.Directory]::CreateDirectory($fixture)
    $copiedSource=Join-Path $fixture 'source.spr';[IO.File]::WriteAllBytes($copiedSource,[IO.File]::ReadAllBytes($source.Path))
    $occurrence=$source.Occurrences[0]|ConvertTo-Json -Depth 12|ConvertFrom-Json
    $occurrence.SourcePath=$copiedSource
    $asset=$textures.ById[$occurrence.AssetId].Row|ConvertTo-Json -Depth 12|ConvertFrom-Json
    $asset.OccurrenceCount='1'
    $fixtureLibrary=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@($asset),[Management.Automation.PSObject[]]@($occurrence),$fixture,[string[]]@())
    $fixtureSource=$fixtureLibrary.Sprites[0]
    $before=[DqixTextureExport]::NativeRgbaHash($canvas.Image)
    [IO.File]::WriteAllBytes($copiedSource,[byte[]]@(0,1,2))
    Reject 'Corrupted isolated SPR bytes fail source SHA before composition/export' {$fixtureLibrary.ExportSpriteFrame($fixtureSource,0,"$run\exports",$root,$before)}
    Remove-Item -LiteralPath $fixture -Recurse -Force
    $path=$source.Path
    try {
        $source.Path=Join-Path $run 'missing-or-wrong-source.spr'
        Reject 'Wrong SPR source correspondence blocks current export' {$viewer.ExportCurrentSpritePng("$run\exports")}
        Check 'Failed SPR current export clears stale native image/button/result' ($null -eq $canvas.Image -and !$spriteButton.Enabled -and $null -eq $viewer.LastExportDirectory)
    }finally{$source.Path=$path}
    $viewer.Controls.Find('Search',$true)[0].Text='no matching assembled SPR source'
    Pump {$viewer.VisibleResultCount -eq 0}
    Check 'Empty actual sprite filter clears export surface' ($null -eq $canvas.Image -and !$spriteButton.Enabled)
    Reject 'Empty sprite filter cannot export stale/blank fallback' {$viewer.ExportCurrentSpritePng("$run\exports")}
    $viewer.NavigateTo('Symbols')
    Check 'Symbols auto-preview and custom picks survive SPR export/section navigation' ($browser.CurrentContextId -eq 'main-topmenu-vocation-cursor42-loaded' -and $browser.SelectionCount -eq 1 -and $null -ne $browser.Canvas.Image)
    foreach($path in $protected.Keys){if((Get-FileHash -LiteralPath $path).Hash -ine $protected[$path]){throw "Protected input changed: $path"}}
    $hashes=@{};foreach($name in @('DqixSymbols.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixTextureExport.cs','Test-DqixCurrentAssembledPng.ps1','DQIX-VIEWER-README.md')){$hashes[$name]=(Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf) { Join-Path $root $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $name) } ) }))).Hash}
    $map=ConvertTo-DqixProtectedInputMap $root $protected
    $validation=Confirm-DqixSerializedProtectedInputs $root $map $protected
    $receipt=@{Status='passed-current-native-assembled-png-exports';Assertions=$checks.Count;Checks=$checks.ToArray();SymbolContextsExported=21;SymbolPixelComparisons=$symbolPixels;SymbolTransparentPixels=$transparent;RealSpriteFramesExported=3;IndependentRawSpritePixelComparisons=$spritePixels;Exports=$exports.ToArray();CodeHashes=$hashes;ProtectedInputs=$map;ProtectedValidation=$validation;PackageRelative=$SymbolPackageRelative;ManifestSHA256=$SymbolManifestSHA256;VisibleUiLaunched=$false;OwnerRestarted=$false;PaletteAdmissionsChanged=$false;NativeTracingPerformed=$false}
    [IO.File]::WriteAllText("$run\completion.private.json",($receipt|ConvertTo-Json -Depth 20),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Status=$receipt.Status;Assertions=$checks.Count;CompletionRelative=$run.Substring($root.Length+1)+'\completion.private.json';CompletionSHA256=(Get-FileHash "$run\completion.private.json").Hash}
}finally{
    if($null -ne $copyBrowser){$copyBrowser.Dispose()}
    if($null -ne $viewer){$viewer.Dispose()}
    if($null -ne $textures){$textures.Catalog.Dispose()}
    Remove-Item -LiteralPath "$run\compiler-work" -Recurse -Force
}
