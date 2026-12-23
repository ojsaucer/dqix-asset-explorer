<#
.SYNOPSIS
Shows what bin\apinfo.bin holds around the one 0x67 row.

.DESCRIPTION
Reads the file with the script reader, counts its opcodes, and prints the first
three instructions of each opcode with their arguments. It also counts the string
arguments that are dotted addresses or 16-byte hex values, so the one 0x67 row can
be placed next to the rows that surround it.
#>
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED')
)
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..\..'
Push-Location $repo
try {
    . .\scripts\CompileAll2.ps1 | Out-Null
    if (-not ('DqixLzDecompressor' -as [type])) { Add-Type -Path (Join-Path $repo 'src\DqixDesktop\Containers\DqixLzDecompressor.cs') }
} finally { Pop-Location }

$census = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixScriptOpcodeCensus.ps1') -Raw
foreach ($function in @('Read-ScriptBound', 'Try-Lz')) {
    $m = [regex]::Match($census, "(?ms)^function $function \{.*?^\}")
    if (-not $m.Success) { throw "function $function not found in the census script." }
    Invoke-Expression $m.Value
}

$path = Join-Path $Root 'data\data\bin\apinfo.bin'
$data = [IO.File]::ReadAllBytes($path)
$read = Read-ScriptBound -B $data -Label 'apinfo.bin'
if (-not $read.Ok) {
    $expanded = Try-Lz $data
    if ($null -eq $expanded) { throw ('apinfo.bin refused: ' + $read.Why) }
    $read = Read-ScriptBound -B $expanded -Label 'apinfo.bin'
    if (-not $read.Ok) { throw ('apinfo.bin refused after LZ: ' + $read.Why) }
}
"apinfo.bin: {0} bytes; {1} instructions" -f $data.Length, $read.Instructions.Count

$counts = @{}
$shown = @{}
$strings = 0
$dotted = 0
$hex32 = 0
foreach ($ins in $read.Instructions) {
    $op = '0x' + $ins.Opcode.ToString('x2')
    if (-not $counts.ContainsKey($op)) { $counts[$op] = 0; $shown[$op] = 0 }
    $counts[$op]++
    foreach ($a in $ins.Args) {
        if ($a -isnot [string] -or $a -eq '') { continue }
        $strings++
        if ($a -match '^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$') { $dotted++ }
        if ($a -match '^[0-9A-Fa-f]{32}$') { $hex32++ }
    }
    if ($shown[$op] -lt 3) {
        $shown[$op]++
        $parts = New-Object System.Collections.ArrayList
        foreach ($a in $ins.Args) { [void]$parts.Add([string]$a) }
        "  {0} ({1})" -f $op, ($parts -join ', ')
    }
}
"opcodes: {0}" -f (($counts.GetEnumerator() | Sort-Object Name | ForEach-Object { '{0} {1}' -f $_.Key, $_.Value }) -join ', ')
"string arguments: {0}; dotted addresses: {1}; 32-hex values: {2}" -f $strings, $dotted, $hex32
