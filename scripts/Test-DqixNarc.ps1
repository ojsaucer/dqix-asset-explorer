$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$failed = 0
$checks = 0

function Check([bool]$condition, [string]$message) {
    $script:checks++
    if ($condition) { Write-Output ("PASS: " + $message) }
    else { $script:failed++; Write-Output ("FAIL: " + $message) }
}

Add-Type -Path (Join-Path $root 'src\DqixDesktop\Containers\DqixNarc.cs')

# Builds a NARC from one or two member byte arrays in memory, so the suite needs no ROM and no fixture.
function New-NarcFrom([byte[]]$first, [byte[]]$second) {
    $count = if ($null -eq $second) { 1 } else { 2 }
    $fatSize = 12 + $count * 8
    $fntSize = 16
    $imageSize = 8 + $first.Length
    if ($null -ne $second) { $imageSize += $second.Length }
    $total = 16 + $fatSize + $fntSize + $imageSize

    $buffer = New-Object byte[] $total
    [System.Text.Encoding]::ASCII.GetBytes('NARC').CopyTo($buffer, 0)
    [BitConverter]::GetBytes([uint16]0xFFFE).CopyTo($buffer, 4)
    [BitConverter]::GetBytes([uint16]0x0100).CopyTo($buffer, 6)
    [BitConverter]::GetBytes([uint32]$total).CopyTo($buffer, 8)
    [BitConverter]::GetBytes([uint16]0x10).CopyTo($buffer, 12)
    [BitConverter]::GetBytes([uint16]3).CopyTo($buffer, 14)

    $fat = 16
    [System.Text.Encoding]::ASCII.GetBytes('BTAF').CopyTo($buffer, $fat)
    [BitConverter]::GetBytes([uint32]$fatSize).CopyTo($buffer, $fat + 4)
    [BitConverter]::GetBytes([uint16]$count).CopyTo($buffer, $fat + 8)

    $fnt = $fat + $fatSize
    [System.Text.Encoding]::ASCII.GetBytes('BTNF').CopyTo($buffer, $fnt)
    [BitConverter]::GetBytes([uint32]$fntSize).CopyTo($buffer, $fnt + 4)

    $gmif = $fnt + $fntSize
    [System.Text.Encoding]::ASCII.GetBytes('GMIF').CopyTo($buffer, $gmif)
    [BitConverter]::GetBytes([uint32]$imageSize).CopyTo($buffer, $gmif + 4)

    $record = $fat + 12
    [BitConverter]::GetBytes([uint32]0).CopyTo($buffer, $record)
    [BitConverter]::GetBytes([uint32]$first.Length).CopyTo($buffer, $record + 4)
    if ($null -ne $second) {
        [BitConverter]::GetBytes([uint32]$first.Length).CopyTo($buffer, $record + 8)
        [BitConverter]::GetBytes([uint32]($first.Length + $second.Length)).CopyTo($buffer, $record + 12)
    }

    $data = $gmif + 8
    $first.CopyTo($buffer, $data)
    if ($null -ne $second) { $second.CopyTo($buffer, $data + $first.Length) }
    return $buffer
}

$one = [byte[]](1..37)
$two = [byte[]](200..255)
$valid = New-NarcFrom $one $two

$narc = [NarcReader]::Read($valid)
Check ($null -eq $narc.Error) 'a valid NARC reads without a refusal'
Check ($narc.Count -eq 2) 'a valid NARC reports both members, never a short list'
Check ($narc.Members.Count -eq 2) 'the member list matches the declared count'
Check ($narc.Members[0].Name -eq 'member0' -and $narc.Members[1].Name -eq 'member1') 'members keep their index names'
Check ($narc.Members[0].Start -eq 0 -and $narc.Members[1].Start -eq 37) 'members keep their FAT offsets'
$sameOne = $true
for ($i = 0; $i -lt $one.Length; $i++) { if ($narc.Members[0].Data[$i] -ne $one[$i]) { $sameOne = $false; break } }
$sameTwo = $true
for ($i = 0; $i -lt $two.Length; $i++) { if ($narc.Members[1].Data[$i] -ne $two[$i]) { $sameTwo = $false; break } }
Check $sameOne 'member 0 bytes match the source exactly'
Check $sameTwo 'member 1 bytes match the source exactly'
$sha = [System.Security.Cryptography.SHA256]::Create()
$hashMember = [BitConverter]::ToString($sha.ComputeHash([byte[]]$narc.Members[0].Data)).Replace('-', '').ToLower()
$hashSource = [BitConverter]::ToString($sha.ComputeHash($one)).Replace('-', '').ToLower()
Check ($hashMember -eq $hashSource) 'an exported member hash equals the source hash'

$truncated = New-Object byte[] 28
[System.Array]::Copy($valid, $truncated, 28)
$refused = [NarcReader]::Read($truncated)
Check ($null -ne $refused.Error) 'a truncated NARC is refused by name'
Check ($refused.Members.Count -eq 0) 'a refused NARC returns no partial member list'

$mismatch = [byte[]]$valid.Clone()
[BitConverter]::GetBytes([uint32]($valid.Length + 4)).CopyTo($mismatch, 8)
$wrong = [NarcReader]::Read($mismatch)
Check ($null -ne $wrong.Error) 'a size mismatch is refused by name'
Check ($wrong.Members.Count -eq 0) 'a size mismatch returns no partial member list'

$inner = New-NarcFrom ([byte[]](7..12)) $null
$outer = New-NarcFrom $inner $null
$nested = [NarcReader]::Read($outer)
$child = [NarcReader]::Read([byte[]]$nested.Members[0].Data)
Check ($null -eq $nested.Error -and $null -eq $child.Error) 'a nested NARC reads at both levels'
Check ($child.Count -eq 1 -and $child.Members[0].Length -eq 6) 'the nested member keeps its own count and length'
Check (($nested.Members[0].Name + '/' + $child.Members[0].Name) -eq 'member0/member0') 'ancestry joins the container and the member'

if ($failed -gt 0) { Write-Output ("FAILED: " + $failed + " of " + $checks + " NARC contract checks."); exit 1 }
Write-Output ("PASS: " + $checks + " NARC contract checks (members, ancestry, byte-exact export, refusals).")
exit 0
