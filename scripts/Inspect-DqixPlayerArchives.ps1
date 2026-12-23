[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string[]]$ArchivePath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path @((Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),(Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs')) -ReferencedAssemblies @('System.Core')

function NativeSignature([byte[]]$Bytes) {
    if($null -eq $Bytes -or $Bytes.Length -lt 4){ return '' }
    return [Text.Encoding]::ASCII.GetString($Bytes,0,4)
}
function HashBytes([byte[]]$Bytes) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try { return (-join ($sha.ComputeHash($Bytes) | ForEach-Object { $_.ToString('x2') })) }
    finally { $sha.Dispose() }
}

$rows=[Collections.Generic.List[object]]::new()
foreach($path in $ArchivePath){
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){ throw "Archive not found: $path" }
    $bytes=[IO.File]::ReadAllBytes($path)
    $archive=[DqixGpcVerifier]::Read($bytes)
    $sourceHash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    foreach($member in $archive.Members){
        $rows.Add([ordered]@{
            schemaVersion=1
            archive=[IO.Path]::GetFileName($path)
            archiveSourceHash=$sourceHash
            memberName=$member.Name
            memberBytes=$member.Data.Length
            memberSourceHash=(HashBytes $member.Data)
            nativeSignature=(NativeSignature $member.Data)
            provenance='extracted'
            confidence='measured'
            semanticStatus='unknown'
        })
    }
}
$dir=Split-Path -Parent $OutputPath
if($dir -and !(Test-Path -LiteralPath $dir)){New-Item -ItemType Directory -Path $dir -Force|Out-Null}
$rows | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Host "Wrote $($rows.Count) player archive member rows: $OutputPath"
