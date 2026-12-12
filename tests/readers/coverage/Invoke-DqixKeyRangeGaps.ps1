# Key-range gaps: is "no key range holds the key" the format or our reader?
#
# Read-only. For one SDAT it reads every bank the sequences use and counts, per program, how many of
# the 128 keys have no note definition. A gap means the bank itself leaves that key empty, so the DS
# would produce silence there too. It also reports programs the reader could not read at all, which
# would be a reader gap instead.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Sdat,
    [Parameter(Mandatory = $true)][string]$CodeRoot,
    [int]$Sequence = 1,
    [string]$Out = (Join-Path $env:TEMP 'a03-keys')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }
Add-Type -Path @((Join-Path $CodeRoot 'DqixExportRules.cs'), (Join-Path $CodeRoot 'DqixAudioInventory.cs')) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$bytes = [IO.File]::ReadAllBytes($Sdat)
$seqBank = [DqixSdatIndex]::SequenceBank($bytes, $Sequence)
"sequence $Sequence uses bank entry $seqBank"
$report = New-Object DqixSbnkReport
$instruments = [DqixSbnk]::Read($bytes, $seqBank, $report)
"programs read: $($instruments.Count); unsupported programs: $($report.UnsupportedPrograms) [$($report.UnsupportedProgramNumbers -join ',')]"
$rows = New-Object System.Collections.Generic.List[object]
$gapped = 0; $totalGapKeys = 0
foreach ($ins in $instruments) {
    $gapKeys = New-Object System.Collections.Generic.List[int]
    for ($k = 0; $k -le 127; $k++) {
        if ($null -eq $ins.For($k)) { $gapKeys.Add($k) }
    }
    if ($gapKeys.Count -gt 0) { $gapped++; $totalGapKeys += $gapKeys.Count }
    $rows.Add([pscustomobject]@{
            program = $ins.Program; record_type = $ins.RecordType; notes = $ins.Notes.Count
            gap_keys = $gapKeys.Count
            first_gap = $(if ($gapKeys.Count -gt 0) { $gapKeys[0] } else { '' })
            last_gap = $(if ($gapKeys.Count -gt 0) { $gapKeys[$gapKeys.Count - 1] } else { '' })
        })
}
$rows | Export-Csv -LiteralPath (Join-Path $Out 'key-gaps.csv') -NoTypeInformation -Encoding UTF8
"programs with a key gap: $gapped of $($instruments.Count)"
"keys with no definition, summed over programs: $totalGapKeys"
"---"
$rows | Where-Object { $_.gap_keys -gt 0 } | Select-Object -First 10 | ForEach-Object { "  program $($_.program) type $($_.record_type): $($_.gap_keys) gap key(s), first $($_.first_gap), last $($_.last_gap)" }
exit 0
