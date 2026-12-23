# Validates the first additive candidate class (SYMBOL_LIBRARY_CANDIDATE_20261016_I, superseded by
# SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J):
#   1. the source package's 21 proven + 8 diagnostic contexts are carried over byte-identically;
#   2. exactly the 24 context-less identities gained exactly one candidate context;
#   3. the library still withholds a candidate (and an unrequested diagnostic) from a caller that
#      has not asked for one, so the provenance gate is unchanged;
#   4. the explicit "unresolved metadata only" pick still works for those identities;
#   5. the browser preview and tile grid resolve the sole candidate by default, and the rendered
#      grid is written to disk as visual evidence;
#   6. the single default launcher pins a successor package, not this superseded one.
# Nothing here admits a palette or activates a package.
[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$SourcePackageRelative='SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H',
    [string]$SourceManifestSHA256='1AE3776EBE13FAC099E09F92A9D37FCED4E87545FAFCA3728E1D3576F11EB573',
    [string]$PackageRelative='SYMBOL_LIBRARY_CANDIDATE_20261016_I',
    [string]$ManifestSHA256='92313BE73523A3E854E1EF9CB312ABD395CA7EAECCC1AB4EBAAE573BA377A307',
    [string]$OutputRelative='TEXTURE_LIBRARY_V2.work\symbol-candidate-class-20261016'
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

$source=[DqixSymbolLibrary]::new($root,$SourcePackageRelative,$SourceManifestSHA256,$null)
$library=[DqixSymbolLibrary]::new($root,$PackageRelative,$ManifestSHA256,$null)

$targets=@(0..20)+@(25,30,31)
$expectedIds=@($targets|ForEach-Object{"obj-bt3-en-cell{0:D3}" -f $_})

# 1/2: inventory and carry-over
Check 'identity count unchanged' ($library.Manifest.Entries.Count -eq $source.Manifest.Entries.Count -and $library.Manifest.Entries.Count -eq 53)
$counts=@{proven=0;diagnostic=0;candidate=0}
foreach($entry in $library.Manifest.Entries){foreach($context in $entry.Contexts){
    if($context.Status -eq 'proven-game-colors'){$counts.proven++}
    elseif($context.Status -eq [DqixSymbolLibrary]::CandidateStatus){$counts.candidate++}
    elseif($context.Status -eq 'diagnostic-palette-unverified'){$counts.diagnostic++}
}}
Check 'proven contexts unchanged at 21' ($counts.proven -eq 21)
Check 'diagnostic contexts unchanged at 8' ($counts.diagnostic -eq 8)
Check 'candidate contexts exactly 24' ($counts.candidate -eq 24)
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
$candidateIds=@($library.Manifest.Entries|Where-Object {$_.Contexts.Length -eq 1 -and $_.Contexts[0].Status -eq [DqixSymbolLibrary]::CandidateStatus}|ForEach-Object{$_.Id})
Check 'candidate identities are exactly the context-less set' (($candidateIds -join ',') -ceq ($expectedIds -join ','))
foreach($id in $expectedIds){
    $entry=$library.ById[$id]
    Check "$id has no proven/diagnostic context" (@($entry.Contexts|Where-Object {$_.Status -ne [DqixSymbolLibrary]::CandidateStatus}).Count -eq 0)
    Check "$id keeps its explicit unresolved blocker" (-not [string]::IsNullOrEmpty($entry.UnresolvedReason))
}

# 3: opt-in separation and pixel fidelity
$receipt=Get-Content -LiteralPath (Join-Path $root ($PackageRelative+'\verification.json')) -Raw | ConvertFrom-Json
foreach($render in $receipt.CandidateRenders){
    $blocked=$false
    try{$image=$library.ReadNative($render.Id,$render.ContextId,$false);$image.Dispose()}catch{$blocked=$true}
    Check "$($render.Id) hidden without opt-in" $blocked
    $blocked=$false
    try{$image=$library.ReadNative($render.Id,$render.ContextId,$true);$image.Dispose()}catch{$blocked=$true}
    Check "$($render.Id) still hidden with only the diagnostic opt-in" $blocked
    $image=$library.ReadNative($render.Id,$render.ContextId,$false,$true)
    try{
        Check "$($render.Id) renders the receipted pixels with the candidate opt-in" ([DqixSymbolLibrary]::RgbaHash($image) -ieq $render.RgbaSHA256)
    }finally{$image.Dispose()}
}

# 4: the metadata-only pick survives for an identity that now carries a candidate
$browser=[DqixSymbolBrowser]::new($root,$PackageRelative,$ManifestSHA256,$null)
$form=New-Object System.Windows.Forms.Form
$form.Text='DQIX candidate class verification'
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
    Check 'consumer-overridden cell is named as not effective' ($browser.CurrentContextId -eq 'encoded-ncer-attr2-palette-bank-candidate-consumer-override-not-effective')
    $browser.SetSelected('obj-bt3-en-cell000',[DqixSymbolLibrary]::UnresolvedMetadataContext,$true)
    Check 'metadata-only pick still available' ($browser.SelectionCount -eq 1)
    # visual evidence: the tile grid with candidates ON, painted to a bitmap
    $browser.SelectEntry('obj-bt3-en-cell000')
    $browser.SetGridLayout($true)
    for($i=0;$i -lt 240;$i++){
        [void][System.Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 25
    }
    $size=$browser.Size
    if($size.Width -lt 100 -or $size.Height -lt 100){throw 'Browser surface is too small to capture.'}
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

# 6: the single default launcher pins the successor candidate package, and this superseded package is
# pinned nowhere. The successor's own test pins its coordinates exactly.
$defaultVbs=Join-Path $root 'src\DqixDesktop\Launchers\Open-DqixTextureViewer.vbs'
Check 'default launcher script exists' (Test-Path -LiteralPath $defaultVbs)
$vbsText=[IO.File]::ReadAllText($defaultVbs)
$pinnedPackage=[regex]::Match($vbsText,'-SymbolPackageRelative ""([^""]+)""').Groups[1].Value
$pinnedManifest=[regex]::Match($vbsText,'-SymbolManifestSHA256 ""([^""]+)""').Groups[1].Value
Check 'default launcher pins a package' ($pinnedPackage.Length -gt 0)
Check 'default launcher pins a manifest hash' ($pinnedManifest.Length -eq 64)
Check 'default launcher pin matches the package bytes on disk' ([IO.File]::Exists((Join-Path $root ($pinnedPackage+'\manifest.json'))) -and $pinnedManifest -ieq (Get-FileHash -LiteralPath (Join-Path $root ($pinnedPackage+'\manifest.json')) -Algorithm SHA256).Hash)
Check 'default launcher no longer pins this superseded package' ($pinnedPackage -cne $PackageRelative)
Check 'default launcher starts the shared viewer script' ($vbsText.Contains('\Start-DqixTextureViewer.ps1'))
Check 'default launcher runs hidden and waits' ($vbsText.Contains('shell.Run(command, 0, True)'))
$vbsBytes=[IO.File]::ReadAllBytes($defaultVbs)
$plainAscii=$true
foreach($octet in $vbsBytes){if($octet -gt 127){$plainAscii=$false;break}}
Check 'default launcher is plain ASCII' $plainAscii
Check 'the separate candidate launcher is gone' (-not (Test-Path -LiteralPath (Join-Path $root 'Open-DqixTextureViewer-Candidates.vbs')))

$result=[pscustomobject]@{Status='passed';Checks=$checks.Count;Output=$out
    Screenshot=(Join-Path $out 'symbol-grid-candidates-on.png');Checks_Detail=$checks}
[IO.File]::WriteAllText((Join-Path $out 'candidate-class-checks.json'),($result|ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
$checks|Format-Table Test,Passed -AutoSize
"checks passed: $($checks.Count)"
"screenshot: $((Join-Path $out 'symbol-grid-candidates-on.png'))"
