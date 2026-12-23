Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (!('DqixAssetContainers' -as [type])) { Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGp2Extractor.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs") }
Add-Type -AssemblyName System.Drawing
# ReadPac has a NARC branch, so the NARC reader must compile beside it.
if (!('DqixGraphics' -as [type])) { Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs","$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs") -ReferencedAssemblies System.Drawing }
$assertions=0
function Assert([bool]$Condition,[string]$Message) {
    if (!$Condition) { throw $Message }; $script:assertions++
}
# The fixture is a real cchr from a prepared build. Its asset folder id differs per build (a039637 in
# the export this suite was written against, a039639 in the current build), so the file is resolved by
# name. When no prepared tree holds it, the suite skips loudly with the paths it looked in instead of
# failing on a missing export folder.
$cchr=@(Get-ChildItem -Path (Join-Path $PSScriptRoot 'TEXTURE_EXPORT\assets') -Filter 'b003a.cchr' -Recurse -File -ErrorAction SilentlyContinue)
if (!$cchr.Count) { $cchr=@(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA') -Filter 'b003a.cchr' -Recurse -File -ErrorAction SilentlyContinue) }
$unpackedRoot=Join-Path $PSScriptRoot 'UNPACKED'
if (!(Test-Path -LiteralPath (Join-Path $unpackedRoot 'data\data\ani\bg_qm.pac'))) {
    $prepared=@(Get-ChildItem -Path (Join-Path $PSScriptRoot 'DQIX_DATA') -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'UNPACKED' } |
        Where-Object { Test-Path -LiteralPath (Join-Path $_ 'data\data\ani\bg_qm.pac') })
    if ($prepared.Count) { $unpackedRoot=$prepared[0] }
}
if (!$cchr.Count -or !(Test-Path -LiteralPath (Join-Path $unpackedRoot 'data\data\ani\bg_qm.pac'))) {
    Write-Output ('SKIPPED: Test-DqixAssetContainers.ps1 needs TEXTURE_EXPORT\assets\*\files\b003a.cchr and UNPACKED\data\data\ani\bg_qm.pac; looked under "' + $PSScriptRoot + '" and "' + (Join-Path $PSScriptRoot 'DQIX_DATA') + '".')
    return
}
$cchrPath=$cchr[0].FullName
$literal=[byte[]]@(16,4,0,0,0,66,77,68,48)
$decoded=[DqixAssetContainers]::DecodeLz10($literal)
Assert ([DqixAssetContainers]::Signature($decoded) -eq 'BMD0') 'LZ10 literal fixture'
$failed=$false
try { $null=[DqixAssetContainers]::DecodeLz10([byte[]]@(16,4,0,0,128,0,0)) }
catch { $failed=$true }
Assert $failed 'Invalid backreference must fail'
$actual=[IO.File]::ReadAllBytes($cchrPath)
$narc=[DqixAssetContainers]::DecodeLz10($actual)
Assert ([DqixAssetContainers]::Signature($narc) -eq 'NARC') 'Enemy cchr decoded signature'
$members=[DqixAssetContainers]::ReadNarc($narc)
Assert ($members.Count -gt 0) 'Actual nested NARC member count'
foreach ($member in $members) {
    Assert ($member.Length -eq $member.Data.Length) 'NARC member length preserved'
}
$bad=[byte[]]$narc.Clone()
$bad[8]=0
$failed=$false
try { $null=[DqixAssetContainers]::ReadNarc($bad) } catch { $failed=$true }
Assert $failed 'NARC invalid declared length must fail'
foreach ($source in @('ani\bg_qm.pac','menu\bg_lv5.pac')) {
    $raw=[IO.File]::ReadAllBytes((Join-Path $unpackedRoot "data\data\$source"))
    $pac=[DqixGraphics]::ReadPac($raw)
    Assert ($pac.Count -gt 0) 'Actual CP932-named PAC parses with bounded strides'
    foreach ($entry in $pac) {
        Assert ($entry.NameBytes.Length -eq 64) 'Exact fixed-width PAC name bytes retained'
        Assert ($entry.DataOffset+$entry.Data.Length -le $raw.Length) 'PAC member range lies within source'
        $decoded=[Text.Encoding]::GetEncoding(932).GetString($entry.NameBytes).Split([char]0)[0]
        Assert ($decoded -ceq $entry.Name) 'PAC display name has exact CP932 interpretation'
    }
}
Write-Host "$assertions container assertions passed."
