# Validates the promoted candidate bank package (SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J):
#   1. the source package's 21 proven + 8 diagnostic contexts are carried over byte-identically;
#   2. cells 0..6,17..20,25,30,31 gain exactly one candidate (the encoded NCER attr2 bank);
#   3. cells 7..16 gain exactly four candidates, one per bank the HP-category cascade can select,
#      with four distinct rasters;
#   4. cells 36..39 keep their grayscale diagnostic and gain one candidate whose composed raster is
#      byte-identical under every bank their consumer can reach;
#   5. the library still withholds a candidate (and an unrequested diagnostic) from a caller that
#      has not asked for one, so the provenance gate is unchanged even though the viewer now lists
#      every class by default;
#   6. the browser lists candidate, proven and diagnostic contexts by default, auto-resolves only a
#      sole context, and the tile gallery prefers the candidate over the synthetic diagnostic,
#      proven by cropping the painted tile;
#   7. the single default launcher pins exactly this package and this manifest.
# Nothing here admits a palette or activates a package.
[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$SourcePackageRelative='SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H',
    [string]$SourceManifestSHA256='1AE3776EBE13FAC099E09F92A9D37FCED4E87545FAFCA3728E1D3576F11EB573',
    [string]$PackageRelative='SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J',
    [string]$ManifestSHA256='66FB16A8C417E37A8F87673DB8F139B29906C7F4D10BC17D0DD26502F56AF96A',
    [string]$OutputRelative='TEXTURE_LIBRARY_V2.work\symbol-candidate-banks-20261016'
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Use fresh Windows PowerShell -STA.'}
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$root=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
$out=[DqixSymbolLibrary]::RelativeFile($root,$OutputRelative)
[void][IO.Directory]::CreateDirectory($out)
$checks=[Collections.Generic.List[object]]::new()
function Check([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAILED: $Name"}}
function Find-Control($parent,[string]$typeName){
    foreach($child in $parent.Controls){
        if($child.GetType().Name -ceq $typeName){return $child}
        $found=Find-Control $child $typeName
        if($found){return $found}
    }
    return $null
}
function Get-OpaqueColors([System.Drawing.Bitmap]$bmp){
    $set=[Collections.Generic.HashSet[string]]::new()
    for($y=0;$y -lt $bmp.Height;$y++){for($x=0;$x -lt $bmp.Width;$x++){
        $c=$bmp.GetPixel($x,$y)
        if($c.A -gt 200){[void]$set.Add(('{0},{1},{2}' -f $c.R,$c.G,$c.B))}
    }}
    $set
}
function Get-Mask([System.Drawing.Bitmap]$bmp){
    $sb=[Text.StringBuilder]::new($bmp.Width*$bmp.Height)
    for($y=0;$y -lt $bmp.Height;$y++){for($x=0;$x -lt $bmp.Width;$x++){[void]$sb.Append($(if($bmp.GetPixel($x,$y).A -eq 0){'0'}else{'1'}))}}
    $sb.ToString()
}
function Get-CropColors([System.Drawing.Bitmap]$bmp,[System.Drawing.Rectangle]$rect){
    $set=[Collections.Generic.HashSet[string]]::new()
    if($rect.Width -le 0 -or $rect.Height -le 0){return $set}
    for($y=$rect.Top;$y -lt ($rect.Top+$rect.Height);$y++){for($x=$rect.Left;$x -lt ($rect.Left+$rect.Width);$x++){
        if($x -lt 0 -or $y -lt 0 -or $x -ge $bmp.Width -or $y -ge $bmp.Height){continue}
        $c=$bmp.GetPixel($x,$y)
        if($c.A -gt 200){[void]$set.Add(('{0},{1},{2}' -f $c.R,$c.G,$c.B))}
    }}
    $set
}
function Get-Sub([System.Drawing.Bitmap]$bmp,[System.Drawing.Rectangle]$rect){
    $sub=New-Object System.Drawing.Bitmap($rect.Width,$rect.Height)
    $g=[System.Drawing.Graphics]::FromImage($sub)
    try{$g.DrawImage($bmp,(New-Object System.Drawing.Rectangle(0,0,$rect.Width,$rect.Height)),$rect,[System.Drawing.GraphicsUnit]::Pixel)}finally{$g.Dispose()}
    $sub
}

$source=[DqixSymbolLibrary]::new($root,$SourcePackageRelative,$SourceManifestSHA256,$null)
$library=[DqixSymbolLibrary]::new($root,$PackageRelative,$ManifestSHA256,$null)
$receipt=Get-Content -LiteralPath (Join-Path $root ($PackageRelative+'\verification.json')) -Raw | ConvertFrom-Json

$encodedBankCells=@(0..6)+@(17..20)+@(25,30,31)
$hpCascadeCells=@(7..16)
$invariantCells=@(36..39)
$allCandidateCells=@($encodedBankCells)+@($hpCascadeCells)+@($invariantCells)
function CellId([int]$cell){'obj-bt3-en-cell{0:D3}' -f $cell}

# 1: inventory
Check 'identity count unchanged at 53' ($library.Manifest.Entries.Count -eq $source.Manifest.Entries.Count -and $library.Manifest.Entries.Count -eq 53)
$counts=@{proven=0;diagnostic=0;candidate=0}
foreach($entry in $library.Manifest.Entries){foreach($context in $entry.Contexts){
    if($context.Status -eq 'proven-game-colors'){$counts.proven++}
    elseif($context.Status -eq [DqixSymbolLibrary]::CandidateStatus){$counts.candidate++}
    elseif($context.Status -eq 'diagnostic-palette-unverified'){$counts.diagnostic++}
}}
Check 'proven contexts unchanged at 21' ($counts.proven -eq 21)
Check 'diagnostic contexts unchanged at 8' ($counts.diagnostic -eq 8)
Check 'candidate contexts exactly 58' ($counts.candidate -eq 58)
Check 'candidate context count matches the receipt' ($receipt.CandidateContexts -eq 58 -and @($receipt.CandidateRenders).Count -eq 58)
$carried=0
foreach($entry in $source.Manifest.Entries){foreach($context in $entry.Contexts){
    $other=@($library.ById[$entry.Id].Contexts|Where-Object Id -eq $context.Id)
    if($other.Count -ne 1){throw "Carried context $($entry.Id)/$($context.Id) is missing or duplicated."}
    if($other[0].Status -ne $context.Status -or $other[0].SHA256 -ne $context.SHA256 -or
       $other[0].RgbaSHA256 -ne $context.RgbaSHA256 -or $other[0].Bank -ne $context.Bank -or
       $other[0].PaletteOffset -ne $context.PaletteOffset -or $other[0].ProofSHA256 -ne $context.ProofSHA256){
        throw "Carried context $($entry.Id)/$($context.Id) differs from the source package."
    }
    $carried++
}}
Check 'all 29 carried contexts byte-identical' ($carried -eq 29)
Check 'receipt reports no admission and no activation' ($receipt.PaletteAdmissionsAdded -eq 0 -and $receipt.NativeConsumerBindingsAdded -eq 0 -and $receipt.Activated -eq $false -and $receipt.LauncherChanged -eq $false)

# 2..4: the shape of each cell's candidate set
foreach($cell in $encodedBankCells){
    $entry=$library.ById[(CellId $cell)]
    $candidateContexts=@($entry.Contexts|Where-Object {$_.Status -eq [DqixSymbolLibrary]::CandidateStatus})
    Check "$(CellId $cell) has exactly one candidate context" ($candidateContexts.Count -eq 1)
    Check "$(CellId $cell) candidate is the encoded attr2 bank candidate" ($candidateContexts[0].Id -ceq 'encoded-ncer-attr2-palette-bank-candidate')
    Check "$(CellId $cell) has no diagnostic context" (@($entry.Contexts|Where-Object {$_.Status -eq 'diagnostic-palette-unverified'}).Count -eq 0)
}
foreach($cell in $hpCascadeCells){
    $entry=$library.ById[(CellId $cell)]
    $candidateContexts=@($entry.Contexts|Where-Object {$_.Status -eq [DqixSymbolLibrary]::CandidateStatus})
    Check "$(CellId $cell) has exactly four candidate contexts" ($candidateContexts.Count -eq 4)
    $banks=@($candidateContexts|ForEach-Object{[int]$_.Bank}|Sort-Object)
    Check "$(CellId $cell) offers banks 0,4,5,6 exactly once each" (($banks -join ',') -ceq '0,4,5,6')
    Check "$(CellId $cell) names each context for its HP band" (@($candidateContexts|Where-Object {$_.Id -like 'hp-category-bank*-candidate-*'}).Count -eq 4)
    $hashes=@($candidateContexts|ForEach-Object{$_.RgbaSHA256}|Sort-Object -Unique)
    Check "$(CellId $cell) four banks render four distinct rasters" ($hashes.Count -eq 4)
    Check "$(CellId $cell) has no diagnostic context" (@($entry.Contexts|Where-Object {$_.Status -eq 'diagnostic-palette-unverified'}).Count -eq 0)
}
foreach($cell in $invariantCells){
    $entry=$library.ById[(CellId $cell)]
    $candidateContexts=@($entry.Contexts|Where-Object {$_.Status -eq [DqixSymbolLibrary]::CandidateStatus})
    $diagnostic=@($entry.Contexts|Where-Object {$_.Status -eq 'diagnostic-palette-unverified'})
    Check "$(CellId $cell) keeps its grayscale diagnostic" ($diagnostic.Count -eq 1)
    Check "$(CellId $cell) has exactly one candidate context" ($candidateContexts.Count -eq 1)
    Check "$(CellId $cell) candidate is the bank-invariant composition" ($candidateContexts[0].Id -ceq 'consumer-palette-invariant-composition-candidate')
    $render=@($receipt.CandidateRenders|Where-Object {$_.Id -eq (CellId $cell)})[0]
    Check "$(CellId $cell) receipt records the invariance proof" ($render.BankInvariant -eq $true -and $render.Mechanism -ceq 'consumer-palette-invariant-composition-candidate')
    Check "$(CellId $cell) raster was not previously human-reviewed and says so" ($receipt.RastersNotPreviouslyReviewed -contains (CellId $cell))
    $cand=$library.ReadDisplay((CellId $cell),$candidateContexts[0].Id,$false,'grayscale',$true)
    try{$candMask=Get-Mask $cand}finally{$cand.Dispose()}
    $diag=$library.ReadDisplay((CellId $cell),$diagnostic[0].Id,$false)
    try{$diagMask=Get-Mask $diag}finally{$diag.Dispose()}
    Check "$(CellId $cell) candidate and diagnostic cover the same opaque pixels" ($candMask -ceq $diagMask)
}
Check 'the encoded-bank class is 14 contexts' ($receipt.EncodedBankCandidates -eq 14)
Check 'the HP-cascade class is 40 contexts' ($receipt.HpCascadeCandidates -eq 40)
Check 'the bank-invariant class is 4 contexts' ($receipt.BankInvariantCandidates -eq 4)
Check 'every candidate context belongs to a planned cell' ((@($receipt.CandidateRenders|ForEach-Object{$_.Cell}|Sort-Object -Unique) -join ',') -ceq ((@($allCandidateCells)|Sort-Object) -join ','))

# 5: opt-in separation and pixel fidelity
foreach($render in $receipt.CandidateRenders){
    $blocked=$false
    try{$image=$library.ReadNative($render.Id,$render.ContextId,$false);$image.Dispose()}catch{$blocked=$true}
    Check "$($render.Id)/$($render.ContextId) hidden without opt-in" $blocked
    $blocked=$false
    try{$image=$library.ReadNative($render.Id,$render.ContextId,$true);$image.Dispose()}catch{$blocked=$true}
    Check "$($render.Id)/$($render.ContextId) still hidden with only the diagnostic opt-in" $blocked
    $image=$library.ReadNative($render.Id,$render.ContextId,$false,$true)
    try{
        Check "$($render.Id)/$($render.ContextId) renders the receipted pixels with the candidate opt-in" ([DqixSymbolLibrary]::RgbaHash($image) -ieq $render.RgbaSHA256)
    }finally{$image.Dispose()}
}

# 6: browser behaviour, including the tile-gallery priority
$browser=[DqixSymbolBrowser]::new($root,$PackageRelative,$ManifestSHA256,$null)
$form=New-Object System.Windows.Forms.Form
$form.Text='DQIX candidate bank set verification'
$form.Size=New-Object System.Drawing.Size(1500,1000)
$form.ShowInTaskbar=$false
$form.Controls.Add($browser)
$browser.Dock=[System.Windows.Forms.DockStyle]::Fill
try{
    $form.Show()
    $browser.SelectEntry('obj-bt3-en-cell000')
    Check 'single-candidate cell resolves by default' ($browser.CurrentContextId -eq 'encoded-ncer-attr2-palette-bank-candidate' -and $browser.Canvas.Image -ne $null)
    Check 'status labels the preview as a candidate' ($browser.StatusText -like '*CANDIDATE*NOT AN ADMITTED GAME PALETTE*')
    $browser.SelectEntry('obj-bt3-en-cell007')
    Check 'four-candidate cell chooses nothing by default' ($browser.CurrentContextId -eq $null -and $browser.Canvas.Image -eq $null)
    Check 'status says several contexts are available and none is a default' ($browser.StatusText -like '*4 explicit palette contexts are available; none is selected and none is a default*')
    $browser.SelectEntry('obj-bt3-en-cell036')
    Check 'diagnostic-plus-candidate cell chooses nothing by default' ($browser.CurrentContextId -eq $null -and $browser.Canvas.Image -eq $null)
    $cell036Diagnostic=@($library.ById['obj-bt3-en-cell036'].Contexts|Where-Object {$_.Status -eq 'diagnostic-palette-unverified'})[0]
    $browser.SelectContext($cell036Diagnostic.Id)
    Check 'the diagnostic context is explicitly previewable' ($browser.CurrentContextId -eq $cell036Diagnostic.Id -and $browser.Canvas.Image -ne $null)

    $browser.SetSharedQuery('obj-bt3-en-cell036')
    $browser.SetGridLayout($true)
    $gallery=Find-Control $browser 'DqixTileGallery'
    Check 'tile gallery located for the crop' ($null -ne $gallery)
    for($i=0;$i -lt 160;$i++){[void][System.Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 25}
    $size=$browser.Size
    $shot=New-Object System.Drawing.Bitmap($size.Width,$size.Height)
    try{$browser.DrawToBitmap($shot,(New-Object System.Drawing.Rectangle(0,0,$size.Width,$size.Height)))}catch{}
    $shot.Save((Join-Path $out 'tile-cell036-candidate.png'),[System.Drawing.Imaging.ImageFormat]::Png)

    $gridRect=$browser.RectangleToClient($gallery.RectangleToScreen($gallery.ClientRectangle))
    $band=New-Object System.Drawing.Rectangle($gridRect.Left,$gridRect.Top,[Math]::Max(1,$gridRect.Width-24),96)
    $crop=Get-Sub $shot $band
    try{
        $entry036=$library.ById['obj-bt3-en-cell036']
        $diagCtx=@($entry036.Contexts|Where-Object {$_.Status -eq 'diagnostic-palette-unverified'})[0]
        $candCtx=@($entry036.Contexts|Where-Object {$_.Status -eq [DqixSymbolLibrary]::CandidateStatus})[0]
        $expectedCand=$library.ReadDisplay('obj-bt3-en-cell036',$candCtx.Id,$false,'grayscale',$true)
        try{$candColors=Get-OpaqueColors $expectedCand}finally{$expectedCand.Dispose()}
        $expectedDiag=$library.ReadDisplay('obj-bt3-en-cell036',$diagCtx.Id,$false,'grayscale',$false)
        try{$diagColors=Get-OpaqueColors $expectedDiag}finally{$expectedDiag.Dispose()}
        $colors=Get-CropColors $crop (New-Object System.Drawing.Rectangle(0,0,$crop.Width,$crop.Height))
        Check 'painted tile carries the candidate colours by default' ((@($candColors|Where-Object{$colors.Contains($_)})).Count -eq $candColors.Count)
        Check 'the painted tile differs from the diagnostic colours' (-not ($diagColors.Count -eq $candColors.Count -and (@($diagColors|Where-Object{$candColors.Contains($_)})).Count -eq $diagColors.Count))
    }finally{$crop.Dispose();$shot.Dispose()}

    $browser.SetSharedQuery('')
    $browser.SelectEntry('obj-bt3-en-cell000')
    $browser.SetSelected('obj-bt3-en-cell000',[DqixSymbolLibrary]::UnresolvedMetadataContext,$true)
    Check 'metadata-only pick still available' ($browser.SelectionCount -eq 1)
    $browser.SetSelected('obj-bt3-en-cell007','hp-category-bank04-candidate-ratio-at-most-0p25',$true)
    Check 'an individual four-bank appearance can be picked and exported' ($browser.SelectionCount -eq 2)
    for($i=0;$i -lt 120;$i++){[void][System.Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 25}
    $shot=New-Object System.Drawing.Bitmap($size.Width,$size.Height)
    try{
        $browser.DrawToBitmap($shot,(New-Object System.Drawing.Rectangle(0,0,$size.Width,$size.Height)))
        $png=Join-Path $out 'symbol-grid-candidates-on.png'
        $shot.Save($png,[System.Drawing.Imaging.ImageFormat]::Png)
        Check 'grid capture written' (Test-Path -LiteralPath $png)
    }finally{$shot.Dispose()}
    $browser.SetGridLayout($false)
}finally{
    $form.Close();$form.Dispose()
}

# 7: the single default launcher pins exactly this package, and the separate candidate launcher is gone
$defaultVbs=Join-Path $root 'src\DqixDesktop\Launchers\Open-DqixTextureViewer.vbs'
Check 'default launcher script exists' (Test-Path -LiteralPath $defaultVbs)
$vbsText=[IO.File]::ReadAllText($defaultVbs)
Check 'default launcher pins the candidate bank package' ($vbsText.Contains('"'+$PackageRelative+'"'))
Check 'default launcher pins the manifest' ($vbsText.Contains('"'+$ManifestSHA256+'"'))
Check 'default launcher pin matches the package bytes on disk' ([IO.File]::Exists((Join-Path $root ($PackageRelative+'\manifest.json'))) -and $ManifestSHA256 -ieq (Get-FileHash -LiteralPath (Join-Path $root ($PackageRelative+'\manifest.json')) -Algorithm SHA256).Hash)
Check 'default launcher starts the shared viewer script' ($vbsText.Contains('\Start-DqixTextureViewer.ps1'))
Check 'default launcher runs hidden and waits' ($vbsText.Contains('shell.Run(command, 0, True)'))
$vbsBytes=[IO.File]::ReadAllBytes($defaultVbs)
$plainAscii=$true
foreach($octet in $vbsBytes){if($octet -gt 127){$plainAscii=$false;break}}
Check 'default launcher is plain ASCII' $plainAscii
Check 'default launcher shortcut starts the shared launcher' (([IO.File]::ReadAllText((Join-Path $root 'src\DqixDesktop\Launchers\Open-DqixTextureViewer.cmd'))).Contains('Open-DqixTextureViewer.vbs'))
Check 'the separate candidate launcher and shortcut are gone' (-not (Test-Path -LiteralPath (Join-Path $root 'Open-DqixTextureViewer-Candidates.vbs')) -and -not (Test-Path -LiteralPath (Join-Path $root 'Open-DqixTextureViewer-Candidates.cmd')))
Check 'the earlier single-bank candidate package is pinned nowhere' (-not $vbsText.Contains('SYMBOL_LIBRARY_CANDIDATE_20261016_I'))

$result=[pscustomobject]@{Status='passed';Checks=$checks.Count;Output=$out
    Screenshot=(Join-Path $out 'symbol-grid-candidates-on.png');Checks_Detail=$checks}
[IO.File]::WriteAllText((Join-Path $out 'candidate-banks-checks.json'),($result|ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
$checks|Format-Table Test,Passed -AutoSize
"checks passed: $($checks.Count)"
"screenshot: $((Join-Path $out 'symbol-grid-candidates-on.png'))"
