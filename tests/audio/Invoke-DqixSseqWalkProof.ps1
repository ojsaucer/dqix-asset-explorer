# ROM-reading proof for the SE walk rule. It reads the two retail sound archives from an unpacked
# build, walks every used record twice (entry-bounded and shared-area), and compares the note counts,
# ticks and durations with the certified 2026-12-11 table (1,900 records, 6,188,127 ms).
#
#   powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\audio\Invoke-DqixSseqWalkProof.ps1 `
#       -Sound "C:\...\UNPACKED\data\data\sound" -Certified docs\workbench\sound-effects-2026-12-11.csv `
#       -Out "%TEMP%\dqix-sseq-walk"
param(
    [Parameter(Mandatory = $true)][string]$Sound,
    [string]$Certified,
    [string]$Out
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrEmpty($Certified)) { $Certified = Join-Path $root 'docs\workbench\sound-effects-2026-12-11.csv' }
if ([string]::IsNullOrEmpty($Out)) { $Out = Join-Path $env:TEMP 'dqix-sseq-walk' }
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Media\DqixAudioInventory.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
New-Item -ItemType Directory -Force -Path $Out | Out-Null

$certifiedRows = @{}
$certifiedMs = [double]0
foreach ($row in (Import-Csv -LiteralPath $Certified)) {
    if ($row.used -ne '1') { continue }
    # The first header may carry a byte-order mark, so the column is read by position as well.
    $first = $row.PSObject.Properties.Name[0]
    $key = [string]$row.$first + '|' + $row.archive + '|' + $row.record
    $certifiedRows[$key] = $row
    $certifiedMs += [double]$row.length_ms
}

function Milliseconds($sequence) {
    # Tick to milliseconds from the sequence's own tempo list; the last tempo covers the tail.
    $tempos = $sequence.TempoList
    if ($null -eq $tempos -or $tempos.Count -eq 0) { return $sequence.TickRange * 60000.0 / (48.0 * 120.0) }
    $total = 0.0
    for ($i = 0; $i -lt $tempos.Count; $i++) {
        $next = if ($i + 1 -lt $tempos.Count) { $tempos[$i + 1].Tick } else { $sequence.TickRange }
        if ($next -gt $sequence.TickRange) { $next = $sequence.TickRange }
        if ($next -lt $tempos[$i].Tick) { continue }
        $total += ($next - $tempos[$i].Tick) * 60000.0 / (48.0 * [double]$tempos[$i].Value)
    }
    return $total
}

$rows = New-Object System.Collections.Generic.List[object]
foreach ($file in @('se_norm.sdat', 'se_btl.sdat')) {
    $path = Join-Path $Sound $file
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing sound archive: $path" }
    $sdat = [IO.File]::ReadAllBytes($path)
    $ids = [DqixSdatIndex]::ListFileIds($sdat, 1)
    for ($archiveIndex = 0; $archiveIndex -lt $ids.Length; $archiveIndex++) {
        if ($ids[$archiveIndex] -lt 0) { continue }
        $archive = [DqixSseqArchive]::Read($sdat, $archiveIndex, $file)
        for ($entry = 0; $entry -lt $archive.EntryList.Count; $entry++) {
            if (-not $archive.EntryList[$entry].Used) { continue }
            $result = [ordered]@{ sdat = $file; archive = $archiveIndex; record = $entry; used = 1 }
            foreach ($mode in @(@{ Name = 'bounded'; Shared = $false }, @{ Name = 'shared'; Shared = $true })) {
                try {
                    $sequence = [DqixSseq]::ReadArchiveEntry($archive, $entry, $file, $mode.Shared)
                    $result[$mode.Name + '_notes'] = $sequence.NotesDecoded
                    $result[$mode.Name + '_ticks'] = $sequence.TickRange
                    $result[$mode.Name + '_ms'] = [Math]::Round((Milliseconds $sequence), 1)
                    $result[$mode.Name + '_shared_notes'] = $sequence.SharedAreaNotes
                    $result[$mode.Name + '_shared_tracks'] = $sequence.SharedAreaTracks
                    if ($mode.Name -eq 'bounded') { $result['zero_opcodes'] = $sequence.ZeroOpcodeCount }
                }
                catch {
                    $result[$mode.Name + '_error'] = $_.Exception.Message
                }
            }
            $key = $file + '|' + $archiveIndex + '|' + $entry
            if ($certifiedRows.ContainsKey($key)) {
                $certified = $certifiedRows[$key]
                $result['certified_notes'] = [int]$certified.notes
                $result['certified_ticks'] = [int]$certified.ticks
                $result['certified_ms'] = [double]$certified.length_ms
            }
            $rows.Add([pscustomobject]$result)
        }
    }
}

$csv = Join-Path $Out 'se-walk.csv'
$rows | Export-Csv -LiteralPath $csv -NoTypeInformation -Encoding UTF8

function Total($name) { ($rows | Where-Object { $null -ne $_.$name } | Measure-Object -Property $name -Sum).Sum }
$summary = [ordered]@{
    records = $rows.Count
    certified_records = $certifiedRows.Count
    certified_ms = [Math]::Round($certifiedMs, 1)
    bounded_notes = [int](Total 'bounded_notes')
    shared_notes = [int](Total 'shared_notes')
    bounded_ms = [Math]::Round([double](Total 'bounded_ms'), 1)
    shared_ms = [Math]::Round([double](Total 'shared_ms'), 1)
    bounded_errors = @($rows | Where-Object { $null -ne $_.bounded_error }).Count
    shared_errors = @($rows | Where-Object { $null -ne $_.shared_error }).Count
    bounded_without_notes = @($rows | Where-Object { $null -ne $_.bounded_notes -and $_.bounded_notes -eq 0 }).Count
    shared_only_notes = [int](Total 'bounded_shared_notes')
    zero_opcode_commands = [int](Total 'zero_opcodes')
}
$summary['verified_rows'] = @($rows | Where-Object { $null -ne $_.certified_notes }).Count
if ($summary.verified_rows -gt 0) {
    $summary['bounded_matches_certified_notes'] = @($rows | Where-Object { $null -ne $_.certified_notes -and $_.bounded_notes -eq $_.certified_notes }).Count
    $summary['shared_matches_certified_notes'] = @($rows | Where-Object { $null -ne $_.certified_notes -and $_.shared_notes -eq $_.certified_notes }).Count
}
$summary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'se-walk-summary.json') -Encoding UTF8
$summary | ConvertTo-Json
Write-Output ("CSV: " + $csv)
