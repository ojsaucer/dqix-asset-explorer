<#
.SYNOPSIS
Regression test for the metadata palette signature cache used by shared-palette nitro textures.
.DESCRIPTION
Rom-free test. Compiles the real MetadataStage sources under Windows PowerShell (the test
fixture DqixJsonSerializerShim.cs stands in for the unrelated System.Text.Json helper and
preparation stage types) and calls the private
Signature(cache, path) helper directly. A failed Dictionary.TryGetValue writes null to its out
variable; if the cache stores that same variable it caches null for every path and every
shared-palette mapping is reported blocked (68 rows in the fresh 9e7e095 workspace). The test
proves the helper returns the real header signature on the first call, returns the same value
from the cache, keeps separate values per path, and returns a plain four-character signature for
non-Nitro bytes instead of null.
#>
[CmdletBinding()]
param(
    [string]$TestRoot = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
$ownRoot = $false
if ([string]::IsNullOrWhiteSpace($TestRoot)) {
    $TestRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-metadata-signature-' + [guid]::NewGuid().ToString('N'))
    $ownRoot = $true
}
[void][IO.Directory]::CreateDirectory($TestRoot)
try {
    if ($null -eq ('Dqix.Preparation.MetadataStage' -as [type])) {
        $DqixCompileExtras = @(
            'tests/v1-01/DqixJsonSerializerShim.cs',
            'src/DqixDesktop/DqixRow.cs',
            'src/DqixDesktop/Preparation/MetadataStage.cs'
        )
        Push-Location $repo
        try { . (Join-Path $repo 'scripts\CompileAll2.ps1') } finally { Pop-Location }
    }
    $checks = 0
    function Assert([string]$Name, [bool]$Value) {
        if (-not $Value) { throw ('FAIL: ' + $Name) }
        $script:checks++
        Write-Host ('PASS: ' + $Name)
    }
    $flags = [Reflection.BindingFlags]'NonPublic,Static'
    $cacheType = [Dqix.Preparation.MetadataStage].GetNestedType('Cache', [Reflection.BindingFlags]'NonPublic')
    Assert 'the private Signature cache type exists' ($null -ne $cacheType)
    $signature = [Dqix.Preparation.MetadataStage].GetMethod('Signature', $flags)
    Assert 'the private Signature helper exists' ($null -ne $signature)
    $cache = [Activator]::CreateInstance($cacheType, $true)

    function New-Bytes([string]$Path, [string]$Head, [int]$Length = 32) {
        $bytes = New-Object byte[] $Length
        $headBytes = [Text.Encoding]::ASCII.GetBytes($Head)
        [Array]::Copy($headBytes, 0, $bytes, 0, [Math]::Min($headBytes.Length, $bytes.Length))
        [IO.File]::WriteAllBytes($Path, $bytes)
        return $Path
    }
    $btx = New-Bytes (Join-Path $TestRoot 'palette.nsbtx') 'BTX0'
    $bmd = New-Bytes (Join-Path $TestRoot 'palette.nsbm') 'BMD0'
    $other = New-Bytes (Join-Path $TestRoot 'other.nsbtx') 'DATA'
    $short = New-Bytes (Join-Path $TestRoot 'short.bin') 'AB' 2
    $invoke = { param($Path) $signature.Invoke($null, @($cache, $Path)) }

    $first = & $invoke $btx
    $second = & $invoke $btx
    Assert 'first shared-palette signature is BTX0' ($first -eq 'BTX0')
    Assert 'cached shared-palette signature is BTX0' ($second -eq 'BTX0')
    Assert 'second palette path returns BMD0' ((& $invoke $bmd) -eq 'BMD0')
    Assert 'first palette path keeps BTX0 after another path' ((& $invoke $btx) -eq 'BTX0')
    Assert 'non-Nitro file returns its four-character header, not null' ((& $invoke $other) -eq 'DATA')
    Assert 'short file returns an empty signature, not null' ((& $invoke $short) -eq '')
    Write-Host ("PASS: {0} metadata palette signature checks passed, 0 failed (denominator {0})." -f $script:checks)
    exit 0
}
finally {
    if ($ownRoot -and (Test-Path -LiteralPath $TestRoot)) {
        try { Remove-Item -LiteralPath $TestRoot -Recurse -Force } catch { }
    }
}
