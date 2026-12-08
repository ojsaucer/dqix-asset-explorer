Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (!('DqixAssetContainers' -as [type])) { Add-Type -Path @("$PSScriptRoot\DqixLzDecompressor.cs","$PSScriptRoot\DqixGp2Extractor.cs","$PSScriptRoot\DqixGpcVerifier.cs","$PSScriptRoot\DqixAssetContainers.cs") }
Add-Type -AssemblyName System.Drawing
if (!('DqixGraphics' -as [type])) { Add-Type -Path "$PSScriptRoot\DqixGraphics.cs" -ReferencedAssemblies System.Drawing }
$assertions=0
function Assert([bool]$Condition,[string]$Message) {
    if (!$Condition) { throw $Message }; $script:assertions++
}
$literal=[byte[]]@(16,4,0,0,0,66,77,68,48)
$decoded=[DqixAssetContainers]::DecodeLz10($literal)
Assert ([DqixAssetContainers]::Signature($decoded) -eq 'BMD0') 'LZ10 literal fixture'
$failed=$false
try { $null=[DqixAssetContainers]::DecodeLz10([byte[]]@(16,4,0,0,128,0,0)) }
catch { $failed=$true }
Assert $failed 'Invalid backreference must fail'
$actual=[IO.File]::ReadAllBytes("$PSScriptRoot\TEXTURE_EXPORT\assets\a039637\files\b003a.cchr")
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
    $raw=[IO.File]::ReadAllBytes("$PSScriptRoot\UNPACKED\data\data\$source")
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
