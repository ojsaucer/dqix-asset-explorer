<# .SYNOPSIS
Checks the Jay converted-export definition and the converted_export_common_format column.

.DESCRIPTION
ROM-free check over the repository files. It verifies that:
- the ledger CSV has the converted_export_common_format column after converted_export;
- the definition text (Jay's 2026-12-23 04:50 rule and the common-file-format
  examples) is recorded in the ledger summary Markdown and JSON, the manifest
  README, the generator and the measurement report;
- every row value is yes, no, not_run or not_applicable;
- summary totals and per-family counts match the ledger;
- every package row is no and the package total is 0 of 8,189 preview-passing
  rows (0 of 8,193 ledger rows);
- the measurement CSV and Markdown exist and agree on the total.

Exit code 0 means PASS; any failure throws and exits non-zero.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:StartedAt = Get-Date
$checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    $script:checks++
    if (!$Condition) { throw ('CONVERTED EXPORT VERIFY FAILED: ' + $Message) }
}
function Read-Text([string]$Path) {
    if (!(Test-Path -LiteralPath $Path)) { throw ('missing file: ' + $Path) }
    return [IO.File]::ReadAllText($Path)
}

$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
$ledgerPath = Join-Path $Workbench 'coverage-ledger.csv'
$summaryMdPath = Join-Path $Workbench 'coverage-ledger-summary.md'
$summaryJsonPath = Join-Path $Workbench 'coverage-ledger-summary.json'
$manifestsReadme = Join-Path $Workbench 'manifests\README.md'
$generator = Join-Path $RepoRoot 'ci\Build-DqixCoverageLedger.ps1'
$measureMd = Join-Path $Workbench 'converted-export-measurement-2026-12-23.md'
$measureCsv = Join-Path $Workbench 'converted-export-measurement-2026-12-23.csv'

$needles = @(
    'exported instantly to a popular file format',
    'images to PNG',
    'models to glTF/GLB/OBJ',
    'audio to WAV/MIDI',
    'movies to MP4',
    'tables and text to CSV/JSON/TXT',
    'never counts'
)
foreach ($path in @($summaryMdPath, $summaryJsonPath, $manifestsReadme, $generator, $measureMd)) {
    $text = ((Read-Text $path) -replace '\s+', ' ') -replace '> ', ''
    foreach ($needle in $needles) { Assert-True ($text.Contains($needle)) ($path + ' is missing definition text: ' + $needle) }
    Assert-True ($text.Contains('Raw-copy export of the stored bytes')) ($path + ' lacks the raw-copy exclusion sentence')
    Assert-True ($text.Contains('converted_export_common_format')) ($path + ' does not name converted_export_common_format')
}
foreach ($path in @($summaryMdPath, $summaryJsonPath, $generator, $manifestsReadme, $measureMd)) {
    $text = Read-Text $path
    Assert-True ($text.Contains('separate, unrelated third-party MIDI editor') -or $text.Contains('3rd party midi editor')) ($path + ' lacks the third-party MIDI editor example')
}
foreach ($path in @($summaryJsonPath, $generator, $manifestsReadme, $measureMd)) {
    Assert-True (((Read-Text $path) -replace '\s+', ' ').Contains('Raw-copy export of the stored bytes never counts')) ($path + ' lacks the full raw-copy exclusion sentence')
}

$summary = (Read-Text $summaryJsonPath) | ConvertFrom-Json
$definition = [string]$summary.ConvertedExportCommonFormat.Definition
Assert-True ($definition.Contains('exported instantly to a popular file format')) 'summary ConvertedExportCommonFormat.Definition lacks Jay rule'
Assert-True ($definition.Contains('tables and text to CSV/JSON/TXT')) 'summary ConvertedExportCommonFormat.Definition lacks target examples'

Add-Type -AssemblyName Microsoft.VisualBasic
$expectedHeader = @('schema_version','resource_id','content_sha256','original_path','family','format','layer','size_bytes','non_gap','duplicate_occurrence','duplicate_of','extraction_availability','discovery','source_bytes_resolved','classification','classification_status','routing','route_outcome','route_target','metadata','hex_inspection','raw_export','raw_export_hash_match','hash_verification','preview','preview_family_run','converted_export','converted_export_common_format','gui_verification','failure','failure_reason','evidence_refs')
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($ledgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(',')
$parser.HasFieldsEnclosedInQuotes = $true
$parser.TrimWhiteSpace = $false
$header = $parser.ReadFields()
Assert-True ($header.Count -eq $expectedHeader.Count) ('ledger header count ' + $header.Count + ', expected ' + $expectedHeader.Count)
for ($i = 0; $i -lt $expectedHeader.Count; $i++) { Assert-True ($header[$i] -eq $expectedHeader[$i]) ('ledger header column ' + $i + ' is ' + $header[$i] + ', expected ' + $expectedHeader[$i]) }
$col = @{}
for ($i = 0; $i -lt $header.Count; $i++) { $col[$header[$i]] = $i }
$iC = $col['converted_export_common_format']; $iFam = $col['family']; $iPrev = $col['preview']; $iPath = $col['original_path']
$counts = @{ yes = 0; no = 0; not_run = 0; not_applicable = 0 }
$famYes = @{}; $famNo = @{}; $famRun = @{}; $famNa = @{}
$rows = 0; $pkgRows = 0; $pkgPreview = 0; $pkgYes = 0; $dataTableYes = 0
while (!$parser.EndOfData) {
    $f = $parser.ReadFields()
    if ($null -eq $f) { continue }
    $rows++
    $v = $f[$iC]
    Assert-True ($v -eq 'yes' -or $v -eq 'no' -or $v -eq 'not_run' -or $v -eq 'not_applicable') ('row ' + $rows + ' invalid converted_export_common_format ' + $v)
    $counts[$v] = [int]$counts[$v] + 1
    $fam = $f[$iFam]
    if (!$famYes.ContainsKey($fam)) { $famYes[$fam] = 0; $famNo[$fam] = 0; $famRun[$fam] = 0; $famNa[$fam] = 0 }
    if ($v -eq 'yes') { $famYes[$fam]++ } elseif ($v -eq 'no') { $famNo[$fam]++ } elseif ($v -eq 'not_run') { $famRun[$fam]++ } else { $famNa[$fam]++ }
    if ($fam -eq 'package') {
        $pkgRows++
        if ($f[$iPrev] -eq 'yes') { $pkgPreview++ }
        if ($v -eq 'yes') { $pkgYes++ }
    }
    if ($fam -eq 'data-table' -and $v -eq 'yes') { $dataTableYes++ }
    if ($fam -eq 'unreferenced') { Assert-True ($v -eq 'not_applicable') 'unreferenced row must be not_applicable' }
    if ($fam -eq 'map' -or $fam -eq 'font') { Assert-True ($v -eq 'not_run') ($fam + ' row must be not_run') }
}
$parser.Close()

Assert-True ($rows -eq 104031) ('ledger rows ' + $rows + ', expected 104031')
Assert-True ($counts['yes'] -eq 75343) ('yes total ' + $counts['yes'] + ', expected 75343')
Assert-True ($counts['no'] -eq 20533) ('no total ' + $counts['no'] + ', expected 20533')
Assert-True ($counts['not_run'] -eq 692) ('not_run total ' + $counts['not_run'] + ', expected 692')
Assert-True ($counts['not_applicable'] -eq 7463) ('not_applicable total ' + $counts['not_applicable'] + ', expected 7463')
Assert-True (($counts['yes'] + $counts['no'] + $counts['not_run'] + $counts['not_applicable']) -eq 104031) 'status totals do not add to 104031'
Assert-True ($pkgRows -eq 8193) ('package rows ' + $pkgRows + ', expected 8193')
Assert-True ($pkgPreview -eq 8189) ('package preview yes ' + $pkgPreview + ', expected 8189')
Assert-True ($pkgYes -eq 0) ('package converted-export yes ' + $pkgYes + ', expected 0 of 8189 preview-passing rows')
Assert-True ($dataTableYes -eq 243) ('data-table yes ' + $dataTableYes + ', expected 243 (224 text + 19 typed)')

$cf = $summary.ConvertedExportCommonFormat
foreach ($v in @('yes','no','not_run','not_applicable')) { Assert-True ([int]$cf.CountsAllRows.$v -eq [int]$counts[$v]) ('summary all-row ' + $v + ' does not match ledger') }
Assert-True ([int]$cf.Package.Rows -eq 8193) 'summary package rows is not 8193'
Assert-True ([int]$cf.Package.PreviewYes -eq 8189) 'summary package preview yes is not 8189'
Assert-True ([int]$cf.Package.ConvertedExportYes -eq 0) 'summary package converted-export yes is not 0'
foreach ($prop in $cf.Families.PSObject.Properties) {
    $fam = $prop.Name; $fs = $prop.Value
    Assert-True ([int]$fs.Yes -eq [int]$famYes[$fam]) ('summary ' + $fam + ' yes does not match ledger')
    Assert-True ([int]$fs.No -eq [int]$famNo[$fam]) ('summary ' + $fam + ' no does not match ledger')
    Assert-True ([int]$fs.NotRun -eq [int]$famRun[$fam]) ('summary ' + $fam + ' not_run does not match ledger')
    Assert-True ([int]$fs.NotApplicable -eq [int]$famNa[$fam]) ('summary ' + $fam + ' not_applicable does not match ledger')
}

$m = Import-Csv -LiteralPath $measureCsv
$mYes = 0; $mNo = 0; $mRun = 0; $mNa = 0
foreach ($r in $m) { $mYes += [int]$r.converted_export_common_format_yes; $mNo += [int]$r.converted_export_common_format_no; $mRun += [int]$r.converted_export_common_format_not_run; $mNa += [int]$r.converted_export_common_format_not_applicable }
Assert-True ($mYes -eq 75343 -and $mNo -eq 20533 -and $mRun -eq 692 -and $mNa -eq 7463) 'measurement CSV totals do not match the ledger'
$mPkg = $m | Where-Object { $_.family -eq 'package' }
Assert-True ([int]$mPkg.rows -eq 8193 -and [int]$mPkg.preview_yes -eq 8189 -and [int]$mPkg.converted_export_common_format_yes -eq 0) 'measurement CSV package row does not match 0 of 8189'

$md = Read-Text $summaryMdPath
Assert-True ($md.Contains('## Converted export in a common file format (Jay definition, 2026-12-23)')) 'summary Markdown lacks the converted export section'
Assert-True ($md.Contains('0 of 8189') -or $md.Contains('0 of 8,189')) 'summary Markdown lacks the package 0 of 8189 line'

# Sound common-format proof manifests: per-row BEFF/SADL manifest and audio proof summary.
$soundManifest = Join-Path $Workbench 'export-sound-common-format-manifest-2026-12-23.tsv'
$audioProof = Join-Path $Workbench 'export-sound-common-format-audio-proof-2026-12-23.tsv'
Assert-True (Test-Path -LiteralPath $soundManifest -PathType Leaf) 'sound common-format manifest is missing'
Assert-True (Test-Path -LiteralPath $audioProof -PathType Leaf) 'audio proof manifest is missing'
$soundRows = @(Import-Csv -LiteralPath $soundManifest -Delimiter "`t")
$effPass = @($soundRows | Where-Object { $_.family -eq 'effect-table' -and $_.status -eq 'pass' })
$sadlPass = @($soundRows | Where-Object { $_.family -eq 'sound-defines' -and $_.status -eq 'pass' })
$sadlRefused = @($soundRows | Where-Object { $_.family -eq 'sound-defines' -and $_.status -eq 'refused' })
Assert-True ($soundRows.Count -eq 111) ('sound manifest rows ' + $soundRows.Count + ', expected 111')
Assert-True ($effPass.Count -eq 107) ('effect-table proof passes ' + $effPass.Count + ', expected 107')
Assert-True ($sadlPass.Count -eq 3) ('sound-defines proof passes ' + $sadlPass.Count + ', expected 3')
Assert-True ($sadlRefused.Count -eq 1) ('sound-defines proof refusals ' + $sadlRefused.Count + ', expected 1')
Assert-True ($sadlRefused[0].original_path -eq 'data/data/sound/sound_data.sadl') 'refused sound-defines row is not sound_data.sadl'
Assert-True ($sadlRefused[0].note -eq 'refused: no #def header.') 'refused sound-defines row lacks the exact refusal reason'
Assert-True ([int]$famYes['effect-table'] -eq 107 -and [int]$famYes['sound-defines'] -eq 3) 'proved sound family yes counts do not match 107 effect-table and 3 sound-defines'
$audioRows = @(Import-Csv -LiteralPath $audioProof -Delimiter "`t")
$midiRows = @($audioRows | Where-Object { $_.family -eq 'audio-midi' })
$midiTotal = 0; foreach ($r in $midiRows) { $midiTotal += [int]$r.files }
$anchorRow = @($midiRows | Where-Object { $_.source -like '*browser row*' })
Assert-True ($midiTotal -eq 1965) ('audio proof MIDI files ' + $midiTotal + ', expected 1965 (1964 sequences + browser anchor)')
Assert-True ($anchorRow.Count -eq 1 -and [int]$anchorRow[0].tracks -eq 17 -and [int]$anchorRow[0].notes -eq 8809) 'audio proof browser-row MIDI anchor lacks 17 tracks / 8,809 notes'
$wavTotal = 0; $wavFrames = [int64]0
foreach ($r in @($audioRows | Where-Object { $_.family -eq 'audio-wav' })) { $wavTotal += [int]$r.files; $wavFrames += [int64]$r.frames }
Assert-True ($wavTotal -eq 2104) ('audio proof WAV files ' + $wavTotal + ', expected 2104')
Assert-True ($wavFrames -eq 98959886) ('audio proof WAV frames ' + $wavFrames + ', expected 98959886')
Assert-True ($md.Contains('| effect-table | 107 | 107 |') -or $md.Contains('| effect-table | 107 |')) 'summary Markdown effect-table row lacks 107 rows'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`effect-table`') 'summary Markdown still lists effect-table as having no converted export'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`sound-defines`') 'summary Markdown still lists sound-defines as having no converted export'

$elapsed = [int64]((Get-Date) - $script:StartedAt).TotalMilliseconds
Write-Host ('PASS converted export definition and ledger column verified checks=' + $checks + ' rows=' + $rows + ' yes=' + $counts['yes'] + ' no=' + $counts['no'] + ' not_run=' + $counts['not_run'] + ' not_applicable=' + $counts['not_applicable'] + ' package_yes=' + $pkgYes + ' package_preview_yes=' + $pkgPreview)
