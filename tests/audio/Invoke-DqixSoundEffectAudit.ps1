# Read-only sound-effect audit. It compiles the application's own audio files and the audit, then
# binds every used SSAR record, renders a bounded sample to WAV, and exports the same entries to MIDI.
# It writes only to -Out. It never writes to the ROM or a prepared workspace.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Sdat,
    [string]$Music,
    [string]$Out = (Join-Path $env:TEMP 'dqix-se-audit'),
    [int]$Render = 120,
    [int]$Midi = 120,
    [switch]$MeasureOnly
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$paths = @(
    (Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $root 'src\DqixDesktop\Media\DqixAudioInventory.cs'),
    (Join-Path $PSScriptRoot 'DqixSoundEffectAudit.cs')
)
Add-Type -Path $paths -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

$resolved = @()
$list = @($Sdat); if ($Music) { $list += $Music }; foreach ($path in $list) { $resolved += (Resolve-Path $path).Path }
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$outPath = (Resolve-Path -LiteralPath $Out).Path

$json = [DqixSoundEffectAudit]::Run($resolved, $outPath, $Render, $Midi, (-not $MeasureOnly))
$s = Get-Content -LiteralPath $json -Raw | ConvertFrom-Json

Write-Host ("summary: " + $json)
Write-Host ("archives " + $s.Archives + " refused " + $s.ArchivesRefused + " used records " + $s.UsedRecords + " holes " + $s.Holes)
Write-Host ("distinct sequences " + $s.DistinctSequences + " duplicate occurrences " + $s.DuplicateOccurrences)
Write-Host ("rendered " + $s.Rendered + " in " + $s.RenderedDurationMs + " ms, bytes " + $s.RenderedBytes + ", sample rate " + $s.SampleRate)
Write-Host ("smallest " + $s.SmallestWav.Name + " " + $s.SmallestWav.Bytes + " B; largest " + $s.LargestWav.Name + " " + $s.LargestWav.Bytes + " B")
Write-Host ("midi " + $s.MidiExported + " files, " + $s.MidiBytes + " bytes; over ceiling " + $s.OverCeiling.Count)
Write-Host ("music: " + ($s.MusicComparison | ConvertTo-Json -Compress))
Write-Host ("elapsed " + $s.ElapsedSeconds + " s; rows " + $s.Rows)

