<#
.SYNOPSIS
Checks that a NARC package lists its members and extracts one member byte for byte.
.DESCRIPTION
Rom-free test. Builds a NARC from bytes this test writes, reads its member table with the same reader
the catalog uses, extracts every member with the same extractor the package export uses, and compares
the written bytes with the originals. It also checks the refusals: a container without the NARC
signature, and a truncated allocation table.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\package-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixAssetContainers' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message = $message + ' ' + $_.Exception.InnerException.Message }
    }
    Assert $Name ($null -ne $message)
    if ($Pattern) { Assert ($Name + ' says why') ($message -match $Pattern) }
}
function Hash([byte[]]$bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant() } finally { $sha.Dispose() }
}
function Narc([byte[][]]$members) {
    $stream = [IO.MemoryStream]::new(); $writer = [IO.BinaryWriter]::new($stream)
    try {
        $payload = 0; foreach ($member in $members) { $payload += $member.Length }
        $fat = 12 + 8 * $members.Count
        # A filename block whose first word is 4 marks an intentionally nameless package, which the
        # extractor accepts and writes out as numbered files.
        $fnt = 16
        $writer.Write([Text.Encoding]::ASCII.GetBytes('NARC')); $writer.Write([uint16]0xfffe); $writer.Write([uint16]0x100)
        $writer.Write([uint32](16 + $fat + $fnt + 8 + $payload)); $writer.Write([uint16]16); $writer.Write([uint16]3)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTAF')); $writer.Write([uint32]$fat); $writer.Write([uint16]$members.Count); $writer.Write([uint16]0)
        $cursor = 0
        foreach ($member in $members) { $writer.Write([uint32]$cursor); $cursor += $member.Length; $writer.Write([uint32]$cursor) }
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTNF')); $writer.Write([uint32]$fnt); $writer.Write([uint32]4); $writer.Write([uint32]0)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('GMIF')); $writer.Write([uint32](8 + $payload))
        foreach ($member in $members) { $writer.Write($member) }
        $writer.Flush()
        return ,$stream.ToArray()
    } finally { $writer.Dispose(); $stream.Dispose() }
}

$first = [Text.Encoding]::ASCII.GetBytes('first member bytes')
$second = [byte[]]::new(300); for ($i = 0; $i -lt 300; $i++) { $second[$i] = [byte]($i % 251) }
$package = Narc ([byte[][]]@($first, $second))

# 1. The member table lists both members, with the exact bytes of each.
$members = [DqixAssetContainers]::ReadNarc($package)
Assert 'the reader finds both members' ($members.Count -eq 2)
Assert 'member 0 has its own length' ($members[0].Length -eq $first.Length)
Assert 'member 0 bytes are exact' ((Hash $members[0].Data) -ceq (Hash $first))
Assert 'member 1 length is exact' ($members[1].Length -eq $second.Length)
Assert 'member 1 bytes are exact' ((Hash $members[1].Data) -ceq (Hash $second))

# 2. The extractor writes each member as its own file, byte for byte.
$extracted = Join-Path $run 'extract'
[void][DqixArchiveExtraction]::ExtractNarc($package, $extracted)
$written = @(Get-ChildItem -LiteralPath $extracted -File)
Assert 'the extractor writes one file per member' ($written.Count -eq 2)
$byLength = $written | Sort-Object Length
Assert 'the small member is written with its own bytes' ((Hash ([IO.File]::ReadAllBytes($byLength[0].FullName))) -ceq (Hash $first))
Assert 'the large member is written with its own bytes' ((Hash ([IO.File]::ReadAllBytes($byLength[1].FullName))) -ceq (Hash $second))

# 3. Refusals: a container that is not a NARC, and one whose table is truncated.
$notNarc = [byte[]]::new(64); [Array]::Copy([Text.Encoding]::ASCII.GetBytes('NARC'), $notNarc, 4)
Refused 'a container without the NARC version word is refused' { [DqixAssetContainers]::ReadNarc($notNarc) } 'NARC'
$truncated = [byte[]]::new(32); [Array]::Copy($package, $truncated, 32)
Refused 'a truncated NARC is refused' { [DqixAssetContainers]::ReadNarc($truncated) } 'NARC'
Refused 'a NARC whose allocation table is truncated is refused' {
    $short = Narc ([byte[][]]@($first))
    $cut = [byte[]]::new(24); [Array]::Copy($short, $cut, 24)
    [DqixAssetContainers]::ReadNarc($cut)
} 'NARC'
$empty = Narc ([byte[][]]@())
$emptyFolder = Join-Path $run 'empty'
[void][DqixArchiveExtraction]::ExtractNarc($empty, $emptyFolder)
Assert 'an empty NARC extracts no file' ((Get-ChildItem -LiteralPath $emptyFolder -File | Measure-Object).Count -eq 0)

Write-Host ("PASS: {0} package checks (member listing, member bytes, extraction, refusals)." -f $checks.Count)
