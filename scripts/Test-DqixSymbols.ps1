[CmdletBinding()]
param([switch]$HiddenNavigation)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Use a fresh Windows PowerShell -STA process.'}
$fixtureTempRoot=[IO.Path]::GetTempPath()
. "$PSScriptRoot\DqixTestOutput.ps1"
$run=New-DqixTestRun 'sym'
[void][IO.Directory]::CreateDirectory("$run\compiler-work")
[void][IO.Directory]::CreateDirectory("$run\sources")
[void][IO.Directory]::CreateDirectory("$run\evidence")
[void][IO.Directory]::CreateDirectory("$run\exports")
$env:TEMP="$run\compiler-work";$env:TMP=$env:TEMP
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()}
    Assert $Name ($message -match $Pattern)
}
$json=[Web.Script.Serialization.JavaScriptSerializer]::new();$json.MaxJsonLength=16*1024*1024
function Write-Json([string]$Path,$Object){[IO.File]::WriteAllText($Path,$json.Serialize($Object),[Text.UTF8Encoding]::new($false))}
$manifest=[DqixSymbolManifest]::new();$manifest.SchemaVersion=1;$manifest.Kind='source-bound-symbol-inspection'
$manifest.Producer='independent synthetic RGBA fixture producer';$manifest.Coverage='53 synthetic source identities; NOT GAME PALETTE PROOF';$manifest.SyntheticFixture=$true
[IO.File]::WriteAllBytes("$run\sources\graphics.bin",[byte[]]@(0,1,1,0))
[IO.File]::WriteAllBytes("$run\sources\palette.bin",[byte[]]@(0,0,0,0,255,0,0,255,0,0,0,0,0,255,0,255))
[IO.File]::WriteAllText("$run\evidence\consumer.txt",'Synthetic explicit layout: 2x2 row-major; index zero transparent; variant offsets 0 and 8; RGBA8 colors.')
$sources=@()
foreach($pair in @(@('graphics','sources\graphics.bin'),@('palette','sources\palette.bin'))){
    $file=[DqixSymbolFile]::new();$file.Id=$pair[0];$file.Path=$pair[1];$file.SHA256=[DqixSymbolLibrary]::Hash((Join-Path $run $file.Path));$sources+=$file
}
$manifest.Sources=[DqixSymbolFile[]]$sources
$file=[DqixSymbolFile]::new();$file.Id='consumer';$file.Path='evidence\consumer.txt';$file.SHA256=[DqixSymbolLibrary]::Hash("$run\evidence\consumer.txt")
$manifest.Evidence=[DqixSymbolFile[]]@($file)
$paletteBytes=[IO.File]::ReadAllBytes("$run\sources\palette.bin")
$variants=@()
for($v=0;$v -lt 2;$v++){
    $slice=[byte[]]$paletteBytes[($v*8)..($v*8+7)]
    $image=[Drawing.Bitmap]::new(2,2)
    try{
        $color=if($v -eq 0){[Drawing.Color]::FromArgb(255,255,0,0)}else{[Drawing.Color]::FromArgb(255,0,255,0)}
        $image.SetPixel(0,0,[Drawing.Color]::FromArgb(0,0,0,0));$image.SetPixel(1,0,$color)
        $image.SetPixel(0,1,$color);$image.SetPixel(1,1,[Drawing.Color]::FromArgb(0,0,0,0))
        $rgba=[DqixSymbolLibrary]::RgbaHash($image)
        $stream=[IO.MemoryStream]::new()
        try{$image.Save($stream,[Drawing.Imaging.ImageFormat]::Png);$pngBytes=$stream.ToArray()}finally{$stream.Dispose()}
    }finally{$image.Dispose()}
    $variants+=,[pscustomobject]@{PaletteFingerprint=[DqixSymbolLibrary]::Hash($slice);RgbaSHA256=$rgba;PngBytes=[byte[]]$pngBytes;SHA256=[DqixSymbolLibrary]::Hash($pngBytes)}
}
$entries=@()
for($i=0;$i -lt 53;$i++){
    $entry=[DqixSymbolEntry]::new();$entry.Family=if($i -lt 13){'windata3.bncg'}else{'obj_bt3'}
    $entry.Index=if($i -lt 13){$i}else{$i-13}
    $entry.Id="$($entry.Family):$($entry.Index)";$entry.Width=2;$entry.Height=2
    $entry.LayoutFingerprint=[DqixSymbolLibrary]::Hash([Text.Encoding]::UTF8.GetBytes('synthetic-row-major-2x2'))
    $entry.SourceIds=[string[]]@('graphics');$contexts=@()
    for($v=0;$v -lt 2;$v++){
        $variant=$variants[$v]
        $context=[DqixSymbolContext]::new();$context.Id="synthetic-variant-$v";$context.Status='proven-game-colors'
        $context.Png="evidence\image-$i-$v.png";$context.Bank=$v;$context.PaletteSourceIds=[string[]]@('palette')
        $context.PaletteSourceId='palette';$context.PaletteOffset=$v*8;$context.PaletteLength=8;$context.PaletteEncoding='synthetic-RGBA8'
        $context.PaletteFingerprint=$variant.PaletteFingerprint
        $context.IndexZero='index 0 => RGBA 0,0,0,0';$context.AlphaRule='synthetic RGBA8 exact alpha';$context.ConsumerProof='Synthetic fixture only: evidence consumer'
        $context.EvidenceIds=[string[]]@('consumer')
        $context.ProofPath="evidence\proof-$i-$v.json";$context.ProofSHA256=('0'*64)
        $context.RgbaSHA256=$variant.RgbaSHA256;[IO.File]::WriteAllBytes((Join-Path $run $context.Png),$variant.PngBytes)
        $context.SHA256=$variant.SHA256;$contexts+=$context
    }
    $entry.Contexts=[DqixSymbolContext[]]$contexts;$entries+=$entry
}
$manifest.Entries=[DqixSymbolEntry[]]$entries
foreach($entry in $entries){foreach($context in $entry.Contexts){
    $proof=[DqixSymbolProof]::new();$proof.SchemaVersion=1;$proof.Kind='independent-symbol-pixel-proof';$proof.SyntheticFixture=$true
    $proof.EntryId=$entry.Id;$proof.ContextId=$context.Id;$proof.BindingSHA256=[DqixSymbolLibrary]::ComputeBinding($manifest,$entry,$context)
    Write-Json (Join-Path $run $context.ProofPath) $proof
    $context.ProofSHA256=[DqixSymbolLibrary]::Hash((Join-Path $run $context.ProofPath))
}}
$script:DqixSymbolsFixtureStaticHash=''
function Get-DqixSymbolsFixtureCacheKey([string]$Workspace,$Manifest,[string]$ManifestRelative){
    if([string]::IsNullOrWhiteSpace($script:DqixSymbolsFixtureStaticHash)){
        $staticLines=New-Object 'System.Collections.Generic.List[string]'
        $staticLines.Add('dqix-symbols-build-fixture-v1')
        foreach($script in @('Build-DqixSymbolLibrary.ps1','Initialize-DqixSymbolsHelpers.ps1')){
            $hash=([DqixSymbolLibrary]::Hash((Join-Path $PSScriptRoot $script))).ToLowerInvariant()
            $staticLines.Add('script|'+$script+'|'+$hash)
        }
        foreach($source in @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixDesktop') -Recurse -Filter '*.cs' -File | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object Name)){
            $hash=([DqixSymbolLibrary]::Hash($source.FullName)).ToLowerInvariant()
            $staticLines.Add('helper|'+$source.Name+'|'+$hash)
        }
        $staticSha=[Security.Cryptography.SHA256]::Create()
        try{$script:DqixSymbolsFixtureStaticHash=([BitConverter]::ToString($staticSha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($staticLines -join "`n"))))).Replace('-','').ToLowerInvariant()}finally{$staticSha.Dispose()}
    }
    $inputPaths=New-Object 'System.Collections.Generic.List[string]'
    $inputPaths.Add($ManifestRelative)
    foreach($file in @($Manifest.Sources)+@($Manifest.Evidence)){$inputPaths.Add([string]$file.Path)}
    foreach($entry in $Manifest.Entries){foreach($context in $entry.Contexts){$inputPaths.Add([string]$context.Png);$inputPaths.Add([string]$context.ProofPath)}}
    $lines=New-Object 'System.Collections.Generic.List[string]'
    $lines.Add('static|'+$script:DqixSymbolsFixtureStaticHash)
    foreach($name in @($inputPaths|ForEach-Object{($_ -replace '/','\').TrimStart('\')}|Sort-Object -Unique)){
        $hash=([DqixSymbolLibrary]::Hash((Join-Path $Workspace $name))).ToLowerInvariant()
        $lines.Add('input|'+$name.ToLowerInvariant()+'|'+$hash)
    }
    $sha=[Security.Cryptography.SHA256]::Create()
    try{return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
}
function Remove-DqixCachedFixture([string]$Path){
    for($attempt=0;$attempt -lt 4 -and (Test-Path -LiteralPath $Path);$attempt++){
        try{Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop}catch{Start-Sleep -Milliseconds 100}
    }
}
Write-Json "$run\input.json" $manifest
$inputHash=[DqixSymbolLibrary]::Hash("$run\input.json")
$fixtureCacheRoot=if(![string]::IsNullOrWhiteSpace($env:DQIX_SYMBOLS_FIXTURE_CACHE)){[IO.Path]::GetFullPath($env:DQIX_SYMBOLS_FIXTURE_CACHE)}else{Join-Path $fixtureTempRoot 'dqix-symbols-build-fixture'}
$fixtureCacheKey=Get-DqixSymbolsFixtureCacheKey $run $manifest 'input.json'
$fixtureCachePath=Join-Path $fixtureCacheRoot $fixtureCacheKey
$seal=$null
$cacheHit=$false
if((Test-Path -LiteralPath (Join-Path $fixtureCachePath 'manifest.json') -PathType Leaf) -and !(Test-Path -LiteralPath (Join-Path $fixtureCachePath 'INCOMPLETE.txt'))){
    try{
        $cachedVerification=Get-Content -LiteralPath (Join-Path $fixtureCachePath 'verification.json') -Raw -Encoding UTF8|ConvertFrom-Json
        $cachedManifestHash=[DqixSymbolLibrary]::Hash((Join-Path $fixtureCachePath 'manifest.json'))
        if([string]$cachedVerification.ManifestSHA256 -ceq $cachedManifestHash -and [string]$cachedVerification.SourceEvidenceManifestSHA256 -ceq $inputHash -and $cachedVerification.SyntheticFixture -eq $true -and [int]$cachedVerification.Entries -eq 53 -and [int]$cachedVerification.Contexts -eq 106 -and $cachedVerification.NativeReplacementReady -eq $false){
            Copy-Item -LiteralPath $fixtureCachePath -Destination "$run\package" -Recurse -ErrorAction Stop
            if([DqixSymbolLibrary]::Hash("$run\package\manifest.json") -cne $cachedManifestHash){throw 'cached manifest hash changed after copy'}
            $seal=[pscustomobject]@{SchemaVersion=1;Status='verified-source-bound-symbol-package';ManifestSHA256=$cachedManifestHash;SourceEvidenceManifestSHA256=$inputHash;Entries=53;Contexts=106;SyntheticFixture=$true;NativeReplacementReady=$false}
            $cacheHit=$true
        }
    }catch{
        $cacheHit=$false
        if(Test-Path -LiteralPath "$run\package"){Remove-DqixCachedFixture "$run\package"}
    }
}
if(!$cacheHit){
    if(Test-Path -LiteralPath "$run\package"){Remove-DqixCachedFixture "$run\package"}
    if(Test-Path -LiteralPath $fixtureCachePath){Remove-DqixCachedFixture $fixtureCachePath}
    $seal=& "$PSScriptRoot\Build-DqixSymbolLibrary.ps1" -Workspace $run -SourceEvidenceManifestRelative 'input.json' -SourceEvidenceManifestSHA256 $inputHash -PackageRelative 'package'
    $staging=$null
    try{
        [void][IO.Directory]::CreateDirectory($fixtureCacheRoot)
        $staging=Join-Path $fixtureCacheRoot ('staging-'+$fixtureCacheKey.Substring(0,12)+'-'+[guid]::NewGuid().ToString('N'))
        Copy-Item -LiteralPath "$run\package" -Destination $staging -Recurse -ErrorAction Stop
        try{[IO.Directory]::Move($staging,$fixtureCachePath)}
        catch{if(!(Test-Path -LiteralPath (Join-Path $fixtureCachePath 'manifest.json') -PathType Leaf)){throw}}
    }catch{
        # A cache write failure is not a product failure; the freshly built package in $run is used.
    }finally{
        if($staging -and (Test-Path -LiteralPath $staging)){Remove-DqixCachedFixture $staging}
    }
}
$library=[DqixSymbolLibrary]::new($run,'package',$seal.ManifestSHA256,$null)
$browser=$null;$viewer=$null;$catalog=$null
try{
    Assert '53 synthetic identities: 13 vocation, 40 battle; 106 explicit palette variants' ($library.ById.Count -eq 53 -and $seal.Contexts -eq 106 -and $seal.SyntheticFixture)
    $picks=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach($entry in $library.Manifest.Entries){
        $picks.Add($entry.Id,$entry.Contexts[0].Id)
        foreach($context in $entry.Contexts){
            $image=$library.ReadNative($entry.Id,$context.Id,$false)
            try{
                Assert "$($entry.Id)/$($context.Id) exact synthetic RGBA" ($image.GetPixel(0,0).ToArgb() -eq 0 -and $image.GetPixel(1,0).ToArgb() -eq $(if($context.Bank -eq 0){[Drawing.Color]::Red.ToArgb()}else{[Drawing.Color]::Lime.ToArgb()}))
            }finally{$image.Dispose()}
        }
    }
    Reject 'No silent context default' {$library.ReadNative('obj_bt3:20',$null,$false)} 'explicit'
    Reject 'Wrong context does not substitute' {$library.ReadNative('obj_bt3:20','wrong',$false)} 'explicit'
    $output=$library.Export($picks,"$run\exports",$false)
    $export=Get-Content "$output\symbol-export.json" -Raw|ConvertFrom-Json
    Assert 'Export all 53 synthetic identities, explicit contexts and fixture disclaimers' ($export.Entries.Count -eq 53 -and $export.SyntheticFixture -and !$export.NativeReplacementReady -and !(Test-Path "$output\INCOMPLETE.txt"))
    $exportSha=[Security.Cryptography.SHA256]::Create()
    try{
        foreach($item in $export.Entries){
            $exportHash=[BitConverter]::ToString($exportSha.ComputeHash([IO.File]::ReadAllBytes((Join-Path $output $item.OutputPng)))).Replace('-','')
            Assert "$($item.Entry.Id) exact PNG byte export" ($exportHash -eq $item.Entry.Contexts[0].SHA256)
        }
    }finally{$exportSha.Dispose()}
    $browser=[DqixSymbolBrowser]::new($run,'package',$seal.ManifestSHA256,$null)
    $browser.SelectEntry('obj_bt3:20')
    Assert 'No context auto-selected and no grayscale fallback' ($null -eq $browser.CurrentContextId -and $null -eq $browser.Canvas.Image)
    Assert 'Ambiguous current-PNG button is disabled until an explicit context is chosen' (!$browser.Controls.Find('ExportCurrentSymbolPng',$true)[0].Enabled)
    Reject 'Ambiguous source cannot direct-export an implicit palette PNG' {$browser.ExportCurrentPng("$run\exports")} 'explicit palette context|ambiguous'
    $browser.SelectContext('synthetic-variant-1')
    Assert 'Preview uses the actually selected palette variant' ($browser.Canvas.Image.GetPixel(1,0).G -eq 255 -and $browser.Canvas.Image.GetPixel(1,0).R -eq 0)
    foreach($zoom in @(1,2,4,8)){$browser.Controls.Find('SymbolZoom',$true)[0].SelectedItem=$zoom;Assert "Zoom $zoom is display-only" ($browser.Canvas.Image.GetPixel(1,0).G -eq 255)}
    $browser.Canvas.Appearance.Background=[DqixPreviewBackground]::Black
    Assert 'Preview background preserves native alpha' ($browser.Canvas.Image.GetPixel(0,0).A -eq 0)
    $browser.SetSelected('obj_bt3:20','synthetic-variant-1',$true)
    $browser.SetSharedQuery('obj_bt3:20')
    Assert 'Search retains separate picks and explicit selected context' ($browser.SelectionCount -eq 1 -and $browser.CurrentContextId -eq 'synthetic-variant-1')
    foreach($path in @($run,"$run\sources","$run\evidence","$run\package","$run\UNPACKED","$run\VIEWER_USER_DATA")) {
        if(!(Test-Path $path)){[void][IO.Directory]::CreateDirectory($path)}
        Reject "Protected output $path" {$library.Export($picks,$path,$false)} 'protected|workspace'
    }
    Reject 'Prior export destination guarded' {$library.Export($picks,$output,$false)} 'Existing export'
    Reject 'Path traversal guarded' {[DqixSymbolLibrary]::RelativeFile($run,'..\escape')} 'path'
    Reject 'Alternate stream guarded' {[DqixSymbolLibrary]::RelativeFile($run,'sources\palette.bin:stream')} 'path'
    $context=$library.Manifest.Entries[0].Contexts[0];$png=Join-Path "$run\package" $context.Png;$original=[IO.File]::ReadAllBytes($png)
    [IO.File]::WriteAllBytes($png,[byte[]]@(1,2,3))
    Reject 'Corrupt artifact blocks preview' {$library.ReadNative($library.Manifest.Entries[0].Id,$context.Id,$false)} 'PNG hash'
    Reject 'Corrupt artifact blocks export' {$library.Export($picks,"$run\exports",$false)} 'PNG hash'
    [IO.File]::WriteAllBytes($png,$original)
    $proofPath=Join-Path $run $context.ProofPath;$original=[IO.File]::ReadAllBytes($proofPath);[IO.File]::AppendAllText($proofPath,' ')
    Reject 'Changed proof blocks preview' {$library.ReadNative($library.Manifest.Entries[0].Id,$context.Id,$false)} 'hash changed'
    [IO.File]::WriteAllBytes($proofPath,$original)
    $original=[IO.File]::ReadAllBytes("$run\sources\palette.bin");[IO.File]::AppendAllText("$run\sources\palette.bin",'changed')
    $changedKey=Get-DqixSymbolsFixtureCacheKey $run $manifest 'input.json'
    $paletteMessage='';try{$null=$library.ReadNative('obj_bt3:20','synthetic-variant-1',$false)}catch{$paletteMessage=$_.Exception.ToString()}
    Assert 'Changed palette blocks every selected variant and invalidates the immutable build fixture cache' ($paletteMessage -match 'hash changed' -and $changedKey -cne $fixtureCacheKey -and !(Test-Path -LiteralPath (Join-Path $fixtureCacheRoot $changedKey)))
    [IO.File]::WriteAllBytes("$run\sources\palette.bin",$original)
    $original=[IO.File]::ReadAllBytes("$run\sources\graphics.bin");[IO.File]::AppendAllText("$run\sources\graphics.bin",'changed')
    Reject 'Changed graphics source blocks preview even with unchanged PNG' {$library.ReadNative('obj_bt3:20','synthetic-variant-1',$false)} 'hash changed'
    [IO.File]::WriteAllBytes("$run\sources\graphics.bin",$original)
    $context.Bank=9
    Reject 'Wrong bank rejected by exact bound proof' {$library.ReadNative($library.Manifest.Entries[0].Id,$context.Id,$false)} 'evidence does not bind'
    $context.Bank=0
    $diagnosticManifest=$json.Deserialize($json.Serialize($manifest),[DqixSymbolManifest])
    $diagnosticManifest.Entries[0].Contexts[0].Status='diagnostic-palette-unverified'
    $diagnosticManifest.Entries[0].Contexts[0].ProofPath='evidence\diagnostic-proof.json'
    $diag=$diagnosticManifest.Entries[0].Contexts[0]
    $proof=[DqixSymbolProof]::new();$proof.SchemaVersion=1;$proof.Kind='independent-symbol-pixel-proof';$proof.SyntheticFixture=$true
    $proof.EntryId=$diagnosticManifest.Entries[0].Id;$proof.ContextId=$diag.Id;$proof.BindingSHA256=[DqixSymbolLibrary]::ComputeBinding($diagnosticManifest,$diagnosticManifest.Entries[0],$diag)
    Write-Json "$run\evidence\diagnostic-proof.json" $proof;$diag.ProofSHA256=[DqixSymbolLibrary]::Hash("$run\evidence\diagnostic-proof.json")
    $diagnosticManifest.Entries[1].Contexts=[DqixSymbolContext[]]@();$diagnosticManifest.Entries[1].UnresolvedReason='Synthetic missing bank/consumer evidence; no game-color artifact.'
    $diagnosticManifest.Entries[2].Contexts=[DqixSymbolContext[]]@($diagnosticManifest.Entries[2].Contexts[0])
    $diagnosticManifest.Entries=[DqixSymbolEntry[]]@($diagnosticManifest.Entries[0],$diagnosticManifest.Entries[1],$diagnosticManifest.Entries[2])
    Write-Json "$run\diagnostic-input.json" $diagnosticManifest
    $diagSeal=& "$PSScriptRoot\Build-DqixSymbolLibrary.ps1" -Workspace $run -SourceEvidenceManifestRelative 'diagnostic-input.json' -SourceEvidenceManifestSHA256 ([DqixSymbolLibrary]::Hash("$run\diagnostic-input.json")) -PackageRelative 'diagnostic-package'
    $diagLibrary=[DqixSymbolLibrary]::new($run,'diagnostic-package',$diagSeal.ManifestSHA256,$null)
    Reject 'Diagnostic lane requires explicit opt-in' {$diagLibrary.ReadNative($proof.EntryId,$diag.Id,$false)} 'opt-in'
    $image=$diagLibrary.ReadNative($proof.EntryId,$diag.Id,$true);$image.Dispose()
    $diagBrowser=[DqixSymbolBrowser]::new($run,'diagnostic-package',$diagSeal.ManifestSHA256,$null)
    try{
        $diagBrowser.Controls.Find('SymbolEntries',$true)[0].SelectedItem=$diagBrowser.Library.ById[$diagnosticManifest.Entries[2].Id]
        Assert 'List selection automatically loads the sole proven palette and exact pixels without picking for export' ($diagBrowser.CurrentContextId -eq 'synthetic-variant-0' -and $diagBrowser.Canvas.Image.GetPixel(1,0).R -eq 255 -and $diagBrowser.SelectionCount -eq 0)
        $diagBrowser.SetSharedQuery($diagnosticManifest.Entries[2].Id)
        Assert 'Filtering retains the automatically loaded symbol' ($diagBrowser.CurrentContextId -eq 'synthetic-variant-0' -and $null -ne $diagBrowser.Canvas.Image)
        $diagBrowser.SetSharedQuery('no-matching-symbol')
        Assert 'Empty filter clears previous preview' ($null -eq $diagBrowser.CurrentEntryId -and $null -eq $diagBrowser.Canvas.Image)
        $diagBrowser.SetSharedQuery($diagnosticManifest.Entries[2].Id)
        Assert 'First filtered symbol loads automatically' ($diagBrowser.CurrentContextId -eq 'synthetic-variant-0' -and $null -ne $diagBrowser.Canvas.Image)
        $diagBrowser.SetSharedQuery('')
        $diagBrowser.SelectEntry($proof.EntryId)
        Assert 'Sole proven context auto-loads even with a diagnostic also listed' ($diagBrowser.CurrentContextId -eq 'synthetic-variant-1' -and $diagBrowser.Canvas.Image.GetPixel(1,0).G -eq 255)
        $diagBrowser.SelectContext($diag.Id)
        Assert 'Diagnostic preview is listed by default and prominently palette-unverified' ($diagBrowser.CurrentContextId -eq $diag.Id -and $diagBrowser.StatusText.Contains('diagnostic-palette-unverified'))
        $diagnosticOutput=$diagBrowser.ExportCurrentPng("$run\exports")
        $diagnosticExport=Get-Content -LiteralPath "$diagnosticOutput\symbol-export.json" -Raw|ConvertFrom-Json
        Assert 'Explicit diagnostic current export retains unverified metadata/UI, never promotes game colors or adds picks' ($diagnosticExport.Entries.Count -eq 1 -and $diagnosticExport.Entries[0].Status -eq 'diagnostic-palette-unverified' -and $diagBrowser.StatusText.Contains('diagnostic-palette-unverified') -and $diagBrowser.SelectionCount -eq 0)
        $diagBrowser.SelectEntry($diagnosticManifest.Entries[1].Id)
        Assert 'Unresolved identities remain visible without substituted pixels' ($null -eq $diagBrowser.Canvas.Image -and $null -eq $diagBrowser.CurrentContextId)
    }finally{$diagBrowser.Dispose()}
    [IO.File]::WriteAllText("$run\diagnostic-package\INCOMPLETE.txt",'fixture incomplete')
    Reject 'INCOMPLETE package cannot load' {[DqixSymbolLibrary]::new($run,'diagnostic-package',$diagSeal.ManifestSHA256,$null)} 'INCOMPLETE'
    [IO.File]::Delete("$run\diagnostic-package\INCOMPLETE.txt")
    $context.PaletteOffset=15
    Reject 'Palette slice bounds validated' {$library.ReadNative($library.Manifest.Entries[0].Id,$context.Id,$false)} 'slice exceeds'
    $context.PaletteOffset=0
    $context.PaletteFingerprint=('0'*64)
    Reject 'Actual palette slice fingerprint validated' {$library.ReadNative($library.Manifest.Entries[0].Id,$context.Id,$false)} 'slice fingerprint'
    $context.PaletteFingerprint=$manifest.Entries[0].Contexts[0].PaletteFingerprint
    [IO.File]::WriteAllText("$run\exports\helper.cs",'fixture helper')
    Reject 'Existing helper destination rejected' {$library.Export($picks,"$run\exports",$false)} 'protected helpers'
    [IO.File]::Delete("$run\exports\helper.cs")
    Reject 'Wrong expected manifest hash rejected' {[DqixSymbolLibrary]::new($run,'package',('0'*64),$null)} 'manifest hash'
    $original=[IO.File]::ReadAllBytes("$run\package\manifest.json");[IO.File]::AppendAllText("$run\package\manifest.json",' ')
    Reject 'Manifest changes invalidate loaded library' {$library.ReadNative('obj_bt3:20','synthetic-variant-1',$false)} 'hash changed'
    [IO.File]::WriteAllBytes("$run\package\manifest.json",$original)
    $junction="$run\source-junction"
    [void](New-Item -ItemType Junction -Path $junction -Target "$run\sources")
    try{Reject 'Reparse source path rejected' {[DqixSymbolLibrary]::RelativeFile($run,'source-junction\palette.bin')} 'reparse|link'}finally{[IO.Directory]::Delete($junction)}
    $unavailable=[DqixSymbolBrowser]::new($run,'missing-package',$null,$null)
    try { Assert 'Missing package is explicit unavailable, never blank success' ($unavailable.StatusText.StartsWith('Symbols unavailable:') -and !$unavailable.PreviewReady) } finally {$unavailable.Dispose()}
    $unconfigured=[DqixSymbolBrowser]::new($run,'',$null,$null)
    try { Assert 'Unconfigured optional package is explicit and actionable' ($unconfigured.StatusText -eq 'Symbols unavailable: No optional symbol evidence package is configured.' -and !$unconfigured.PreviewReady) } finally {$unconfigured.Dispose()}
    if($HiddenNavigation){
        $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath "$PSScriptRoot\TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json" -CacheDirectory "$run\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
        $catalog=$startup.Library
        $catalog.ModelOptions.CacheDirectory=Join-Path $run 'model-cache'
        $viewer=[DqixTextureViewer]::new($catalog,(Join-Path $run 'selections'));$viewer.FontWorkspace=(Split-Path -Parent $PSScriptRoot);$viewer.SymbolWorkspace=$run;$viewer.SymbolPackageRelative='package';$viewer.SymbolManifestSHA256=$seal.ManifestSHA256;$viewer.SuppressErrorDialogs=$true
        if($startup.Maps.Count){$viewer.AttachMaps($startup.Maps)}
        Assert 'Symbols remains lazy at native startup' ($null -eq $viewer.SymbolBrowser)
        foreach($section in @('Sprites','Maps','Models','Fonts','Symbols','Textures')){
            $viewer.NavigateTo($section);Assert "Hidden navigation $section" ($viewer.ActiveSection -eq $section)
        }
        $viewer.NavigateTo('Symbols');$viewer.SymbolBrowser.SelectEntry('obj_bt3:20');$viewer.SymbolBrowser.SelectContext('synthetic-variant-1');$viewer.SymbolBrowser.SetSelected('obj_bt3:20','synthetic-variant-1',$true)
        $battleButton=$viewer.Controls.Find('SectionSymbols',$true)[0]
        Assert 'Battle UI navigation label is accessible' ($battleButton.Text.Replace('&','').StartsWith("Battle UI`r`n") -and $battleButton.AccessibleName -eq 'Battle UI')
        Assert 'Battle UI inspector tab is renamed' ($viewer.Controls.Find('SymbolTab',$true)[0].Text -eq 'Battle UI')
        Assert 'Battle UI heading is renamed' ($viewer.Controls.Find('SectionHeading',$true)[0].Text.StartsWith('Battle UI - '))
        $viewer.NavigateTo('Textures');$viewer.NavigateTo('Symbols')
        Assert 'Section roundtrip preserves explicit context and separate picks' ($viewer.SymbolBrowser.CurrentContextId -eq 'synthetic-variant-1' -and $viewer.SymbolBrowser.SelectionCount -eq 1 -and $viewer.Selection.Count -eq 0)
    }
    $scriptHashes=[ordered]@{}
    foreach($name in @('Initialize-DqixSymbolsHelpers.ps1','Build-DqixSymbolLibrary.ps1','Test-DqixSymbols.ps1','Initialize-DqixViewerStartup.ps1','Start-DqixTextureViewer.ps1')){$scriptHashes[$name]=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $name)).Hash}
    [IO.File]::WriteAllText("$run\report.json",([ordered]@{Status='passed';Claim='SYNTHETIC FIXTURE ONLY; no real-game palette evidence inferred';Checks=$checks.Count;Results=$checks.ToArray();PackageManifestSHA256=$seal.ManifestSHA256;HiddenNavigation=[bool]$HiddenNavigation;HelperFingerprint=$global:DqixSymbolsHelperFingerprint;Scripts=$scriptHashes}|ConvertTo-Json -Depth 8),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Status='passed';Checks=$checks.Count;Run=$run;Claim='synthetic fixtures only'}
}finally{
    if($null -ne $viewer){$viewer.Dispose()}
    if($null -ne $catalog){$catalog.Catalog.Dispose()}
    if($null -ne $browser){$browser.Dispose()}
    Clear-DqixTestRun -Path $run -Quiet
}
