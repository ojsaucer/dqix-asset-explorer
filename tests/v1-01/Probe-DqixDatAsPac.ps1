<#
.SYNOPSIS
Tests whether the three refused .dat files are Level-5 PAC containers.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED')
)
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..\..'
Push-Location $repo
try { . .\scripts\CompileAll2.ps1 | Out-Null } finally { Pop-Location }

foreach ($name in @('spell.dat', 'spell2.dat', 'battleaction.dat')) {
    $path = Join-Path $Root ('data\data\bin\' + $name)
    $bytes = [IO.File]::ReadAllBytes($path)
    "== {0}: {1} bytes, sha256 {2}" -f $name, $bytes.Length, (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    "   word at 64: {0}   word at 68: {1}   word at 72: {2}   word at 76: {3}" -f `
        ([BitConverter]::ToUInt32($bytes, 64)), ([BitConverter]::ToUInt32($bytes, 68)), `
        ([BitConverter]::ToUInt32($bytes, 72)), ([BitConverter]::ToUInt32($bytes, 76))
    try {
        $entries = [DqixGraphics]::ReadPac($bytes)
        "   ReadPac: {0} members" -f $entries.Count
        foreach ($entry in $entries) {
            "     [{0}] {1,-20} len {2,5} step {3,5}" -f $entry.Index, $entry.Name, $entry.Data.Length, $entry.Stride
        }
    } catch {
        "   ReadPac REFUSED: {0}" -f $_.Exception.Message
    }
    ""
}
