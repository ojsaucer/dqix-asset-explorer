<#
.SYNOPSIS
Checks the sealed font package binds with its reviewed pin and exports real glyph masks.
.DESCRIPTION
Rom-free test. Binds FONT_MASK_LIBRARY with the reviewed manifest pin, which is the constructor the
launcher calls for the sealed package, then exports one glyph from each of the three banks through the
same Export the font browser uses. Each written PNG must be a real image with a width, and the export
must write its verification file. A pin that does not match the manifest must be refused, so the
package cannot authenticate itself.
#>
[CmdletBinding()]
param([string]$TestRoot,[string]$Workspace='')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\font-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixFontLibrary' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }

$dataRoot = $PSScriptRoot
if([string]::IsNullOrWhiteSpace($Workspace)){$Workspace=[string]$env:DQIX_PREPARED_WORKSPACE}
if(![string]::IsNullOrWhiteSpace($Workspace)){$dataRoot=[IO.Path]::GetFullPath($Workspace)}
$package = Join-Path $dataRoot 'FONT_MASK_LIBRARY'
# The sealed package and the ROM banks it reads are both built from the ROM and are not committed, so a
# clean checkout has neither. Say so by name and stop: a skip is not a pass, and the gate prints every
# skip line with its suite.
$banks = Join-Path $dataRoot 'UNPACKED\data\data\pack_lv5\fi_s7.bin'
if (!(Test-Path -LiteralPath (Join-Path $package 'manifest.json')) -or !(Test-Path -LiteralPath $banks)) {
    $missing = @()
    if (!(Test-Path -LiteralPath (Join-Path $package 'manifest.json'))) { $missing += $package }
    if (!(Test-Path -LiteralPath $banks)) { $missing += $banks }
    Write-Host ('SKIP this checkout has no ROM-prepared font data (' + ($missing -join '; ') + '). The package and the banks it reads are built from the ROM and are not committed, so the pin, the entry counts, the three-bank export and the wrong-pin refusal did not run.')
    return
}
if(![string]::IsNullOrWhiteSpace($Workspace)){
    $checkpointPath=Join-Path $dataRoot 'checkpoint\viewer-checkpoint.json'
    if(!(Test-Path -LiteralPath $checkpointPath -PathType Leaf)){throw 'Prepared workspace checkpoint is missing.'}
    $checkpoint=Get-Content -LiteralPath $checkpointPath -Raw -Encoding UTF8|ConvertFrom-Json
    $fontPackage=@($checkpoint.ResourcePackages.Packages|Where-Object Kind -eq 'fonts')
    if($fontPackage.Count -ne 1){throw 'Prepared checkpoint must contain exactly one font resource package.'}
    $expectedManifestHash=[string]$fontPackage[0].ManifestSHA256
    Assert 'prepared checkpoint font package pin matches manifest' ((Get-FileHash -LiteralPath (Join-Path $package 'manifest.json') -Algorithm SHA256).Hash -ceq $expectedManifestHash)
}else{$expectedManifestHash=[DqixFontLibrary]::ManifestSHA256}
Assert 'the sealed package is available from the selected data root' $true
$manifestHash = (Get-FileHash -LiteralPath (Join-Path $package 'manifest.json') -Algorithm SHA256).Hash
Assert 'the manifest matches the reviewed pin' ($manifestHash -ceq $expectedManifestHash)

$fonts = [DqixFontLibrary]::new($dataRoot, $null, $expectedManifestHash)
Assert 'the library binds with the reviewed pin' ($fonts.PackageManifestSHA256 -ceq $expectedManifestHash)
Assert 'the package holds 539 entries' ($fonts.Manifest.EntryCount -eq 539)
Assert 'the package holds 537 masks' ($fonts.Manifest.PngCount -eq 537)

# One drawable glyph from each bank, the widest in the bank.
$ids = [Collections.Generic.List[string]]::new()
foreach ($bank in @('s7', 'me', 'f8')) {
    $widest = $null
    foreach ($entry in $fonts.Manifest.Entries) {
        if ($entry.Bank -cne $bank -or $entry.MetadataOnly) { continue }
        if ($null -eq $widest -or $entry.Width -gt $widest.Width) { $widest = $entry }
    }
    Assert ("bank {0} has a drawable glyph" -f $bank) ($null -ne $widest)
    if ($null -ne $widest) { $ids.Add($widest.Id) }
}
Assert 'three banks give three glyph ids' ($ids.Count -eq 3)

$out = $fonts.Export($ids.ToArray(), $run)
Assert 'the export folder exists' (Test-Path -LiteralPath $out)
Assert 'the export writes its verification file' (Test-Path -LiteralPath (Join-Path $out 'verification.json'))
Assert 'the export writes its record file' (Test-Path -LiteralPath (Join-Path $out 'font-export.json'))
Add-Type -AssemblyName System.Drawing
for ($i = 0; $i -lt $ids.Count; $i++) {
    $bank = @('s7', 'me', 'f8')[$i]
    $png = Join-Path $out ($bank + '-000.png')
    if (!(Test-Path -LiteralPath $png)) { $png = (Get-ChildItem -LiteralPath $out -Filter ($bank + '-*.png') | Select-Object -First 1).FullName }
    Assert ("bank {0} writes a PNG" -f $bank) ($null -ne $png -and (Test-Path -LiteralPath $png))
    $image = [Drawing.Image]::FromFile($png)
    try {
        Assert ("bank {0} PNG has a width" -f $bank) ($image.Width -gt 0)
        Assert ("bank {0} PNG has the bank height" -f $bank) ($image.Height -eq $(if ($bank -eq 'f8') { 8 } else { 12 }))
        $image.Dispose()
    } catch { Assert ("bank {0} PNG decodes as an image" -f $bank) $false }
}
$record = Get-Content -LiteralPath (Join-Path $out 'font-export.json') -Raw | ConvertFrom-Json
Assert 'the record names the exported ids' (@($record.Entries).Count -eq 3)
Assert 'the record keeps the exported ids' ((@($record.Entries | ForEach-Object { $_.Id }) -join '|') -eq ($ids -join '|'))

# The package may not authenticate itself: a pin that is not the manifest hash is refused.
$message = $null
try { [void][DqixFontLibrary]::new($dataRoot, $null, ('0' * 64)) } catch { $message = $_.Exception.Message }
Assert 'a wrong pin is refused' ($null -ne $message)
Assert 'the refusal names the hash' ($message -match 'hash|SHA|manifest')

Write-Host ("PASS: {0} sealed font package checks (pin, 539 entries, 537 masks, three-bank export, wrong pin refused)." -f $checks.Count)
