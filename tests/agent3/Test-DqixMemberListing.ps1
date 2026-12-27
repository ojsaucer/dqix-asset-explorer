[CmdletBinding()]
param([string]$Root)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$Root) { $Root = Join-Path $PSScriptRoot "../.." }
$root = (Resolve-Path -LiteralPath $Root).Path
. (Join-Path $root 'scripts/CompileAll2.ps1')

function New-TestNarc([byte[][]]$Members) {
    $fatBytes = 12 + 8 * $Members.Count
    $dataBytes = 0
    foreach ($member in $Members) { $dataBytes += $member.Length }
    $total = 16 + $fatBytes + 16 + 8 + $dataBytes
    $buffer = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($buffer)
    try {
        $writer.Write([Text.Encoding]::ASCII.GetBytes('NARC'))
        $writer.Write([uint16]0xfffe)
        $writer.Write([uint16]0x0100)
        $writer.Write([uint32]$total)
        $writer.Write([uint16]16)
        $writer.Write([uint16]3)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTAF'))
        $writer.Write([uint32]$fatBytes)
        $writer.Write([uint32]$Members.Count)
        $offset = 0
        foreach ($member in $Members) {
            $writer.Write([uint32]$offset)
            $offset += $member.Length
            $writer.Write([uint32]$offset)
        }
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTNF'))
        $writer.Write([uint32]16)
        $writer.Write([uint64]4)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('GMIF'))
        $writer.Write([uint32](8 + $dataBytes))
        foreach ($member in $Members) { $writer.Write($member) }
        return ,$buffer.ToArray()
    } finally { $writer.Dispose() }
}

function Get-Refusal([scriptblock]$Read) {
    try { $result = & $Read; if ($null -eq $result) { return 'null' }; return 'accepted' }
    catch { return $_.Exception.GetBaseException().Message }
}

$dir = Join-Path ([IO.Path]::GetTempPath()) ('dqix-list-members-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
try {
    # LZ10 literal stream, nested archive, and an invalid nested archive kept as a leaf.
    $lz = [byte[]](0x10, 4, 0, 0, 0, 0x52, 0x41, 0x57, 0x21)
    $inner = New-TestNarc -Members (,[byte[]]$lz)
    $broken = [byte[]]::new(16)
    [Text.Encoding]::ASCII.GetBytes('NARC').CopyTo($broken, 0)
    $outer = New-TestNarc -Members @($inner, $broken)
    $path = Join-Path $dir 'nested.narc'
    [IO.File]::WriteAllBytes($path, $outer)
    $preview = [DqixArchiveMemberActions]::Members($path)
    $listing = [DqixArchiveMemberActions]::ListMembers($path)
    if ($preview.Count -ne 3 -or $listing.Count -ne $preview.Count) { throw 'Unexpected nested member count' }
    $paths = @('#0', '#0/#0', '#1')
    for ($i = 0; $i -lt $preview.Count; $i++) {
        if ($preview[$i].Path -cne $paths[$i] -or $listing[$i].Path -cne $preview[$i].Path -or
            [Convert]::ToBase64String($listing[$i].Data) -cne [Convert]::ToBase64String($preview[$i].Data)) {
            throw "Member $i differs in path, order or decoded data"
        }
        if (!$preview[$i].Description -or $listing[$i].Description) { throw "Description policy differs at member $i" }
    }
    if ($listing[1].Data.Length -ne 4 -or $preview[2].Description -notlike '*Nested archive refused:*') {
        throw 'Expected a decoded child and a refused nested archive kept as a leaf'
    }
    $malformed = Join-Path $dir 'malformed.narc'
    $unsupported = Join-Path $dir 'unsupported.pac'
    [IO.File]::WriteAllBytes($malformed, $broken)
    [IO.File]::WriteAllBytes($unsupported, [byte[]](1..24))
    foreach ($refused in @($malformed, $unsupported, (Join-Path $dir 'absent.narc'))) {
        $old = Get-Refusal { [DqixArchiveMemberActions]::Members($refused) }
        $new = Get-Refusal { [DqixArchiveMemberActions]::ListMembers($refused) }
        if ($old -eq 'accepted' -or $old -cne $new) { throw "Archive refusal differs for $refused" }
    }
    $viewerSource = [IO.File]::ReadAllText((Join-Path $root 'src/DqixDesktop/DqixTextureViewer.cs'))
    if ($viewerSource -notmatch 'AllFilesCatalog\.MemberIndexReader\s*=\s*DqixArchiveMemberActions\.ListMembers\s*;') {
        throw 'The viewer must use the listing reader for the member index'
    }
    Write-Host 'PASS member listing preserves ordered paths, decoded bytes and archive refusals'
} finally {
    foreach ($name in 'nested.narc','malformed.narc','unsupported.pac') { [IO.File]::Delete((Join-Path $dir $name)) }
    [IO.Directory]::Delete($dir)
}
