[CmdletBinding()]
param(
    [string]$PackageRelative='SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H',
    [Parameter(Mandatory=$true)][string]$ManifestSHA256,
    # The serialized protected-input record read for the guard. Defaults to the package's own receipt;
    # pass a refreshed record (see Correct-DqixSymbolDiagnosticProtectedInputRecord.ps1) when a
    # protected input moved after the historical receipt was written.
    [string]$RecordRelative
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Use fresh Windows PowerShell -STA.'}
$root=Split-Path -Parent $PSScriptRoot
if([string]::IsNullOrWhiteSpace($RecordRelative)){$RecordRelative="$PackageRelative\verification.json"}
$run=Join-Path $root ('TEST_SYMBOLS\diagnostic-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$run\exports")
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
. "$PSScriptRoot\DqixProtectedInputs.ps1"
$checks=[Collections.Generic.List[object]]::new()
$outputs=[Collections.Generic.List[object]]::new()
function Check([string]$Name,[bool]$Value){if(!$Value){throw $Name};$checks.Add(@{Test=$Name;Passed=$true})}
function Reject([string]$Name,[scriptblock]$Action){$failed=$false;try{& $Action|Out-Null}catch{$failed=$true};Check $Name $failed}
function Click($Button){[void]$Button.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($Button,[object[]]@([EventArgs]::Empty))}
$json=[Web.Script.Serialization.JavaScriptSerializer]::new();$json.MaxJsonLength=16777216
$baseline=[DqixSymbolLibrary]::new($root,'SYMBOL_LIBRARY_MERGED_BATTLE_CONTEXTS_20261014_F','FFD0A9F7C43512DCCFE522063079EE22DCB200BB8FD648238608027F9E6C4D28',$null)
$browser=[DqixSymbolBrowser]::new($root,$PackageRelative,$ManifestSHA256,$null)
$pixels=0;$provenPixels=0;$transparent=0;$opaque=0;$navigation=0
try {
    $null=$browser.Handle
    Check 'Candidate available as hidden real browser with all53 identities' ($null -eq $browser.LastError -and $browser.VisibleEntryCount -eq 53)
    $library=$browser.Library
    $raw=$json.DeserializeObject($library.SourceManifestJson)
    $protected=@{}
    foreach($file in @($library.Manifest.Sources)+@($library.Manifest.Evidence)){
        $protected[[DqixSymbolLibrary]::RelativeFile($root,$file.Path)]=$file.SHA256
    }
    foreach($file in Get-ChildItem -LiteralPath (Join-Path $root $PackageRelative) -File -Recurse){$protected[$file.FullName]=(Get-FileHash $file.FullName).Hash}
    $candidateReceipt=Get-Content -LiteralPath (Join-Path $root $RecordRelative) -Raw|ConvertFrom-Json
    if($candidateReceipt.ManifestSHA256 -ine $ManifestSHA256){throw 'The protected-input record does not pin this manifest.'}
    if($candidateReceipt.PSObject.Properties.Name -contains 'ProtectedInputRecordCorrection'){
        $correction=$candidateReceipt.ProtectedInputRecordCorrection
        if((Get-FileHash -LiteralPath (Join-Path $root $correction.HistoricalReceipt.Path) -Algorithm SHA256).Hash -ine $correction.HistoricalReceipt.SHA256){
            throw 'The refreshed record''s historical receipt no longer matches its pin.'
        }
        Check 'Refreshed record supersedes exactly the launcher pair and still pins the historical receipt' (@($correction.SupersededPins).Count -eq 2 -and $correction.UnchangedPins -eq 327)
    }
    foreach($property in $candidateReceipt.ProtectedInputs.PSObject.Properties){
        $protected[(Resolve-DqixProtectedInputPath $root $property.Name)]=$property.Value
    }
    $map=ConvertTo-DqixProtectedInputMap $root $protected
    $null=Confirm-DqixSerializedProtectedInputs $root $map $protected
    $rootFile=@($library.Manifest.Sources|Where-Object Id -eq 'obj-bt3-root')[0]
    $pac=@([DqixGpcVerifier]::Read([IO.File]::ReadAllBytes((Join-Path $root $rootFile.Path))).Members|Where-Object Name -eq 'obj_bt3_en.pac')[0]
    $members=[DqixGraphics]::ReadPac($pac.Data)
    $ncgr=@($members|Where-Object Name -eq 'obj_bt.NCGR')[0].Data
    $ncer=@($members|Where-Object Name -eq 'obj_bt.NCER')[0].Data
    $tiles=[DqixGraphics]::ReadNcgr($ncgr)
    $button=$browser.Controls.Find('ExportCurrentSymbolPng',$true)[0]
    $browser.CurrentPngExportParent="$run\exports"
    foreach($entry in $library.Manifest.Entries){
        $browser.SelectEntry($entry.Id);$navigation++
        $old=$baseline.ById[$entry.Id]
        Check "$($entry.Id) canonical source identity/layout unchanged" ($entry.Index -eq $old.Index -and $entry.Family -ceq $old.Family -and $entry.LayoutFingerprint -ceq $old.LayoutFingerprint -and $entry.Width -eq $old.Width -and $entry.Height -eq $old.Height)
        if($entry.Contexts.Length -eq 0){
            Check "$($entry.Id) remains unresolved without guessed preview or enabled export" ($null -eq $browser.CurrentContextId -and $null -eq $browser.Canvas.Image -and !$button.Enabled)
            continue
        }
        if($entry.Contexts[0].Status -eq 'proven-game-colors'){
            $context=$entry.Contexts[0];$original=$old.Contexts[0]
            Check "$($entry.Id) proven context and exact PNG bytes unchanged" ($context.Id -ceq $original.Id -and $context.SHA256 -ceq $original.SHA256 -and $context.ProofSHA256 -ceq $original.ProofSHA256 -and $browser.CurrentContextId -eq $context.Id -and $button.Enabled)
            $image=$baseline.ReadNative($entry.Id,$original.Id,$false)
            try {for($y=0;$y -lt $image.Height;$y++){for($x=0;$x -lt $image.Width;$x++){
                if($image.GetPixel($x,$y).ToArgb() -ne $browser.Canvas.Image.GetPixel($x,$y).ToArgb()){throw 'Proven RGBA changed.'};$provenPixels++
            }}}finally{$image.Dispose()}
            continue
        }
        Check "$($entry.Id) designated grayscale automatically visible with no opt-in" ($browser.CurrentContextId -eq [DqixSymbolLibrary]::GrayscaleContext -and $button.Enabled -and $browser.StatusText.Contains('NOT GAME PALETTE PROOF') -and $browser.StatusText.Contains('UNCATEGORIZED'))
        $layout=@($raw['Entries']|Where-Object {$_['Id'] -eq $entry.Id})[0]['Layout']
        $part=$layout['Objects'][0]
        $attr=[int]$part['AttributeOffset']
        Check "$($entry.Id) exact original native mapping2 OAM and selector128 bounds" ([BitConverter]::ToUInt16($ncer,$attr) -eq 0 -and [BitConverter]::ToUInt16($ncer,$attr+2) -eq 0x4000 -and [BitConverter]::ToUInt16($ncer,$attr+4) -eq [int]$part['Selector'] -and [int]$part['Mapping'] -eq 2 -and $entry.Width -eq 16 -and $entry.Height -eq 16)
        foreach($tint in @('grayscale','#3DA7E2')){
            $browser.SetDiagnosticTint($tint)
            $browser.Canvas.Zoom=8;$browser.Canvas.Appearance.Background=[DqixPreviewBackground]::Black
            Check "$($entry.Id) native preview dimensions independent of zoom/background" ($browser.Canvas.Image.Width -eq 16 -and $browser.Canvas.Image.Height -eq 16)
            Click $button
            Check "$($entry.Id) actual current export handler captures $tint" ($null -eq $browser.LastError -and $null -ne $browser.LastExportDirectory)
            $out=$browser.LastExportDirectory;$metadata=Get-Content "$out\symbol-export.json" -Raw|ConvertFrom-Json
            $item=$metadata.Entries[0];$png=Join-Path $out $item.OutputPng
            $image=[Drawing.Bitmap]::new($png)
            try {
                $r=255;$g=255;$b=255
                if($tint -ne 'grayscale'){$r=61;$g=167;$b=226}
                for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
                    # Independent direct byte oracle, not the runtime renderer or stored diagnostic PNG.
                    $tile=[int][Math]::Floor($y/8)*2+[int][Math]::Floor($x/8)
                    $pixel=$tile*64+($y%8)*8+($x%8)
                    $offset=[int]$part['Selector']*128+[int][Math]::Floor($pixel/2)
                    $index=($tiles.Pixels[$offset] -shr (($pixel%2)*4)) -band 15
                    $expected=[Drawing.Color]::FromArgb(0,0,0,0)
                    if($index -gt 0){
                        $expected=[Drawing.Color]::FromArgb(255,[int][Math]::Floor(($index*$r+7)/15),[int][Math]::Floor(($index*$g+7)/15),[int][Math]::Floor(($index*$b+7)/15));$opaque++
                    }else{$transparent++}
                    if($image.GetPixel($x,$y).ToArgb() -ne $expected.ToArgb() -or $browser.Canvas.Image.GetPixel($x,$y).ToArgb() -ne $expected.ToArgb()){throw "Native RGBA differs at $($entry.Id)/$tint/$x/$y"}
                    $pixels++
                }}
                Check "$($entry.Id) native current export pixels hashes and tint metadata match" ($item.SelectedTint -ceq $tint -and $item.Status -eq 'diagnostic-palette-unverified' -and $item.DiagnosticStatus.Contains('NOT GAME PALETTE PROOF') -and $item.NativeIndexContext.Cell -eq $entry.Index -and $item.NativeIndexContext.SelectorByteScale -eq 128 -and $item.OutputSHA256 -eq (Get-FileHash $png).Hash -and $item.OutputRgbaSHA256 -eq [DqixSymbolLibrary]::RgbaHash($image) -and !$item.Composition.DisplayBackgroundIncluded -and !$item.Composition.DisplayZoomIncluded -and $item.Composition.SourceOrigin.X -eq 0 -and $item.Composition.RasterBounds.Width -eq 16)
                Check "$($entry.Id) export retains original source fingerprint and diagnostic transform not palette certification" ($metadata.NativeReplacementReady -eq $false -and @($metadata.Sources|Where-Object Id -eq 'obj-bt3-root')[0].SHA256 -ieq $rootFile.SHA256 -and $item.Transformation.Contains('index0=(0,0,0,0)'))
                $outputs.Add(@{Id=$entry.Id;Tint=$tint;Directory=$out.Substring($root.Length+1);PngSHA256=$item.OutputSHA256;RgbaSHA256=$item.OutputRgbaSHA256})
            }finally{$image.Dispose()}
        }
        $browser.SetSelected($entry.Id,$browser.CurrentContextId,$true)
        $browser.SetDiagnosticTint('grayscale')
        Check "$($entry.Id) reset restores exact default grayscale" ($browser.CurrentDiagnosticTint -eq 'grayscale' -and $browser.SelectionCount -gt 0)
    }
    Check 'All53 navigate,21 proven and8 diagnostic cells compare every native RGBA' ($navigation -eq 53 -and $provenPixels -eq 5376 -and $pixels -eq 4096 -and $transparent -gt 0 -and $opaque -gt 0)
    $out=$browser.ExportSelected("$run\exports")
    $batch=Get-Content "$out\symbol-export.json" -Raw|ConvertFrom-Json
    Check 'Custom diagnostic picks capture tint at pick-time and survive reset/other selections' ($browser.SelectionCount -eq 8 -and $batch.Entries.Count -eq 8 -and @($batch.Entries|Where-Object {$_.SelectedTint -cne '#3DA7E2'}).Count -eq 0)
    foreach($item in $batch.Entries){
        $image=[Drawing.Bitmap]::new((Join-Path $out $item.OutputPng))
        $oracle=$library.ReadNative($item.Entry.Id,$item.SelectedContext,$false,'#3DA7E2')
        try{Check "$($item.Entry.Id) captured batch tint pixels bytehash and alpha match" ([DqixSymbolLibrary]::RgbaHash($image) -eq [DqixSymbolLibrary]::RgbaHash($oracle) -and (Get-FileHash (Join-Path $out $item.OutputPng)).Hash -eq $item.OutputSHA256)}finally{$image.Dispose();$oracle.Dispose()}
    }
    $browser.SetSharedQuery('obj-bt3-en-cell032')
    Check 'Filtered first diagnostic result auto-previews grayscale' ($browser.CurrentContextId -eq [DqixSymbolLibrary]::GrayscaleContext -and $browser.CurrentDiagnosticTint -eq 'grayscale')
    Check 'Designated diagnostic picks retained for the filtered diagnostic preview' ($browser.SelectionCount -eq 8 -and $null -ne $browser.Canvas.Image)
    Reject 'Wrong explicit context never substitutes a diagnostic palette' {$library.ReadNative('obj-bt3-en-cell032','wrong-context',$false).Dispose()}
    $context=$library.ById['obj-bt3-en-cell032'].Contexts[0];$consumer=$context.ConsumerProof
    try{
        $recipe=$json.DeserializeObject($consumer);$recipe['Cell']=33;$context.ConsumerProof=$json.Serialize($recipe)
        Reject 'Cross-cell diagnostic recipe rejected by context binding' {$library.ReadNative('obj-bt3-en-cell032',$context.Id,$false).Dispose()}
    }finally{$context.ConsumerProof=$consumer}
    $sourcePath=$rootFile.Path
    try{
        $corrupt="$run\corrupt-root.gp2";[IO.File]::WriteAllBytes($corrupt,[byte[]]@(0,1,2))
        $rootFile.Path=$corrupt.Substring($root.Length+1)
        Reject 'Actual corrupt source bytes cannot export cached diagnostic preview' {$browser.ExportCurrentPng("$run\exports")}
        Check 'Failed source export clears stale native preview and output' ($null -eq $browser.Canvas.Image -and !$button.Enabled -and $null -eq $browser.LastExportDirectory)
    }finally{$rootFile.Path=$sourcePath}
    $browser.SelectEntry('obj-bt3-en-cell032')
    $browser.SetSharedQuery('obj-bt3-en-cell031')
    Check 'Cell31 semantic user confidence never becomes inferred palette preview' ($null -eq $browser.Canvas.Image -and !$button.Enabled)
    $browser.SetSharedQuery('none-match-diagnostic')
    Reject 'Empty filter cannot export stale diagnostic image' {$browser.ExportCurrentPng("$run\exports")}
    $validation=Confirm-DqixSerializedProtectedInputs $root $map $protected
    $hashes=@{};foreach($name in @('DqixSymbols.cs','Build-DqixSymbolDiagnostics.ps1','Test-DqixSymbolDiagnostics.ps1','DqixTextureExport.cs','DqixTextureViewer.cs')){$hashes[$name]=(Get-FileHash ($(if (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf) { Join-Path $root $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $name) } ) }))).Hash}
    $receipt=@{Status='passed-source-bound-native-diagnostic-preview-and-export';PackageRelative=$PackageRelative;ManifestSHA256=$ManifestSHA256;ProtectedInputRecordRelative=$RecordRelative;ProtectedInputRecordSHA256=(Get-FileHash -LiteralPath (Join-Path $root $RecordRelative) -Algorithm SHA256).Hash;Assertions=$checks.Count;Checks=$checks.ToArray();CanonicalIdentitiesNavigated=$navigation;ProvenRgbaComparisons=$provenPixels;DiagnosticRgbaComparisons=$pixels;DiagnosticTransparentPixels=$transparent;DiagnosticOpaquePixels=$opaque;CurrentExports=$outputs.ToArray();CapturedTintBatchExport=$out.Substring($root.Length+1);ProtectedInputs=$map;ProtectedValidation=$validation;CodeHashes=$hashes;VisibleUiLaunched=$false;OwnerRestarted=$false;LauncherChanged=$false;NativePaletteProofAdded=$false}
    [IO.File]::WriteAllText("$run\completion.private.json",($receipt|ConvertTo-Json -Depth 25),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Status=$receipt.Status;Assertions=$checks.Count;CompletionRelative=$run.Substring($root.Length+1)+'\completion.private.json';CompletionSHA256=(Get-FileHash "$run\completion.private.json").Hash}
}finally{$browser.Dispose()}
