<#
.SYNOPSIS
Discovers Nitro resources behind LZ10 and nested NARC independent of filenames.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string[]]$SourceArchives = @('data\pack_lv5\enemy.gp2'),
    [ValidateRange(1,16)][int]$MaxDepth = 8
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (!('DqixAssetContainers' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs" }
Add-Type -AssemblyName System.Drawing
if (!('DqixGraphics' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing }
$output=[IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Choose a fresh recovery directory: $output" }
[IO.Directory]::CreateDirectory("$output\decoded") | Out-Null
$records=[Collections.Generic.List[object]]::new()
$reviews=[Collections.Generic.List[object]]::new()
$sequence=0
function Inspect-Resource([byte[]]$Bytes, $RootRecord, [string]$Source, [string]$Chain, [string]$Context, [int]$Depth) {
    if ($Depth -gt $MaxDepth) { throw 'Wrapper nesting exceeds the configured limit.' }
    $magic=[DqixAssetContainers]::Signature($Bytes)
    if ($magic -in @('BMD0','BTX0','BTP0')) {
        $script:sequence++
        $extension=@{ BMD0='.nsbmd'; BTX0='.nsbtx'; BTP0='.nsbtp' }[$magic]
        $path="$output\decoded\r{0:D7}{1}" -f $script:sequence,$extension
        [IO.File]::WriteAllBytes($path,$Bytes)
        $key='WRAPPED:' + [DqixAssetContainers]::Hash([Text.Encoding]::UTF8.GetBytes($Source))
        $records.Add([pscustomobject]@{
            Key=$key; Source=$Source; Path=$RootRecord.Path; Decoded=$path; Parent=$Context
            Status='recovered-nitro'; Canonical=''; Context=$Context; IsNitro=$true
            WrapperChain=$Chain; RootOriginalId='TEXTURE_EXPORT:'+$RootRecord.Id
            DecodedSHA256=[DqixAssetContainers]::Hash($Bytes)
        })
    }
    elseif ($magic -eq 'NARC') {
        $containerHash=[DqixAssetContainers]::Hash([Text.Encoding]::UTF8.GetBytes($Source))
        foreach ($member in [DqixAssetContainers]::ReadNarc($Bytes)) {
            $name='member[{0:D4}]' -f $member.Index
            $step=[ordered]@{ Type='NARC'; Index=$member.Index; Offset=$member.Offset; Length=$member.Length }
            Inspect-Resource $member.Data $RootRecord ($Source+' > '+$name) `
                ($Chain+'|'+($step|ConvertTo-Json -Compress)) ('WRAPPED:container:'+ $containerHash) ($Depth+1)
        }
    }
    elseif ($Bytes.Length -ge 4 -and $Bytes[0] -eq 16) {
        $decoded=[DqixAssetContainers]::DecodeLz10($Bytes)
        Inspect-Resource $decoded $RootRecord ($Source+' > LZ10') ($Chain+'|{"Type":"LZ10"}') $Context ($Depth+1)
    }
    elseif ($magic -notin @('BCA0','BTA0','BMA0','BVA0')) {
        $reviews.Add([pscustomobject]@{
            Source=$Source; SourcePath=$RootRecord.Path; OriginalId='TEXTURE_EXPORT:'+$RootRecord.Id
            Reason='Opaque wrapped member remains unresolved; signature hex '+[BitConverter]::ToString($Bytes,0,[Math]::Min(8,$Bytes.Length))
        })
    }
}
$inventory=@(Import-Csv -LiteralPath "$PSScriptRoot\TEXTURE_EXPORT\files.csv")
$examined=0
foreach ($row in $inventory) {
    if ($row.Status -ne 'unresolved') { continue }
    if ($SourceArchives.Count -gt 0 -and ($row.Source -split ' > ')[0] -cnotin $SourceArchives) { continue }
    $bytes=[IO.File]::ReadAllBytes($row.Path)
    # Header overlap is not enough to rule out compression: validate the entire SPR.
    $validSprite=$false
    $spriteError=''
    if ($bytes.Length -ge 4 -and $bytes[0] -eq 16 -and $bytes[1] -eq 0 -and $bytes[2] -in @(3,4) -and $bytes[3] -eq 0) {
        try { $null=[DqixGraphics]::ReadSprite($bytes); $validSprite=$true }
        catch {
            $spriteError='; overlapping SPR header failed validation: '+$_.Exception.Message
            Write-Verbose ($row.Source+$spriteError)
        }
    }
    if ($bytes.Length -ge 4 -and $bytes[0] -eq 16 -and !$validSprite) {
        $examined++
        try { Inspect-Resource $bytes $row $row.Source '' ('TEXTURE_EXPORT:'+ $row.Parent) 0 }
        catch {
            $reviews.Add([pscustomobject]@{ Source=$row.Source; SourcePath=$row.Path
                OriginalId='TEXTURE_EXPORT:'+$row.Id; Reason='Wrapper recovery failed: '+$_.Exception.Message+$spriteError })
        }
    }
}
if ($records.Count -gt 0) { $records|Export-Csv -LiteralPath "$output\resources.csv" -NoTypeInformation -Encoding UTF8 }
else { throw 'No Nitro resources recovered; inspect source selection and headers.' }
if ($reviews.Count -gt 0) { $reviews|Export-Csv -LiteralPath "$output\review.csv" -NoTypeInformation -Encoding UTF8 }
else { '"Source","SourcePath","OriginalId","Reason"'|Set-Content -LiteralPath "$output\review.csv" -Encoding UTF8 }
[ordered]@{ WrapperSourcesExamined=$examined; NitroResources=$records.Count; ReviewItems=$reviews.Count
    FullGameCompletenessClaimed=$false; SourceArchives=$SourceArchives } |
    ConvertTo-Json | Set-Content -LiteralPath "$output\summary.json" -Encoding UTF8
Get-Content -LiteralPath "$output\summary.json"
