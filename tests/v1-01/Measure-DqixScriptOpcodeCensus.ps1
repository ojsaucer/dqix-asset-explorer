# Opcode census over every generic script the reader can parse.
#
# Scope: loose .bin/.dat/.bmdj/.bmbl/.bedl files, .amdj and .ambl NARC members, and .npc NARC members.
# A .bin is classified by rule, in this order:
#   script  the reader parses it and the instruction count equals the file's declared count;
#   text    more than 70% of its bytes are printable ASCII or line breaks;
#   opaque  anything else, reported by name.
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED\data\data'
)
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..\..'
Push-Location $repo
try {
    . .\CompileAll2.ps1 | Out-Null
    if (-not ('DqixLzDecompressor' -as [type])) { Add-Type -Path (Join-Path $repo 'DqixLzDecompressor.cs') }
} finally { Pop-Location }

# The NARC reader is the one in the census script; load its type without running the census.
$null = & (Join-Path $PSScriptRoot 'Measure-DqixNarcCensus.ps1') -ListArchive (Join-Path $Root 'bin\icon.nsarc') 2>$null

$opcodes = @{}
$samples = @{}
$scripts = 0
$scriptFiles = 0
$binCount = 0; $binScript = 0; $binText = 0; $binOpaque = 0
$binTextNames = New-Object System.Collections.ArrayList
$opaqueNames = New-Object System.Collections.ArrayList
$refusals = New-Object System.Collections.ArrayList

function Add-Script {
    param([byte[]]$Bytes, [string]$Label)
    # Most .amdj/.ambl members are LZ10 or LZ11 wrapped; expand them before the reader sees them.
    if ($Bytes.Length -ge 4 -and ($Bytes[0] -eq 0x10 -or $Bytes[0] -eq 0x11)) {
        try { $Bytes = [DqixLzDecompressor]::Decompress($Bytes) } catch { [void]$refusals.Add($Label + ': LZ ' + $_.Exception.Message); return $false }
    }
    try {
        $ins = [DqixAreaScenes]::ReadScript($Bytes)
    } catch {
        [void]$refusals.Add($Label + ': ' + $_.Exception.Message)
        return $false
    }
    $declared = [BitConverter]::ToUInt32($Bytes, 0)
    if ($declared -ne $ins.Count) { [void]$refusals.Add($Label + ": declared $declared, parsed " + $ins.Count); return $false }
    foreach ($i in $ins) {
        $key = '0x' + $i.Opcode.ToString('x2')
        if (-not $opcodes.ContainsKey($key)) { $opcodes[$key] = 0; $samples[$key] = New-Object System.Collections.ArrayList }
        $opcodes[$key]++
        if ($samples[$key].Count -lt 2) {
            $parts = New-Object System.Collections.ArrayList
            foreach ($a in $i.Args) { [void]$parts.Add([string]$a) }
            [void]$samples[$key].Add(($parts -join ', '))
        }
    }
    $script:scripts += $ins.Count
    return $true
}

function Get-TextRatio {
    param([byte[]]$Bytes)
    $limit = [Math]::Min($Bytes.Length, 4096)
    if ($limit -eq 0) { return 0 }
    $printable = 0
    for ($i = 0; $i -lt $limit; $i++) {
        $b = $Bytes[$i]
        if (($b -ge 32 -and $b -lt 127) -or $b -eq 10 -or $b -eq 13 -or $b -eq 9) { $printable++ }
    }
    return $printable / $limit
}

# Loose files first.
foreach ($file in Get-ChildItem $Root -Recurse -File) {
    $ext = $file.Extension.ToLowerInvariant()
    if ($ext -notin @('.bin', '.dat', '.bmdj', '.bmbl', '.bedl')) { continue }
    if ($file.Length -lt 16 -or $file.Length -gt 16777216) { continue }
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $label = $file.FullName.Substring($Root.Length)
    if ($ext -eq '.bin') {
        $binCount++
        if (Add-Script -Bytes $bytes -Label $label) { $binScript++; $scriptFiles++; continue }
        $ratio = Get-TextRatio $bytes
        if ($ratio -gt 0.70) { $binText++; if ($binTextNames.Count -lt 12) { [void]$binTextNames.Add($label) } }
        else { $binOpaque++; if ($opaqueNames.Count -lt 12) { [void]$opaqueNames.Add($label) } }
        continue
    }
    if (Add-Script -Bytes $bytes -Label $label) { $scriptFiles++ }
}

# Container members: .amdj/.ambl are NARCs of scripts, .npc is a NARC of two .bin scripts.
foreach ($archive in (Get-ChildItem $Root -Recurse -File -Include '*.amdj', '*.ambl', '*.npc')) {
    $narc = [NarcReader]::Read([IO.File]::ReadAllBytes($archive.FullName))
    if ($narc.Error) { [void]$refusals.Add($archive.Name + ': ' + $narc.Error); continue }
    foreach ($member in $narc.Members) {
        $name = $member.Name
        if (-not $name) { continue }
        $ext = [IO.Path]::GetExtension($name).ToLowerInvariant()
        if ($ext -notin @('.bmdj', '.bmbl', '.bin', '.bedl')) { continue }
        $label = $archive.Name + '/' + $name
        if (Add-Script -Bytes $member.Data -Label $label) { $scriptFiles++ }
    }
}

$sorted = $opcodes.GetEnumerator() | Sort-Object Value -Descending
Write-Host ".bin split: total $binCount, script $binScript, text $binText, opaque $binOpaque"
Write-Host "script files parsed: $scriptFiles, instructions: $scripts"
Write-Host "refusals by name: $($refusals.Count)"
$reasons = @{}
foreach ($r in $refusals) {
    $why = ($r -replace '^.*: ', '') -replace '\(.*', ''
    if (-not $reasons.ContainsKey($why)) { $reasons[$why] = 0 }
    $reasons[$why]++
}
Write-Host "refusal reasons:"
$reasons.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { Write-Host ("  {0,6}  {1}" -f $_.Value, $_.Key) }
$refusals | Group-Object { ($_ -split '/')[0] } | Sort-Object Count -Descending | Select-Object -First 6 | ForEach-Object { Write-Host ("  by container {0,5}  {1}" -f $_.Count, $_.Name) }
$refusals | ForEach-Object { Write-Host "  refused: $_" }
Write-Host "text samples:"; $binTextNames | ForEach-Object { Write-Host "  $_" }
Write-Host "opaque samples:"; $opaqueNames | ForEach-Object { Write-Host "  $_" }
Write-Host "top opcodes:"
$sorted | Select-Object -First 12 | ForEach-Object {
    $key = $_.Key
    $ex = if ($samples[$key].Count -gt 0) { $samples[$key][0] } else { '' }
    Write-Host ("  {0} {1,7}  e.g. ({2})" -f $key, $_.Value, $ex)
}
