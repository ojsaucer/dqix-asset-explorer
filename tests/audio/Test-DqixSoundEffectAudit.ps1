# ROM-free suite for the sound-effect audit. It builds a synthetic SSAR in memory: four records,
# two used and two holes, and checks that the audit binds the used records with their bank and that
# the reader refuses a file that is not an SSAR. No ROM and no workspace are needed.
$ErrorActionPreference = 'Stop'
$fail = 0
$check = 0
function Assert($condition, $message) {
    $script:check++
    if (-not $condition) { $script:fail++; Write-Host ("FAIL: " + $message) }
}
function U32([long]$value) {
    $o = New-Object byte[] 4
    $o[0] = [byte]($value -band 0xFF); $o[1] = [byte](($value -shr 8) -band 0xFF)
    $o[2] = [byte](($value -shr 16) -band 0xFF); $o[3] = [byte](($value -shr 24) -band 0xFF)
    return ,$o
}
function Record([long]$relative, [int]$bank, [byte]$volume) {
    $r = New-Object System.Collections.Generic.List[byte]
    $r.AddRange((U32 $relative))
    $r.Add([byte]($bank -band 0xFF)); $r.Add([byte](($bank -shr 8) -band 0xFF))
    $r.Add($volume); $r.Add(64); $r.Add(32); $r.Add(0); $r.Add(0); $r.Add(0)
    return ,$r.ToArray()
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Media\DqixAudioInventory.cs'),
    (Join-Path $PSScriptRoot 'DqixSoundEffectAudit.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$records = 4
$commandOffset = 0x20 + $records * 12
$bytes = New-Object System.Collections.Generic.List[byte]
$bytes.AddRange([System.Text.Encoding]::ASCII.GetBytes('SSAR'))
for ($z = 0; $z -lt 12; $z++) { $bytes.Add(0) }
$bytes.AddRange([System.Text.Encoding]::ASCII.GetBytes('DATA')); for ($d = 0; $d -lt 4; $d++) { $bytes.Add(0) }
$bytes.AddRange((U32 $commandOffset))
$bytes.AddRange((U32 $records))
$bytes.AddRange((Record 0 3 100))
$bytes.AddRange((Record ([uint32]::MaxValue) 0 0))
$bytes.AddRange((Record 4 7 90))
for ($i = 0; $i -lt 12; $i++) { $bytes.Add(0) }
for ($i = 0; $i -lt 8; $i++) { $bytes.Add(0xFF) }
$ssar = $bytes.ToArray()

$rows = [DqixSoundEffectAudit]::BindArchive($ssar, 'se_norm', 'synthetic', 0, 16)
Assert ($rows.Count -eq 4) ("four records bound, got " + $rows.Count)
Assert ($rows[0].Used) 'record 0 is used'
Assert ($rows[0].Bank -eq 3) ('record 0 bank is 3, got ' + $rows[0].Bank)
Assert ($rows[0].Name -eq 'se_norm/SEQARC0/SE000') ('record 0 name, got ' + $rows[0].Name)
Assert (-not $rows[1].Used) 'record 1 is a hole'
Assert ($rows[2].Used) 'record 2 is used'
Assert ($rows[2].Bank -eq 7) ('record 2 bank is 7, got ' + $rows[2].Bank)
Assert (-not $rows[3].Used) 'record 3 is a hole'

$archive = [DqixSseqArchive]::Parse($ssar, 'synthetic')
Assert ($archive.UsedCount -eq 2) ('used count is 2, got ' + $archive.UsedCount)
Assert ($archive.Holes -eq 2) ('holes are 2, got ' + $archive.Holes)
Assert ($archive.EntryList[0].Length -eq 4) ('record 0 length is 4, got ' + $archive.EntryList[0].Length)
Assert ($archive.EntryList[2].Length -eq 4) ('record 2 length is 4, got ' + $archive.EntryList[2].Length)

$refused = $false
try { [DqixSseqArchive]::Parse([System.Text.Encoding]::ASCII.GetBytes('NOPE' + (' ' * 40)), 'bad') | Out-Null }
catch { $refused = $true }
Assert $refused 'a non-SSAR file is refused'

if ($fail -gt 0) { Write-Host ("FAIL: " + $fail + " of " + $check + " checks"); exit 1 }
Write-Host ("PASS: " + $check + " sound-effect binding checks, no ROM")
exit 0
