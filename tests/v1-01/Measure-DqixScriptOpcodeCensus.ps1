# Opcode census over every generic script the workspace holds.
#
# The bound is taken from the file, not from a fixed number: a declared count is accepted when
# count * 4 (the smallest possible instruction) fits between offset 16 and the end of the file.
# A count that cannot fit is refused with the count and the largest count that would fit.
#
# A file is read raw first. Only when the raw read fails is an LZ10/LZ11 wrapper tried, and only
# when its declared size is plausible. If both fail, the file is refused and both reasons are printed.
#
# Scope: loose .bin/.dat/.bmdj/.bmbl/.bedl, the members of .amdj/.ambl archives, and the members of
# .npc archives. The .bin split uses the same three rules as docs/specs/script-opcodes.md.
param(
    [string]$Root = (Join-Path $env:TEMP 'dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data'),
    [string]$Report = ''
)
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..\..'
Push-Location $repo
try {
    . .\scripts\CompileAll2.ps1 | Out-Null
    if (-not ('DqixLzDecompressor' -as [type])) { Add-Type -Path (Join-Path $repo 'src\DqixDesktop\Containers\DqixLzDecompressor.cs') }
    if (-not ('NarcReader' -as [type])) {
        # The NARC reader is the census script's own inline type; reuse that text, not a copy.
        $text = Get-Content (Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1') -Raw
        $match = [regex]::Match($text, "(?s)Add-Type -TypeDefinition @'\r?\n(.*?)\r?\n'@")
        if (-not $match.Success) { throw 'NARC reader source not found in the census script.' }
        Add-Type -TypeDefinition $match.Groups[1].Value
    }
} finally { Pop-Location }

$opcodes = @{}
$samples = @{}
$scripts = 0
$scriptFiles = 0
$binCount = 0; $binScript = 0; $binText = 0; $binOpaque = 0
$datFiles = 0; $datMembers = 0
$opaqueNames = New-Object System.Collections.ArrayList
$refusals = New-Object System.Collections.ArrayList

function Read-ScriptBound {
    param([byte[]]$B, [string]$Label)
    $len = $B.Length
    if ($len -lt 16) { return @{ Ok = $false; Why = 'shorter than the 16-byte header' } }
    $count = [BitConverter]::ToUInt32($B, 0)
    $start = [BitConverter]::ToUInt32($B, 4)
    $slen  = [BitConverter]::ToUInt32($B, 8)
    $maxCount = [int](($len - 16) / 4)
    if ($count -eq 0) { return @{ Ok = $false; Why = 'declared count is 0' } }
    if ($count -gt $maxCount) { return @{ Ok = $false; Why = "declared count $count does not fit in $len bytes (largest fitting count $maxCount)" } }
    if ($start -lt 16 -or $start + $slen -gt $len) { return @{ Ok = $false; Why = "string pool at $start+$slen is outside $len bytes" } }
    $list = New-Object System.Collections.Generic.List[object]
    $pos = 16
    for ($j = 0; $j -lt $count; $j++) {
        if ($pos + 4 -gt $start) { return @{ Ok = $false; Why = "instruction $j crosses the string pool at $start" } }
        $op = [BitConverter]::ToUInt16($B, $pos)
        $argc = [int]$B[$pos + 2]
        if ($argc -gt 128) { return @{ Ok = $false; Why = "instruction $j declares $argc arguments" } }
        # Integer shifts, not [int] on a division: PowerShell rounds a double when it casts.
        $argsAt = $pos + ((3 + (($argc + 3) -shr 2) + 3) -band (-bnot 3))
        if ($argsAt + $argc * 4 -gt $start) { return @{ Ok = $false; Why = "instruction $j arguments cross the string pool" } }
        $values = New-Object object[] $argc
        for ($i = 0; $i -lt $argc; $i++) {
            # Parenthesize the shift: -band binds tighter than -shr when both are written in line.
            $tagByte = [int]$B[$pos + 3 + ($i -shr 2)]
            $kind = (($tagByte -shr (2 * ($i % 4))) -band 3)
            $value = [BitConverter]::ToInt32($B, $argsAt + $i * 4)
            if ($env:DQIX_DEBUG) { Write-Host ("    j={0} i={1} pos={2} argc={3} tag=0x{4:x2} kind={5} value={6}" -f $j, $i, $pos, $argc, $tagByte, $kind, $value) }
            if ($kind -eq 1) { $values[$i] = $value }
            elseif ($kind -eq 2) {
                $f = [BitConverter]::ToSingle($B, $argsAt + $i * 4)
                if ([double]::IsNaN($f) -or [double]::IsInfinity($f)) { return @{ Ok = $false; Why = "instruction $j has a non-finite float" } }
                $values[$i] = $f
            }
            elseif ($kind -eq 0) {
                if ($value -eq -1) { $values[$i] = '' }
                elseif ($value -lt 0) { $values[$i] = $null }
                else {
                    if ($value -ge $slen) { return @{ Ok = $false; Why = "instruction $j string offset past the pool" } }
                    $at = $start + $value; $stop = $at
                    while ($stop -lt $start + $slen -and $B[$stop] -ne 0) { $stop++ }
                    if ($stop -ge $start + $slen) { return @{ Ok = $false; Why = "instruction $j string is unterminated" } }
                    $values[$i] = [Text.Encoding]::GetEncoding(932).GetString($B, $at, $stop - $at)
                }
            }
            else { return @{ Ok = $false; Why = "instruction $j has parameter tag 3" } }
        }
        $list.Add([pscustomobject]@{ Opcode = $op; Args = $values })
        $pos = $argsAt + $argc * 4
    }
    return @{ Ok = $true; Instructions = $list }
}

function Try-Lz {
    param([byte[]]$B)
    $script:lzError = $null
    if ($B.Length -lt 8) { return $null }
    if ($B[0] -ne 0x10 -and $B[0] -ne 0x11) { return $null }
    # Cast every byte before shifting: in Windows PowerShell 5.1 a byte shifted by 8 gives 0.
    $size = ([int]$B[1]) -bor (([int]$B[2]) -shl 8) -bor (([int]$B[3]) -shl 16)
    if ($size -lt 32 -or $size -gt (8 * 1024 * 1024) -or $size -eq $B.Length) { return $null }
    try { return [DqixLzDecompressor]::Decompress($B) } catch { $script:lzError = $_.Exception.Message; return $null }
}

function Add-Script {
    param([byte[]]$Bytes, [string]$Label)
    $read = Read-ScriptBound -B $Bytes -Label $Label
    $why = $null
    if (-not $read.Ok) {
        $why = $read.Why
        $expanded = Try-Lz $Bytes
        if ($expanded -ne $null) {
            $read = Read-ScriptBound -B $expanded -Label $Label
            if ($read.Ok) { $why = $null } else { $why = 'raw: ' + $why + '; expanded: ' + $read.Why }
        } elseif ($lzError) { $why = 'raw: ' + $why + '; LZ: ' + $lzError }
    }
    if (-not $read.Ok) { $script:lastWhy = $why; $script:lastOk = $false; return }
    foreach ($i in $read.Instructions) {
        $key = '0x' + $i.Opcode.ToString('x2')
        if (-not $opcodes.ContainsKey($key)) { $opcodes[$key] = 0; $samples[$key] = New-Object System.Collections.ArrayList }
        $opcodes[$key]++
        if ($samples[$key].Count -lt 1) {
            $parts = New-Object System.Collections.ArrayList
            foreach ($a in $i.Args) { [void]$parts.Add([string]$a) }
            [void]$samples[$key].Add(($parts -join ', '))
        }
    }
    $script:scripts += $read.Instructions.Count
    $script:lastOk = $true
}

function Get-TextRatio {
    param([byte[]]$B)
    $limit = [Math]::Min($B.Length, 4096)
    if ($limit -eq 0) { return 0 }
    $printable = 0
    for ($i = 0; $i -lt $limit; $i++) {
        # $b would collide with the $B parameter: PowerShell names are case-insensitive.
        $value = $B[$i]
        if (($value -ge 32 -and $value -lt 127) -or $value -eq 10 -or $value -eq 13 -or $value -eq 9) { $printable++ }
    }
    return $printable / $limit
}

if ($Report -ne '') {
    # -File cannot bind an array, so the report list is comma separated.
    foreach ($path in ($Report -split ',')) {
        $path = $path.Trim()
        if ($path -eq '') { continue }
        $full = if ([IO.Path]::IsPathRooted($path)) { $path } else { Join-Path $Root $path }
        if (-not (Test-Path $full)) { Write-Host "$path : missing"; continue }
        $bytes = [IO.File]::ReadAllBytes($full)
        $read = Read-ScriptBound -B $bytes -Label $path
        if ($read.Ok) { Write-Host ("{0} : read {1} instructions" -f $path, $read.Instructions.Count) }
        else {
            $line = "$path : refused, $($read.Why)"
            $expanded = Try-Lz $bytes
            if ($expanded) { $again = Read-ScriptBound -B $expanded -Label $path; if ($again.Ok) { $line = "$path : read $($again.Instructions.Count) instructions after LZ expansion" } else { $line += "; expanded: " + $again.Why } }
            Write-Host $line
        }
    }
    exit 0
}

foreach ($file in Get-ChildItem $Root -Recurse -File) {
    $ext = $file.Extension.ToLowerInvariant()
    if ($ext -notin @('.bin', '.dat', '.bmdj', '.bmbl', '.bedl')) { continue }
    if ($file.Length -lt 16 -or $file.Length -gt 16777216) { continue }
            $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $label = $file.FullName.Substring($Root.Length)
    if ($ext -eq '.bin') {
        $binCount++
        Add-Script -Bytes $bytes -Label $label
        if ($lastOk) { $binScript++; $scriptFiles++; continue }
        [void]$refusals.Add($label + ': ' + $lastWhy)
        if ((Get-TextRatio $bytes) -gt 0.70) { $binText++ }
        else { $binOpaque++; if ($opaqueNames.Count -lt 12) { [void]$opaqueNames.Add($label) } }
        continue
    }
    if ($ext -eq '.dat') {
        # A .dat can be a Level-5 PAC of scripts (spell, spell2, battleaction).
        # Split it with the PAC reader and read one script per member.
        $entries = $null
        try { $entries = [DqixGraphics]::ReadPac($bytes) } catch { $entries = $null }
        if ($null -ne $entries -and $entries.Count -gt 0) {
            $datFiles++; $datMembers += $entries.Count
            foreach ($entry in $entries) {
                Add-Script -Bytes $entry.Data -Label ($label + '/' + $entry.Name)
                if ($lastOk) { $scriptFiles++ } else { [void]$refusals.Add($label + '/' + $entry.Name + ': ' + $lastWhy) }
            }
            continue
        }
    }
    Add-Script -Bytes $bytes -Label $label
    if ($lastOk) { $scriptFiles++ } else { [void]$refusals.Add($label + ': ' + $lastWhy) }
}

foreach ($archive in (Get-ChildItem $Root -Recurse -File -Include '*.amdj', '*.ambl', '*.npc')) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { [void]$refusals.Add($archive.Name + ': ' + $narc.Error); continue }
    foreach ($member in $narc.Members) {
        $name = $member.Name
        if (-not $name) { continue }
        $ext = [IO.Path]::GetExtension($name).ToLowerInvariant()
        # A .dat inside an archive (the .ambl member) is an LZ10 script, not a PAC. Add-Script
        # reads it raw first and expands only on failure. A loose .dat is handled above as a PAC.
        if ($ext -notin @('.bmdj', '.bmbl', '.bin', '.bedl', '.dat')) { continue }
        Add-Script -Bytes $member.Data -Label ($archive.Name + '/' + $name)
        if ($lastOk) { $scriptFiles++ } else { [void]$refusals.Add($archive.Name + '/' + $name + ': ' + $lastWhy) }
    }
}

$sorted = $opcodes.GetEnumerator() | Sort-Object Value -Descending
Write-Host ".bin split: total $binCount, script $binScript, text $binText, opaque $binOpaque"
Write-Host ".dat split: containers $datFiles, member scripts $datMembers"
Write-Host "script files parsed: $scriptFiles, instructions: $scripts"
Write-Host "refusals by name: $($refusals.Count)"
$reasons = @{}
foreach ($r in $refusals) {
    $why = ($r -replace '^.*: ', '') -replace ';.*', ''
    $why = $why -replace 'declared count \d+ ', 'declared count '
    if (-not $reasons.ContainsKey($why)) { $reasons[$why] = 0 }
    $reasons[$why]++
}
Write-Host "refusal reasons:"
$reasons.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { Write-Host ("  {0,6}  {1}" -f $_.Value, $_.Key) }
$refusals | ForEach-Object { Write-Host "  refused: $_" }
Write-Host "opaque samples:"; $opaqueNames | ForEach-Object { Write-Host "  $_" }
Write-Host "top opcodes:"
$sorted | Select-Object -First 12 | ForEach-Object {
    $key = $_.Key
    $ex = if ($samples[$key].Count -gt 0) { $samples[$key][0] } else { '' }
    Write-Host ("  {0} {1,7}  e.g. ({2})" -f $key, $_.Value, $ex)
}
